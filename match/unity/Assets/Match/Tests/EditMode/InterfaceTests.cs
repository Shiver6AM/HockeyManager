using System.IO;
using System.Linq;
using System.Reflection;
using HockeyGM.Match;
using HockeyGM.Match.AI;
using HockeyGM.Match.Contract;
using HockeyGM.Match.Sim;
using HockeyGM.Match.View;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using CoreMatch = HockeyGM.Match.Sim.Match;

namespace HockeyGM.Game.Tests
{
    /// <summary>Stage 9.5: the menus and the heads-up display, without a screen. The build's self-check clicks through the real thing.</summary>
    public sealed class InterfaceTests
    {
        private GameObject _root;
        private MatchApp _app;
        private GameUi _ui;
        private string _dir;

        [SetUp]
        public void SetUp()
        {
            Prefs.ReadOnly = true;
            _root = new GameObject("Interface test");
            _app = _root.AddComponent<MatchApp>();
            typeof(MatchApp).GetMethod("Awake", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(_app, null);
            _dir = Path.Combine(Path.GetTempPath(), "hgm-interface-" + System.Guid.NewGuid().ToString("N"));
            _app.RecordTo = _dir;
            _ui = _root.AddComponent<GameUi>();
            _ui.Build(_app, new VisualElement());
        }

        [TearDown]
        public void TearDown()
        {
            _app.Stop();
            Object.DestroyImmediate(_root);
            Prefs.ReadOnly = false;
            if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
        }

        private string Words(string cls) => string.Join("\n", _ui.Root.Query<Label>(className: cls).ToList().Select(l => l.text));

        [Test]
        public void EveryPairOfTeamsMakesAGame()
        {
            var teams = Teams.Load();
            Assert.That(teams.All.Count, Is.EqualTo(6));
            Assert.That(teams.All.Select(t => t.Abbr).Distinct().Count(), Is.EqualTo(6));
            for (var h = 0; h < 6; h++)
                for (var a = 0; a < 6; a++)
                {
                    if (a == h) continue;
                    var s = teams.Exhibition(h, a);
                    Assert.That((s.Home.Abbr, s.Away.Abbr), Is.EqualTo((teams.All[h].Abbr, teams.All[a].Abbr)));
                    Assert.That(s.Rules.Shootout, "exhibitions use regular-season rules");
                    var m = new CoreMatch(s);
                    var ai = new TeamAI(m);
                    for (var t = 0; t < 120; t++)
                    {
                        var input = new TickInput();
                        ai.Produce(m, input);
                        m.Step(input);
                    }
                }
        }

        [Test]
        public void TheScoreBugAndBannersFollowTheGame()
        {
            _app.PeriodMinutes = 3;
            _app.StartLive(practice: false);
            var m = _app.Match;
            var (goals, penalties, whistles) = (0, 0, 0);
            var ai = new TeamAI(m);
            var frame = _app.Frame;
            while (!m.IsOver)
            {
                var (g, p) = (m.GoalEvents.Count, m.PenaltyEvents.Count);
                var input = new TickInput();
                ai.Produce(m, input);
                m.Step(input);
                frame.Capture(m);
                _ui.Hud.Update(_app, 1 / 60f);
                if (m.GoalEvents.Count > g)
                {
                    goals++;
                    var last = m.GoalEvents[m.GoalEvents.Count - 1];
                    StringAssert.Contains("GOAL", _ui.Hud.Banner);
                    StringAssert.Contains(HudView.Name(m, last.Scorer), _ui.Hud.Banner);
                }
                else if (m.PenaltyEvents.Count == p + 1)
                {
                    penalties++;
                    StringAssert.Contains(HudView.Name(m, m.PenaltyEvents[p].PlayerId), _ui.Hud.Banner);
                }
                else if (_ui.Hud.Toast != "") whistles++;
                if (m.Phase == MatchPhase.Play && m.SkatersFor(Side.Home) != m.SkatersFor(Side.Away)) Assert.That(_ui.Hud.Strength, Is.Not.Empty);
            }
            Assert.That(whistles, Is.GreaterThan(0));
            Assert.That(goals, Is.EqualTo(m.GoalEvents.Count));
            Assert.That(Words("bug-score"), Is.EqualTo($"{m.Away.Score}\n{m.Home.Score}"));
            StringAssert.Contains("FINAL", _ui.Hud.Clock);
            for (var t = 0; t < 10 && _ui.Screens.Open != Screens.Page.Final; t++) _ui.Tick(1);
            Assert.That(_ui.Screens.Open, Is.EqualTo(Screens.Page.Final), "the final box score opens by itself");
            Assert.That(_ui.Root.Query<VisualElement>(className: "star").ToList().Count, Is.EqualTo(3));
            Assert.That(_ui.Root.Query<VisualElement>(className: "play").ToList().Count, Is.EqualTo(m.GoalEvents.Count + m.PenaltyEvents.Count));
        }

        [Test]
        public void ADesignIsMadeKeptAndWorn()
        {
            Designs.Folder = Path.Combine(_dir, "designs");
            try
            {
                var teams = Teams.Load();
                var i = teams.IndexOf("REG");
                var before = teams.All[i].Colors.ToList();
                var studio = new Studio(new VisualElement(), teams, "REG", null, () => { });
                foreach (Studio.Tab tab in System.Enum.GetValues(typeof(Studio.Tab)))
                {
                    studio.Show(tab);
                    if (tab <= Studio.Tab.Alternate) continue;
                    foreach (Studio.Part part in System.Enum.GetValues(typeof(Studio.Part))) studio.Show(part);
                }
                studio.Design.Palette[0] = "#123456";
                studio.Show(Studio.Tab.Home);
                typeof(Studio).GetMethod("Changed", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(studio, new object[] { "" });
                studio.Close();
                Assert.That(Designs.Saved("REG")?.Palette[0], Is.EqualTo("#123456"));
                Assert.That(teams.All[i].Colors[0], Is.EqualTo("#123456"));
                var s = teams.Exhibition(i, (i + 1) % 6);
                Assert.That(s.Home.Design?.Palette[0], Is.EqualTo("#123456"));
                Assert.That(teams.Original(i).Palette[0], Is.EqualTo(before[0].ToLowerInvariant()), "starting over goes back to the team's own");

                // Text that isn't a design never gets in.
                foreach (var bad in new[] { "", "{}", "{\"version\":1}", "[1,2]", "hello" }) Assert.That(Designs.Read(bad, out var why), Is.Null, why);
                Designs.Save("REG", null);
                teams.Dress(i);
                Assert.That(teams.All[i].Colors, Is.EqualTo(before));
            }
            finally
            {
                Designs.Folder = null;
            }
        }

        [Test]
        public void APictureIsBroughtInToTheMaskAndKept()
        {
            Designs.Folder = Path.Combine(_dir, "designs with pictures");
            try
            {
                Directory.CreateDirectory(_dir);
                string At(string name) => Path.Combine(_dir, name);
                var half = new HockeyGM.Match.Design.Raster(400, 200); // the left half solid orange, a see-through margin round it
                for (var y = 50; y < 150; y++)
                    for (var x = 100; x < 300; x++)
                        (half.Pixels[(y * 400 + x) * 4], half.Pixels[(y * 400 + x) * 4 + 1], half.Pixels[(y * 400 + x) * 4 + 3]) = (255, 128, 255);
                File.WriteAllBytes(At("a very long name for a picture.png"), Pictures.Encode(half));
                var studio = new Studio(new VisualElement(), Teams.Load(), "REG", null, () => { });
                studio.Show(Studio.Tab.Home);
                studio.Show(Studio.Part.MaskArt);
                studio.Import(At("a very long name for a picture.png"));
                studio.Close();
                var layer = Designs.Saved("REG")!.Home.Goalie.Mask.Layers.Single();
                Assert.That(layer.W / layer.H, Is.EqualTo(2).Within(0.01), "its own shape, without the margin");
                Assert.That(layer.Text, Is.EqualTo("a very long name"));
                var id = layer.Shape.Substring(6);
                Assert.That(File.Exists(Path.Combine(Designs.Folder, "pictures", id + ".png")));
                // Read back from its file, not from memory.
                ((System.Collections.IDictionary)typeof(Pictures).GetField("Known", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)).Clear();
                var p = Pictures.Get(id);
                Assert.That((p.W, p.H), Is.EqualTo((200, 100)));
                var (r, g, b, a) = p.At(50, 50, 0.1);
                Assert.That((r, a), Is.EqualTo((1.0, 1.0)));
                Assert.That(g, Is.EqualTo(0.5).Within(0.01));
                Assert.That(b, Is.EqualTo(0));

                void Refused(string name, byte[] file, string why)
                {
                    File.WriteAllBytes(At(name), file);
                    StringAssert.Contains(why, Assert.Throws<System.FormatException>(() => Pictures.Import(At(name))).Message);
                }
                var png = Pictures.Encode(half);
                Refused("photo.jpg", new byte[100], "isn't a PNG or SVG");
                Refused("words.svg", new byte[100], "isn't an SVG");
                Refused("cut.png", png.Take(20).ToArray(), "isn't a PNG");
                Refused("empty.png", Pictures.Encode(new HockeyGM.Match.Design.Raster(8, 8)), "nothing to see");
                Refused("heavy.png", new byte[Pictures.PngMegabytes * 1024 * 1024 + 1], "over 10 MB");
                png[16] = 1; // says it's sixteen million pixels wide
                Refused("wide.png", png, "the most is 4096");
                StringAssert.Contains("can't be opened", Assert.Throws<System.FormatException>(() => Pictures.Import(At("nothing.png"))).Message);
            }
            finally
            {
                Designs.Folder = null;
            }
        }

        [Test]
        public void EscPausesAndEveryScreenLeadsBack()
        {
            _ui.Screens.Go(Screens.Page.Main);
            foreach (var page in new[] { Screens.Page.Matchup, Screens.Page.League, Screens.Page.Design, Screens.Page.Replays, Screens.Page.Settings, Screens.Page.Controls })
            {
                _ui.Screens.Go(page);
                Assert.That(_ui.Root.Q<Label>(className: page == Screens.Page.Design ? "studio-name" : "title"), Is.Not.Null, page.ToString());
                _ui.Screens.Escape();
                Assert.That(_ui.Screens.Open, Is.EqualTo(Screens.Page.Main), page.ToString());
            }
            _ui.Screens.Play(practice: false);
            Assert.That(_app.Current, Is.EqualTo(MatchApp.Mode.Live));
            Assert.That(_app.Paused, Is.False);
            _ui.Screens.Escape();
            Assert.That((_ui.Screens.Open, _app.Paused), Is.EqualTo((Screens.Page.Pause, true)));
            _ui.Screens.Go(Screens.Page.Box);
            Assert.That(_ui.Root.Query<VisualElement>(className: "compare-row").ToList().Count, Is.EqualTo(7));
            _ui.Screens.Escape();
            Assert.That(_ui.Screens.Open, Is.EqualTo(Screens.Page.Pause));
            _ui.Screens.Escape();
            Assert.That((_ui.Screens.Open, _app.Paused), Is.EqualTo((Screens.Page.None, false)));
        }

        [Test]
        public void YouCanPlayTheAwaySideAndPeriodsWaitForYou()
        {
            _app.You = Side.Away;
            _app.PeriodMinutes = 3;
            _app.StartLive(practice: false);
            var m = _app.Match;
            Assert.That(m.Setup.ControlledSide, Is.EqualTo("away"));
            while (_app.Controlled < 0) _app.Hurry(1);
            Assert.That(m.Players[_app.Controlled].Side, Is.EqualTo(Side.Away));
            _app.Hurry(200000);
            Assert.That(_app.PeriodOver && m.Period == 2, "it stops at the end of the first");
            _ui.Tick(0.1f);
            Assert.That(_ui.Screens.Open, Is.EqualTo(Screens.Page.Intermission));
            StringAssert.Contains("END OF THE 1ST", Words("title"));
            var tick = m.Tick;
            _app.Hurry(60);
            Assert.That(m.Tick, Is.EqualTo(tick));
            _ui.Screens.Escape();
            _app.Hurry(60);
            Assert.That(m.Tick, Is.GreaterThan(tick), "and goes on when you say");
        }
    }
}
