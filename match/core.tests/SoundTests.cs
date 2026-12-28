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
            Assert.InRange(count[Sfx.Pad] + count[Sfx.Glove], 30, 90);
            Assert.InRange(count[Sfx.Boards] + count[Sfx.Glass], 100, 2500);
            Assert.True(count[Sfx.Pass] > 200 && count[Sfx.Receive] > 150, "passes and catches");
            Assert.True(count[Sfx.WristShot] + count[Sfx.SlapShot] > 60, "shots");
            Assert.InRange(count[Sfx.Buzzer], 3, 5);
            Assert.True(busiest <= 14, $"{busiest} sounds in one tick");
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
