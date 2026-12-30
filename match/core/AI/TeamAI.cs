using System;
using System.Collections.Generic;
using System.Linq;
using HockeyGM.Match.Physics;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Rink;
using HockeyGM.Match.Sim;
using HockeyGM.Match.View;

namespace HockeyGM.Match.AI
{
    /// <summary>
    /// The team AI (stage 5): a brain per team picks the situation and roles, each skater steers to
    /// his role's spot. It only produces <see cref="SkaterIntent"/>s, the same as a controller, and
    /// it reads the match without changing it. Puck decisions (passing, shooting) and actions come
    /// in stage 6, so for now a carrier just carries.
    /// </summary>
    public sealed partial class TeamAI : IInputSource, IDebugSource
    {
        /// <summary>Each skater rethinks his steering every this many ticks (20 Hz), staggered.</summary>
        public const int SteerTicks = 3;
        /// <summary>A new intent is only sent when the stick would move this much (of 127).</summary>
        public const int DeadZone = 4;

        private readonly TeamBrain[] _brains;
        private readonly bool[] _controls;
        /// <summary>The skaters people control on each side, in the order the people were given.</summary>
        private readonly List<int>[] _humans = { new List<int>(), new List<int>() };
        private readonly LooseRead _loose;
        private readonly Vec2[] _target;
        private readonly (int side, int at)[] _round;
        private readonly bool[] _chasing;
        /// <summary>Skating all out until this tick at least: nobody goes in and out of a sprint.</summary>
        private readonly int[] _hustleUntil = new int[64];
        /// <summary>Each skater's spot, eased toward his role's anchor so a jumpy anchor doesn't make him zigzag.</summary>
        private readonly Vec2[] _eased;
        private readonly Role[] _easedFor;
        public const double Ease = 0.3;
        private int _lastCarrier = -2;
        private readonly Rng _rng;
        private readonly int[] _nextDecide;
        private readonly int[] _cooldown;
        private readonly string?[] _decision;
        private readonly List<PuckOption> _scratch = new List<PuckOption>();
        /// <summary>How often each carrier option was picked, for tuning and the failure checks.</summary>
        public readonly Dictionary<string, int> Picks = new Dictionary<string, int>();
        /// <summary>Each skater's last carrier decision, for tuning.</summary>
        public readonly string?[] LastPick;
        /// <summary>Told of every choice a man with the puck makes: what he looked at, best first, and what he picked (for measuring).</summary>
        public Action<PlayerState, IReadOnlyList<PuckOption>, PuckOption>? Decided;
        private int _passFrom = -1, _passTo = -1, _passTick = int.MinValue / 2;
        /// <summary>The last pass the AI chose: from, to, and the tick it was chosen.</summary>
        public (int From, int To, int Tick) LastPass => (_passFrom, _passTo, _passTick);
        /// <summary>
        /// Tell the AI a pass is on its way to this man (the AI's own passes are noted already; this is for a person's).
        /// <paramref name="his"/>: the passer finishes it, so his man shoots it first time only if he asks.
        /// </summary>
        public void ExpectPass(Sim.Match m, int from, int to, bool his = true)
        {
            _passFrom = from;
            _passTo = to;
            _passTick = m.Tick;
            _personsPass = his;
        }

        /// <summary>The passer's own odds of it getting there.</summary>
        public double LastPassOdds { get; private set; }
        /// <summary>Ticks a man takes to settle the puck and look up before he passes or shoots (fewer with offIQ).</summary>
        public const int SettleTicks = 13;
        /// <summary>The same in the slot: just long enough to have it on his stick.</summary>
        public const int SlotSettleTicks = 5;
        /// <summary>Ticks between a defender's stick or body plays.</summary>
        public const int DefendCooldown = 26;
        /// <summary>Ticks a slower level needs to see a shot being wound up, for each time over the usual reaction.</summary>
        public const int BlockReaction = 12;
        /// <summary>A second man doubling the carrier comes this close, on the side away from the first (metres).</summary>
        public const double DoubleGap = 2.2;
        private bool _idle;

        /// <param name="players">How many players the match has.</param>
        /// <param name="sides">The sides it plays; both if none are given.</param>
        public TeamAI(int players, params Side[] sides) : this(players, 0u, sides) { }

        public TeamAI(int players, uint seed, params Side[] sides)
        {
            _rng = new Rng(Rng.DeriveSeed(seed, "team-ai"));
            _nextDecide = new int[players];
            _cooldown = new int[players];
            _decision = new string?[players];
            LastPick = new string?[players];
            _brains = new[] { new TeamBrain(Side.Home, players), new TeamBrain(Side.Away, players) };
            _controls = new[] { sides.Length == 0 || sides.Contains(Side.Home), sides.Length == 0 || sides.Contains(Side.Away) };
            _loose = new LooseRead(players);
            _target = new Vec2[players];
            _round = new (int, int)[players];
            _chasing = new bool[players];
            _eased = new Vec2[players];
            _easedFor = new Role[players];
        }

        public TeamAI(Sim.Match m, params Side[] sides) : this(m.Players.Count, m.Setup.Seed, sides) { }

        /// <summary>For <see cref="Recording.MatchRunner"/>, which builds the match itself.</summary>
        public TeamAI(Contract.MatchSetup setup, params Side[] sides) : this(setup.Home.Players.Count + setup.Away.Players.Count, setup.Seed, sides) { }

        public TeamBrain Brain(Side side) => _brains[(int)side];
        public LooseRead Loose => _loose;

        /// <summary>Carriers choose shots and passes (stage 6). Off, they only carry: for testing positioning alone.</summary>
        public bool PuckDecisions { get; set; } = true;
        /// <summary>Defenders poke, lift, hit and block (stage 6).</summary>
        public bool DefensivePlays { get; set; } = true;

        private readonly int[] _shotCalled = { -1000, -1000 };
        private readonly View.NetSpot[] _shotAim = new View.NetSpot[2];
        /// <summary>A pass a person made is for him to finish: his man shoots it first time only if he asks.</summary>
        private bool _personsPass;

        /// <summary>The person on this side wants the pass on its way one-timed, at that spot on the net.</summary>
        public void CallShot(Side side, View.NetSpot at)
        {
            _shotCalled[(int)side] = _tick;
            _shotAim[(int)side] = at;
        }
        private int _tick;

        /// <summary>The skater the only person on this side controls (-1 for none). The AI plays around him.</summary>
        public void SetHuman(Side side, int player)
        {
            _humans[(int)side].Clear();
            AddHuman(side, player);
        }

        /// <summary>One more skater on this side a person controls (-1 for none). <see cref="SetHuman"/> starts the side over.</summary>
        public void AddHuman(Side side, int player)
        {
            if (player >= 0) _humans[(int)side].Add(player);
        }

        private bool IsHuman(PlayerState p) => _humans[(int)p.Side].Contains(p.Index);

        public Role RoleOf(int player, Side side) => _brains[(int)side].RoleOf(player);
        /// <summary>Where this skater was last steering to.</summary>
        public Vec2 TargetOf(int player) => _target[player];
        /// <summary>Was this skater last steering for the puck itself (carrying, retrieving, pressuring)?</summary>
        public bool IsChasing(int player) => _chasing[player];

