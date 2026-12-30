using System;
using System.Collections.Generic;
using System.Linq;
using HockeyGM.Match.AI;
using HockeyGM.Match.Sim;
using HockeyGM.Match.Sound;
using HockeyGM.Match.View;
using Xunit;
using Xunit.Abstractions;

namespace HockeyGM.Match.Tests
{
    /// <summary>Stage 14: the sounds, what makes them, and the tape goals are shown again from.</summary>
    public class SoundTests
    {
        private readonly ITestOutputHelper _out;
        public SoundTests(ITestOutputHelper output) => _out = output;

        [Fact]
        public void EverySoundIsSoundAndEndsQuietly()
        {
            foreach (var s in SoundBank.All)
            {
                var d = SoundBank.Make(s);
                Assert.True(d.All(v => !float.IsNaN(v) && Math.Abs(v) <= 1), $"{s} is out of range");
                Assert.True(d.Max(v => Math.Abs(v)) > 0.2, $"{s} can't be heard");
                Assert.InRange(d.Length / (double)Synth.Rate, 0.3, s == Sfx.Entrance ? 31 : 20);
                Assert.True(Math.Abs(d.Average(v => (double)v)) < 0.02, $"{s} sits off centre");
                if (SoundBank.Loops(s))
                {
                    // Round again: no bigger a step at the seam than there is inside it.
                    var most = Enumerable.Range(1, d.Length - 1).Max(i => Math.Abs(d[i] - d[i - 1]));
                    Assert.True(Math.Abs(d[0] - d[d.Length - 1]) <= most, $"{s} clicks as it goes round");
                }
                else Assert.True(Math.Abs(d[d.Length - 1]) < 1e-3, $"{s} is cut off");
                Assert.Equal(d, SoundBank.Make(s));
            }
        }

        [Fact]
        public void AGameSoundsLikeOneAndListeningChangesNothing()
        {
            var setup = Fixtures.Setup("game-243");
            var (m, deaf) = (new Sim.Match(setup), new Sim.Match(Fixtures.Setup("game-243")));
            var (ai, ai2) = (new TeamAI(m), new TeamAI(deaf));
            var cues = new Cues();
            var heard = new List<Cue>();
            var count = SoundBank.All.ToDictionary(s => s, _ => 0);
            int homeGoals = 0, whistles = 0, stoppages = 0, busiest = 0;
            double loudestCheer = 0, before = 0;
            cues.Read(m, heard);
            while (!m.IsOver)
            {
                var (phase, score, away) = (m.Phase, m.Home.Score, m.Away.Score);
                var (a, b) = (new TickInput(), new TickInput());
                ai.Produce(m, a);
                m.Step(a);
                ai2.Produce(deaf, b);
                deaf.Step(b);
                before = cues.Cheer;
                cues.Read(m, heard);
                busiest = Math.Max(busiest, heard.Count);
                foreach (var c in heard)
                {
                    count[c.Sound]++;
                    Assert.InRange(c.Level, 0, 1);
                }
                Assert.InRange(cues.Buzz, 0, 1);
                Assert.InRange(cues.Cheer, 0, 1);
                if (m.Home.Score > score && m.ShootoutWinner == null)
                {
                    homeGoals++;
                    Assert.Contains(heard, c => c.Sound == Sfx.Horn);
                    Assert.True(cues.Cheer > 0.9 && cues.SinceHomeGoal <= 1);
                }
                else if (m.Away.Score > away && m.ShootoutWinner == null)
                {
                    Assert.DoesNotContain(heard, c => c.Sound == Sfx.Horn);
                    Assert.Contains(heard, c => c.Sound == Sfx.Groan);
                }
                if (heard.Any(c => c.Sound == Sfx.Whistle)) whistles++;
                if (phase == MatchPhase.Play && m.Phase == MatchPhase.Stoppage) stoppages++;
                loudestCheer = Math.Max(loudestCheer, cues.Cheer);
            }
            Assert.Equal(deaf.StateHash(), m.StateHash());
            _out.WriteLine(string.Join(", ", count.Where(c => c.Value > 0).Select(c => $"{c.Key} {c.Value}")) + $"; at most {busiest} at once");
            Assert.Equal(homeGoals, count[Sfx.Horn]);
            Assert.InRange(whistles, 20, stoppages);
            Assert.InRange(count[Sfx.Pad] + count[Sfx.Glove], 30, 130); // (more shots since 0.53.0)
            Assert.InRange(count[Sfx.Boards] + count[Sfx.Glass], 100, 2500);
            Assert.True(count[Sfx.Pass] > 200 && count[Sfx.Receive] > 150, "passes and catches");
            Assert.True(count[Sfx.WristShot] + count[Sfx.SlapShot] > 60, "shots");
            Assert.InRange(count[Sfx.Buzzer], 3, 5);
            Assert.True(busiest <= 14, $"{busiest} sounds in one tick");
        }

