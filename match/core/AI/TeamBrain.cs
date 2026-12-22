using System;
using System.Collections.Generic;
using System.Linq;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Rink;
using HockeyGM.Match.Sim;
using HockeyGM.Match.View;

namespace HockeyGM.Match.AI
{
    /// <summary>
    /// One team's brain. Five times a second (and at once when possession changes) it reads the
    /// game, picks the situation, and gives every skater on the ice one role in it with the
    /// Hungarian method. Hysteresis and minimum hold times stop roles flickering.
    /// </summary>
    public sealed class TeamBrain
    {
        /// <summary>Ticks between decisions: 5 Hz.</summary>
        public const int ThinkTicks = CoreInfo.TickRate / 5;
        /// <summary>With a person on the puck, how far from his spot a teammate goes to get open, what a clear lane is worth to him, and how clear it must be (metres).</summary>
        public const double SupportRadius = 6, SupportLane = 0.7, SupportWidth = 2.2;
        /// <summary>A role is kept at least this long unless the situation changes.</summary>
        public const int HoldTicks = 45;
        /// <summary>A new role must be this much cheaper than the current one (the 15% of the plan).</summary>
        public const double Hysteresis = 0.85;
        /// <summary>Time on top of the cost of a role a skater isn't built for (a forward on the point, a D up front).</summary>
        public const double OffPositionCost = 0.8;

        public Side Side { get; }
        public Situation Situation { get; private set; }
        /// <summary>The puck is loose and this team expects to win it.</summary>
        public bool Loose { get; private set; }
        public readonly InfluenceMap Map = new InfluenceMap();

        private readonly Role[] _role;
        private readonly int[] _since;
        /// <summary>Per role: the anchor's offset from the open-ice nudge, kept between decisions.</summary>
        private readonly Dictionary<Role, Vec2> _nudge = new Dictionary<Role, Vec2>();
        private int _lastThink = int.MinValue;
        private int _lastCarrier = -2;
        private int _expectSide = -1;
        private int _onIceKey;
        private int _lastReceiver = -1;

        /// <summary>Special teams set up (stage 10): the formation's spots or the kill's shape replace the ordinary roles.</summary>
        public SpecialPlay Special { get; private set; }
        /// <summary>The side a power play set up on (+1 or -1 in y), kept while it has the zone.</summary>
        public int PowerPlaySide { get; private set; } = 1;
        /// <summary>The power-play spot of the man with the puck: he keeps it while he has it.</summary>
        public Role CarrierSlot { get; private set; }
        /// <summary>The tactics in force: a short-handed team doesn't forecheck hard, whatever its system.</summary>
        public Contract.Tactics? Tactics { get; private set; }
        private Contract.Tactics? _shortTactics;
        private int _skaters = 5;

        public TeamBrain(Side side, int players)
        {
            Side = side;
            _role = new Role[players];
            _since = new int[players];
            _mark = new int[players];
            for (var i = 0; i < players; i++) _mark[i] = -1;
        }

        public Role RoleOf(int player) => _role[player];
        public int RoleSince(int player) => _since[player];

        public AttackFrame Frame(Sim.Match m) => new AttackFrame(m.AttackSign(Side));

        /// <summary>Where the team plays the puck from: the puck, or where a loose puck will be won.</summary>
        public Vec2 PuckSpot { get; private set; }

        /// <summary>The strong side (+1 or -1 in y): it only changes once the puck is clearly across the middle.</summary>
        public int StrongSide { get; private set; } = 1;
        public const double SideBand = 2.5;
        /// <summary>The zone only changes once the puck is clearly across a blue line.</summary>
        public const double ZoneBand = 1.5;
        private Zone _zone = Zone.Neutral;

        /// <summary>
        /// Update the situation and roles if it's time. <paramref name="human"/> is the skater a
        /// person controls on this team (or -1): he keeps whatever role suits where he is, and the
        /// AI fills the others around him.
        /// </summary>
        /// <summary>A teammate a pass is on its way to: he's the one who goes to get it.</summary>
        public int Receiver = -1;