        public void Produce(Sim.Match m, TickInput into)
        {
            _tick = m.Tick + 1; // a call made before the next Produce
            if (m.Fight.On)
            {
                Brawl(m, into);
                _idle = false; // (so that everybody's told to stop when it's over)
                return;
            }
            if (m.Celebrating)
            {
                _idle = false;
                Celebrate(m, into);
                _idle = true;
                return;
            }
            if (m.Phase != MatchPhase.Play && m.Phase != MatchPhase.Shootout)
            {
                // Coast to a stop through stoppages and faceoffs.
                if (!_idle)
                    foreach (var p in m.Players)
                        if (Plays(p) && !p.Intent.Equals(SkaterIntent.Idle)) into.SetIntent(p.Index, SkaterIntent.Idle);
                _idle = true;
                if (m.Phase == MatchPhase.Faceoff) Faceoff(m, into);
                return;
            }
            var restart = _idle;
            _idle = false;
            if (m.Phase == MatchPhase.Shootout)
            {
                Alone(m, into);
                return;
            }
            // A draw won clean is a pass: the man it's for knows it.
            if (restart && m.Phase == MatchPhase.Play && m.Draw.Winner is Side won && m.Draw.To >= 0 && m.Draw.To != m.Puck.LastTouch && m.Draw.Clean > 0.25) (_passFrom, _passTo, _passTick, _personsPass) = (m.Puck.LastTouch, m.Draw.To, m.Tick, false);
            var carrierChanged = m.Puck.Carrier != _lastCarrier;
            if (carrierChanged && m.Puck.Carrier < 0 && _lastCarrier >= 0 && IsHuman(m.Players[_lastCarrier])
                && !(_passTick == m.Tick && _passFrom == _lastCarrier)) ReadPersonsPass(m, _lastCarrier);
            _lastCarrier = m.Puck.Carrier;
            if (restart || carrierChanged || m.Tick % 6 == 0) _loose.Read(m);
            foreach (var side in _humans) side.RemoveAll(i => m.Players[i].IsGoalie); // a goalie with the puck is theirs, but he plays no skater's part
            WatchForDumps(m, restart);
            // A pass in flight belongs to its receiver until someone has it or it's had time to arrive.
            var passLive = m.Puck.Carrier < 0 && _passTo >= 0 && m.Tick - _passTick < 100 && m.Puck.LastTouch == _passFrom;
            foreach (var b in _brains)
            {
                b.Receiver = passLive && m.Players[_passTo].Side == b.Side ? _passTo : -1;
                b.AfterIt = AfterIt(m, b.Side);
                b.Think(m, _humans[(int)b.Side], _loose);
            }

            WatchForLosses(m, restart);

            foreach (var p in m.Players)
            {
                if (!Plays(p) || IsHuman(p)) continue;
                if (!restart && !carrierChanged && (m.Tick + p.Index) % SteerTicks != 0) continue;
                var intent = Steering.RoundNet(p, Steering.RoundMen(m, p, Steer(m, p), ref _round[p.Index]), _target[p.Index]);
                if (Differs(intent, p.Intent)) into.SetIntent(p.Index, intent);
            }
        }

        /// <summary>After losing it, a side's men come back for this long (ticks) before they go up the ice for anything but the puck.</summary>
        public const int ComeBackTicks = 90;
        private readonly int[] _hadAt = { -1000, -1000 }, _lostAt = { -1000, -1000 };

        /// <summary>
        /// The puck has been taken off a side: they have it, or it's loose and they'll get there. (Not a shot, or a puck put in deep on
        /// purpose: his side is after those.)
        /// </summary>
        private void WatchForLosses(Sim.Match m, bool restart)
        {
            foreach (var b in _brains)
            {
                var i = (int)b.Side;
                if (restart) { (_hadAt[i], _lostAt[i]) = (-1000, -1000); continue; }
                var ours = m.Puck.Carrier >= 0 ? m.Players[m.Puck.Carrier].Side == b.Side : b.Receiver >= 0;
                if (ours) { (_hadAt[i], _lostAt[i]) = (m.Tick, -1000); continue; }
                if (_lostAt[i] >= 0 || m.Tick - _hadAt[i] > ComeBackTicks || m.Shot.Active || b.AfterIt) continue;
                if (m.Puck.Carrier >= 0 || _loose.ExpectSide == 1 - i || _loose.Lead(b.Side) < InDoubt) _lostAt[i] = m.Tick;
            }
        }

        /// <summary>A loose puck they're less than this much quicker to (seconds) isn't one to go up the ice for.</summary>
        private const double InDoubt = 0.25;

        /// <summary>This side has just lost it.</summary>
        public bool JustLostIt(Sim.Match m, Side side) => m.Tick - _lostAt[(int)side] < ComeBackTicks;

        /// <summary>The side that put the puck in deep keeps after it this long (ticks), or until the other side has had it this long.</summary>
        public const int ChaseTicks = 330, ChaseLost = 100;
        private readonly int[] _dumpedAt = { -1000, -1000 };

        /// <summary>A side has just put the puck in deep: from outside the other team's zone, loose, and not a pass to anybody.</summary>
        private void WatchForDumps(Sim.Match m, bool restart)
        {
            foreach (var b in _brains)
            {
                var i = (int)b.Side;
                if (restart || m.Phase != MatchPhase.Play) { _dumpedAt[i] = -1000; continue; }
                var f = b.Frame(m);
                var u = f.U(m.Puck.Position.XY);
                var ours = m.Puck.LastTouch >= 0 && m.Players[m.Puck.LastTouch].Side == b.Side;
                if (m.Puck.Carrier >= 0)
                {
                    // Ours again, or theirs for good.
                    if (ours || m.Puck.CarryTicks > ChaseLost || u < RinkGeometry.BlueLineX) _dumpedAt[i] = -1000;
                    continue;
                }
                if (m.Tick - _dumpedAt[i] < ChaseTicks) continue;
                var fast = f.U(m.Puck.Velocity.XY);
                if (ours && fast > 7 && u > -2 && u < RinkGeometry.BlueLineX + 6 && u + fast * 1.2 > RinkGeometry.BlueLineX + 10 && !m.Shot.Active
                    && (_passTo < 0 || m.Tick - _passTick > 100 || _passFrom != m.Puck.LastTouch))
                    _dumpedAt[i] = m.Tick;
            }
        }

        /// <summary>This side dumped it in and is going after it. Short of a man it doesn't.</summary>
        public bool AfterIt(Sim.Match m, Side side) => m.Tick - _dumpedAt[(int)side] < ChaseTicks && m.SkatersFor(side) >= m.SkatersFor(side == Side.Home ? Side.Away : Side.Home);

        private Breakaway _alone, _move;
        private int _inAlone = -1, _inAloneAt;
        private int _aloneSince = -1;

        /// <summary>A shootout attempt: the shooter and the goalie, nobody else.</summary>
        private void Alone(Sim.Match m, TickInput into)
        {
            if (m.ShootoutShooter < 0) return;
            var p = m.Players[m.ShootoutShooter];
            if (!Plays(p) || IsHuman(p)) return;
            var attempt = m.ShootoutScore.HomeTaken * 1000 + m.ShootoutScore.AwayTaken;
            if (attempt != _aloneSince) _alone.Reset();
            _aloneSince = attempt;
            var intent = m.Puck.Carrier == p.Index ? _alone.Play(m, p, _rng) : SkaterIntent.Skate(p.Velocity, 0.4);
            if (Differs(intent, p.Intent)) into.SetIntent(p.Index, intent);
        }

        private readonly (int Tick, DrawMove Move)[] _draw = new (int, DrawMove)[2];

