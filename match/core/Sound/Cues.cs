using System;
using System.Collections.Generic;
using System.Linq;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Physics;
using HockeyGM.Match.Rink;
using HockeyGM.Match.Sim;

namespace HockeyGM.Match.Sound
{
    /// <summary>Something to be heard: what, where on the ice, and how hard (0 to 1).</summary>
    public readonly struct Cue
    {
        public readonly Sfx Sound;
        public readonly Vec2 At;
        public readonly double Level;

        public Cue(Sfx sound, Vec2 at, double level) => (Sound, At, Level) = (sound, at, Math.Max(0, Math.Min(1, level)));
    }

    /// <summary>
    /// Listens to a match: called after every tick, it says what there was to hear in it, and how the crowd feels. It only
    /// reads the match, so it's the same live and in a replay, and a game plays out the same with nobody listening.
    /// </summary>
    public sealed class Cues
    {
        private Sim.Match? _match;
        private int _tick, _events, _carrier = -1;
        private MatchPhase _phase;
        private Vec2 _puckVelocity;
        private double _puckSpeed;
        private Vec2[] _velocity = Array.Empty<Vec2>();
        private int[] _quiet = Array.Empty<int>();
        private int[] _stride = Array.Empty<int>();
        private int _bounceQuiet, _nets, _lifts;

        /// <summary>How much noise there is in the seats, 0 to 1.</summary>
        public double Buzz { get; private set; } = 0.2;
        /// <summary>How many are on their feet shouting, 0 to 1.</summary>
        public double Cheer { get; private set; }
        /// <summary>The home side scored this many ticks ago, or a big number.</summary>
        public int SinceHomeGoal { get; private set; } = int.MaxValue / 2;
        private double _hush;
        private int _punches;

        private void Begin(Sim.Match m)
        {
            if (m != _match) (Buzz, Cheer, _hush, SinceHomeGoal) = (0.2, 0, 0, int.MaxValue / 2);
            _match = m;
            (_nets, _lifts) = (m.NetsOff, m.Lifts);
            if (_velocity.Length != m.Players.Count) (_velocity, _quiet, _stride) = (new Vec2[m.Players.Count], new int[m.Players.Count], new int[m.Players.Count]);
            Remember(m);
        }

        private void Remember(Sim.Match m)
        {
            (_tick, _events, _carrier, _phase) = (m.Tick, m.Events.Count, m.Puck.Carrier, m.Phase);
            _punches = m.Fight.A.Landed + m.Fight.B.Landed;
            _puckVelocity = m.Puck.Velocity.XY;
            _puckSpeed = m.Puck.Velocity.Length;
            for (var i = 0; i < _velocity.Length; i++) _velocity[i] = m.Players[i].Velocity;
        }

        /// <summary>What there was to hear in the tick just played. A match that has jumped (a replay) starts afresh.</summary>
        public void Read(Sim.Match m, List<Cue> into)
        {
            into.Clear();
            if (m != _match || m.Tick != _tick + 1)
            {
                Begin(m);
                return;
            }
            if (SinceHomeGoal < int.MaxValue / 2) SinceHomeGoal++;
            for (var k = _events; k < m.Events.Count; k++) Happened(m, m.Events[k], into);
            // The whistle: play has stopped, and not for a goal or the end of a period, which have their own.
            if (_phase == MatchPhase.Play && m.Phase == MatchPhase.Stoppage && m.Stoppage != StoppageReason.InNet && m.Stoppage != StoppageReason.None)
                into.Add(new Cue(Sfx.Whistle, Vec2.Zero, 0.8));
            if (_phase == MatchPhase.Play || _phase == MatchPhase.Shootout) TheIce(m, into);
            Fists(m, into);
            Feel(m);
            Remember(m);
        }

