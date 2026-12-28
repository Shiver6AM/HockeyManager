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
    /// A goalie, one in eighty games, finishes the play and gives way to the backup at the whistle.
    /// </summary>
    public sealed partial class Match
    {
        /// <summary>The chance that somebody of average proneness who is put down just hard enough is hurt; it grows with the square of the hit, up to here.</summary>
        private const double FallHurts = 0.017, HardestFall = 1.5;
        /// <summary>The same for blocking a shot, from the speed that hurts (m/s) up, for each m/s over it.</summary>
        private const double BlockHurts = 0.0021, HardShot = 24;
        /// <summary>The same for a goalie, for each shot on him.</summary>
        private const double SaveHurts = 0.00045;
        /// <summary>
        /// The most risk a side's skaters run in one game, however often they're put down: near what the stat sim has a side lose in one
        /// (`GameSim`'s SkaterInjuries). A person's man is put down twice as often as anybody else's, and without it he'd lose three times the men.
        /// It's let out as the game goes by, with this share of it there from the start.
        /// </summary>
        private const double MostRisk = 0.25, RiskAtOnce = 0.3;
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

        /// <summary>What men get hurt by: put down, a blocked shot, a save.</summary>
        private const int ByFall = 0, ByShot = 1, BySave = 2;
        /// <summary>The chances taken so far, added up, for a man of average proneness: home's by each cause, then away's.</summary>
        public double[] HurtRisk { get; } = new double[6];

        /// <summary>What's left to risk, 0 to 1: the more of it a side has run already for this stage of the game, the less the next knock does.</summary>
        private double StillAtRisk(Side side)
        {
            var whole = (double)Setup.Rules.Periods * Setup.Rules.PeriodSeconds * CoreInfo.TickRate;
            var allowed = MostRisk * (RiskAtOnce + (1 - RiskAtOnce) * Math.Min(1, (ElapsedBeforePeriod + PeriodTicks) / whole));
            return Math.Max(0, Math.Min(1, (allowed - HurtRisk[3 * (int)side + ByFall] - HurtRisk[3 * (int)side + ByShot]) / (MostRisk * RiskAtOnce)));
        }

        private void HurtByFall(PlayerState p, in Knock knock)
        {
            if (MayBeHurt(p, ByFall, FallHurts * Math.Min(HardestFall, knock.Force) * Math.Min(HardestFall, knock.Force))) p.DownTicks += HurtDownTicks;
        }

        private void HurtByShot(PlayerState p, double speed) => MayBeHurt(p, ByShot, BlockHurts * Math.Max(0, speed - HardShot));

        private void HurtBySave(PlayerState g) => MayBeHurt(g, BySave, SaveHurts);

        /// <summary>The other goalie, if he's fit, or -1.</summary>
        private int Backup(TeamState t)
        {
            foreach (var i in t.Players) if (i != t.Goalie && _players[i].IsGoalie && !t.IsHurt(i)) return i;
            return -1;
        }

        /// <summary>At a whistle: if the man in goal is hurt, the other one takes over.</summary>
        private void RelieveGoalie(TeamState t)
        {
            if (t.IsHurt(t.Goalie)) ChangeGoalie(t);
        }

        /// <summary>A starter who has had a bad night doesn't come out for the last period: the stat sim's rule (`GameSim.Run`).</summary>
        private void PullStarter(TeamState t)
        {
            var g = _players[t.Goalie];
            var bad = g.GoalsAgainst >= 5 || g.GoalsAgainst >= 4 && g.ShotsAgainst <= 22 && new Rng(Rng.DeriveSeed(Setup.Seed, $"pull {t.Goalie}")).Chance(0.5);
            if (bad && !Options.EmptyNets) ChangeGoalie(t);
        }

        private void ChangeGoalie(TeamState t)
        {
            var to = Backup(t);
            if (to < 0) return;
            var from = _players[t.Goalie];
            PutOnBench(from);
            t.Goalie = to;
            ResetBody(_players[to]);
            Emit("goalie-change", t.Side, from.Id, _players[to].Id);
        }

        /// <summary>
        /// Is he hurt? It has random numbers of its own, from the moment and the man, so a game in which nobody is goes as it always did.
        /// </summary>
        private bool MayBeHurt(PlayerState p, int by, double chance)
        {
            var t = Team(p.Side);
            var s = Setup.Rules.Sliders;
            if (Phase != MatchPhase.Play && !Fight.On || InShootout || Options.EmptyNets || t.IsHurt(p.Index)) return false;
            if (!p.IsGoalie) chance *= StillAtRisk(p.Side);
            HurtRisk[3 * (int)p.Side + by] += chance;
            var rng = new Rng(Rng.DeriveSeed(Setup.Seed, $"hurt {Tick} {p.Index}"));
            if (!rng.Chance(chance * s.InjuryRate * (0.4 + 2 * p.Setup.Hidden.InjuryProneness))) return false;
            if (p.IsGoalie ? Backup(t) < 0 : t.Players.Count(i => !_players[i].IsGoalie && !t.IsHurt(i)) <= FewestHealthy) return false;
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