        [Fact]
        public void TheCrowdNeverGoesRound()
        {
            var lengths = new[] { 41.3, 47.9, 53.7, 59.1 };
            var mix = new CrowdMix(lengths, 7);
            const double dt = 1 / 60.0;
            var entered = new int[4];
            var at = new double[4];
            var last = mix.Beds.Select(b => b.Level).ToArray();
            // Where each bed is in itself, twice a second: the same two at the same two places would be the same crowd again.
            var moments = new HashSet<string>();
            int again = 0, together = 0;
            for (var tick = 0; tick < 20 * 60 * 60; tick++)
            {
                mix.Tick(dt);
                Assert.Equal(1, mix.Beds.Sum(b => b.Level * b.Level), 6);
                for (var i = 0; i < 4; i++)
                {
                    var b = mix.Beds[i];
                    if (entered[i] != b.Entrances)
                    {
                        if (tick > 0) Assert.True(last[i] < 1e-9, "one that could be heard was moved");
                        Assert.InRange(b.From, 0, lengths[i]);
                        (entered[i], at[i]) = (b.Entrances, b.From);
                    }
                    at[i] = (at[i] + dt * b.Speed) % lengths[i];
                    if (tick > 0) Assert.True(Math.Abs(b.Level - last[i]) < 0.03, $"a bed jumps by {Math.Abs(b.Level - last[i])}");
                    last[i] = b.Level;
                }
                if (tick % 30 > 0) continue;
                var up = Enumerable.Range(0, 4).Where(i => mix.Beds[i].Level > 0.3).ToList();
                if (up.Count < 2) continue;
                together++;
                if (!moments.Add(string.Join("|", up.Select(i => $"{i}:{(int)(at[i] * 10)}")))) again++;
            }
            Assert.True(together > 2000 && again < together / 200, $"{again} of {together} moments came again in twenty minutes");
            Assert.All(mix.Beds, b => Assert.True(b.Entrances > 10));
            Assert.NotEqual(new CrowdMix(lengths, 8).Beds.Select(b => b.From), new CrowdMix(lengths, 9).Beds.Select(b => b.From));
        }

        [Fact]
        public void OneBedOfCrowdIsStillACrowd()
        {
            var mix = new CrowdMix(new[] { 8.0 }, 3);
            for (var i = 0; i < 4000; i++) mix.Tick(0.02);
            Assert.Equal((1.0, 0.0, 1), (Math.Round(mix.Beds[0].Level, 6), mix.Beds[0].Side, mix.Beds[0].Entrances));
        }

