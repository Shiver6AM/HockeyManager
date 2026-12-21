using System;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Rink;
using HockeyGM.Match.Sim;

namespace HockeyGM.Match.Scripted
{
    /// <summary>
    /// Skates every on-ice skater around at random: a new direction and effort every second or so,
    /// heading back toward centre ice when near the boards. It exercises movement, shifts and
    /// recordings until the team AI exists, and stays useful as a test input after that.
    /// </summary>
    public sealed class WanderBot : IInputSource
    {
        private readonly Rng _rng;
        private int[] _nextChange = Array.Empty<int>();

        public WanderBot(uint matchSeed)
        {
            _rng = new Rng(Rng.DeriveSeed(matchSeed, "scripted:wander"));
        }

        public void Produce(Sim.Match match, TickInput into)
        {
            if (_nextChange.Length != match.Players.Count) _nextChange = new int[match.Players.Count];
            if (match.Phase != MatchPhase.Play) return;
            foreach (var p in match.Players)
            {
                if (p.IsGoalie || !p.OnIce || match.Tick < _nextChange[p.Index]) continue;
                _nextChange[p.Index] = match.Tick + _rng.Int(40, 110);
                Vec2 dir;
                if (RinkGeometry.BoardDistance(p.Position) > -4) dir = (-p.Position).Normalized() + Vec2.FromAngle(_rng.Range(-Math.PI, Math.PI)) * 0.5;
                else dir = Vec2.FromAngle(_rng.Range(-Math.PI, Math.PI));
                into.SetIntent(p.Index, SkaterIntent.Skate(dir, _rng.Range(0.3, 1.0)));
            }
        }
    }
}