        /// <summary>
        /// Its centres take the draw as a person has to: a pick made before the puck falls, and a swing as near to the moment it
        /// lands as a man that good gets.
        /// </summary>
        private void Faceoff(Sim.Match m, TickInput into)
        {
            var draw = m.Draw;
            foreach (var side in new[] { Side.Home, Side.Away })
            {
                var p = m.DrawMan(side);
                if (!Plays(p) || IsHuman(p)) continue;
                var level = m.Level(side);
                if (draw.Ticks == 0)
                {
                    var good = ActionSpec.Scale(p.Ratings?.Faceoffs ?? 50);
                    var off = (_rng.Range(-1, 1) + _rng.Range(-1, 1)) * (7.5 - 3.5 * good) * level.DrawTiming;
                    _draw[(int)side] = (draw.LandTick + (int)Math.Round(Math.Max(-DrawState.FallTicks + 1, off)), PickDraw(m, p, level));
                }
                var (at, move) = _draw[(int)side];
                if (draw.Ticks + 1 == at) into.SetIntent(p.Index, SkaterIntent.Skate(m.DrawStick(side, move), 1, IntentButtons.Draw));
                else if (draw.Ticks + 1 == at + 1) into.SetIntent(p.Index, SkaterIntent.Idle);
            }
        }

        /// <summary>His favourite as often as his level lets him be read, and otherwise one of the others. In his own end he won't push it at his own net's front.</summary>
        private DrawMove PickDraw(Sim.Match m, PlayerState p, Difficulty level)
        {
            var favourite = DrawState.Favourite(p);
            var rest = (1 - level.DrawHabit) / 2;
            double Weight(DrawMove k) => k == favourite ? level.DrawHabit : rest;
            var kind = _rng.Weighted(new[] { Weight(DrawMove.Pull), Weight(DrawMove.TieUp), Weight(DrawMove.SweepLeft) });
            if (kind == 0) return DrawMove.Pull;
            if (kind == 1) return DrawMove.TieUp;
            // Across: to the boards in his own end, to either side elsewhere.
            var own = m.FaceoffSpot.X * m.AttackSign(p.Side) < -RinkGeometry.BlueLineX;
            var left = own ? m.FaceoffSpot.Y > 0 : _rng.Chance(0.5);
            return left ? DrawMove.SweepLeft : DrawMove.SweepRight;
        }

        /// <summary>A person's pass just left his stick: the teammate it's heading for goes to meet it.</summary>
        private void ReadPersonsPass(Sim.Match m, int from)
        {
            if (m.Puck.LastTouch != from || !ActionSpec.Of(m.Players[from].Action).IsPass || m.Puck.Velocity.XY.Length < 3) return;
            var puck = m.Puck.Position.XY;
            var vel = m.Puck.Velocity.XY;
            var best = 3.0;
            var to = -1;
            foreach (var q in m.Players)
            {
                if (!q.OnIce || q.IsGoalie || q.Changing || q.Index == from || q.Side != m.Players[from].Side) continue;
                // How near his blade it will come, both moving as they are.
                var d = q.Blade - puck;
                var rel = q.Velocity - vel;
                var t = Math.Max(0, Math.Min(2, -Vec2.Dot(d, rel) / Math.Max(1e-6, rel.LengthSquared)));
                var miss = (d + rel * t).Length;
                if (t <= 0 || miss >= best) continue;
                best = miss;
                to = q.Index;
            }
            if (to >= 0) ExpectPass(m, from, to);
        }

        /// <summary>
        /// A goal: the man who scored it swings away toward the glass or up the ice, the others go to him, and the ones who gave
        /// it up drift off. People's skaters do as the rest do, unless they're steered.
        /// </summary>
        private static void Celebrate(Sim.Match m, TickInput into)
        {
            var scorer = m.Players[m.IndexOf(m.GoalEvents[m.GoalEvents.Count - 1].Scorer)];
            var t = m.SinceWhistle;
            var end = m.Puck.Position.X >= 0 ? 1 : -1;
            var side = Math.Abs(scorer.Velocity.Y) > 1 ? Math.Sign(scorer.Velocity.Y) : scorer.Position.Y >= 0 ? 1 : -1;
            var place = (m.GoalEvents.Count + scorer.Index) % 3;
            var spot = place == 0 ? new Vec2(end * (RinkGeometry.GoalLineX - 2.5), side * (RinkGeometry.HalfWidth - 1.5))
                : place == 1 ? new Vec2(end * (RinkGeometry.GoalLineX - 11), side * (RinkGeometry.HalfWidth - 1.6)) : new Vec2(end * 9, side * 5);
            var mate = 0;
            foreach (var p in m.Players)
            {
                if (!p.OnIce || p.IsGoalie || p.DownTicks > 0) continue;
                var move = Vec2.Zero;
                if (p == scorer)
                {
                    var to = spot - p.Position;
                    if (t < 150 && to.Length > 1.2) move = to / to.Length * Math.Min(0.75, 0.15 + 0.2 * to.Length);
                }
                else if (p.Side == scorer.Side)
                {
                    // Round him, each at his own shoulder.
                    var round = (mate - 1.5) * 1.15 + scorer.Facing;
                    var to = scorer.Position + scorer.Velocity * 0.25 + Vec2.FromAngle(round) * 1.0 - p.Position;
                    if (t > 14 + 9 * mate && to.Length > 0.3) move = to / to.Length * Math.Min(0.9, 0.35 * to.Length);
                    mate++;
                }
                else if (t > 50)
                {
                    var to = new Vec2(end * 4, p.Position.Y * 0.8) - p.Position;
                    if (to.Length > 2) move = to / to.Length * 0.3;
                }
                var intent = SkaterIntent.Skate(move, move.Length, IntentButtons.None);
                if (!p.Intent.Equals(intent)) into.SetIntent(p.Index, intent);
            }
        }

        private readonly Brawler[] _brawlers = { new Brawler(), new Brawler() };

        /// <summary>Two men are having it out, or one's asking: he goes over, they go at it, and everybody else stands and watches.</summary>
        private void Brawl(Sim.Match m, TickInput into)
        {
            var g = m.Fight;
            foreach (var p in m.Players)
            {
                if (!Plays(p) || IsHuman(p)) continue;
                var intent = SkaterIntent.Idle;
                if (g.Has(p.Index) && g.Dropped) intent = _brawlers[(int)p.Side].Play(m, p, _rng);
                else if (g.A.Man == p.Index && !g.Jumped && m.Phase == MatchPhase.Stoppage)
                {
                    var to = m.Players[g.B.Man].Position - p.Position;
                    if (to.Length > 2.2) intent = SkaterIntent.Skate(to, Math.Min(0.8, 0.2 * to.Length));
                }
                if (!p.Intent.Equals(intent)) into.SetIntent(p.Index, intent);
            }
        }

        private bool Plays(PlayerState p) => p.OnIce && !p.IsGoalie && _controls[(int)p.Side];

        private static bool Differs(SkaterIntent a, SkaterIntent b) =>
            a.Action != b.Action || Math.Abs(a.MoveX - b.MoveX) > DeadZone || Math.Abs(a.MoveY - b.MoveY) > DeadZone || a.Buttons != b.Buttons
            || ((a.MoveX == 0 && a.MoveY == 0) != (b.MoveX == 0 && b.MoveY == 0)) || b.Action != ActionKind.None;

