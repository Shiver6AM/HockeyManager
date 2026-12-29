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
    public sealed partial class TeamBrain
    {
        /// <summary>Ticks between decisions: 5 Hz.</summary>
        public const int ThinkTicks = CoreInfo.TickRate / 5;
        /// <summary>How much farther up the ice they start for a man they needn't wait for: Before You Ask (metres).</summary>
        public const double EarlyBy = 3;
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
        private Contract.Tactics? _shape;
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
        /// Update the situation and roles if it's time. <paramref name="humans"/> are the skaters
        /// people control on this team: each keeps whatever role suits where he is, and the AI fills
        /// the others around them.
        /// </summary>
        /// <summary>A teammate a pass is on its way to: he's the one who goes to get it.</summary>
        public int Receiver = -1;

        /// <summary>We put the puck in deep and are going after it: nobody hangs back for it, whatever the system.</summary>
        public bool AfterIt;

        public void Think(Sim.Match m, IReadOnlyList<int> humans, LooseRead loose)
        {
            var carrier = m.Puck.Carrier;
            var key = 0;
            foreach (var p in m.Players) if (p.OnIce && p.Side == Side && !p.IsGoalie && !p.Changing) key = key * 31 + p.Index + 1;
            var due = m.Tick - _lastThink >= m.Level(Side).Ticks(humans.Contains(carrier) ? ThinkTicks / 2 : ThinkTicks) || carrier != _lastCarrier || key != _onIceKey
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
            Tactics = m.CalledBy(Side) ?? Shape(m, m.Team(Side).Setup.Tactics, mine, theirs); // (one of them runs it: the coach has stopped adjusting)

            var roles = (special == SpecialPlay.PowerPlay ? Playbook.PowerPlayRoles(Tactics.Pp, skaters.Count)
                : special == SpecialPlay.PenaltyKill ? Playbook.PenaltyKillRoles(Tactics.Pk, skaters.Count)
                : Roles.For(situation, skaters.Count, Loose, mine == 3 && theirs == 3, HasIt(m, carrier, ours) && Frame(m).U(PuckSpot) < (situation == Situation.OffensiveZone ? Roles.High : 0))).ToList();
            Map.Build(m, Side);
            var tactics = Tactics;
            _nudge.Clear();
            var support = humans.Contains(carrier);
            var early = carrier >= 0 && m.Players[carrier].Side == Side && m.Players[carrier].Can(Skill.BeforeYouAsk);
            if (Roles.Attacking(situation) && special == SpecialPlay.None)
                foreach (var r in roles)
                {
                    if (Roles.Chases(r) || r == Role.Cover) continue;
                    var spot = Anchors.Spot(r, situation, f, PuckSpot, tactics, StrongSide);
                    if (early)
                    {
                        // They're off before he has looked up.
                        var ahead = f.At(f.U(spot) + EarlyBy, spot.Y);
                        _nudge[r] = Map.Nudge(ahead, PuckSpot, SupportRadius * 1.5, SupportLane * 1.6, SupportWidth * 1.3) - spot;
                        continue;
                    }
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
            else if (Loose && Receiver >= 0 && !humans.Contains(Receiver) && roles.Contains(Role.Retrieve) && skaters.Any(p => p.Index == Receiver))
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
                if (!humans.Contains(to)) fixedRole[to] = Role.Retrieve;
                else fixedRole[to] = CarrierSlot;
            }
            if (carrier < 0 && Receiver < 0 && !fixedRole.ContainsValue(Role.Retrieve)) SendOne(m, humans, loose, skaters, roles, fixedRole);
            else if (special == SpecialPlay.PenaltyKill && carrier >= 0 && !ours) PressTheCarrier(m, m.Players[carrier], humans, skaters, roles, fixedRole);
            else if (carrier >= 0 && !ours && roles.Contains(Role.Pressure)) SendAtCarrier(m, m.Players[carrier], humans, skaters, roles, fixedRole);
            foreach (var human in humans)
            {
                if (!m.Players[human].OnIce || fixedRole.ContainsKey(human) || roles.Count == 0) continue;
                var h = m.Players[human];
                // The puck is only his to chase if he's the man on it: otherwise a teammate goes and he keeps the spot he's near.
                var open = roles.Where(r => !Roles.Chases(r) || OnTheCarrier(m, h, skaters)).DefaultIfEmpty(roles[0]);
                var best = open.OrderBy(r => Vec2.Distance(h.Position, Anchor(m, r, loose))).First();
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
            PickUpMen(m, humans);
        }

        /// <summary>One of our defencemen has the puck, or a pass is on its way to him.</summary>
        private bool HasIt(Sim.Match m, int carrier, bool ours) => ours && (carrier >= 0 ? carrier : Receiver) is var who && who >= 0 && m.Players[who].Setup.Pos == "D";

        /// <summary>The last man back leaves the puck to somebody else who is less than this much farther from it (metres).</summary>
        public const double LastMan = 6;

        /// <summary>The man nearest our net, with the puck still outside our end: if he goes for it and misses there's nobody behind him.</summary>
        private PlayerState? LastBack(Sim.Match m, List<PlayerState> skaters, Vec2 puck)
        {
            var f = Frame(m);
            if (f.U(puck) < -RinkGeometry.BlueLineX) return null;
            PlayerState? last = null;
            foreach (var p in skaters) if (last == null || f.U(p.Position) < f.U(last.Position)) last = p;
            return last;
        }

        /// <summary>How far to our side of the opponent nearest our net the last man stays (metres), and how far back he'll go for it.</summary>
        public const double Behind = 7, BehindTo = -20;

        /// <summary>Nobody of theirs is left behind our last man, whoever has the puck; and with it loose and in doubt, both men back give some ground.</summary>
        private Vec2 StayBack(Sim.Match m, Vec2 spot, Role r, AttackFrame f, LooseRead loose)
        {
            var u = f.U(spot);
            if (Situation == Situation.Regroup && Loose && Receiver < 0 && loose.Lead(Side) < SafeLead) u -= 3;
            if (r == Role.Cover || r == Role.WeakD)
                foreach (var q in m.Players)
                    if (q.OnIce && !q.IsGoalie && !q.Changing && q.Side != Side)
                        u = System.Math.Min(u, System.Math.Max(BehindTo, f.U(q.Position + q.Velocity * 0.4) - Behind));
            return u < f.U(spot) ? f.At(u, spot.Y) : spot;
        }

        /// <summary>
        /// On the forecheck a defenceman leaves the line for the puck only as his system says, which is counted as so many metres
        /// farther away: in a 2-1-2 to come down the wall on it, otherwise when nobody else is near.
        /// </summary>
        private double Leaves(PlayerState p, AttackFrame f, Vec2 puck)
        {
            if (Situation != Situation.Forecheck || p.Setup.Pos != "D") return 0;
            var wall = System.Math.Abs(puck.Y) > 8.5 && f.U(puck) < RinkGeometry.GoalLineX - 6;
            return Tactics?.Forecheck switch { "aggressive" => wall ? 0 : 4, "trap" => 9, _ => wall ? 3 : 6 };
        }

        /// <summary>A teammate leaves a loose puck to a person who is this much (seconds) nearer to it and going for it.</summary>
        public const double LeaveIt = 0.15;
        /// <summary>The man already going for it keeps going unless another gets there this much (seconds) sooner.</summary>
        public const double KeepGoing = 0.2;

        /// <summary>
        /// A loose puck: the man who can get there first goes, whatever he was doing. (Holding men to their roles for
        /// three quarters of a second left the nearest one watching while another skated over from across the ice, and a
        /// person near the puck had it left to him whether he wanted it or not: the owner's second playtest.)
        /// </summary>
        private void SendOne(Sim.Match m, IReadOnlyList<int> humans, LooseRead loose, List<PlayerState> skaters, List<Role> roles, Dictionary<int, Role> given)
        {
            var job = roles.Contains(Role.Retrieve) ? Role.Retrieve : Role.Pressure;
            PlayerState? first = null;
            var last = LastBack(m, skaters, loose.AtFor(Side));
            var soonest = double.MaxValue;
            foreach (var p in skaters)
            {
                if (humans.Contains(p.Index) || given.ContainsKey(p.Index)) continue;
                var s = loose.SecondsFor(p.Index) + (last == p ? LastMan / 8 : 0) - (Roles.Chases(_role[p.Index]) ? KeepGoing : 0) + (p.DownTicks > 0 ? 1 : 0);
                if (s >= soonest) continue;
                soonest = s;
                first = p;
            }
            soonest -= LeaveIt;
            foreach (var human in humans)
            {
                if (given.ContainsKey(human) || !m.Players[human].OnIce || !skaters.Contains(m.Players[human])) continue;
                var h = m.Players[human];
                var to = loose.AtFor(human) - h.Position;
                var going = to.Length < 1.5 || Vec2.Dot(h.Velocity, to.Normalized()) > 0.35 * h.Skating.TopSpeed;
                var his = loose.SecondsFor(human);
                if (first != null && !(going && his < soonest)) continue;
                first = h;
                if (going) soonest = his; // of two people going for it, the nearer
            }
            if (first == null) return;
            // The kill's shapes have nobody to chase: he leaves the spot nearest him.
            if (!roles.Remove(job) && roles.Count > 0)
                roles.Remove(roles.Contains(_role[first.Index]) ? _role[first.Index] : roles.OrderBy(r => Vec2.Distance(first.Position, Anchor(m, r, loose))).First());
            given[first.Index] = job;
        }

        /// <summary>Being up ice of the carrier counts as this much farther away (metres): the man between him and the net goes first.</summary>
        public const double WrongSide = 3;
        /// <summary>The man already on him stays on him unless another is this much nearer (metres).</summary>
        public const double StayOn = 2;

        /// <summary>Somebody always goes at the man with the puck: the nearest, for choice from the goal side of him.</summary>
        private void SendAtCarrier(Sim.Match m, PlayerState c, IReadOnlyList<int> humans, List<PlayerState> skaters, List<Role> roles, Dictionary<int, Role> given)
        {
            if (c.IsGoalie && !c.GoalieOut) return; // out of his net with it he's fair game, for a stick
            var f = Frame(m);
            var at = c.Position + c.Velocity * 0.5;
            var last = LastBack(m, skaters, at);
            double Away(PlayerState p) => Vec2.Distance(p.Position + p.Velocity * 0.3, at) + (f.U(p.Position) > f.U(c.Position) + 1 ? WrongSide : 0)
                - (_role[p.Index] == Role.Pressure ? StayOn : 0) + (p.DownTicks > 0 ? 6 : 0) + (last == p ? LastMan : 0) + Leaves(p, f, at);
            PlayerState? first = null;
            foreach (var p in skaters)
            {
                // Nobody leaves the front of the net to chase up high.
                if (humans.Contains(p.Index) || given.ContainsKey(p.Index) || Situation == Situation.DefensiveZone && _role[p.Index] == Role.WeakD && Vec2.Distance(at, f.OwnNet) > 9) continue;
                if (first == null || Away(p) < Away(first)) first = p;
            }
            // A person already on him does the job himself.
            if (first == null || humans.Any(h => !given.ContainsKey(h) && skaters.Contains(m.Players[h]) && Vec2.Distance(m.Players[h].Position, at) < 2.5)) return;
            roles.Remove(Role.Pressure);
            given[first.Index] = Role.Pressure;
        }

        /// <summary>A penalty killer within this of the man with the puck goes at him (metres), and stays on him out to the second.</summary>
        public const double PressWithin = 3.5, PressUntil = 5;
        /// <summary>With the puck held this long (seconds) somebody goes from further away: standing still with it is over.</summary>
        public const double PressAfter = 1.4;
        private int _presser = -1;

        /// <summary>Killing a penalty: the nearest man pressures the puck and the other three hold the middle behind him.</summary>
        private void PressTheCarrier(Sim.Match m, PlayerState c, IReadOnlyList<int> humans, List<PlayerState> skaters, List<Role> roles, Dictionary<int, Role> given)
        {
            if (roles.Contains(Role.Pressure) || c.IsGoalie) return; // the aggressive kill always does
            PlayerState? first = null;
            var least = double.MaxValue;
            foreach (var p in skaters)
            {
                if (humans.Contains(p.Index) || given.ContainsKey(p.Index) || p.DownTicks > 0) continue;
                var d = Vec2.Distance(p.Position + p.Velocity * 0.2, c.Position) - (p.Index == _presser ? 1.5 : 0);
                if (d >= least) continue;
                least = d;
                first = p;
            }
            var reach = first != null && first.Index == _presser ? PressUntil : PressWithin + 5 * Math.Max(0, m.Puck.CarryTicks * CoreInfo.Dt - PressAfter);
            if (first == null || least > reach || humans.Any(h => Vec2.Distance(m.Players[h].Position, c.Position) < 2.5))
            {
                _presser = -1;
                return;
            }
            _presser = first.Index;
            // The lowest spot is covered to the end: he gives up his own, or the one farthest from the net of those left.
            var own = Frame(m).OwnNet;
            if (roles.Count > 0)
                roles.Remove(roles.Contains(_role[first.Index]) ? _role[first.Index]
                    : roles.OrderByDescending(r => Vec2.Distance(Playbook.PenaltyKillSpot(r, Tactics!.Pk, Frame(m), PuckSpot, StrongSide), own)).First());
            given[first.Index] = Role.Pressure;
        }

        /// <summary>He's the nearest of his team to the man (or puck) they're after, or on him already.</summary>
        private static bool OnTheCarrier(Sim.Match m, PlayerState h, List<PlayerState> skaters)
        {
            var puck = m.Puck.Position.XY;
            var mine = Vec2.Distance(h.Position, puck);
            return mine < 2.5 || skaters.All(p => p == h || Vec2.Distance(p.Position, puck) > mine);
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
            // A defenceman at the line walks it to the middle, where the lane to the net is, instead of taking it down low.
            if (c.Setup.Pos == "D" && u < gl - PointLine - 1 && Decisions.RoomAhead(m, c, (f.TheirNet - c.Position).Normalized()) >= StepIn)
                return f.At(gl - PointLine, y * 0.6);
            if (c.Setup.Pos == "D" && u < gl - PointLine)
                return f.At(RinkGeometry.BlueLineX + 3, System.Math.Abs(y) > 1 ? y - System.Math.Sign(y) * 7 : (c.Velocity.Y >= 0 ? 5 : -5));
            double side = System.Math.Abs(y) > 1.5 ? System.Math.Sign(y) : System.Math.Abs(c.Velocity.Y) > 1 ? System.Math.Sign(c.Velocity.Y) : StrongSide;
            if (u > gl - 1.5) return f.At(gl - 5, side * 10); // from below the goal line, up the wall
            // Round and round: down the wall and up the circle, or the other way, as he's already going.
            var down = f.U(c.Velocity) >= 0;
            if (down && u > gl - 5.5) down = false;
            if (!down && u < gl - 12) down = true;
            return down ? f.At(gl - 4, side * 9.5) : f.At(gl - 14, side * 6.5);
        }

        /// <summary>A defenceman at the point with this much ice between him and the net (metres) steps into it.</summary>
        public const double StepIn = 7;
        /// <summary>What one of his own men in the way takes off a way up the ice (metres of open ice).</summary>
        private const double OwnManInTheWay = 2.5;
        /// <summary>The ways up the ice a carrier looks at, radians off straight ahead.</summary>
        private static readonly double[] Headings = { 0, -0.35, 0.35, -0.7, 0.7, -1.05, 1.05 };

        /// <summary>
        /// Bringing it up: into the ice that's open in front of him, a dozen metres on, so he's skating through the spot and not to it.
        /// With nothing between the ways he goes where the team's system would have him, and keeps on as he's going.
        /// </summary>
        private Vec2 OpenIce(Sim.Match m, PlayerState c, AttackFrame f)
        {
            var page = Anchors.Spot(Role.Carrier, Situation, f, PuckSpot, Tactics ?? m.Team(Side).Setup.Tactics, StrongSide);
            var toPage = (page - c.Position).Normalized();
            var (best, pick) = (double.MinValue, page);
            foreach (var h in Headings)
            {
                var way = f.At(DetMath.Cos(h), DetMath.Sin(h));
                var at = c.Position + way * 12;
                if (System.Math.Abs(at.Y) > RinkGeometry.HalfWidth - 2)
                {
                    // He comes to the boards on the way: up along them from there.
                    if (System.Math.Abs(h) > 0.4) continue;
                    at = new Vec2(at.X, System.Math.Sign(at.Y) * (RinkGeometry.HalfWidth - 2));
                }
                var v = Decisions.RoomAhead(m, c, (at - c.Position).Normalized()) * DetMath.Cos(h) + 1.5 * Vec2.Dot(way, toPage) + 0.35 * Vec2.Dot(way, c.Velocity);
                // Not through his own men.
                foreach (var q in m.Players)
                {
                    if (!q.OnIce || q.IsGoalie || q == c || q.Side != Side) continue;
                    var off = q.Position - c.Position;
                    var along = Vec2.Dot(off, (at - c.Position).Normalized());
                    if (along > 0 && along < 9 && (off - (at - c.Position).Normalized() * along).Length < 2.5) v -= OwnManInTheWay;
                }
                if (v > best) (best, pick) = (v, at);
            }
            return pick;
        }

        /// <summary>Farther from the goal line than this (metres), a defenceman with the puck is at the point.</summary>
        public const double PointLine = 11.5;

        /// <summary>
        /// Set up with the puck: nobody stands still. Each man works a short way up and down (or along) from his spot, out
        /// of step with the others, so there's always somebody arriving in space and the kill has to keep moving.
        /// </summary>
        private Vec2 Working(Sim.Match m, Role r, AttackFrame f, PlayerState who)
        {
            double du, dv, period;
            switch (r)
            {
                case Role.PpPoint: case Role.PpWeakPoint: (du, dv, period) = (0.3, 2.2, 4.5); break; // along the line
                case Role.PpHalfWall: (du, dv, period) = (1.8, 0.9, 4.0); break; // up and down the wall
                case Role.PpFlank: (du, dv, period) = (1.6, 0.8, 3.6); break;
                case Role.PpBumper: (du, dv, period) = (1.4, 1.8, 3.2); break;
                case Role.PpLowPost: (du, dv, period) = (0.5, 1.6, 3.4); break;
                case Role.Point: case Role.Cover: (du, dv, period) = (0.3, 2.0, 5.0); break;
                case Role.Support: (du, dv, period) = (1.6, 1.8, 4.2); break;
                case Role.Wide: (du, dv, period) = (1.6, 0.8, 4.2); break;
                default: return Vec2.Zero;
            }
            var t = 2 * System.Math.PI * (m.Tick * CoreInfo.Dt / period + who.Index * 0.37);
            return f.At(du * DetMath.Sin(t), dv * DetMath.Cos(t));
        }

        private Vec2 _walk;
        private int _walkTick = int.MinValue / 2, _walkFor = -1;

        /// <summary>
        /// Where a man on the power play takes the puck: the best place a stride or two away. A step to open a lane to the
        /// net or draw a killer beats standing on his spot, which is where every power play used to die.
        /// </summary>
        private Vec2 PowerPlayWalk(Sim.Match m, PlayerState c, AttackFrame f, Vec2 spot)
        {
            if (_walkFor == c.Index && m.Tick - _walkTick < 20) return _walk;
            var net = f.TheirNet;
            var best = double.MinValue;
            var pick = spot;
            for (var k = 0; k < 16; k++)
            {
                var at = c.Position + Vec2.FromAngle(k * System.Math.PI / 8) * 3.5;
                if (RinkGeometry.BoardDistance(at) > -1 || f.U(at) < RinkGeometry.BlueLineX + 2 || f.U(at) > RinkGeometry.GoalLineX - 1) continue;
                var room = 30.0;
                foreach (var q in m.Players)
                    if (q.OnIce && !q.IsGoalie && q.Side != Side) room = System.Math.Min(room, Vec2.Distance(q.Position + q.Velocity * 0.4, at));
                var v = 0.35 * System.Math.Min(5, room) + (Map.LaneClear(at, net, 0.9) ? 0.8 : 0) - 0.05 * Vec2.Distance(at, net) - 0.18 * System.Math.Max(0, Vec2.Distance(at, spot) - 1.5)
                    + 0.35 * Vec2.Dot((at - c.Position).Normalized(), c.Velocity.Normalized()); // he keeps going the way he's going
                if (v <= best) continue;
                best = v;
                pick = at;
            }
            (_walk, _walkTick, _walkFor) = (pick, m.Tick, c.Index);
            return pick;
        }

        /// <summary>
        /// The other side is on its way out of its zone with the puck: the men at the line give ground, always ahead of it.
        /// Until then they hold the line, and keep the puck in.
        /// </summary>
        private Vec2 HoldTheLine(Vec2 spot, Role r, AttackFrame f, Vec2 puck)
        {
            var ahead = r == Role.StrongD ? 6.5 : 10;
            var u = System.Math.Min(f.U(spot), f.U(puck) - ahead);
            return f.At(System.Math.Max(-2, u), spot.Y);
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

        private void PickUpMen(Sim.Match m, IReadOnlyList<int> humans)
        {
            var before = (int[])_mark.Clone();
            for (var i = 0; i < _mark.Length; i++) _mark[i] = -1;
            var lured = Lured(m, humans);
            if (Situation != Situation.DefensiveZone) return;
            var net = Frame(m).OwnNet;
            var threats = m.Players.Where(q => q.OnIce && !q.IsGoalie && q.Side != Side && q.Index != m.Puck.Carrier && !lured.Contains(q.Index) && !m.Hot(q) && !m.Unmarked(q) && Vec2.Distance(q.Position + q.Velocity * 0.5, net) < MarkWithin)
                .OrderBy(q => Vec2.Distance(q.Position, net) + 0.5 * System.Math.Abs(q.Position.Y)).ThenBy(q => q.Index).ToList();
            foreach (var q in threats)
            {
                var best = -1;
                var least = MarkReach;
                foreach (var p in m.Players)
                {
                    if (!p.OnIce || p.IsGoalie || p.Side != Side || humans.Contains(p.Index) || p.Changing || _mark[p.Index] >= 0 || !Marks(_role[p.Index]) || _role[p.Index] == Role.High && Early(m)) continue;
                    var d = Vec2.Distance(p.Position + p.Velocity * 0.3, q.Position) - (before[p.Index] == q.Index ? 2.5 : 0); // he stays with his man
                    if (d >= least) continue;
                    least = d;
                    best = p.Index;
                }
                if (best >= 0) _mark[best] = q.Index;
            }
        }

        /// <summary>A man skating hard without the puck, if that's what he's good at: the nearest goes with him wherever it is, and so does the next. One who always gets it straight back has the nearest with him as well, once they've worked that out. Who they are.</summary>
        private List<int> Lured(Sim.Match m, IReadOnlyList<int> humans)
        {
            var after = new List<int>();
            if (Roles.Attacking(Situation) || Situation == Situation.Forecheck) return after;
            foreach (var q in m.Players)
            {
                var known = m.WorkedOut(q);
                if (q.Side == Side || !known && !m.Lures(q)) continue;
                after.Add(q.Index);
                foreach (var p in m.Players.Where(p => p.OnIce && !p.IsGoalie && p.Side == Side && !humans.Contains(p.Index) && !p.Changing && p.DownTicks == 0 && !Roles.Chases(_role[p.Index]) && Vec2.Distance(p.Position, q.Position) < LureReach)
                             .OrderBy(p => Vec2.Distance(p.Position, q.Position)).ThenBy(p => p.Index).Take(known ? 1 : 2)) _mark[p.Index] = q.Index;
            }
            return after;
        }

        /// <summary>How near a man has to be to go with a decoy (metres).</summary>
        public const double LureReach = 11;

        /// <summary>We have a man who hits a stick at their line from our own end, so the wingers leave for it early.</summary>
        private bool Early(Sim.Match m) => Special == SpecialPlay.None && m.With(Side, Skill.HomeRun) != null;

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

        /// <summary>From this long before the end of the last period (minutes of a full one) the score decides how a team that's ahead, or level and happy with a point, plays it.</summary>
        public const double SitOnLead = 20, PlayForPoint = 20;

        /// <summary>
        /// How they forecheck now. A kill sits back and a power play goes and gets the puck. Late in a game the score decides: a
        /// team that's ahead, or level and playing for the point, clogs the middle.
        /// </summary>
        private Contract.Tactics Shape(Sim.Match m, Contract.Tactics t, int mine, int theirs)
        {
            var forecheck = t.Forecheck;
            if (mine < theirs) forecheck = "trap";
            else if (mine > theirs) forecheck = "aggressive";
            else if (!m.IsOvertime && m.Period == m.Setup.Rules.Periods)
            {
                var left = 20 * (1 - m.PeriodTicks / (double)m.PeriodLengthTicks);
                var up = m.Team(Side).Score - m.Opponent(Side).Score;
                if (up > 0 && left < SitOnLead || up == 0 && left < PlayForPoint) forecheck = "trap";
            }
            if (AfterIt && forecheck == "trap" && mine >= theirs) forecheck = "balanced"; // no sense putting it in to wait for it
            if (forecheck == t.Forecheck) return t;
            if (_shape == null || _shape.Forecheck != forecheck)
                _shape = new Contract.Tactics { Forecheck = forecheck, Offense = t.Offense, Pp = t.Pp, Pk = t.Pk, FUsage = t.FUsage, DUsage = t.DUsage };
            return _shape;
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
            {
                var own = Playbook.PowerPlaySpot(CarrierSlot, Tactics!.Pp, _skaters, f, PuckSpot, PowerPlaySide);
                return m.Puck.Carrier >= 0 && m.Players[m.Puck.Carrier].Side == Side ? PowerPlayWalk(m, m.Players[m.Puck.Carrier], f, own) : own;
            }
            if (r == Role.Carrier && (Situation == Situation.Regroup || Situation == Situation.Breakout) && m.Puck.Carrier >= 0 && m.Players[m.Puck.Carrier].Side == Side
                && f.U(m.Players[m.Puck.Carrier].Position) > -RinkGeometry.GoalLineX + 3) return OpenIce(m, m.Players[m.Puck.Carrier], f);
            // Defending, read where the carrier is going, not where he is: gaps open before he arrives.
            var from = PuckSpot;
            if (!Roles.Attacking(Situation) && m.Puck.Carrier >= 0) from += m.Players[m.Puck.Carrier].Velocity * Lead;
            var tactics = Tactics ?? m.Team(Side).Setup.Tactics;
            var spot = Playbook.IsPowerPlay(r) ? Playbook.PowerPlaySpot(r, tactics.Pp, _skaters, f, PuckSpot, PowerPlaySide)
                : Playbook.IsPenaltyKill(r) ? Playbook.PenaltyKillSpot(r, tactics.Pk, f, from, StrongSide)
                : Anchors.Spot(r, Situation, f, from, tactics, StrongSide);
            if (_nudge.TryGetValue(r, out var n)) spot += n;
            if (Roles.Chases(r)) return spot;
            if (Situation == Situation.Forecheck && (r == Role.StrongD || r == Role.WeakD) && m.Puck.Carrier >= 0) spot = HoldTheLine(spot, r, f, from);
            if (Situation == Situation.OffensiveZone && who != null && m.Puck.Carrier >= 0)
            {
                spot += Working(m, r, f, who);
                if (f.U(spot) < RinkGeometry.BlueLineX + 1.2) spot = f.At(RinkGeometry.BlueLineX + 1.2, spot.Y);
            }
            if (who != null && !Playbook.IsPowerPlay(r) && !Playbook.IsPenaltyKill(r)) spot = Playbook.ForPlayer(spot, r, Situation, f, who.Setup, StrongSide);
            if (who != null && GoesUp(r)) spot = UpIce(m, spot, f, who);
            spot = KeepOff(spot, m.Puck.Position.XY, Playbook.Berth(r));
            if (Early(m))
            {
                if (Situation == Situation.Breakout && (r == Role.Far || r == Role.Wide)) spot = f.At(RinkGeometry.BlueLineX - 1.2, spot.Y);
                else if (Situation == Situation.DefensiveZone && r == Role.High) spot = f.At(-1, spot.Y);
            }
            if (m.AllGo(Side) && Roles.ForDefence(r) && Roles.Attacking(Situation)) spot = f.At(System.Math.Max(f.U(spot), System.Math.Min(f.U(PuckSpot) - 2.5, RinkGeometry.GoalLineX - 7)), spot.Y); // all five
            else if (Special == SpecialPlay.None && Roles.ForDefence(r) && Situation != Situation.DefensiveZone && Situation != Situation.Breakout) spot = StayBack(m, spot, r, f, loose);
            return Anchors.Onside(spot, f, m.Puck.Position.XY);
        }

        /// <summary>
        /// We've got it and are on the way up: a forward already ahead of his spot stays up there for the pass,
        /// this far past it (metres), rather than skating back to the puck.
        /// </summary>
        public const double StayAhead = 1.5;

        private bool GoesUp(Role r) => Special == SpecialPlay.None && (Situation == Situation.Breakout || Situation == Situation.Regroup) && (r == Role.Support || r == Role.Far || r == Role.Wide);

        private Vec2 UpIce(Sim.Match m, Vec2 spot, AttackFrame f, PlayerState who)
        {
            var ours = m.Puck.Carrier >= 0 ? m.Players[m.Puck.Carrier].Side == Side : Receiver >= 0;
            if (!ours) return spot; // not ours for sure yet
            var u = f.U(spot);
            u = System.Math.Max(u, System.Math.Min(f.U(who.Position), u + StayAhead));
            return f.At(System.Math.Min(u, RinkGeometry.GoalLineX - 3), spot.Y);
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
    public sealed partial class LooseRead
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
            PuckPrediction.Predict(m.Puck.Position, m.Puck.Velocity, m.Puck.InNet, Horizon, Path, Every, m.Feel);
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
