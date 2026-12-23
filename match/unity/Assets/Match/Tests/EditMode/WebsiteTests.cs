using System;
using System.Linq;
using System.Reflection;
using HockeyGM.Match.Sound;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace HockeyGM.Game.Tests
{
    /// <summary>
    /// Stage 15: what the match does differently inside the website. The page around it is packages/web/public/ice, and
    /// its side of the league is packages/server/test/phase49.test.ts.
    /// </summary>
    public sealed class WebsiteTests
    {
        [TearDown]
        public void TearDown()
        {
            Work.Finish();
            Work.InLine = false;
        }

        [Test]
        public void ThePageSaysWhichLeagueItCameFrom()
        {
            var s = Site.Read("https://hockey.example.com/ice/index.html?x=1&league=lg_abc%2D1#top");
            Assert.That((s.Origin, s.LeagueId, s.Menu), Is.EqualTo(("https://hockey.example.com", "lg_abc-1", false)));
            Assert.That(Site.Read("https://hockey.example.com/ice/index.html?league=lg_1&menu=1").Menu);
            Assert.That(Site.Read("http://localhost:3987/ice/index.html").LeagueId, Is.Empty);
            Assert.That(Site.Read("http://localhost:3987/ice/index.html?league=" + new string('x', 65)).LeagueId, Is.Empty);
            Assert.That(Site.Read(""), Is.Null);
            Assert.That(Site.Read("file:///c:/ice/index.html?league=lg_1"), Is.Null);
            Assert.That(Site.Here, Is.Null, "nothing here is a browser");
        }

        [Test]
        public void WithoutThreadsJobsAreDoneOneAFrameAndPatientOnesLast()
        {
            Work.InLine = true;
            var order = "";
            var patient = Work.Run(() => order += "c", patient: true);
            var (first, bad) = (Work.Run(() => order += "a"), Work.Run<string>(() => throw new InvalidOperationException("no paint")));
            Assert.That(first.IsCompleted, Is.False);
            Work.Tick();
            Assert.That((first.IsCompleted, bad.IsCompleted, order), Is.EqualTo((true, false, "a")));
            Work.Tick();
            Assert.That(bad.IsFaulted);
            Assert.That(bad.Exception!.GetBaseException().Message, Is.EqualTo("no paint"));
            Assert.That(patient.IsCompleted, Is.False);
            Work.Finish();
            Assert.That((patient.Result, Work.Waiting), Is.EqualTo(("ac", 0)));
            Work.Tick(); // (nothing left is fine)
        }

        [Test]
        public void TheGameRunsWithoutThreads()
        {
            Work.InLine = true;
            var root = new GameObject("Website test");
            try
            {
                var booth = SoundBooth.Build(root.transform);
                Assert.That(Work.Waiting, Is.InRange(1, SoundBank.All.Length)); // (the recorded ones needn't be made)
                booth.CollectAll();
                Assert.That(Work.Waiting, Is.Zero);

                var app = root.AddComponent<MatchApp>();
                typeof(MatchApp).GetMethod("Awake", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(app, null);
                app.StartLive(practice: false);
                Assert.That(Work.Waiting, Is.GreaterThan(0), "jerseys to paint");
                for (var i = 0; i < 400 && Work.Waiting > 0; i++) Work.Tick();
                Assert.That(Work.Waiting, Is.Zero);
                app.Hurry(600);
                LogAssert.NoUnexpectedReceived();
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void TheInterfaceFitsWhicheverWayTheWindowIsShort()
        {
            Assert.That((GameUi.Fit(1920, 1080), GameUi.Fit(3440, 1440), GameUi.Fit(1018, 1078), GameUi.Fit(1440, 900)), Is.EqualTo((1f, 1f, 0f, 0f)));
        }

        [Test]
        public void EveryTeamComesWithTheGame()
        {
            Assert.That(Fixtures.All().Select(f => f.Name), Is.EqualTo(new[] { "game-101001", "game-243", "game-244" }));
            Assert.That(Teams.Load().All.Count, Is.GreaterThanOrEqualTo(4));
        }
    }
}
