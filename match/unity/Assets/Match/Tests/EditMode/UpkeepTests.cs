using System;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace HockeyGM.Game.Tests
{
    /// <summary>Stage S10: crash reports that stay on the player's computer, and the line about a newer version.</summary>
    public sealed class UpkeepTests
    {
        private string _dir;

        [SetUp]
        public void SetUp()
        {
            Prefs.ReadOnly = true;
            _dir = Path.Combine(Path.GetTempPath(), "hgm-crashes-" + Guid.NewGuid().ToString("N"));
        }

        [TearDown]
        public void TearDown()
        {
            UpdateCheck.Newer = null;
            Prefs.ReadOnly = false;
            if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
        }

        [Test]
        public void AnErrorIsWrittenDownOnce()
        {
            var log = new CrashLog(_dir, "Game: 0.30.0\n") { Where = "Settings" };
            for (var i = 0; i < 60; i++) Assert.That(log.Hear($"line <{i}>", "", "Log", false), Is.Null);
            var file = log.Hear("Player 12 is missing", "Lineup.Read ()\nMain ()", "Exception", true);
            var text = File.ReadAllText(file);
            foreach (var part in new[] { "Game: 0.30.0", "On screen: Settings", "Exception: Player 12 is missing", "Lineup.Read ()", "line <59>", "line <10>" }) Assert.That(text, Does.Contain(part));
            Assert.That(text, Does.Not.Contain("line <9>"), "only the last fifty");
            Assert.That(log.Hear("Player 13 is missing", "Lineup.Read ()\nMain ()", "Exception", true), Is.Null, "the same error");
            for (var i = 0; i < 30; i++) log.Hear("Another: " + new string('x', i), "", "Error", true);
            Assert.That(Directory.GetFiles(_dir).Length, Is.EqualTo(CrashLog.MostARun));
        }

        [Test]
        public void OnlyTheNewestReportsAreKept()
        {
            Directory.CreateDirectory(_dir);
            for (var i = 10; i < 40; i++) File.WriteAllText(Path.Combine(_dir, $"crash-202001{i}-000000-01.txt"), "");
            File.WriteAllText(Path.Combine(_dir, "mine.txt"), "");
            var file = new CrashLog(_dir, "").Hear("Bad", "", "Error", true);
            Assert.That(Directory.GetFiles(_dir, "crash-*").Length, Is.EqualTo(CrashLog.Kept));
            Assert.That(File.Exists(file) && File.Exists(Path.Combine(_dir, "mine.txt")));
        }

        [TestCase("Authorization: Bearer abc.def", "abc")]
        [TestCase("{\"token\":\"short1\"}", "short1")]
        [TestCase("signed in with K7QM-2XRP", "K7QM")]
        [TestCase("{\"code\":\"k7qm2xrp\"}", "k7qm")]
        [TestCase("no mail for sam.lee+x@example.co.uk today", "example")]
        [TestCase("GET https://site.example/api?input=hello failed", "hello")]
        [TestCase("got Zk3vQ9-x_Lm2Rt8Yw1Bn4Hc6Jd5Fg7Ks0Pq failed", "Zk3v")]
        [TestCase("C:\\Users\\Sam Lee\\AppData\\x.json", "Sam")]
        public void SecretsAreLeftOut(string line, string secret) => Assert.That(CrashLog.Clean(line), Does.Contain("(").And.Not.Contain(secret));

        [Test]
        public void WhatHelpsStays()
        {
            const string text = "HockeyGM.Game.Screens.Draw (HockeyGM.Game.Screens+Page page, System.String at) (at Assets/Match/Runtime/Ui/Screens.cs:348)\nError code: 404 from https://site.example/trpc/play.mine";
            Assert.That(CrashLog.Clean(text), Is.EqualTo(text));
        }

        [TestCase("v0.31.0", "0.30.0", true)]
        [TestCase("0.10.0", "0.9.1", true)]
        [TestCase("v0.30.0", "0.30.0", false)]
        [TestCase("v0.30", "0.30.0", false)]
        [TestCase("v0.29.9", "0.30.0", false)]
        public void AVersionIsNewerByItsNumbers(string tag, string mine, bool newer) =>
            Assert.That(Release.Of(tag, Release.Home + "releases/tag/x").NewerThan(mine), Is.EqualTo(newer));

        [Test]
        public void OnlyTheGamesOwnPageIsOpened()
        {
            const string page = Release.Home + "releases/tag/v0.31.0";
            Assert.That(Release.Read($"{{\"tag_name\":\"v0.31.0\",\"html_url\":\"{page}\",\"draft\":false}}").Page, Is.EqualTo(page));
            Assert.That(Release.Of("v0.31.0", page).File("a.b"), Is.EqualTo(Release.Home + "releases/download/v0.31.0/a.b"));
            var whole = Release.Read($"{{\"tag_name\":\"v0.31.0\",\"html_url\":\"{page}\",\"body\":\"New\\r\\nthings\",\"prerelease\":true,\"assets\":[{{\"name\":\"HockeyGM.files\"}},{{\"name\":\"HockeyGM.pack\"}}]}}", true);
            Assert.That((whole.Version, whole.Notes, whole.Whole), Is.EqualTo(("0.31.0", "New\nthings", true)));
            Assert.That(Release.Read($"{{\"tag_name\":\"v0.31.0\",\"html_url\":\"{page}\",\"assets\":[{{\"name\":\"HockeyGM.files\"}}]}}").Whole, Is.False);
            foreach (var bad in new[] { "https://evil.example/", "http://github.com/Shiver6AM/HockeyManager/", "https://github.com/Shiver6AM/HockeyManager/../../evil/", "file:///c:/x.exe", "" })
                Assert.That(Release.Of("v0.31.0", bad), Is.Null, bad);
            foreach (var bad in new[] { "", "[]", "not json", "{}", "{\"tag_name\":5,\"html_url\":{}}", $"{{\"tag_name\":\"nightly\",\"html_url\":\"{page}\"}}", $"{{\"tag_name\":\"v9.0.0\",\"html_url\":\"{page}\",\"prerelease\":true}}" })
                Assert.That(Release.Read(bad), Is.Null, bad);
        }

        [Test]
        public void TheMainMenuSaysThereIsANewerVersion()
        {
            var root = new GameObject("Upkeep test");
            var app = root.AddComponent<MatchApp>();
            try
            {
                typeof(MatchApp).GetMethod("Awake", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(app, null);
                var ui = root.AddComponent<GameUi>();
                ui.Build(app, new VisualElement());
                ui.Screens.Go(Screens.Page.Main);
                Assert.That(ui.Root.Q<Button>(className: "menu-update"), Is.Null);
                UpdateCheck.Newer = Release.Of("v99.0.0", Release.Home + "releases/tag/v99.0.0");
                ui.Screens.Update(0.1f);
                ui.Screens.Update(0.1f);
                var expected = Prefs.Updates ? 1 : 0; // (whoever runs this may have turned it off)
                Assert.That(ui.Root.Query<Button>(className: "menu-update").ToList().Count, Is.EqualTo(expected));
                UpdateCheck.Newer = Release.Read($"{{\"tag_name\":\"v99.0.0\",\"html_url\":\"{Release.Home}releases/tag/v99.0.0\",\"body\":\"Fights\",\"assets\":[{{\"name\":\"HockeyGM.files\"}},{{\"name\":\"HockeyGM.pack\"}}]}}");
                if (Prefs.Updates)
                {
                    ui.Screens.Go(Screens.Page.Update);
                    ui.Screens.Update(0.1f);
                    Assert.That(ui.Root.Query<Label>().ToList().Select(l => l.text), Does.Contain("VERSION 99.0.0").And.Contain("Fights"));
                    Assert.That(ui.Root.Q<Button>("Cancel"), Is.Not.Null);
                }
                ui.Screens.Go(Screens.Page.Settings);
                Assert.That(ui.Root.Query<Label>(className: "setting-label").ToList().Select(l => l.text), Does.Contain("Look for new versions").And.Contain("Crash reports"));
                Assert.That(ui.Root.Q<Button>("Open the folder"), Is.Not.Null);
            }
            finally
            {
                app.Stop();
                Object.DestroyImmediate(root);
            }
        }
    }
}