        public void Think(Sim.Match m, int human, LooseRead loose)
        {
            var carrier = m.Puck.Carrier;
            var key = 0;
            foreach (var p in m.Players) if (p.OnIce && p.Side == Side && !p.IsGoalie && !p.Changing) key = key * 31 + p.Index + 1;
            var due = m.Tick - _lastThink >= m.Level(Side).Ticks(human >= 0 && carrier == human ? ThinkTicks / 2 : ThinkTicks) || carrier != _lastCarrier || key != _onIceKey
                || (carrier < 0 && loose.ExpectSide != _expectSide) || Receiver != _lastReceiver;
            _lastReceiver = Receiver;
            if (!due) return;
            _lastThink = m.Tick;
            _lastCarrier = carrier;
            _onIceKey = key;
            _expectSide = loose.ExpectSide;

            var f = Frame(m);
            // Men heading off for a change have no role: the rest cover for them.
            var skaters = m.Players.Where(p => p.OnIce && p.Side == Side && !p.IsGoalie && (!p.Changing || p.Index == carrier)).ToList();
            var ours = carrier >= 0 ? m.Players[carrier].Side == Side : Receiver >= 0 || loose.ExpectSide == (int)Side;
            // A loose puck in front of our net isn't a breakout until it's safely ours: nobody leaves his man for it.
            if (ours && carrier < 0 && Receiver < 0 && f.U(loose.AtFor(Side)) < -RinkGeometry.BlueLineX && m.Puck.LastTouch >= 0
                && m.Players[m.Puck.LastTouch].Side != Side && loose.Lead(Side) < SafeLead) ours = false;
            Loose = carrier < 0 && ours;
            PuckSpot = carrier >= 0 ? m.Puck.Position.XY : loose.AtFor(Side);
            if (PuckSpot.Y * StrongSide < -SideBand) StrongSide = -StrongSide;
            var zone = RinkGeometry.ZoneOf(PuckSpot.X, f.Sign);
            if (zone != _zone && (RinkGeometry.ZoneOf(PuckSpot.X - ZoneBand, f.Sign) == _zone || RinkGeometry.ZoneOf(PuckSpot.X + ZoneBand, f.Sign) == _zone))
                zone = _zone; // within the band of a blue line: keep the zone we had
            _zone = zone;
            var situation = ours
                ? zone == Zone.Defensive ? Situation.Breakout : zone == Zone.Neutral ? Situation.Regroup : Situation.OffensiveZone
                : zone == Zone.Offensive ? Situation.Forecheck : zone == Zone.Neutral ? Situation.NeutralDefence : Situation.DefensiveZone;
            Situation = situation;

            var mine = m.SkatersFor(Side);
            var theirs = m.SkatersFor(Side == Side.Home ? Side.Away : Side.Home);
            var special = mine > theirs && situation == Situation.OffensiveZone ? SpecialPlay.PowerPlay
                : mine < theirs && situation == Situation.DefensiveZone ? SpecialPlay.PenaltyKill
                : SpecialPlay.None;
            if (special == SpecialPlay.PowerPlay && Special != SpecialPlay.PowerPlay) PowerPlaySide = StrongSide;
            Special = special;
            _skaters = skaters.Count;
            Tactics = mine < theirs ? ShortHanded(m.Team(Side).Setup.Tactics) : m.Team(Side).Setup.Tactics;

            var roles = (special == SpecialPlay.PowerPlay ? Playbook.PowerPlayRoles(Tactics.Pp, skaters.Count)
                : special == SpecialPlay.PenaltyKill ? Playbook.PenaltyKillRoles(Tactics.Pk, skaters.Count)
                : Roles.For(situation, skaters.Count, Loose, mine == 3 && theirs == 3)).ToList();
            Map.Build(m, Side);
            var tactics = Tactics;
            _nudge.Clear();
            var support = human >= 0 && carrier == human;
            if (Roles.Attacking(situation) && special == SpecialPlay.None)
                foreach (var r in roles)
                {
                    if (Roles.Chases(r) || r == Role.Cover) continue;
                    var spot = Anchors.Spot(r, situation, f, PuckSpot, tactics, StrongSide);
                    // A person can't tell them where he's looking, so they work harder to get open for him.
                    _nudge[r] = (support ? Map.Nudge(spot, PuckSpot, SupportRadius, SupportLane, SupportWidth) : Map.Nudge(spot, PuckSpot)) - spot;
                }

            // Fixed first: the carrier carries, the person keeps the role nearest him, and anyone
            // who took a role recently keeps it if the situation still has it.
            var fixedRole = new Dictionary<int, Role>();
            if (carrier >= 0 && ours && roles.Contains(Role.Carrier))
            {
                fixedRole[carrier] = Role.Carrier;
                roles.Remove(Role.Carrier);
            }
            else if (Loose && Receiver >= 0 && Receiver != human && roles.Contains(Role.Retrieve) && skaters.Any(p => p.Index == Receiver))
            {
                // A pass is his: he goes for it whatever he was doing.
                fixedRole[Receiver] = Role.Retrieve;
                roles.Remove(Role.Retrieve);
            }
            if (special == SpecialPlay.PowerPlay && carrier >= 0 && ours)
            {
                // The man with the puck plays his own spot in the formation; the others fill the rest.
                var c = m.Players[carrier];
                CarrierSlot = roles.OrderBy(r => Cost(m, c, r, loose) + Inside(m, c, r, loose) - (_role[carrier] == Role.Carrier && r == CarrierSlot ? 0.5 : 0)).First();
                roles.Remove(CarrierSlot);
                fixedRole[carrier] = Role.Carrier;
            }
            else if (special == SpecialPlay.PowerPlay && Loose && skaters.Count > 0)
            {
                // A pass on its way or a loose puck: one man goes for it, the rest keep the formation.
                var to = Receiver >= 0 && skaters.Any(p => p.Index == Receiver) ? Receiver
                    : skaters.OrderBy(p => loose.SecondsFor(p.Index) - (_role[p.Index] == Role.Retrieve ? 0.2 : 0)).First().Index;
                if (_role[to] != Role.Retrieve)
                    CarrierSlot = roles.Contains(_role[to]) ? _role[to] : roles.OrderBy(r => Cost(m, m.Players[to], r, loose) + Inside(m, m.Players[to], r, loose)).First();
                roles.Remove(CarrierSlot);
                if (to != human) fixedRole[to] = Role.Retrieve;
                else fixedRole[to] = CarrierSlot;
            }
            if (human >= 0 && m.Players[human].OnIce && !fixedRole.ContainsKey(human) && roles.Count > 0)
            {
                var h = m.Players[human];
                var best = roles.OrderBy(r => Vec2.Distance(h.Position, Anchor(m, r, loose))).First();
                fixedRole[human] = best;
                roles.Remove(best);
            }
            foreach (var p in skaters)
            {
                if (fixedRole.ContainsKey(p.Index)) continue;
                var r = _role[p.Index];
                if (m.Tick - _since[p.Index] < HoldTicks && roles.Contains(r) && !Roles.Chases(r))
                {
                    fixedRole[p.Index] = r;
                    roles.Remove(r);
                }
            }

            var free = skaters.Where(p => !fixedRole.ContainsKey(p.Index)).ToList();
            while (roles.Count < free.Count) roles.Add(Role.Support);
            var cost = new double[free.Count, roles.Count];
            for (var i = 0; i < free.Count; i++)
            for (var j = 0; j < roles.Count; j++)
                cost[i, j] = Cost(m, free[i], roles[j], loose);
            var pick = Hungarian.Assign(cost);
            for (var i = 0; i < free.Count; i++) fixedRole[free[i].Index] = roles[pick[i]];

            for (var i = 0; i < _role.Length; i++)
            {
                var r = fixedRole.TryGetValue(i, out var got) ? got : Role.None;
                if (r != _role[i])
                {
                    _role[i] = r;
                    _since[i] = m.Tick;
                }
            }
            PickUpMen(m, human);
        }

