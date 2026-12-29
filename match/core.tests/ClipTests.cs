using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using HockeyGM.Match.AI;
using HockeyGM.Match.Career;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Sim;
using HockeyGM.Match.View;
using Xunit;
using Xunit.Abstractions;

namespace HockeyGM.Match.Tests
{
    /// <summary>Clips cut from a career's own games, and the files they're kept in (stage 5 of docs/pro-career-plan.md).</summary>
    public class ClipTests
    {
        private readonly ITestOutputHelper _out;

        public ClipTests(ITestOutputHelper o) => _out = o;

        private static (Sim.Match M, Watcher W, List<Clip> Clips) Night(uint seed, double before = 0)
        {
            var setup = Fixtures.Setup(Fixtures.Regular);
            setup.Seed = seed;
            setup.Rules.PeriodSeconds = 600;
            var him = setup.Home.Lines.Forwards[0][1];
            var m = new Sim.Match(setup);
            var (ai, input, w, tape, frame) = (new TeamAI(m), new TickInput(), new Watcher(m, him), new FrameTape(600), new MatchFrame());
            var reel = new Reel(m, w, him, tape);
            while (!m.IsOver)
            {
                input.Clear();
                ai.Produce(m, input);
                m.Step(input);
                w.Look(m);
                frame.Capture(m);
                tape.Add(frame);
                reel.Look(m);
            }
            return (m, w, reel.Finish(m, before));
        }

        [Fact]
        public void HisGoalsAreCutAndNamed()
        {
            var (goals, cut, titles) = (0, 0, new List<string>());
            for (uint k = 1; k <= 5 || goals < 2 && k <= 20; k++) // (until he has scored: some weeks he doesn't)
            {
                var (m, w, clips) = Night(k);
                foreach (var c in clips)
                {
                    titles.Add(c.Info.Title);
                    Assert.InRange(c.Frames.Count, 60, Reel.Before + Reel.After);
                    Assert.NotEqual("", c.Info.Title);
                    Assert.True(c.Frames.Zip(c.Frames.Skip(1), (a, b) => b.Tick - a.Tick).All(d => d == 1), "a clip with a hole in it");
                    if (c.Info.Kind == "goal") Assert.Contains(c.Frames, f => f.Tick == c.Info.At || f.Scorer == m.IndexOf(c.Info.Who));
                }
                var his = m.GoalEvents.Count(g => g.Scorer == clips.FirstOrDefault()?.Info.Who);
                goals += his;
                cut += clips.Count(c => c.Info.Kind == "goal");
                if (his > 0) Assert.Single(clips, c => c.Info.Title == "Your first goal");
                Assert.True(clips.Count(c => Reel.IsTheCoachs(c.Info.Kind)) <= Reel.MostOfTheCoachs && clips.Count <= Reel.Most + Reel.MostOfTheCoachs);
            }
            _out.WriteLine(string.Join("\n", titles));
            Assert.True(goals > 0 && cut >= goals - 1, $"{cut} of {goals}");
        }

        [Fact]
        public void TheShelfKeepsTheBestAndTheCoachsOnce()
        {
            var dir = Path.Combine(Path.GetTempPath(), "hgm-reel-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                var clip = Night(1).Clips[0];
                var shelf = new ReelShelf(dir);
                Clip Of(string kind, double worth, int day, int at) => new() { Setup = clip.Setup, Frames = clip.Frames.Take(60).ToList(), Info = new ClipInfo { Kind = kind, Worth = worth, Season = 2026, Day = day, At = at, Title = $"{day}" } };
                shelf.Keep(new[] { Of("goal", 20, 1, 5), Of("giveaway", 0, 1, 9) });
                Assert.Equal(2, shelf.List().Count);
                for (var d = 2; d <= ReelShelf.Most + 6; d++) shelf.Keep(new[] { Of("goal", 3, d, 5) });
                var left = shelf.List();
                Assert.Equal(ReelShelf.Most, left.Count);
                Assert.DoesNotContain(left, x => x.Info.Kind == "giveaway");
                Assert.Equal((ReelShelf.Most + 6, 1), (left[0].Info.Day, left[^1].Info.Day)); // the newest first, and his first goal still there
                File.WriteAllText(Path.Combine(dir, "bad.clip"), "nonsense");
                Assert.Equal(ReelShelf.Most, shelf.List().Count);
                Assert.Equal(60, ReelShelf.Open(left[0].File).Frames.Count);
            }
            finally
            {
                Directory.Delete(dir, true);
            }
        }

        [Fact]
        public void AClipComesBackAsItWas()
        {
            var clip = Night(1).Clips.Concat(Night(2).Clips).OrderByDescending(c => c.Info.Worth).First();
            (clip.Info.Season, clip.Info.Day) = (2027, 41);
            var file = new MemoryStream();
            var t = Stopwatch.StartNew();
            clip.Write(file);
            var wrote = t.ElapsedMilliseconds;
            file.Position = 0;
            Assert.Equal((2027, 41, clip.Info.Title, clip.Info.Worth), Clip.ReadInfo(file) is var i ? (i.Season, i.Day, i.Title, i.Worth) : default);
            file.Position = 0;
            t.Restart();
            var back = Clip.Read(file);
            _out.WriteLine($"{clip.Info.Title}: {clip.Frames.Count} frames, {file.Length / 1024} KB, written in {wrote} ms, read in {t.ElapsedMilliseconds}");
            Assert.True(file.Length < 250 * 1024);
            Assert.Equal(clip.Frames.Count, back.Frames.Count);
            Assert.Equal(clip.Setup.Home.Players.Select(p => p.Id), back.Setup.Home.Players.Select(p => p.Id));
            for (var k = 0; k < clip.Frames.Count; k += 7)
            {
                var (a, b) = (clip.Frames[k], back.Frames[k]);
                Assert.Equal((a.Tick, a.Phase, a.Carrier, a.Scorer, a.HomeScore, a.HomeTaker), (b.Tick, b.Phase, b.Carrier, b.Scorer, b.HomeScore, b.HomeTaker));
                Assert.True(Math.Abs(a.Puck.X - b.Puck.X) < 1e-4 && Math.Abs(a.Puck.Z - b.Puck.Z) < 1e-4);
                for (var p = 0; p < a.Players.Length; p++)
                {
                    var (x, y) = (a.Players[p], b.Players[p]);
                    Assert.Equal(x.OnIce, y.OnIce);
                    if (!x.OnIce) continue;
                    Assert.True(Vec2.Distance(x.Position, y.Position) < 2e-4 && Vec2.Distance(x.Blade, y.Blade) < 2e-4 && Math.Abs(x.Facing - y.Facing) < 1e-4);
                    Assert.Equal((x.Action, x.ActionPhase, x.ActionTicks, x.Hustle, x.DownTicks), (y.Action, y.ActionPhase, y.ActionTicks, y.Hustle, y.DownTicks));
                    Assert.Equal((x.Keeper.Stance, x.Keeper.Hold, x.Keeper.Guess, x.Knock.Kind), (y.Keeper.Stance, y.Keeper.Hold, y.Keeper.Guess, y.Knock.Kind));
                    Assert.True(Math.Abs(x.HandOff - y.HandOff) < 1e-4);
                }
            }
        }
    }
}