        [Fact]
        public void TakesSuitTheForceAndDontRepeat()
        {
            var rng = new Random(5);
            var names = new[] { "Pad Hard 1", "Pad Hard 2", "Pad Hard 3", "Pad Hard 4", "Pad Soft 1", "Pad Soft 2", "Pad Soft 3" };
            var takes = new Takes(Sfx.Pad, names);
            var last = -1;
            var used = new HashSet<int>();
            for (var i = 0; i < 2000; i++)
            {
                var level = rng.NextDouble();
                var take = takes.Next(level, rng.NextDouble);
                Assert.NotEqual(last, take);
                if (level > 0.85) Assert.StartsWith("Pad Hard", names[take]);
                if (level < 0.6) Assert.StartsWith("Pad Soft", names[take]);
                last = take;
                used.Add(take);
            }
            Assert.Equal(names.Length, used.Count);
            // Where there are light ones the plain ones are heavy; where there aren't they do for everything.
            Assert.True(new Takes(Sfx.Boards, new[] { "Boards 1", "Boards Soft 1" }).Heavy(0));
            Assert.Null(new Takes(Sfx.Pass, new[] { "Pass 1", "Pass 2" }).Heavy(0));
            Assert.Equal(0, new Takes(Sfx.Horn, new[] { "Horn 1" }).Next(0, rng.NextDouble));
        }

        [Fact]
        public void EveryImpactHasTakesEnoughAndTheyAllFit()
        {
            var folder = new System.IO.DirectoryInfo(AppContext.BaseDirectory);
            while (folder != null && !System.IO.Directory.Exists(System.IO.Path.Combine(folder.FullName, "unity", "Assets"))) folder = folder.Parent;
            var files = new System.IO.DirectoryInfo(System.IO.Path.Combine(folder!.FullName, "unity", "Assets", "Match", "Resources", "Sounds")).GetFiles("*.ogg");
            var takes = new Dictionary<Sfx, int>();
            foreach (var f in files)
            {
                Assert.True(Takes.TryName(System.IO.Path.GetFileNameWithoutExtension(f.Name), out var s), f.Name);
                Assert.True(System.IO.File.Exists(f.FullName + ".meta"), $"{f.Name} has no .meta");
                takes[s] = takes.GetValueOrDefault(s) + 1;
            }
            foreach (var s in new[] { Sfx.Pad, Sfx.Glove, Sfx.Block, Sfx.Net, Sfx.Clash, Sfx.Lift, Sfx.Boards, Sfx.Glass, Sfx.Post, Sfx.Crossbar, Sfx.Hit, Sfx.Crash, Sfx.Bump, Sfx.Ooh, Sfx.Cheer })
                Assert.True(takes.GetValueOrDefault(s) >= 3, $"{s} has {takes.GetValueOrDefault(s)} takes");
            Assert.True(takes[Sfx.Murmur] >= 4);
            Assert.True(files.Sum(f => f.Length) < 6_000_000, $"{files.Sum(f => f.Length)} bytes of sound");
        }

        [Fact]
        public void AJumpInAReplayIsSilent()
        {
            var m = new Sim.Match(Fixtures.Setup("game-243"));
            var ai = new TeamAI(m);
            var cues = new Cues();
            var heard = new List<Cue>();
            for (var t = 0; t < 4000; t++)
            {
                var i = new TickInput();
                ai.Produce(m, i);
                m.Step(i);
                if (t % 500 == 0) cues.Read(m, heard); // it only looks in now and then
                Assert.Empty(heard);
            }
        }

        [Fact]
        public void TheTapeKeepsTheLastSecondsAndReadsBetweenFrames()
        {
            var tape = new FrameTape(100);
            Assert.False(tape.Read(0, out _, out _, out _));
            var f = new MatchFrame();
            for (var t = 10; t < 260; t++)
            {
                f.Tick = t;
                f.HomeScore = t * 2;
                tape.Add(f);
            }
            Assert.Equal((160, 259, 100), (tape.First, tape.Last, tape.Count));
            Assert.True(tape.Read(200.25, out var a, out var b, out var k));
            Assert.Equal((200, 201, 400, 0.25), (a.Tick, b.Tick, a.HomeScore, k));
            Assert.True(tape.Read(259, out a, out b, out k));
            Assert.Equal((258, 259, 1.0), (a.Tick, b.Tick, k));
            Assert.False(tape.Read(159, out _, out _, out _));
            Assert.False(tape.Read(260, out _, out _, out _));
            f.Tick = 900; // the game jumped
            tape.Add(f);
            Assert.Equal((900, 1), (tape.First, tape.Count));
        }
    }
}