        /// <summary>
        /// Where a carrier takes it in the attacking zone: at the net if the middle is open; otherwise
        /// round the wall and the circle on his side, always moving, until it opens or a pass does.
        /// </summary>
        private Vec2 WorkTheZone(Sim.Match m, PlayerState c, AttackFrame f)
        {
            const double gl = RinkGeometry.GoalLineX;
            var u = f.U(c.Position);
            var y = c.Position.Y;
            var net = f.At(gl - 3.5, y * 0.25);
            if (u < gl - 1 && WayIn(m, c, net)) return net;
            double side = System.Math.Abs(y) > 1.5 ? System.Math.Sign(y) : System.Math.Abs(c.Velocity.Y) > 1 ? System.Math.Sign(c.Velocity.Y) : StrongSide;
            if (u > gl - 1.5) return f.At(gl - 5, side * 10); // from below the goal line, up the wall
            // Round and round: down the wall and up the circle, or the other way, as he's already going.
            var down = f.U(c.Velocity) >= 0;
            if (down && u > gl - 5.5) down = false;
            if (!down && u < gl - 12) down = true;
            return down ? f.At(gl - 4, side * 9.5) : f.At(gl - 14, side * 6.5);
        }

        /// <summary>Is the way to a spot in front of the net open, with nobody to skate through?</summary>
        private bool WayIn(Sim.Match m, PlayerState c, Vec2 to)
        {
            var d = to - c.Position;
            var len2 = System.Math.Max(1e-6, d.LengthSquared);
            foreach (var q in m.Players)
            {
                if (!q.OnIce || q.IsGoalie || q.Side == Side || q.DownTicks > 0) continue;
                var at = q.Position + q.Velocity * 0.3 - c.Position;
                var t = Vec2.Dot(at, d) / len2;
                if (t < 0.05 || t > 1) continue;
                if ((at - d * t).Length < WayInGap) return false;
            }
            return true;
        }

