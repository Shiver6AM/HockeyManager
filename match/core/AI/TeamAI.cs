using System;
using System.Linq;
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
    public sealed class TeamAI : IInputSource, IDebugSource
    {
        /// <summary>Each skater rethinks his steering every this many ticks (20 Hz), staggered.</summary>
        public const int SteerTicks = 3;
        /// <summary>A new intent is only sent when the stick would move this much (of 127).</summary>
        public const int DeadZone = 4;

        private readonly TeamBrain[] _brains;
        private readonly bool[] _controls;
        private readonly int[] _human = { -1, -1 };
        private readonly LooseRead _loose;
        private readonly Vec2[] _target;
        private readonly bool[] _chasing;
        /// <summary>Each skater's spot, eased toward his role's anchor so a jumpy anchor doesn't make him zigzag.</summary>
        private readonly Vec2[] _eased;
        private readonly Role[] _easedFor;
        public const double Ease = 0.3;
        private int _lastCarrier = -2;
        private bool _idle;

        /// <param name="players">How many players the match has.</param>
        /// <param name="sides">The sides it plays; both if none are given.</param>
        public TeamAI(int players, params Side[] sides)
        {
            _brains = new[] { new TeamBrain(Side.Home, players), new TeamBrain(Side.Away, players) };
            _controls = new[] { sides.Length == 0 || sides.Contains(Side.Home), sides.Length == 0 || sides.Contains(Side.Away) };
            _loose = new LooseRead(players);
            _target = new Vec2[players];
            _chasing = new bool[players];
            _eased = new Vec2[players];
            _easedFor = new Role[players];
        }

        public TeamAI(Sim.Match m, params Side[] sides) : this(m.Players.Count, sides) { }

        /// <summary>For <see cref="Recording.MatchRunner"/>, which builds the match itself.</summary>
        public TeamAI(Contract.MatchSetup setup, params Side[] sides) : this(setup.Home.Players.Count + setup.Away.Players.Count, sides) { }

        public TeamBrain Brain(Side side) => _brains[(int)side];
        public LooseRead Loose => _loose;

        /// <summary>The skater a person controls on this side (-1 for none). The AI plays around him.</summary>
        public void SetHuman(Side side, int player) => _human[(int)side] = player;

        public Role RoleOf(int player, Side side) => _brains[(int)side].RoleOf(player);
        /// <summary>Where this skater was last steering to.</summary>
        public Vec2 TargetOf(int player) => _target[player];
        /// <summary>Was this skater last steering for the puck itself (carrying, retrieving, pressuring)?</summary>
        public bool IsChasing(int player) => _chasing[player];

        public void Produce(Sim.Match m, TickInput into)
        {
            if (m.Phase != MatchPhase.Play)
            {
                // Coast to a stop through stoppages and faceoffs.
                if (!_idle)
                    foreach (var p in m.Players)
                        if (Plays(p) && !p.Intent.Equals(SkaterIntent.Idle)) into.SetIntent(p.Index, SkaterIntent.Idle);
                _idle = true;
                return;
            }
            var restart = _idle;
            _idle = false;
            var carrierChanged = m.Puck.Carrier != _lastCarrier;
            _lastCarrier = m.Puck.Carrier;
            if (restart || carrierChanged || m.Tick % 6 == 0) _loose.Read(m);
            foreach (var b in _brains) b.Think(m, _human[(int)b.Side], _loose);

            foreach (var p in m.Players)
            {
                if (!Plays(p) || p.Index == _human[(int)p.Side]) continue;
                if (!restart && !carrierChanged && (m.Tick + p.Index) % SteerTicks != 0) continue;
                var intent = Steer(m, p);
                if (Differs(intent, p.Intent)) into.SetIntent(p.Index, intent);
            }
        }

        private bool Plays(PlayerState p) => p.OnIce && !p.IsGoalie && _controls[(int)p.Side];

        private static bool Differs(SkaterIntent a, SkaterIntent b) =>
            Math.Abs(a.MoveX - b.MoveX) > DeadZone || Math.Abs(a.MoveY - b.MoveY) > DeadZone || a.Buttons != b.Buttons
            || ((a.MoveX == 0 && a.MoveY == 0) != (b.MoveX == 0 && b.MoveY == 0)) || b.Action != ActionKind.None;

        private SkaterIntent Steer(Sim.Match m, PlayerState p)
        {
            var brain = _brains[(int)p.Side];
            var role = brain.RoleOf(p.Index);
            var f = brain.Frame(m);
            var top = p.Skating.TopSpeed;
            var carrier = m.Puck.Carrier >= 0 ? m.Players[m.Puck.Carrier] : null;
            Vec2 target, v;
            var chase = false;
            switch (role)
            {
                case Role.Carrier:
                    target = brain.Anchor(m, role, _loose);
                    v = Steering.Arrive(p, target).ClampLength(top * 0.85);
                    chase = true;
                    break;
                case Role.Retrieve:
                    target = _loose.AtFor(p.Index);
                    v = Steering.Seek(p, target, 1.0);
                    chase = true;
                    break;
                case Role.Pressure when carrier != null && carrier.Side != p.Side:
                {
                    var contain = brain.Situation == Situation.Forecheck && m.Team(p.Side).Setup.Tactics.Forecheck == "trap";
                    target = carrier.Position;
                    v = Steering.Pursue(p, carrier, f.OwnNet, contain ? 3.0 : 0.9);
                    chase = true;
                    break;
                }
                case Role.Pressure:
                    target = _loose.AtFor(p.Index);
                    v = Steering.Seek(p, target, 1.0);
                    chase = true;
                    break;
                case Role.None:
                    target = p.Position;
                    v = Vec2.Zero;
                    break;
                default:
                {
                    var anchor = brain.Anchor(m, role, _loose);
                    if (_easedFor[p.Index] != role)
                    {
                        _easedFor[p.Index] = role;
                        _eased[p.Index] = anchor;
                    }
                    else _eased[p.Index] += (anchor - _eased[p.Index]) * Ease;
                    target = _eased[p.Index];
                    v = Steering.Arrive(p, target);
                    break;
                }
            }
            _target[p.Index] = target;
            _chasing[p.Index] = chase;

            var mates = m.Players.Where(q => q.OnIce && q.Side == p.Side && !q.IsGoalie);
            v += Steering.Separation(p, mates) * (top * (chase ? 0.2 : 0.5));
            if (!chase) v += Steering.AvoidBoards(p, v);
            var effort = Math.Min(1, v.Length / top);
            if (effort < 0.05) return SkaterIntent.Idle;

            // Defencemen without the puck skate backward when they're retreating while facing play.
            var buttons = IntentButtons.None;
            if (Roles.ForDefence(role) && !Roles.Attacking(brain.Situation) && effort < 0.8)
            {
                var toPuck = (m.Puck.Position.XY - p.Position).Normalized();
                if (Vec2.Dot(v.Normalized(), toPuck) < -0.3) buttons |= IntentButtons.Backskate;
            }
            return SkaterIntent.Skate(v, effort, buttons);
        }

        public bool Describe(Sim.Match m, int player, out DebugNote note)
        {
            note = default;
            var p = m.Players[player];
            if (!p.OnIce || p.IsGoalie) return false;
            var brain = _brains[(int)p.Side];
            note.Role = brain.RoleOf(player).ToString();
            note.Target = _target[player];
            note.Decision = brain.Situation + (brain.Loose ? " (loose)" : "") + (player == _human[(int)p.Side] ? " [you]" : "");
            return true;
        }
    }
}