        /// <summary>Punches that land, and what the building makes of them.</summary>
        private void Fists(Sim.Match m, List<Cue> into)
        {
            var g = m.Fight;
            if (g.Stage != FightStage.Fighting && !(g.Stage == FightStage.Over && g.Ticks < 2)) return;
            var at = m.Players[g.A.Man].Position;
            Cheer = Math.Max(Cheer, 0.55);
            if (g.A.Landed + g.B.Landed > _punches)
            {
                into.Add(new Cue(Sfx.Hit, at, 0.4 + 0.3 * (1 - Math.Min(g.A.Balance, g.B.Balance))));
                Cheer = Math.Max(Cheer, 0.7);
            }
            if (g.Stage == FightStage.Over && g.Ticks == 0 && g.End == FightEnd.Down) into.Add(new Cue(Sfx.Hit, m.Players[g.Other(g.Winner)].Position, 0.8));
        }

        private void Happened(Sim.Match m, Contract.PlayEvent e, List<Cue> into)
        {
            var home = e.Side == "home";
            var i = e.Player != null ? m.IndexOf(e.Player) : -1;
            var at = i >= 0 ? m.Players[i].Position : m.Puck.Position.XY;
            switch (e.Type)
            {
                case "faceoff":
                    into.Add(new Cue(Sfx.Drop, m.Puck.Position.XY, 0.7));
                    break;
                case "shot":
                {
                    var g = e.Other != null ? m.IndexOf(e.Other) : -1;
                    var glove = m.Shot.Save == SaveKind.Glove;
                    into.Add(new Cue(glove ? Sfx.Glove : Sfx.Pad, g >= 0 ? m.Players[g].Position : at, 0.45 + _puckSpeed / 80));
                    Buzz = Math.Min(1, Buzz + (home ? 0.22 : 0.1));
                    if (_puckSpeed > 30 && home) into.Add(new Cue(Sfx.Ooh, Vec2.Zero, 0.35 + Buzz * 0.4));
                    break;
                }
                case "miss":
                    if (home) Buzz = Math.Min(1, Buzz + 0.12);
                    break;
                case "block":
                    into.Add(new Cue(Sfx.Block, at, 0.7));
                    break;
                case "hit":
                {
                    // As loud as it was hard, and the building likes a big one.
                    var hit = e.Other != null ? m.IndexOf(e.Other) : -1;
                    var force = hit >= 0 && m.Players[hit].Knock.Ticks == 0 ? Math.Min(1, m.Players[hit].Knock.Force / BodyContact.RagdollAt) : 0.3;
                    into.Add(NearBoards(at) && force > 0.25 ? new Cue(Sfx.Crash, at, 0.3 + 0.7 * force) : new Cue(Sfx.Hit, at, 0.35 + 0.6 * force));
                    Buzz = Math.Min(1, Buzz + (home ? 0.08 + 0.25 * force : 0.06));
                    if (home && force >= 1) Cheer = Math.Max(Cheer, 0.4);
                }
                    break;
                case "fight":
                    Cheer = Math.Max(Cheer, 0.7);
                    into.Add(new Cue(Sfx.Roar, Vec2.Zero, 0.55));
                    break;
                case "fight-over":
                    Cheer = Math.Max(Cheer, home ? 0.85 : 0.5);
                    break;
                case "penalty":
                    if (home) into.Add(new Cue(Sfx.Boo, Vec2.Zero, 0.6)); // it's never a penalty
                    else Cheer = Math.Max(Cheer, 0.3);
                    break;
                case "goal":
                    into.Add(new Cue(Sfx.Net, m.Puck.Position.XY, 1));
                    if (home)
                    {
                        into.Add(new Cue(Sfx.Horn, m.Puck.Position.XY, 1));
                        into.Add(new Cue(Sfx.Roar, Vec2.Zero, 1));
                        (Cheer, Buzz, SinceHomeGoal, _hush) = (1, 1, 0, 0);
                    }
                    else
                    {
                        into.Add(new Cue(Sfx.Groan, Vec2.Zero, 0.9));
                        (Cheer, _hush) = (0.08, 6); // the few who came with them
                    }
                    break;
                case "shootout" when i >= 0:
                    if (home == (e.Text == "scores"))
                    {
                        Cheer = Math.Max(Cheer, 0.75);
                        into.Add(new Cue(Sfx.Roar, Vec2.Zero, 0.6));
                    }
                    else into.Add(new Cue(Sfx.Groan, Vec2.Zero, 0.7));
                    break;
                case "period-end":
                    into.Add(new Cue(Sfx.Buzzer, Vec2.Zero, 0.9));
                    break;
                case "period-start":
                    Cheer = Math.Max(Cheer, 0.35);
                    break;
                case "final":
                    if (m.Home.Score > m.Away.Score || m.ShootoutWinner == Side.Home) Cheer = 1;
                    break;
            }
        }