        // Marking, in our own end: men in front of our net each get a defender, goal side with a stick in
        // the lane. Playing spots alone left the high slot open all night.
        /// <summary>An opponent this close to our net (metres), in front of it, is somebody's man.</summary>
        public const double MarkWithin = 14;
        /// <summary>A defender goes no farther than this to pick up a man; beyond it he holds his spot.</summary>
        public const double MarkReach = 9;
        /// <summary>How far to the net side of his man he plays (metres).</summary>
        public const double MarkGap = 1.1;
        /// <summary>How far toward the puck he shades, against 1 toward the net: his stick is in the lane.</summary>
        public const double MarkShade = 1.6;
        /// <summary>A loose puck in our end is ours only when we're this much (seconds) quicker to it.</summary>
        public const double SafeLead = 0.6;
        /// <summary>The carrier drives the net only with this much room (metres) either side of his way in.</summary>
        public const double WayInGap = 5;
        private readonly int[] _mark;

        /// <summary>The opponent this defender has, or -1.</summary>
        public int MarkOf(int player) => _mark[player];

        private static bool Marks(Role r) => r == Role.StrongD || r == Role.WeakD || r == Role.Slot || r == Role.High || r == Role.Contain;

        private void PickUpMen(Sim.Match m, int human)
        {
            var before = (int[])_mark.Clone();
            for (var i = 0; i < _mark.Length; i++) _mark[i] = -1;
            if (Situation != Situation.DefensiveZone) return;
            var net = Frame(m).OwnNet;
            var threats = m.Players.Where(q => q.OnIce && !q.IsGoalie && q.Side != Side && q.Index != m.Puck.Carrier && Vec2.Distance(q.Position + q.Velocity * 0.5, net) < MarkWithin)
                .OrderBy(q => Vec2.Distance(q.Position, net) + 0.5 * System.Math.Abs(q.Position.Y)).ThenBy(q => q.Index).ToList();
            foreach (var q in threats)
            {
                var best = -1;
                var least = MarkReach;
                foreach (var p in m.Players)
                {
                    if (!p.OnIce || p.IsGoalie || p.Side != Side || p.Index == human || p.Changing || _mark[p.Index] >= 0 || !Marks(_role[p.Index])) continue;
                    var d = Vec2.Distance(p.Position + p.Velocity * 0.3, q.Position) - (before[p.Index] == q.Index ? 2.5 : 0); // he stays with his man
                    if (d >= least) continue;
                    least = d;
                    best = p.Index;
                }
                if (best >= 0) _mark[best] = q.Index;
            }
        }

        /// <summary>Where to stand to cover a man: goal side of him, shaded toward the puck so his stick is in the lane.</summary>
        public Vec2 MarkSpot(Sim.Match m, int man)
        {
            var q = m.Players[man];
            var at = q.Position + q.Velocity * 0.35;
            var net = Frame(m).OwnNet;
            var goalSide = (net - at).Normalized();
            var puckSide = (m.Puck.Position.XY - at).Normalized();
            return RinkGeometry.ClampInside(at + (goalSide + puckSide * MarkShade).Normalized() * MarkGap, 1.0);
        }

        private Contract.Tactics ShortHanded(Contract.Tactics t)
        {
            if (_shortTactics == null)
                _shortTactics = new Contract.Tactics { Forecheck = "trap", Offense = t.Offense, Pp = t.Pp, Pk = t.Pk, FUsage = t.FUsage, DUsage = t.DUsage };
            return _shortTactics;
        }