        private SkaterIntent Steer(Sim.Match m, PlayerState p)
        {
            var brain = _brains[(int)p.Side];
            var role = brain.RoleOf(p.Index);
            var f = brain.Frame(m);
            var top = p.Skating.TopSpeed;
            var carrier = m.Puck.Carrier >= 0 ? m.Players[m.Puck.Carrier] : null;
            Vec2 target, v;
            var (chase, lost) = (false, false);
            if (p.Changing && m.Puck.Carrier != p.Index)
            {
                // Off for a change: straight to the bench door.
                target = Sim.Match.BenchDoor(p.Side);
                _target[p.Index] = target;
                _chasing[p.Index] = false;
                _decision[p.Index] = "line change";
                v = Steering.Seek(p, target, 1.0);
                return SkaterIntent.Skate(v, 1, IntentButtons.Hustle);
            }
            if (carrier != p && m.Follows(p) is { } gone && p.DownTicks == 0)
            {
                // He hasn't got it any more, and nobody has told this one.
                target = gone.Position + gone.Velocity * 0.4;
                (_target[p.Index], _chasing[p.Index], _decision[p.Index]) = (target, true, "fooled");
                return SkaterIntent.Skate(Steering.Seek(p, target, 1.0), 1);
            }
            if (carrier != p && role != Role.Retrieve && p.DownTicks == 0)
            {
                Vec2? asked = null;
                if (m.SentTo(p) is Vec2 spot) (asked, _decision[p.Index]) = (spot, "sent");
                else if (m.Hunts(p) is { } prey) (asked, _decision[p.Index]) = (prey.Position + prey.Velocity * 0.3, "hunting him");
                else if (m.Sees(p) is (var from, var to))
                {
                    // He knows where it's going: into the lane, if he can get there.
                    var lane = to.Position - from.Position;
                    var along = Math.Max(0.15, Math.Min(0.9, Vec2.Dot(p.Position - from.Position, lane) / Math.Max(1, lane.LengthSquared)));
                    if (Vec2.Distance(from.Position + lane * along, p.Position) < 6) (asked, _decision[p.Index]) = (from.Position + lane * along, "reads it");
                }
                if (asked is Vec2 there)
                {
                    (_target[p.Index], _chasing[p.Index]) = (there, false);
                    v = _decision[p.Index] == "sent" ? Steering.Arrive(p, there) : Steering.Seek(p, there, 1.0);
                    return SkaterIntent.Skate(v, Math.Min(1, v.Length / top));
                }
            }
            switch (role)
            {
                case Role.Carrier:
                    target = brain.Anchor(m, role, _loose);
                    var clear = Decisions.InTheClear(m, p, f);
                    if (clear)
                    {
                        // Nobody between him and the net: straight at it, as hard as he can.
                        target = f.At(RinkGeometry.GoalLineX - 3, p.Position.Y * 0.35);
                        v = Steering.Seek(p, target, 1.0);
                    }
                    else if (Decisions.LaneIn(m, p, p.Position) is var lane && lane.Open >= Decisions.LaneOpen)
                    {
                        // There's a lane: he goes, and only a man in front of him turns him out of it.
                        v = Steering.Seek(p, target, 1.0);
                        // (And going nowhere, a man leaning on him: he spins off him rather than push.)
                        if (Decisions.Challenged(m, p, f) || p.Velocity.Length < Stalled) v = Escape(m, p, v, top);
                    }
                    else v = Escape(m, p, Steering.Arrive(p, target).ClampLength(top * 0.95), top);
                    if (m.KeptOutside(p) && v.Y * p.Position.Y < 0) v = new Vec2(v.X, 0); // there's a man between him and the middle
                    if (m.Berth(p) is var away && away != 0 && v.Y * away < 0.3 * v.Length) v = new Vec2(v.X, away * 0.5 * v.Length); // and one he'd rather not meet
                    v = WaitForThem(m, p, f, v);
                    chase = true;
                    break;
                case Role.Retrieve:
                    target = _loose.AtFor(p.Index);
                    // With the puck in the zone he meets it inside the line: let it slip out and everyone is offside.
                    if (p.Index == brain.Receiver && f.U(m.Puck.Position.XY) > Sim.Match.ZoneEdge && f.U(target) < Sim.Match.ZoneEdge + Decisions.LineRoom)
                        target = f.At(Sim.Match.ZoneEdge + Decisions.LineRoom, target.Y);
                    // A pass coming to him: get to where it'll be and wait for it rather than skate through it.
                    v = p.Index == brain.Receiver ? Steering.Receive(p, target, m.Puck.Position.XY, m.Puck.Velocity.XY, Math.Abs(f.U(p.Position) - Sim.Match.ZoneEdge - 2.5) < 2.5 && f.U(m.Puck.Velocity.XY) < 0 ? ReceiveByLine : ReceiveWithin) : Steering.Seek(p, target, 1.0);
                    chase = true;
                    break;
                case Role.Pressure when carrier != null && carrier.Side != p.Side:
                {
                    var trap = brain.Situation == Situation.Forecheck && brain.Tactics?.Forecheck == "trap";
                    target = carrier.Position;
                    v = Steering.Pursue(p, carrier, f.OwnNet, trap ? 1.8 : StandOff(p, carrier) * (1 - 0.7 * m.Overheld) + m.BacksOff(carrier));
                    if (trap && m.Overheld <= 0 && m.SkatersFor(p.Side) < m.SkatersFor(carrier.Side))
                    {
                        // Killing a penalty: hold the middle in front of him and back up with the play.
                        target = f.At(Math.Min(RinkGeometry.BlueLineX, f.U(carrier.Position) - 5), carrier.Position.Y * 0.5);
                        v = Steering.Arrive(p, target);
                    }
                    else if (trap && m.Overheld <= 0 && f.U(carrier.Position) > Playbook.TrapDepth)
                    {
                        // The trap's first man waits up ice and turns the carrier into the three behind him.
                        target = f.At(Playbook.TrapDepth, carrier.Position.Y * 0.6);
                        v = Steering.Arrive(p, target);
                    }
                    else if (LastMan(m, p, carrier, f)) v = BackUp(p, carrier, f, out target);
                    chase = true;
                    break;
                }
                case Role.Pressure:
                    target = _loose.AtFor(p.Index);
                    if (m.SkatersFor(p.Side) < m.SkatersFor(p.Side == Side.Home ? Side.Away : Side.Home) && f.U(target) > RinkGeometry.BlueLineX)
                    {
                        // Killing a penalty, the puck is down their end: let them come and get it.
                        target = f.At(RinkGeometry.BlueLineX, target.Y * 0.4);
                        v = Steering.Arrive(p, target);
                        break;
                    }
                    v = Steering.Seek(p, target, 1.0);
                    chase = true;
                    break;
                case Role.None:
                    target = p.Position;
                    v = Vec2.Zero;
                    break;
                default:
                {
                    var anchor = brain.Anchor(m, role, _loose, p);
                    if (_easedFor[p.Index] != role)
                    {
                        _easedFor[p.Index] = role;
                        _eased[p.Index] = anchor;
                    }
                    else _eased[p.Index] += (anchor - _eased[p.Index]) * Ease;
                    var doubles = Doubles(m, p, role, carrier, brain);
                    target = doubles ? DoubleSpot(m, p, carrier!, f) : _eased[p.Index];
                    if (!doubles && brain.MarkOf(p.Index) is int man && man >= 0 && m.Players[man].OnIce) target = brain.MarkSpot(m, man);
                    var blocks = !doubles && brain.LaneMan == p.Index && carrier != null && carrier.Side != p.Side;
                    if (blocks) target = brain.LaneSpot(m);
                    v = Steering.Arrive(p, target);
                    if (blocks)
                    {
                        // Coming at him he gives ground at the carrier's own speed, in front of him; from the circles in he stays between him and the net.
                        if (f.U(carrier!.Position) > -RinkGeometry.GoalLineX + GiveGroundTo && f.U(carrier.Velocity) < -3) v = BackUp(p, carrier, f, out target);
                        else v = (carrier.Velocity * 0.8 + (target - carrier.Velocity * 0.45 - p.Position) * 2.5).ClampLength(top);
                    }
                    if (JustLostIt(m, p.Side))
                    {
                        // They've just taken it: he stops where he is and comes back, whatever spot up the ice his new job has.
                        var puck = f.U(m.Puck.Position.XY);
                        var most = f.U(p.Position) - (f.U(p.Position) > puck - 1 ? 6 : 0.5);
                        if (f.U(target) > most) target = f.At(Math.Max(most, -RinkGeometry.GoalLineX + 3), target.Y);
                        v = Steering.Seek(p, target, Math.Min(1, 0.4 + Vec2.Distance(p.Position, target) / 6));
                        lost = true;
                    }
                    if (Helps(m, p, carrier))
                    {
                        // Nobody holds it this long without help coming, wherever he is: cut him off.
                        target = carrier!.Position + carrier.Velocity * Math.Min(0.8, Vec2.Distance(p.Position, carrier.Position) / p.Skating.TopSpeed);
                        v = Steering.Seek(p, target, 1.0);
                        chase = true;
                    }
                    break;
                }
            }
            // A delayed offside: everyone out of the zone to tag up, and leave the puck alone.
            if (m.DelayedOffside == p.Side && (f.U(p.Position) > Sim.Match.ZoneEdge - 1.0 || f.U(target) > Sim.Match.ZoneEdge - 2.0))
            {
                target = f.At(Sim.Match.ZoneEdge - 2.0, p.Position.Y);
                v = Steering.Seek(p, target, 1.0);
                chase = false;
            }
            // Attacking with the puck still outside: nobody without it crosses the line, and anyone in there comes out.
            var pushing = Roles.Attacking(brain.Situation) && m.Puck.Carrier != p.Index && f.U(m.Puck.Position.XY) < Sim.Match.ZoneEdge;
            var u0 = f.U(p.Position);
            var tagUp = pushing && u0 > Sim.Match.ZoneEdge - 0.3;
            if (tagUp)
            {
                target = f.At(Sim.Match.ZoneEdge - 2.0, p.Position.Y);
                v = Steering.Seek(p, target, 1.0);
                chase = false;
            }
            _target[p.Index] = target;
            _chasing[p.Index] = chase;
            _decision[p.Index] = null;

            var mates = m.Players.Where(q => q.OnIce && q.Side == p.Side && !q.IsGoalie);
            v += Steering.Separation(p, mates) * (top * (chase ? 0.2 : 0.5));
            if (!chase) v += Steering.AvoidBoards(p, v);
            if (pushing && !tagUp)
            {
                // He eases up as he nears the line rather than overrunning it.
                var room = Math.Max(0, Sim.Match.ZoneEdge - 0.6 - u0);
                var most = Math.Sqrt(2 * p.Skating.Braking * 0.35 * room);
                // It's on its way in ahead of them: he times it, to cross flat out right behind it.
                if (brain.AfterIt && f.U(m.Puck.Velocity.XY) is var into && into > 5)
                    most = Math.Max(most, room / (Math.Max(0, Sim.Match.ZoneEdge + 0.4 - f.U(m.Puck.Position.XY)) / into + 0.05));
                if (f.U(v) > most) v = f.At(f.U(p.Velocity) > most ? -1.5 : most, v.Y);
            }
            var hustle = Hustles(m, p, role, carrier, f, v, target);
            if (lost && f.U(p.Position) > f.U(m.Puck.Position.XY) - 1 && p.Energy > SpentEnergy) hustle = true; // it's gone by him, or will
            if (role == Role.Pressure && JustLostIt(m, p.Side)) hustle = true;
            if (brain.LaneMan == p.Index && carrier != null && carrier.Side != p.Side && v.Length > top * Physics.Skating.Cruise) hustle = true;
            // Not hustling, a full push of the stick is only his ordinary pace.
            var effort = Math.Min(1, v.Length / (hustle ? top : top * Physics.Skating.Cruise));
            // At his spot he stands still, but still decides: a carrier at his spot passes or shoots, a defender on the carrier pokes.
            var still = effort < 0.05;

            // Defencemen without the puck skate backward when they're retreating while facing play.
            var buttons = IntentButtons.None;
            if (Roles.ForDefence(role) && !Roles.Attacking(brain.Situation) && effort < 0.8 && !hustle)
            {
                var toPuck = (m.Puck.Position.XY - p.Position).Normalized();
                if (Vec2.Dot(v.Normalized(), toPuck) < -0.3) buttons |= IntentButtons.Backskate;
            }
            if (hustle && (buttons & IntentButtons.Backskate) == 0) buttons |= IntentButtons.Hustle;
            if (JustLostIt(m, p.Side) && f.U(p.Velocity) > 1.5 && f.U(v) < 0) buttons |= IntentButtons.Direct;
            var sharp = m.Level(p.Side).Sharp;
            if (sharp != SharpMen.Nobody && carrier != null && carrier.Side != p.Side && (sharp == SharpMen.Defending || Roles.Chases(role))
                && (buttons & IntentButtons.Backskate) == 0) buttons |= IntentButtons.Direct;
            var intent = still ? SkaterIntent.Idle : SkaterIntent.Skate(v, effort, buttons);
            // He has a man on the boards: he keeps him there.
            if (m.Holds(p) != null) return intent.With(IntentButtons.Check);
            if (p.Action != ActionKind.None || p.DownTicks > 0) return intent; // committed: an action finishes
            if (role == Role.Carrier && m.Puck.Carrier == p.Index) return PuckDecisions ? Carry(m, p, brain, intent, v, top) : intent;
            if (carrier != null && carrier.Side != p.Side) return DefensivePlays ? Defend(m, p, role, carrier, f, intent) : intent;
            if (role == Role.Retrieve && PuckDecisions) return OneTimer(m, p, intent);
            return intent;
        }

