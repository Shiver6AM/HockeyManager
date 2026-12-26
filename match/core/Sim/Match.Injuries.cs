using System;
using System.Collections.Generic;
using System.Linq;
using HockeyGM.Match.Contract;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Physics;

namespace HockeyGM.Match.Sim
{
    /// <summary>
    /// Men who get hurt: put down hard, or in the way of a hard shot. Whoever it is goes off as soon as he's up, his place in the lines is
    /// filled, and he doesn't come back. What he has, and for how long, is drawn as the stat sim draws it, and about as many are hurt a game.
    /// (Goalies aren't: in the sim it's one in eighty games.)
    /// </summary>
    public sealed partial class Match
    {
        /// <summary>The chance that somebody of average proneness who is put down just hard enough is hurt; it grows with the square of the hit.</summary>
        private const double FallHurts = 0.017;
        /// <summary>The same for blocking a shot, from the speed that hurts (m/s) up, for each m/s over it.</summary>
        private const double BlockHurts = 0.0021, HardShot = 24;
        /// <summary>A side keeps this many healthy skaters, whatever happens.</summary>
        public const int FewestHealthy = 14;
        /// <summary>How much longer he stays down.</summary>
        private const int HurtDownTicks = CoreInfo.TickRate;

        private static readonly double[] SeverityWeights = { 0.36, 0.33, 0.19, 0.08, 0.04 };
        /// <summary>Days out and what it can be, the same as in the season engine (`GameSim.InjuryKinds`).</summary>
        public static readonly (string Severity, int Least, int Most, string[] Types)[] InjuryKinds =
        {
            ("day-to-day", 1, 4, new[] { "Upper-body", "Lower-body", "Bruised foot" }),
            ("short-term", 5, 20, new[] { "Upper-body", "Lower-body", "Groin strain", "Ankle sprain", "Hand" }),
            ("medium-term", 21, 45, new[] { "Upper-body", "Lower-body", "Concussion", "Shoulder", "Knee sprain", "Broken finger" }),
            ("long-term", 46, 100, new[] { "Broken foot", "Knee", "Shoulder separation", "Broken wrist", "Concussion" }),
            ("season-ending", 120, 220, new[] { "Torn ACL", "Shoulder surgery", "Achilles tear", "Hip surgery" }),
        };

        private readonly List<InjuryEvent> _injuries = new List<InjuryEvent>();
        public IReadOnlyList<InjuryEvent> InjuryEvents => _injuries;

        private void HurtByFall(PlayerState p, in Knock knock)
        {
            if (MayBeHurt(p, FallHurts * knock.Force * knock.Force)) p.DownTicks += HurtDownTicks;
        }

        private void HurtByShot(PlayerState p, double speed) => MayBeHurt(p, BlockHurts * Math.Max(0, speed - HardShot));

        /// <summary>
        /// Is he hurt? It has random numbers of its own, from the moment and the man, so a game in which nobody is goes as it always did.
        /// </summary>
        private bool MayBeHurt(PlayerState p, double chance)
        {
            var t = Team(p.Side);
            var s = Setup.Rules.Sliders;
            if (p.IsGoalie || Phase != MatchPhase.Play || InShootout || Options.EmptyNets || t.IsHurt(p.Index)) return false;
            var rng = new Rng(Rng.DeriveSeed(Setup.Seed, $"hurt {Tick} {p.Index}"));
            if (!rng.Chance(chance * s.InjuryRate * (0.4 + 2 * p.Setup.Hidden.InjuryProneness))) return false;
            if (t.Players.Count(i => !_players[i].IsGoalie && !t.IsHurt(i)) <= FewestHealthy) return false;
            t.SetHurt(p.Index);
            var kind = InjuryKinds[rng.Weighted(SeverityWeights)];
            var days = rng.Int(kind.Least, kind.Most);
            if (s.InjuryLength != 1) days = Math.Max(1, (int)Math.Floor(days * s.InjuryLength + 0.5));
            var type = kind.Types[rng.Int(0, kind.Types.Length - 1)];
            _injuries.Add(new InjuryEvent { Period = Period, Time = PeriodTicks / CoreInfo.TickRate, TeamId = t.Setup.Id, PlayerId = p.Id, Type = type, Severity = kind.Severity, Days = days });
            Emit("injury", p.Side, p.Id, at: p.Position, text: $"{type} injury");
            return true;
        }
    }
}