        private static bool NearBoards(Vec2 p) => !RinkGeometry.Contains(p, 1.2);

        /// <summary>Sticks, the puck and skates.</summary>
        private void TheIce(Sim.Match m, List<Cue> into)
        {
            var puck = m.Puck;
            var at = puck.Position.XY;
            if (_carrier >= 0 && puck.Carrier < 0 && puck.LastTouch == _carrier)
            {
                var speed = puck.Velocity.Length;
                var a = m.Players[_carrier].Action;
                if (a == ActionKind.SlapShot || a == ActionKind.OneTimer || a == ActionKind.SlapPass) into.Add(new Cue(Sfx.SlapShot, at, 0.7 + speed / 160));
                else if (a != ActionKind.None && ActionSpec.Of(a).IsShot) into.Add(new Cue(Sfx.WristShot, at, 0.4 + speed / 80));
                else if (speed > 4) into.Add(new Cue(Sfx.Pass, at, 0.25 + speed / 45));
            }
            else if (_carrier < 0 && puck.Carrier < 0 && puck.LastTouch >= 0 && m.Players[puck.LastTouch].Action == ActionKind.OneTimer && puck.Velocity.Length > _puckSpeed + 8)
                into.Add(new Cue(Sfx.SlapShot, at, 0.95));
            else if (_carrier < 0 && puck.Carrier >= 0 && !m.Players[puck.Carrier].IsGoalie && _puckSpeed > 5)
                into.Add(new Cue(Sfx.Receive, at, 0.2 + _puckSpeed / 45));

            if (_bounceQuiet > 0) _bounceQuiet--;
            var c = m.LastPuckContact;
            // How hard it met something: along the boards it only slides.
            var knock = (puck.Velocity.XY - _puckVelocity).Length;
            if (puck.Carrier < 0 && _carrier < 0)
            {
                if ((c & PuckContact.Post) != 0) into.Add(new Cue(Sfx.Post, at, 0.4 + _puckSpeed / 60));
                else if ((c & PuckContact.Crossbar) != 0) into.Add(new Cue(Sfx.Crossbar, at, 0.4 + _puckSpeed / 60));
                else if (_bounceQuiet == 0 && knock > 2.5)
                {
                    Sfx? s = (c & PuckContact.Glass) != 0 ? Sfx.Glass : (c & PuckContact.Boards) != 0 ? Sfx.Boards : (c & PuckContact.NetOutside) != 0 ? Sfx.Net : (Sfx?)null;
                    if (s is Sfx heard)
                    {
                        into.Add(new Cue(heard, at, 0.15 + knock / 40));
                        _bounceQuiet = 6;
                    }
                }
                if ((c & (PuckContact.Post | PuckContact.Crossbar)) != 0)
                {
                    into.Add(new Cue(Sfx.Ooh, Vec2.Zero, 0.8));
                    Buzz = Math.Min(1, Buzz + 0.25);
                }
            }

            // Shoulders, the boards and a goal frame, by how hard. (A check has had its own sound.)
            double brush = 0, wall = 0;
            Vec2 brushAt = default, wallAt = default;
            foreach (var p in m.Players)
            {
                if (!p.OnIce) continue;
                if (p.WallHit > Sim.Match.BoardsAt && p.WallHit > wall) (wall, wallAt) = (p.WallHit, p.Position);
                else if (p.Knock.Kind == KnockKind.Bump && p.Knock.Ticks == 0 && p.Knock.Push.Length > brush) (brush, brushAt) = (p.Knock.Push.Length, p.Position);
            }
            if (wall > 0) into.Add(new Cue(wall > 4.5 ? Sfx.Crash : Sfx.Bump, wallAt, wall > 4.5 ? 0.2 + wall / 16 : 0.15 + wall / 12));
            if (brush > 0) into.Add(new Cue(Sfx.Bump, brushAt, 0.08 + brush / 7));
            if (m.ClashForce > 0.12) into.Add(new Cue(Sfx.Clash, m.ClashPlace, 0.12 + 0.55 * m.ClashForce));
            // A lift: at the stick that went up.
            if (m.Lifts > _lifts)
                foreach (var p in m.Players)
                    if (p.OnIce && p.LiftedTicks >= Sim.Match.LiftedTicks - 1) into.Add(new Cue(Sfx.Lift, p.Blade, 0.75));
            _lifts = m.Lifts;
            if (m.NetsOff > _nets) into.Add(new Cue(Sfx.Post, at, 0.35));
            _nets = m.NetsOff;

            for (var i = 0; i < _velocity.Length; i++)
            {
                if (_quiet[i] > 0) _quiet[i]--;
                var p = m.Players[i];
                if (!p.OnIce || p.IsGoalie || p.DownTicks > 0) continue;
                var near = 1 - Math.Min(1, Vec2.Distance(p.Position, at) / 22);
                var dv = (p.Velocity - _velocity[i]) * CoreInfo.TickRate;
                var speed = p.Velocity.Length;
                if (_quiet[i] == 0 && speed > 3 && dv.Length > 9 && dv.Length < 60 && Vec2.Dot(dv, p.Velocity) < 0)
                {
                    into.Add(new Cue(Sfx.Stop, p.Position, 0.25 + 0.6 * near * Math.Min(1, speed / 8)));
                    _quiet[i] = 40;
                }
                else if (near > 0.35 && speed > 2 && p.Intent.Move.Length > 0.3 && ++_stride[i] >= 26 - speed)
                {
                    _stride[i] = 0;
                    into.Add(new Cue(Sfx.Stride, p.Position, near * (0.25 + speed / 20)));
                }
            }
        }