        /// <summary>A teammate over the line needs a moment to see it and stop (seconds, m/s²), and then to skate out from a standstill (m/s²).</summary>
        private const double TagSees = 0.4, TagStops = 6, TagStarts = 3;

        /// <summary>
        /// He doesn't carry it in on a teammate who is over the line and won't be out of there by the time he gets to it: he takes just
        /// enough off to let him. A man still on his own side of the line is no reason to slow down.
        /// </summary>
        private static Vec2 WaitForThem(Sim.Match m, PlayerState p, AttackFrame f, Vec2 v)
        {
            var room = Sim.Match.ZoneEdge - f.U(m.Puck.Position.XY);
            if (room < 0 || room > 16 || f.U(v) <= 0) return v;
            var wait = 0.0;
            foreach (var q in m.Players)
            {
                if (!q.OnIce || q.IsGoalie || q.Side != p.Side || q == p) continue;
                var pace = f.U(q.Velocity);
                // Where he stops, if he's still going in.
                var over = f.U(q.Position) - Sim.Match.ZoneEdge + (pace > 0 ? pace * pace / (2 * TagStops) : 0);
                if (over < 0) continue;
                var out_ = over + 0.2;
                // From however fast he's already coming out.
                var back = Math.Max(0, -pace);
                wait = Math.Max(wait, (Math.Sqrt(back * back + 2 * TagStarts * out_) - back) / TagStarts + (pace > -1 ? TagSees + Math.Max(0, pace) / TagStops : 0));
            }
            if (wait <= 0) return v;
            var most = Math.Max(0, room - 0.6) / wait;
            if (f.U(v) <= most) return v;
            // Along the line rather than standing at it.
            var across = Math.Min(p.Skating.TopSpeed * 0.6, Math.Sqrt(Math.Max(0, v.LengthSquared - most * most)));
            var way = Math.Abs(p.Velocity.Y) > 1 ? Math.Sign(p.Velocity.Y) : p.Position.Y > 0 ? -1 : 1;
            if (p.Position.Y * way > RinkGeometry.HalfWidth - 4) way = -way;
            return f.At(most, way * across);
        }