        /// <summary>
        /// The man bringing the puck in sets up outside (the wall, the point): he doesn't skate it through
        /// the kill to the net-front spot unless he's already there.
        /// </summary>
        private double Inside(Sim.Match m, PlayerState p, Role r, LooseRead loose) =>
            (r == Role.PpNetFront || r == Role.PpBumper || r == Role.PpLowPost) && Vec2.Distance(p.Position, Anchor(m, r, loose, p)) > 4 ? 5 : 0;

        /// <summary>Is this the spot the man's place in his unit gives him? (Units are listed in the formation's slot order.)</summary>
        private bool UnitSpot(Sim.Match m, PlayerState p, Role r)
        {
            var team = m.Team(Side);
            if (Playbook.IsPowerPlay(r))
            {
                var roles = Playbook.PowerPlayRoles(Tactics!.Pp, _skaters);
                if (_skaters <= 4) return System.Array.IndexOf(team.PowerPlay4, p.Index) is int k && k >= 0 && k < roles.Length && roles[k] == r;
                foreach (var unit in team.PowerPlay)
                    if (System.Array.IndexOf(unit, p.Index) is int i && i >= 0) return i < roles.Length && roles[i] == r;
                return false;
            }
            return false;
        }

        /// <summary>Seconds for this skater to take up a role, plus fit and hysteresis.</summary>
        private double Cost(Sim.Match m, PlayerState p, Role r, LooseRead loose)
        {
            double t;
            if (r == Role.Retrieve) t = p.Index == Receiver ? -5 : loose.SecondsFor(p.Index) * 1.5;
            else if (r == Role.Pressure && m.Puck.Carrier >= 0)
                t = Vec2.Distance(p.Position, m.Players[m.Puck.Carrier].Position) / p.Skating.TopSpeed * 1.5;
            else
            {
                var at = Anchor(m, r, loose, p);
                var d = at - p.Position;
                t = d.Length / p.Skating.TopSpeed;
                if (d.Length > 1)
                {
                    var facing = Vec2.Dot(Vec2.FromAngle(p.Facing), d.Normalized());
                    t += (1 - facing) * 0.25; // turning round costs time
                }
            }
            if (!Roles.Chases(r) && Roles.ForDefence(r) != (p.Setup.Pos == "D")) t += OffPositionCost;
            if (r == _role[p.Index]) t = t * Hysteresis - 0.1;
            if (UnitSpot(m, p, r)) t -= 0.6;
            return t - Playbook.Fit(r, Situation, p.Setup);
        }

        /// <summary>The spot for a role right now: the table's spot, nudged to open ice, kept onside.</summary>
        /// <param name="who">The man playing it: his archetype and traits move the spot a little.</param>
        public Vec2 Anchor(Sim.Match m, Role r, LooseRead loose, PlayerState? who = null)
        {
            var f = Frame(m);
            if (r == Role.Retrieve) return loose.AtFor(Side);
            if (r == Role.Carrier && Special != SpecialPlay.PowerPlay && Situation == Situation.OffensiveZone && m.Puck.Carrier >= 0 && m.Players[m.Puck.Carrier].Side == Side) return WorkTheZone(m, m.Players[m.Puck.Carrier], f);
            if (Special == SpecialPlay.PowerPlay && r == Role.Carrier)
                return Playbook.PowerPlaySpot(CarrierSlot, Tactics!.Pp, _skaters, f, PuckSpot, PowerPlaySide);
            // Defending, read where the carrier is going, not where he is: gaps open before he arrives.
            var from = PuckSpot;
            if (!Roles.Attacking(Situation) && m.Puck.Carrier >= 0) from += m.Players[m.Puck.Carrier].Velocity * Lead;
            var tactics = Tactics ?? m.Team(Side).Setup.Tactics;
            var spot = Playbook.IsPowerPlay(r) ? Playbook.PowerPlaySpot(r, tactics.Pp, _skaters, f, PuckSpot, PowerPlaySide)
                : Playbook.IsPenaltyKill(r) ? Playbook.PenaltyKillSpot(r, tactics.Pk, f, from, StrongSide)
                : Anchors.Spot(r, Situation, f, from, tactics, StrongSide);
            if (_nudge.TryGetValue(r, out var n)) spot += n;
            if (Roles.Chases(r)) return spot;
            if (who != null && !Playbook.IsPowerPlay(r) && !Playbook.IsPenaltyKill(r)) spot = Playbook.ForPlayer(spot, r, Situation, f, who.Setup, StrongSide);
            spot = KeepOff(spot, m.Puck.Position.XY, Playbook.Berth(r));
            return Anchors.Onside(spot, f, m.Puck.Position.XY);
        }

