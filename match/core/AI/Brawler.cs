using System;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Sim;

namespace HockeyGM.Match.AI
{
    /// <summary>
    /// How the computer fights (<see cref="FightState"/>): it takes hold, picks its moments, tucks its chin when it sees one coming and
    /// comes up from underneath at a man who has tucked his, pulls him about, and ties him up when it's out of breath. It presses the
    /// same buttons a person does, and sees a punch as late as its difficulty says.
    /// </summary>
    public sealed partial class Brawler
    {
        private int _punchAt, _planUntil, _restUntil, _tuckUntil, _leanUntil;
        private double _push, _turn;
        private bool _saw;

        public void Begin(Rng rng)
        {
            _punchAt = rng.Int(8, 40);
            _planUntil = _restUntil = _tuckUntil = _leanUntil = 0;
            (_push, _turn, _saw) = (0, 0, false);
        }

        public SkaterIntent Play(Sim.Match m, PlayerState me, Rng rng)
        {
            var g = m.Fight;
            var (f, h) = (g.Of(me.Index), g.Of(g.Other(me.Index)));
            var him = m.Players[h.Man];
            var toward = (him.Position - me.Position).Normalized();
            if (g.Stage != FightStage.Fighting) return SkaterIntent.Idle;
            if (g.Ticks <= 1) Begin(rng);
            var t = g.Ticks;
            var level = m.Level(me.Side);
            var late = 5 * level.Reaction; // ticks before he sees anything
            var hot = Fights.Willing(me);

            // One on its way: he sees it or he doesn't, and once is enough.
            if (h.Punch == ActionKind.None || h.At >= 2) _saw = false;
            else if (!_saw && h.At < 1 && h.At * Sim.Match.Swing(h.Punch).Back >= late)
            {
                _saw = true;
                var does = rng.Next();
                if (h.Punch == ActionKind.Overhand && does < 0.42) _tuckUntil = t + rng.Int(14, 26);
                else if (does < 0.58) _leanUntil = t + rng.Int(12, 20);
            }
            if (f.Wind < 0.22 && t > _restUntil) _restUntil = t + rng.Int(50, 100);
            if (t >= _planUntil)
            {
                // Which way to take him for the next second or so. A man going well presses, a man in trouble holds on.
                _planUntil = t + rng.Int(30, 80);
                var does = rng.Next();
                _push = does < 0.35 ? -0.9 : does < 0.7 ? 0.8 : 0;
                _turn = rng.Range(-0.8, 0.8);
                if (f.Balance < 0.35) _push = 0.35;
            }
            var push = _push;
            // He's being pulled or driven: against it, if he's quick enough about it.
            if (Math.Abs(h.Push) > 0.5 && t % 24 > late * 1.6) push = Math.Sign(h.Push) * 0.9;
            if (t < _leanUntil) push = -1;

            var rest = t < _restUntil;
            var tuck = t < _tuckUntil || rest && h.Punch != ActionKind.Uppercut;
            var punch = ActionKind.None;
            if (!tuck && t >= _punchAt && t >= _leanUntil && f.Punch == ActionKind.None && f.Rocked == 0 && f.Asked == ActionKind.None && (f.Grip > 0.5 || rng.Chance(0.02)))
            {
                punch = rng.Chance(h.Tuck > 0.4 ? 0.8 : 0.28) ? ActionKind.Uppercut : ActionKind.Overhand;
                _punchAt = t + (int)(rng.Int(20, 62) * (1.25 - 0.4 * hot) * (0.75 + 0.25 * level.Reaction));
            }
            var across = new Vec2(-toward.Y, toward.X);
            var move = (toward * push + across * _turn).ClampLength(1);
            var buttons = IntentButtons.Check | (tuck && punch == ActionKind.None ? IntentButtons.Protect : IntentButtons.None);
            var intent = SkaterIntent.Skate(move, move.Length, buttons);
            return punch == ActionKind.None ? intent : intent.WithAction(punch, Vec2.Zero);
        }
    }
}