        /// <summary>
        /// When it's worth skating all out: a race to a loose puck, open ice with the puck, and getting back when the
        /// play has gone by him. The rest of a shift is skated at an ordinary pace, or he'd have nothing left for those.
        /// </summary>
        private bool Hustles(Sim.Match m, PlayerState p, Role role, PlayerState? carrier, AttackFrame f, Vec2 v, Vec2 target)
        {
            if (v.Length < Physics.Skating.Cruise * p.Skating.TopSpeed) return false; // he isn't trying to go that fast
            if (m.Tick < _hustleUntil[p.Index]) return true;
            var spent = p.Energy < SpentEnergy;
            var mine = Vec2.Distance(p.Position, target);
            bool go;
            if (m.DelayedOffside == p.Side) go = mine > 3;
            // We put it in: the first man goes for it as hard as he can, and the second comes in behind him.
            else if (_brains[(int)p.Side].AfterIt && (Roles.Chases(role) && mine > 2 || role == Role.Contain && !spent && mine > 4 && f.U(target) > f.U(p.Position))) go = true;
            else if (carrier == p)
            {
                if (Decisions.InTheClear(m, p, f)) return true;
                // Ice in front of him: he takes it now, from the first stride, before it closes.
                if (f.U(p.Position) < RinkGeometry.GoalLineX - 11 && !spent && f.U(v) > 0.5 * v.Length && Decisions.RoomAhead(m, p, v.Normalized()) >= OpenIce) return Go(m, p);
                // Room to run and a reason to: nobody in front of him, or a man on his heels.
                var (ahead, behind) = (30.0, 30.0);
                foreach (var q in m.Players)
                {
                    if (!q.OnIce || q.IsGoalie || q.Side == p.Side) continue;
                    var d = Vec2.Distance(q.Position, p.Position);
                    if (f.U(q.Position) > f.U(p.Position) - 0.5) ahead = Math.Min(ahead, d);
                    else behind = Math.Min(behind, d);
                }
                go = f.U(p.Position) < RinkGeometry.GoalLineX - 9 && ahead > (behind < 6 ? 6 : 9) && (behind < 10 || f.U(p.Position) > -RinkGeometry.BlueLineX);
            }
            else if (carrier == null)
            {
                // A race: somebody on the other team is about as near.
                if (!Roles.Chases(role) || mine < 1.2) return false;
                // Loose in their zone it's a chance: he goes for it as hard as he can, whoever else is near.
                if (role != Role.Carrier && p.Index != _brains[(int)p.Side].Receiver && f.U(target) > RinkGeometry.BlueLineX) return Go(m, p);
                var theirs = 30.0;
                foreach (var q in m.Players)
                    if (q.OnIce && !q.IsGoalie && q.Side != p.Side) theirs = Math.Min(theirs, Vec2.Distance(q.Position, target));
                go = theirs < mine + 5;
            }
            else if (carrier.Side != p.Side)
            {
                // Back into the play when it has gone by him, or closing on a man in our end with time to make a play.
                var beaten = f.U(p.Position) > f.U(carrier.Position) + 1.5 && f.U(carrier.Position) < RinkGeometry.BlueLineX;
                // The last men back don't wait to be beaten: with him coming at speed and little room between them, they go now.
                var closing = f.U(p.Velocity) - f.U(carrier.Velocity);
                var caught = Roles.ForDefence(role) && f.U(carrier.Position) > -RinkGeometry.BlueLineX && f.U(target) < f.U(p.Position) - 1.5
                    && closing > 1.5 && f.U(carrier.Position) - f.U(p.Position) < 4 + closing * 1.6;
                go = beaten && mine > 4 || caught || role == Role.Pressure && LastMan(m, p, carrier, f) && closing > 1 || role == Role.Pressure && mine > 6 && !spent;
            }
            else go = !spent && f.U(carrier.Position) > -4 && f.U(target) > f.U(p.Position) + 3 // up with a rush, and hard to the net once it's in
                && mine > (f.U(carrier.Position) > Sim.Match.ZoneEdge && (role == Role.Far || role == Role.Support) ? 4 : 9);
            if (go) _hustleUntil[p.Index] = m.Tick + HustleTicks;
            return go;
        }

        /// <summary>With this much ice in front of him (metres) a man with the puck skates all out.</summary>
        private const double OpenIce = 6;
        /// <summary>Slower than this (m/s) with a man on him, a carrier is being held up.</summary>
        private const double Stalled = 3;
        /// <summary>A man lets a pass come to him if it's coming this near (a share of his reach); by the line, with it going out, he gets behind it.</summary>
        private const double ReceiveWithin = 0.4, ReceiveByLine = 0.1;

        private bool Go(Sim.Match m, PlayerState p)
        {
            _hustleUntil[p.Index] = m.Tick + HustleTicks;
            return true;
        }

        /// <summary>Once he goes he goes for at least this long; and this tired, he only does it when he has to.</summary>
        private const int HustleTicks = 45;
        private const double SpentEnergy = 35;

        /// <summary>
        /// With a man on him the carrier doesn't stop: he turns away from the pressure, up ice of it if he can, and keeps
        /// his feet moving.
        /// </summary>
        private static Vec2 Escape(Sim.Match m, PlayerState p, Vec2 v, double top)
        {
            PlayerState? on = null;
            var near = 2.6;
            foreach (var q in m.Players)
            {
                if (!q.OnIce || q.IsGoalie || q.Side == p.Side || q.DownTicks > 0) continue;
                var d = Vec2.Distance(q.Position + q.Velocity * 0.15, p.Position);
                if (d >= near) continue;
                near = d;
                on = q;
            }
            if (on == null) return v;
            var away = (p.Position - on.Position).Normalized();
            var round = new Vec2(-away.Y, away.X);
            var going = v.LengthSquared > 1 ? v : p.Velocity;
            if (Vec2.Dot(round, going) < 0) round = -round; // past him on the side he's already going
            var wanted = v.ClampLength(top * 0.6) + (away * 0.5 + round * 0.8) * (top * 0.6 * (1 - near / 2.6 * 0.5));
            if (RinkGeometry.BoardDistance(p.Position + wanted * 0.3) > -0.6) wanted += RinkGeometry.InwardNormal(p.Position) * (top * 0.4);
            return wanted.Length < top * 0.55 ? wanted.Normalized() * (top * 0.55) : wanted.ClampLength(top * 0.9);
        }

        /// <summary>Nobody is behind him but the goalie, and the carrier is still coming and outside the circles: this isn't the time to go for the puck.</summary>
        private static bool LastMan(Sim.Match m, PlayerState p, PlayerState carrier, AttackFrame f)
        {
            var (u, c) = (f.U(p.Position), f.U(carrier.Position));
            if (u > c - 0.5 || c < -RinkGeometry.GoalLineX + GiveGroundTo || f.U(carrier.Velocity) > -2) return false;
            var behind = 0;
            foreach (var q in m.Players)
                if (q != p && q.OnIce && !q.IsGoalie && !q.Changing && q.DownTicks == 0 && q.Side == p.Side && f.U(q.Position) < u + 1) behind++;
            // A defenceman facing a man at speed plays it like that with his partner behind him too: go at him and he's round the both of them.
            return behind == 0 || behind == 1 && m.Level(p.Side).Nose >= 1 && p.Setup.Pos == "D" && f.U(carrier.Velocity) < -AtSpeed;
        }