        /// <summary>Seconds of the carrier's skating a defending team reads ahead.</summary>
        public const double Lead = 0.8;

        /// <summary>Only the puck role goes to the puck: every other spot stays at least this far from it.</summary>
        public const double PuckBerth = 4.6;

        private static Vec2 KeepOff(Vec2 spot, Vec2 puck, double berth = PuckBerth)
        {
            var d = spot - puck;
            var len = d.Length;
            if (len >= berth) return spot;
            var dir = len > 0.1 ? d / len : RinkGeometry.InwardNormal(puck);
            var pushed = RinkGeometry.ClampInside(puck + dir * berth, 1.0);
            // Against the boards the push can slide back in: go round the puck the other way.
            return Vec2.Distance(pushed, puck) >= berth - 0.5 ? pushed : RinkGeometry.ClampInside(puck - dir * berth, 1.0);
        }
    }

    /// <summary>
    /// A loose puck read once for both teams: its predicted path, when each skater can get to it,
    /// and which team expects to win it (sticky, so a near tie doesn't flip every tick).
    /// </summary>
    public sealed class LooseRead
    {
        public const int Every = 3;
        public const int Horizon = 120;
        public readonly List<Vec3> Path = new List<Vec3>();
        private readonly double[] _seconds;
        private readonly Vec2[] _at;
        public int ExpectSide = -1;
        public int Fastest = -1;
        public Vec2 At;

        public LooseRead(int players)
        {
            _seconds = new double[players];
            _at = new Vec2[players];
        }

        private readonly Vec2[] _sideAt = new Vec2[2];

        public double SecondsFor(int player) => _seconds[player];
        private readonly double[] _sideIn = new double[2];
        /// <summary>How many seconds sooner this team gets to the loose puck than the other.</summary>
        public double Lead(Side side) => _sideIn[1 - (int)side] - _sideIn[(int)side];
        /// <summary>Where this team's quickest skater can get to the puck.</summary>
        public Vec2 AtFor(Side side) => _sideAt[(int)side];
        public Vec2 AtFor(int player) => _at[player];

        public void Read(Sim.Match m)
        {
            if (m.Puck.Carrier >= 0)
            {
                ExpectSide = -1;
                Fastest = -1;
                At = m.Puck.Position.XY;
                _sideAt[0] = _sideAt[1] = At;
                return;
            }
            PuckPrediction.Predict(m.Puck.Position, m.Puck.Velocity, m.Puck.InNet, Horizon, Path, Every);
            double best = double.MaxValue, bestHome = double.MaxValue, bestAway = double.MaxValue;
            foreach (var p in m.Players)
            {
                if (!p.OnIce || p.IsGoalie) continue;
                var (at, s) = Steering.Intercept(p, Path, Every);
                if (p.Index == m.Puck.ReleasedBy) s += m.Puck.ReleaseTicks * CoreInfo.Dt;
                _seconds[p.Index] = s;
                _at[p.Index] = at;
                if (s < best)
                {
                    best = s;
                    Fastest = p.Index;
                }
                if (p.Side == Side.Home && s < bestHome)
                {
                    bestHome = s;
                    _sideAt[0] = at;
                }
                if (p.Side == Side.Away && s < bestAway)
                {
                    bestAway = s;
                    _sideAt[1] = at;
                }
            }
            (_sideIn[0], _sideIn[1]) = (bestHome, bestAway);
            // Sticky: the other team must be clearly quicker to take over.
            if (ExpectSide == (int)Side.Home && bestAway < bestHome - 0.25) ExpectSide = (int)Side.Away;
            else if (ExpectSide == (int)Side.Away && bestHome < bestAway - 0.25) ExpectSide = (int)Side.Home;
            else if (ExpectSide < 0) ExpectSide = bestHome <= bestAway ? (int)Side.Home : (int)Side.Away;
            At = Fastest >= 0 ? _at[Fastest] : m.Puck.Position.XY;
        }
    }
}
