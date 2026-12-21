using System.Collections.Generic;
using System.Linq;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Sim;

namespace HockeyGM.Match.Scripted
{
    /// <summary>
    /// Stand-in for gameplay until stage 6: issues shot attempts at about NHL rates (57 attempts a
    /// team a game, half on goal, about one in ten of those scored) from whoever is on the ice. It
    /// isn't hockey; it lets the clock, overtime, the shootout, the box score and the result checks
    /// run on real-looking numbers. Remove it once puck decisions produce real shots.
    /// </summary>
    public sealed class PlaceholderDirector : IInputSource
    {
        public const double AttemptsPerTeamPerSecond = 57.0 / 3600;
        public const double OnGoalShare = 28.8 / 57;
        public const double ScoringShare = 0.099;

        private readonly Rng _rng;

        public PlaceholderDirector(uint matchSeed)
        {
            _rng = new Rng(Rng.DeriveSeed(matchSeed, "scripted:director"));
        }

        public void Produce(Sim.Match match, TickInput into)
        {
            if (match.Phase != MatchPhase.Play) return;
            foreach (var side in new[] { Side.Home, Side.Away })
            {
                if (!_rng.Chance(AttemptsPerTeamPerSecond * CoreInfo.Dt)) continue;
                var skaters = match.OnIce(side).Where(p => !p.IsGoalie).ToList();
                if (skaters.Count == 0) continue;
                var shooter = skaters[_rng.Weighted(skaters.Select(p => p.Setup.Pos == "D" ? 1.0 : 2.0).ToArray())];
                ScriptedEventKind kind;
                if (!_rng.Chance(OnGoalShare)) kind = ScriptedEventKind.Miss;
                else kind = _rng.Chance(ScoringShare) ? ScriptedEventKind.Goal : ScriptedEventKind.Shot;
                short a1 = -1, a2 = -1;
                if (kind == ScriptedEventKind.Goal)
                {
                    var mates = skaters.Where(p => p != shooter).ToList();
                    var n = _rng.Weighted(new[] { 0.06, 0.18, 0.76 });
                    var picked = new List<short>();
                    for (var i = 0; i < n && mates.Count > 0; i++)
                    {
                        var k = _rng.Int(0, mates.Count - 1);
                        picked.Add((short)mates[k].Index);
                        mates.RemoveAt(k);
                    }
                    if (picked.Count > 0) a1 = picked[0];
                    if (picked.Count > 1) a2 = picked[1];
                }
                into.Events.Add(new ScriptedEvent(kind, side, (short)shooter.Index, a1, a2));
            }
        }
    }
}