        /// <summary>A carrier coming this fast (m/s) isn't stepped up on.</summary>
        private const double AtSpeed = 4.5;

        /// <summary>The last man gives ground until the carrier is this near our goal line; the room he keeps between them, standing and for each m/s the carrier has; and how far ahead he reads him (metres, seconds).</summary>
        private const double GiveGroundTo = 11, GapLeast = 2.5, GapSpeed = 0.45, GapRead = 0.5;

        /// <summary>He goes back with the carrier, in front of him and a little to the inside, at the carrier's own speed.</summary>
        private static Vec2 BackUp(PlayerState p, PlayerState carrier, AttackFrame f, out Vec2 target)
        {
            var at = carrier.Position + carrier.Velocity * GapRead;
            var gap = GapLeast + GapSpeed * Math.Max(0, -f.U(carrier.Velocity));
            target = RinkGeometry.ClampInside(f.At(Math.Max(-RinkGeometry.GoalLineX + 5, f.U(at) - gap), at.Y * 0.8), 1);
            var ahead = target - carrier.Velocity * GapRead; // where that is now
            return (carrier.Velocity + (ahead - p.Position) * 1.8).ClampLength(p.Skating.TopSpeed);
        }

        /// <summary>
        /// How far off the carrier the man on him plays (metres, goal side). A carrier flying at him he keeps in front of
        /// him; one who has slowed down, or has his back to the play, he goes right through.
        /// </summary>
        private static double StandOff(PlayerState p, PlayerState carrier)
        {
            var speed = carrier.Velocity.Length;
            return 0.15 + 0.75 * Math.Max(0, Math.Min(1, (speed - 2) / 4));
        }

        /// <summary>
        /// Time to double the carrier: he's had it long enough for this level, in our end, and this is
        /// the strong-side forward. Everyone else keeps his man, so it leaves a point open.
        /// </summary>
        private static bool Doubles(Sim.Match m, PlayerState p, Role role, PlayerState? carrier, TeamBrain brain) =>
            role == Role.Contain && carrier != null && carrier.Side != p.Side && !carrier.IsGoalie
            && brain.Situation == Situation.DefensiveZone && m.Puck.CarryTicks * CoreInfo.Dt >= m.Level(p.Side).DoubleAfter
            && Vec2.Distance(p.Position, carrier.Position) < 10;

        /// <summary>The nearest man who isn't on the carrier already, once the carrier has overstayed (<see cref="Sim.Match.Overheld"/>).</summary>
        private bool Helps(Sim.Match m, PlayerState p, PlayerState? carrier)
        {
            if (carrier == null || carrier.Side == p.Side || m.Overheld <= 0 && !m.DrawsAnother(carrier)) return false;
            var mine = Vec2.Distance(p.Position, carrier.Position);
            foreach (var q in m.Players)
            {
                if (!q.OnIce || q.IsGoalie || q.Side != p.Side || q.Index == p.Index || q.Changing || q.DownTicks > 0 || IsHuman(q)) continue;
                if (_brains[(int)p.Side].RoleOf(q.Index) == Role.Pressure) continue;
                var his = Vec2.Distance(q.Position, carrier.Position);
                if (his < mine || (his == mine && q.Index < p.Index)) return false;
            }
            return true;
        }

        /// <summary>He closes from up ice, so between him and the first man the carrier has nowhere to turn.</summary>
        private static Vec2 DoubleSpot(Sim.Match m, PlayerState p, PlayerState carrier, AttackFrame f)
        {
            var at = carrier.Position + carrier.Velocity * 0.3;
            return RinkGeometry.ClampInside(at + (f.At(0, at.Y * 0.5) - at).Normalized() * DoubleGap, 1.0);
        }

        /// <summary>The carrier's choice, rethought 4-10 times a second by offIQ.</summary>
        private SkaterIntent Carry(Sim.Match m, PlayerState p, TeamBrain brain, SkaterIntent intent, Vec2 v, double top)
        {
            // One who's owed it back gets it from anywhere. Nobody else calling for it does, for now.
            var owed = m.WantsItBack(p);
            var wanted = owed != null && owed.Intent.Has(IntentButtons.CallForPuck);
            // In alone on the goalie: his move, and he sees it through.
            if (_inAlone != p.Index || m.Tick - _inAloneAt > 2 * SteerTicks) _move.Reset();
            if (!wanted && Breakaway.Alone(m, p))
            {
                (_inAlone, _inAloneAt) = (p.Index, m.Tick);
                _decision[p.Index] = LastPick[p.Index] = "breakaway";
                return _move.Play(m, p, _rng);
            }
            // A person on his team calling for it: he looks for the pass now.
            var calling = -1;
            foreach (var human in _humans[(int)p.Side])
                if (calling < 0 && human != p.Index && m.Players[human].OnIce && m.Players[human].Intent.Has(IntentButtons.CallForPuck)) calling = human;
            if (owed != null) calling = wanted ? owed.Index : -1;
            // Somebody out there reads him: he has shown whom it's for, and half a second later it goes.
            var (seen, shown) = m.Shows(p);
            if (seen && shown == -2) return intent;
            if (seen && shown >= 0)
            {
                var (kind, aim, loft) = View.PadControl.PassTo(m, p, m.Players[shown].Blade + m.Players[shown].Velocity * 0.4, Vec2.Zero, ActionKind.ForehandPass);
                (_passFrom, _passTo, _passTick, _personsPass) = (p.Index, shown, m.Tick, false);
                return intent.WithAction(kind, aim, loft);
            }
            var nervy = m.Nervy(p);
            if (m.Tick < _nextDecide[p.Index] && calling < 0) return intent;
            var offIq = ActionSpec.Scale(p.Ratings?.OffIQ ?? 50);
            // He settles the puck and looks up before he does anything with it.
            // In the slot there's no time for that.
            var pressed = Decisions.Space(m, p.Side, p.Position) < 2.2;
            var settle = Decisions.InSlot(m, p) ? SlotSettleTicks : (SettleTicks - 5 * offIq) * (pressed ? 0.6 : 1);
            settle *= 1 - 0.7 * nervy;
            if (m.Puck.CarryTicks < m.Level(p.Side).Quick(settle) && calling < 0) return intent;
            _nextDecide[p.Index] = m.Tick + m.Level(p.Side).Quick((15 - 9 * offIq) * (pressed ? 0.6 : 1));
            var lastPasser = _passTo == p.Index && m.Tick - _passTick < 3 * CoreInfo.TickRate ? _passFrom : -1;
            var pick = Decisions.Decide(m, p, brain, _loose, _rng, lastPasser, m.Puck.CarryTicks * CoreInfo.Dt + 2 * nervy, _scratch, calling, m.Level(p.Side).Noise * (1 + 2.5 * nervy), owed?.Index ?? -1);
            Decided?.Invoke(p, _scratch, pick);
            _decision[p.Index] = $"{pick.Label} ({pick.Value:0.000})";
            LastPick[p.Index] = pick.Label;
            Picks[pick.Label] = (Picks.TryGetValue(pick.Label, out var n) ? n : 0) + 1;
            if (pick.Label == "protect")
                return SkaterIntent.Skate(v, Math.Min(0.65, Math.Max(0.45, v.Length / top)), IntentButtons.Protect);
            if (pick.Action == ActionKind.None) return intent;
            if (pick.To >= 0 && seen) return intent.Calling(Call.Tell, pick.To);
            if (pick.To >= 0)
            {
                _passFrom = p.Index;
                _passTo = pick.To;
                _passTick = m.Tick;
                _personsPass = false;
                LastPassOdds = pick.Success;
            }
            return intent.WithAction(pick.Action, pick.Aim, pick.Loft);
        }

