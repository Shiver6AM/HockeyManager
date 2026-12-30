using System;
using System.Collections.Generic;
using System.Linq;
using HockeyGM.Match.AI;
using HockeyGM.Match.Physics;
using HockeyGM.Match.Rink;
using HockeyGM.Match.Sim;
using Xunit;
using Xunit.Abstractions;

namespace HockeyGM.Match.Tests
{
    /// <summary>
    /// Stage 11: the AI against itself plays NHL hockey. The real calibration is 1,000+ games on league rosters
    /// (match-harness batch, then tools/check-match.ts); this is a small sample with loose bars, there so a change
    /// that breaks the game can't slip by. The whistles are held as a set with the box score: a first try at this
    /// calibration hit nearly every NHL figure with 120 icings a game.
    /// </summary>
    public class CalibrationTests
    {
        private readonly ITestOutputHelper _out;
        public CalibrationTests(ITestOutputHelper output) => _out = output;

        private sealed class Line
        {
            public double Goals, Shots, Attempts, Blocks, Hits, Pim, PowerPlays, PpGoals, Assists, Icings, Offsides, Stoppages;
            public double Looks, SlotShots, SlotPasses, LongestPlay, Dithers;
            public double Saves => 1 - Goals / Shots;
        }

        private static Line Play(string fixture, uint k)
        {
            var setup = Fixtures.Setup(fixture);
            setup.Seed += k * 7919;
            var ai = new TeamAI(setup);
            var m = new Sim.Match(setup);
            var input = new TickInput();
            var line = new Line();
            var checks = new AiChecks();
            int who = -1, done = -1, run = 0;
            var was = m.Phase;
            while (!m.IsOver)
            {
                Assert.True(m.Tick < 3 * 3600 * CoreInfo.TickRate, $"{fixture} {k}: stuck in {m.Phase}");
                input.Clear();
                ai.Produce(m, input);
                m.Step(input);
                checks.Observe(m, ai);
                if (was == MatchPhase.Play && m.Phase != MatchPhase.Play) line.Stoppages++;
                run = m.Phase == MatchPhase.Play ? run + 1 : 0;
                line.LongestPlay = Math.Max(line.LongestPlay, run / (double)CoreInfo.TickRate);
                was = m.Phase;
                // What a man with the puck in the slot does with it.
                var c = m.Phase == MatchPhase.Play ? m.Puck.Carrier : -1;
                if (c < 0 || m.Players[c].IsGoalie || !Decisions.InSlot(m, m.Players[c])) { who = done = -1; continue; }
                if (c != who) { line.Looks++; who = c; }
                var act = m.Players[c].Action;
                if (done == c || act == ActionKind.None) continue;
                done = c;
                if (ActionSpec.Of(act).IsShot) line.SlotShots++;
                else if (ActionSpec.Of(act).IsPass) line.SlotPasses++;
            }
            foreach (var t in new[] { m.Home, m.Away })
            {
                line.Shots += t.Shots;
                line.Attempts += t.ShotAttempts;
                line.Pim += t.Pim;
                line.PowerPlays += t.PpOpps;
                line.PpGoals += t.PpGoals;
                line.Icings += t.Icings;
                line.Offsides += t.Offsides;
                Assert.True(t.PpGoals <= t.PpOpps, $"{fixture} {k}: {t.PpGoals} power-play goals on {t.PpOpps} power plays");
            }
            line.Dithers = checks.DithersPerMinute;
            line.Goals = m.GoalEvents.Count;
            line.Assists = m.Players.Sum(p => p.Assists);
            line.Hits = m.Players.Sum(p => p.Hits);
            line.Blocks = m.Players.Sum(p => p.Blocks);
            return line;
        }

        [Fact]
        public void TheAiAgainstItselfPlaysNhlHockey()
        {
            const int N = 96; // power plays are rare: 48 games said anything from 9% to 14% of the same teams
            var fixtures = new[] { "game-243", "game-244", Fixtures.Playoff };
            var games = new Line[N];
            System.Threading.Tasks.Parallel.For(0, N, k => games[k] = Play(fixtures[k % fixtures.Length], (uint)k));
            double Sum(Func<Line, double> f) => games.Sum(f);
            var bad = new List<string>();
            void Hold(string what, double value, double low, double high)
            {
                _out.WriteLine($"{what,-34} {value,8:0.000}   {low} to {high}");
                if (value < low || value > high) bad.Add($"{what} {value:0.000}, want {low} to {high}");
            }
            // A team a game. The NHL: 3.05 goals, 28.8 shots, 57 attempts, 14 blocks, 22 hits, 7.5 PIM, 3 power plays.
            const double T = 2 * N;
            // Since 0.53.0 they go for the net, because the owner wanted more goals and shots than that to watch: these hold what the game is
            // now (4.0 goals, 45 shots, 159 attempts, 53 blocks, 32 hits), not the NHL's figures.
            Hold("goals", Sum(g => g.Goals) / T, 3.0, 5.0); // these three setups run low: good goalies
            Hold("shots", Sum(g => g.Shots) / T, 36, 54);
            Hold("shot attempts", Sum(g => g.Attempts) / T, 110, 185);
            Hold("blocked shots", Sum(g => g.Blocks) / T, 30, 62);
            Hold("hits", Sum(g => g.Hits) / T, 16, 38);
            Hold("penalty minutes", Sum(g => g.Pim) / T, 4.5, 12.5);
            Hold("power plays", Sum(g => g.PowerPlays) / T, 2, 5.6);
            Hold("power-play success", Sum(g => g.PpGoals) / Sum(g => g.PowerPlays), 0.12, 0.30);
            Hold("assists a goal", Sum(g => g.Assists) / Sum(g => g.Goals), 1.35, 1.85);
            // A game. The NHL: 9 icings, 6 or 7 offsides, about 60 faceoffs.
            Hold("icings a game", Sum(g => g.Icings) / N, 4, 15);
            Hold("offsides a game", Sum(g => g.Offsides) / N, 3, 13);
            Hold("stoppages a game", Sum(g => g.Stoppages) / N, 48, 100);
            Hold("longest play, seconds", Sum(g => g.LongestPlay) / N, 90, 400);
            // Men who turn back and forth: about 0.82 a minute each, with sticks and legs colliding or not.
            Hold("dithers a minute", Sum(g => g.Dithers) / N, 0, 0.95);
            // The owner's playtest: men in the slot shoot, they don't skate in and pass it off.
            Hold("slot looks a game", Sum(g => g.Looks) / N, 60, 280);
            Hold("slot shots for each slot pass", Sum(g => g.SlotShots) / Sum(g => g.SlotPasses), 4, 100);
            Assert.True(bad.Count == 0, string.Join("; ", bad));
        }
    }
}