        private void Feel(Sim.Match m)
        {
            const double dt = CoreInfo.Dt;
            Cheer = Math.Max(0, Cheer - dt * (Cheer > 0.5 ? 0.075 : 0.13));
            _hush = Math.Max(0, _hush - dt);
            var want = 0.2;
            if (m.Phase == MatchPhase.Play && m.Puck.Carrier >= 0)
            {
                var side = m.Players[m.Puck.Carrier].Side;
                var u = m.Puck.Position.X * m.AttackSign(side); // how far up the ice they have it
                var threat = Math.Max(0, Math.Min(1, (u - RinkGeometry.BlueLineX) / (RinkGeometry.GoalLineX - RinkGeometry.BlueLineX)));
                want += threat * (side == Side.Home ? 0.35 : 0.12);
                if (side == Side.Home && m.SkatersFor(Side.Home) > m.SkatersFor(Side.Away)) want += 0.1;
            }
            if (m.Phase == MatchPhase.Shootout) want = 0.5;
            // Late in a close game nobody sits.
            var left = (m.PeriodLengthTicks - m.PeriodTicks) * dt;
            if (m.Period >= m.Setup.Rules.Periods && Math.Abs(m.Home.Score - m.Away.Score) <= 1) want += m.IsOvertime ? 0.25 : 0.25 * Math.Max(0, 1 - left / 300);
            if (_hush > 0) want = 0.07;
            Buzz += (Math.Min(1, want) - Buzz) * (1 - Math.Exp(-dt * (_hush > 0 ? 2.5 : want > Buzz ? 1.2 : 0.45)));
        }
    }
}