        /// <summary>He goes for the body on this share of his chances to (carriers take it at them now, so there are twice as many).</summary>
        private const double HitLooks = 0.5;

        /// <summary>How often a man who could pin the carrier does (each time he thinks about it), and how often one behind him still tries to reach round him, next to one in front.</summary>
        private const double PinShare = 0.5, ReachRound = 0.4;

        /// <summary>A defender near the carrier: poke, lift or hit; anyone in the lane of a shot being wound up drops to block it.</summary>
        private SkaterIntent Defend(Sim.Match m, PlayerState p, Role role, PlayerState carrier, AttackFrame f, SkaterIntent intent)
        {
            // On the boards with the man going nowhere, that's better than a stick.
            if (m.Tick >= _cooldown[p.Index] && m.CanPin(p, carrier) && _rng.Chance(PinShare * (0.4 + 0.6 * ActionSpec.Scale(p.Ratings?.Checking ?? 50))))
            {
                _decision[p.Index] = "pin";
                return intent.With(IntentButtons.Check);
            }
            if (m.Tick < _cooldown[p.Index]) return intent;
            var level = m.Level(p.Side);
            var r = p.Ratings;
            var defIq = ActionSpec.Scale(r?.DefIQ ?? 50);
            var checking = ActionSpec.Scale(r?.Checking ?? 50);
            var toCarrier = carrier.Position - p.Position;
            var dBody = toCarrier.Length;

            // Shot block: between a winding-up shooter and our net, close to the line.
            if (carrier.Action != ActionKind.None && ActionSpec.Of(carrier.Action).IsShot && carrier.ActionPhase == ActionPhase.Windup
                && carrier.ActionTicks >= (level.Reaction - 1) * BlockReaction)
            {
                var net = f.OwnNet;
                var d = net - carrier.Position;
                var t = Vec2.Dot(p.Position - carrier.Position, d) / d.LengthSquared;
                var off = Vec2.Distance(carrier.Position + d * t, p.Position);
                if (t > 0.05 && t < 0.6 && off < 1.5 && dBody < 9 && _rng.Chance(0.4 + 0.5 * defIq + (Playbook.IsBlocker(p.Setup) ? 0.2 : 0)))
                {
                    _cooldown[p.Index] = m.Tick + DefendCooldown * 2;
                    _decision[p.Index] = "block";
                    return intent.WithAction(ActionKind.ShotBlock, toCarrier.Normalized());
                }
            }
            if (dBody > 3.2) return intent;
            var behind = Sim.Match.Behind(p, carrier);
            _cooldown[p.Index] = m.Tick + (int)(DefendCooldown * (1 - 0.5 * m.Overheld));
            var closing = Vec2.Dot(p.Velocity - carrier.Velocity, toCarrier / Math.Max(0.1, dBody));
            // The more speed he has on him, the likelier he is to finish it.
            if (dBody < 3.0 && closing > 0.8 && !carrier.IsGoalie && _rng.Chance(m.HitShare(carrier) * HitLooks * (0.27 + 0.05 * Math.Min(6, closing)) * (0.25 + 0.5 * checking + (Playbook.IsHitter(p.Setup) ? 0.15 : 0))))
            {
                _decision[p.Index] = "body check";
                return intent.WithAction(ActionKind.BodyCheck, toCarrier.Normalized());
            }
            if (Vec2.Distance(p.Blade, m.Puck.Position.XY) < 1.0 && _rng.Chance((0.45 + 0.35 * defIq) * (behind ? ReachRound : 1)))
            {
                _decision[p.Index] = "poke check";
                return intent.WithAction(ActionKind.PokeCheck, (m.Puck.Position.XY - p.Position).Normalized());
            }
            if (dBody < 1.6 && _rng.Chance(0.2 + 0.2 * checking))
            {
                _decision[p.Index] = "stick lift";
                return intent.WithAction(ActionKind.StickLift, toCarrier.Normalized());
            }
            return intent;
        }

        /// <summary>How long before the swing a man waiting on a pass has his stick up, in ticks.</summary>
        private const int CockTicks = 30;

        /// <summary>A pass coming to a skater in a scoring spot: one-time it rather than settle it.</summary>
        private SkaterIntent OneTimer(Sim.Match m, PlayerState p, SkaterIntent intent)
        {
            if (m.Puck.Carrier >= 0 || m.Puck.LastTouch < 0 || m.Players[m.Puck.LastTouch].Side != p.Side) return intent;
            var puck = m.Puck.Position.XY;
            var vel = m.Puck.Velocity.XY;
            var asked = m.Tick - _shotCalled[(int)p.Side] <= 1 && _passTo == p.Index;
            if (_personsPass && _passTo == p.Index && !asked) return intent;
            var toMe = p.Blade - puck;
            var rel = vel - p.Velocity;
            if (vel.Length < 6 || Vec2.Dot(rel, toMe) <= 0) return intent;
            // The swing takes a tenth of a second: start it so it meets the puck.
            var ticks = Vec2.Dot(toMe, rel) / rel.LengthSquared * CoreInfo.TickRate;
            var spec = ActionSpec.Of(ActionKind.OneTimer);
            if (ticks < spec.Windup - 2 || ticks > spec.Windup + CockTicks) return intent;
            if ((toMe - rel * (ticks / CoreInfo.TickRate)).Length > (asked ? 1.1 : 0.8) || m.Puck.Position.Z > Sim.Match.StickHeight) return intent;
            // Too soon to swing. If he's going to, his stick goes up now.
            var early = ticks > spec.Windup + SteerTicks + 1;
            if (asked)
            {
                if (early) return intent.With(IntentButtons.Cocked);
                var (at, lift) = View.ShotPicker.Toward(m, p, _shotAim[(int)p.Side], ActionKind.OneTimer);
                _decision[p.Index] = "one-timer (asked)";
                return intent.With(IntentButtons.Direct).WithAction(ActionKind.OneTimer, at, lift); // his shot, so it gets the help his shots do
            }
            // It has to come to his forehand side to be hit first time. Across his body he has to stop it first.
            var goal = (RinkGeometry.Net(m.AttackSign(p.Side)).GoalCentre - p.Blade).Normalized();
            if (Vec2.Dot(puck - p.Blade, new Vec2(-goal.Y, goal.X)) * p.Hand < 0.15 * toMe.Length) return intent;
            var worth = m.SkatersFor(p.Side) > m.SkatersFor(p.Side == Side.Home ? Side.Away : Side.Home) ? Decisions.OneTimerWorth : Decisions.OneTimerWorthEven;
            if (Decisions.OneTimerValue(m, p) < worth) return intent;
            if (early) return intent.With(IntentButtons.Cocked);
            var (aim, loft) = Decisions.ShotTarget(m, p, ActionKind.OneTimer, _rng);
            _decision[p.Index] = "one-timer";
            return intent.WithAction(ActionKind.OneTimer, aim, loft);
        }

        public bool Describe(Sim.Match m, int player, out DebugNote note)
        {
            note = default;
            var p = m.Players[player];
            if (!p.OnIce || p.IsGoalie) return false;
            var brain = _brains[(int)p.Side];
            note.Role = brain.RoleOf(player).ToString();
            note.Target = _target[player];
            note.Decision = brain.Situation + (brain.Loose ? " (loose)" : "") + (IsHuman(p) ? " [you]" : "")
                + (_decision[player] != null ? ": " + _decision[player] : "");
            return true;
        }
    }
}
