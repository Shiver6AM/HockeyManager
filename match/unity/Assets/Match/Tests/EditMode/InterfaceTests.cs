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
            Device.Use(pad: false);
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
                    StringAssert.Contains("goal", _ui.Hud.Banner);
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
            StringAssert.Contains("Final", _ui.Hud.Clock);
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
        public void PicturesGoOnLogosAndJerseysToo()
        {
            Designs.Folder = Path.Combine(_dir, "designs with logos");
            try
            {
                Directory.CreateDirectory(_dir);
                var wide = new HockeyGM.Match.Design.Raster(400, 100);
                for (var i = 0; i < wide.Pixels.Length; i += 4) (wide.Pixels[i], wide.Pixels[i + 3]) = (255, 255);
                var file = Path.Combine(_dir, "wide.png");
                File.WriteAllBytes(file, Pictures.Encode(wide));
                var root = new VisualElement();
                var studio = new Studio(root, Teams.Load(), "REG", null, () => { });
                string Said() => string.Join("\n", root.Query<Label>().ToList().Select(l => l.text));
                void Bring(string where)
                {
                    Assert.That(root.Q<Button>("Picture"), Is.Not.Null, where);
                    studio.Import(file);
                    StringAssert.Contains($"wide is on the {where}.", Said());
                }
                studio.Show(Studio.Tab.Logo);
                Bring("logo");
                studio.Show(Studio.Tab.Alternate);
                Bring("second logo");
                studio.Show(Studio.Tab.Away);
                studio.Show(Studio.Part.Art);
                Bring("jersey's front");
                typeof(Clickable).GetMethod("Invoke", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(root.Q<Button>("Sleeves").clickable, new object[] { null });
                Bring("sleeves");
                studio.Close();
                var d = Designs.Saved("REG")!;
                bool IsIt(HockeyGM.Match.Contract.DesignLayer l) => HockeyGM.Match.Design.Picture.Names(l.Shape);
                var logo = d.Logo.Single(IsIt);
                Assert.That((logo.W, logo.H), Is.EqualTo((94.0, 23.5)), "as big as the sheet has room for, and its own shape");
                Assert.That(d.Alt!.Count(IsIt), Is.EqualTo(2), "a second logo starts as a copy of the first");
                Assert.That(d.Away.Jersey.Art!.Where(IsIt).Select(l => l.On ?? "front"), Is.EquivalentTo(new[] { "front", "sleeves" }));
            }
            finally
            {
                Designs.Folder = null;
            }
        }

        /// <summary>Every prompt is for the device in use, whatever is on screen when it changes hands.</summary>
        [Test]
        public void PromptsFollowTheDeviceInUse()
        {
            string Caps() => string.Join(" ", _ui.Root.Query<Label>(className: "cap").ToList().Select(l => l.text));
            _app.StartLive(practice: false);
            _ui.Tick(0.01f);
            StringAssert.Contains("Esc", Caps());
            Assert.That(Words("draw-letter"), Is.EqualTo("W\nA\nS\nD"));
            Device.Use(pad: true);
            _ui.Tick(0.01f);
            StringAssert.DoesNotContain("Esc", Caps());
            StringAssert.Contains("Menu", Caps());
            Assert.That(_ui.Root.Query(className: "stick-nub").ToList().Count, Is.EqualTo(4));
            Assert.That(_ui.Root.ClassListContains("with-pad"));

            _ui.Screens.Go(Screens.Page.Controls);
            _ui.Tick(0.01f);
            var row = _ui.Root.Query<VisualElement>(className: "row").ToList().First(r => r.Q<Label>().text == "Pass (hold: saucer)");
            Assert.That(row.Q<Label>(className: "cap").text, Is.EqualTo(Prefs.Scheme == PadScheme.SkillStick ? "RT" : "A"));
            StringAssert.Contains("B", string.Join(" ", _ui.Root.Q(className: "prompts").Query<Label>().ToList().Select(l => l.text)));
            Device.Use(pad: true, sony: true);
            _ui.Tick(0.01f);
            StringAssert.Contains("Circle", Caps());
            Device.Use(pad: false);
            _ui.Tick(0.01f);
            Assert.That(_ui.Root.Q(className: "prompts").childCount, Is.Zero);
        }

        [Test]
        public void AStepGoesToTheNextRowAndItsMainButton()
        {
            var page = new System.Collections.Generic.List<(string, Rect, bool)>
            {
                ("mine <", new Rect(100, 100, 60, 60), false), ("mine >", new Rect(300, 100, 60, 60), false), ("yours <", new Rect(600, 100, 60, 60), false),
                ("pro", new Rect(350, 300, 100, 44), false), ("5 min", new Rect(450, 360, 100, 44), false),
                ("back", new Rect(300, 460, 170, 58), false), ("play", new Rect(800, 460, 170, 58), true),
            };
            string Step(string from, float x, float y) => Screens.Next(page.First(b => b.Item1 == from).Item2, page.Where(b => b.Item1 != from).ToList(), new Vector2(x, y));
            Assert.That(Step("play", 0, -1), Is.EqualTo("5 min"));
            Assert.That(Step("5 min", 0, -1), Is.EqualTo("pro"));
            Assert.That(Step("pro", 0, -1), Is.EqualTo("mine >"));
            Assert.That(Step("mine >", 1, 0), Is.EqualTo("yours <"));
            Assert.That(Step("mine <", -1, 0), Is.Null);
            Assert.That(Step("mine <", 0, 1), Is.EqualTo("pro"));
            Assert.That(Step("5 min", 0, 1), Is.EqualTo("play"), "the main button, not the nearest");
            Assert.That(Step("play", -1, 0), Is.EqualTo("back"));
            Assert.That(Step("play", 0, 1), Is.EqualTo("yours <"), "round to the top");
            Assert.That(Step("mine <", 0, -1), Is.EqualTo("play"), "and back");
        }

        /// <summary>Only the choice that's on can be stepped onto, so up and down go from setting to setting.</summary>
        [Test]
        public void ASettingIsOneStep()
        {
            _ui.Screens.Go(Screens.Page.Settings);
            foreach (var group in _ui.Root.Query(className: "segments").ToList())
            {
                var stops = group.Query<Button>().ToList().Where(b => b.focusable).ToList();
                Assert.That(stops.Count, Is.EqualTo(1));
                Assert.That(stops[0].ClassListContains("on"));
            }
        }

        /// <summary>How much sticks, arms and legs do to each other is a slider, and the next game you start plays by it.</summary>
        [Test]
        public void ContactIsASliderThatTheNextGameTakes()
        {
            var was = _app.Contact;
            try
            {
                _app.Contact = 0.5f;
                _ui.Screens.Go(Screens.Page.Settings);
                var slider = _ui.Root.Query<Dial>().ToList().Single(d => d.name == "Stick, arm and leg contact");
                Assert.That(slider.Value, Is.EqualTo(50));
                _app.StartLive(practice: false);
                Assert.That(_app.Match.Contact, Is.EqualTo(0.5).Within(1e-6));
                _app.Contact = 9;
                Assert.That(_app.Contact, Is.EqualTo(2), "200% is the most");
                Assert.That(_app.Match.Contact, Is.EqualTo(0.5).Within(1e-6), "the game under way, and its recording, keep what they started with");
            }
            finally { _app.Contact = was; }
        }

        /// <summary>So are how hard hits land and the rest of the physics: in games you set up and your own leagues', never a friends' league's.</summary>
        [Test]
        public void PhysicsAreSlidersForYourOwnGames()
        {
            var hits = _app.Tunings.Single(t => t.Name == "Hitting power");
            try
            {
                _ui.Screens.Go(Screens.Page.Settings);
                foreach (var t in _app.Tunings) Assert.That(_ui.Root.Query<Dial>().ToList().Single(d => d.name == t.Name).Value, Is.EqualTo(100), t.Name);
                _app.Tune(hits, 1.6f);
                _app.StartLive(practice: false);
                Assert.That(_app.Match.Hitting, Is.EqualTo(1.6).Within(1e-6));
                Assert.That(_app.Match.Setup.Rules.Sliders.Skating, Is.Null, "what's normal is left out");
                foreach (var solo in new[] { true, false })
                {
                    _app.StartLeague(HockeyGM.Match.Contract.ContractJson.ReadSetup(Fixtures.Setup("game-243")), new LeagueGame { Solo = solo });
                    Assert.That(_app.Match.Hitting, Is.EqualTo(solo ? 1.6 : 1).Within(1e-6));
                }
                var league = HockeyGM.Match.Contract.ContractJson.ReadSetup(Fixtures.Setup("game-243"));
                (league.Rules.Sliders.Hitting, league.Rules.Sliders.Nets) = (0.5, 0);
                _app.StartLeague(league, new LeagueGame { Solo = true });
                Assert.That(_app.Match.Hitting, Is.EqualTo(0.8).Within(1e-6), "on top of the league's");
                Assert.That(_app.Match.NetsLoose, Is.EqualTo(0), "which stays where you've changed nothing");
                _app.Tune(hits, 9);
                Assert.That(_app.Tuned(hits), Is.EqualTo(2));
            }
            finally { _app.Tune(hits, 1); }
        }

        /// <summary>The first game starts with the few controls it takes, once: whichever way he goes on, he isn't asked again.</summary>
        [Test]
        public void TheFirstGameStartsWithTheControls([Values] bool pad)
        {
            void Press(string name) => typeof(Clickable).GetMethod("Invoke", BindingFlags.NonPublic | BindingFlags.Instance)!
                .Invoke(_ui.Root.Query<Button>().ToList().Single(b => b.name == name).clickable, new object[] { null });
            try
            {
                Device.Use(pad: pad);
                Prefs.Fresh = true;
                _ui.Screens.Go(Screens.Page.Matchup);
                Press("Drop the puck");
                Assert.That(_ui.Screens.Open, Is.EqualTo(Screens.Page.First));
                Assert.That(_app.Current, Is.Not.EqualTo(MatchApp.Mode.Live), "nothing has started");
                var rows = _ui.Root.Q(className: "first-game").Query(className: "row").ToList();
                Assert.That(rows.Count, Is.InRange(6, 8), string.Join(", ", rows.Select(r => r.Q<Label>().text)));
                Press("Play");
                Assert.That(_ui.Screens.Open, Is.EqualTo(Screens.Page.None));
                Assert.That(_app.Current, Is.EqualTo(MatchApp.Mode.Live));
                Assert.That(Prefs.ShownGame, "and that's the last of it");
            }
            finally
            {
                Prefs.Fresh = false;
                Device.Use(pad: false);
            }
        }

        /// <summary>A graphics card built into the processor starts on Low, a small one on Medium, any other on High.</summary>
        [TestCase("Intel(R) Iris(R) Xe Graphics", 8000, 0)]
        [TestCase("AMD Radeon(TM) Graphics", 4000, 0)]
        [TestCase("AMD Radeon 780M Graphics", 8000, 0)]
        [TestCase("NVIDIA GeForce GTX 1650", 3900, 1)]
        [TestCase("NVIDIA GeForce MX150", 2000, 0)]
        [TestCase("Intel(R) Arc(TM) A770 Graphics", 16000, 2)]
        [TestCase("AMD Radeon RX 6700 XT", 12000, 2)]
        [TestCase("NVIDIA GeForce RTX 4070", 12000, 2)]
        public void GraphicsStartAtWhatTheCardCanDo(string card, int memory, int level) => Assert.That(Quality.Guess(card, memory), Is.EqualTo(level));

        /// <summary>The camera's angle is set on a slider under the view it belongs to. Straight down has none.</summary>
        [Test]
        public void TheCameraAngleIsASliderForEachView()
        {
            Dial Slider() => _ui.Root.Query<Dial>().ToList().SingleOrDefault(d => d.name == "Camera angle");
            void Choose(string view)
            {
                var b = _ui.Root.Query<Button>().ToList().First(x => x.text == view);
                typeof(Clickable).GetMethod("Invoke", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(b.clickable, new object[] { null });
            }
            var (view, tilt) = (_app.View, 0f);
            _app.View = GameView.Overhead;
            tilt = _app.Tilt;
            _ui.Screens.Go(Screens.Page.Settings);
            Assert.That(Slider().Value, Is.EqualTo(Mathf.Round(tilt)));
            _app.Tilt = 54;
            Choose("Broadcast");
            Assert.That(_app.View, Is.EqualTo(GameView.Broadcast));
            Assert.That(Slider().Value, Is.EqualTo(Mathf.Round(_app.Tilt)));
            Assert.That(_app.Tilt, Is.LessThan(54));
            Choose("Top-down");
            Assert.That(Slider(), Is.Null);
            Choose("Overhead");
            Assert.That(Slider().Value, Is.EqualTo(54), "it kept its own");
            _app.Tilt = tilt;
            _app.View = view;
        }

        /// <summary>Your draw: the panel names what each key does in this view, the ring closes as the puck falls, and you're told why you won or lost.</summary>
        [Test]
        public void YourFaceoffIsTimedAndExplained()
        {
            _app.StartLive(practice: false);
            var m = _app.Match;
            var view = _root.GetComponentInChildren<MatchView>() ?? Object.FindAnyObjectByType<MatchView>();
            PadState Pad() => new PadState { Move = m.DrawStick(Side.Home, DrawMove.TieUp), Shoot = m.Draw.Ticks + 1 == m.Draw.LandTick + 6 };
            float wide = 0, small = 99;
            var seen = new System.Collections.Generic.HashSet<string>();
            _app.StepLive(m, new PadState());
            _ui.Hud.Update(_app, 1 / 60f);
            Assert.That(_ui.Hud.DrawTitle, Is.EqualTo("Pick your draw"));
            CollectionAssert.AreEquivalent(new[] { "Pull back", "Tie up", "Sweep", "Sweep" }, Words("draw-name").Split('\n'));
            // From above, you attack up the screen: W goes at him and S pulls it back.
            Assert.That(Words("draw-name").Split('\n')[0], Is.EqualTo("Tie up"));
            Assert.That(Words("draw-name").Split('\n')[2], Is.EqualTo("Pull back"));
            while (m.Phase == MatchPhase.Faceoff)
            {
                _app.StepLive(m, Pad());
                if (m.Phase != MatchPhase.Faceoff) break;
                view.Apply(_app.Frame, _app.Frame, 1, _app.Controlled, null, -1, 1 / 60f);
                _ui.Hud.Update(_app, 1 / 60f);
                seen.Add(_ui.Hud.DrawTitle);
                (wide, small) = (Mathf.Max(wide, view.RingAcross), Mathf.Min(small, view.RingAcross));
                var to = view.Linesman.Figure.Root.position - Coords.ToUnity(m.FaceoffSpot);
                Assert.That(to.magnitude, Is.LessThan(1.2f), "the linesman is at the dot");
            }
            CollectionAssert.IsSupersetOf(seen, new[] { "Wait for it", "Go as it lands" });
            Assert.That(wide, Is.GreaterThan(3));
            Assert.That(small, Is.LessThan(0.6f));
            _ui.Hud.Update(_app, 1 / 60f);
            Assert.That(_ui.Hud.DrawTitle, Is.EqualTo(m.Draw.Winner == Side.Home ? "Won the draw" : "Lost the draw"));
            StringAssert.StartsWith("0.10 s late", _ui.Hud.DrawNote);
            StringAssert.Contains("tie-up", _ui.Hud.DrawNote);
            for (var t = 0; t < 180 && m.Phase == MatchPhase.Play; t++)
            {
                _app.StepLive(m, new PadState());
                view.Apply(_app.Frame, _app.Frame, 1, _app.Controlled, null, -1, 1 / 60f);
                _ui.Hud.Update(_app, 1 / 60f);
            }
            Assert.That(_ui.Hud.DrawTitle, Is.Empty);
            Assert.That(view.RingAcross, Is.Zero);
            Assert.That((view.Linesman.Figure.Root.position - Coords.ToUnity(m.FaceoffSpot)).magnitude, Is.GreaterThan(3), "and gets out of the way");
        }

        /// <summary>Letters have a size slider that keeps their shape, and shapes bend as letters do.</summary>
        [Test]
        public void LettersAreSizedAndShapesAreBentWithSliders()
        {
            Designs.Folder = Path.Combine(_dir, "designs with bends");
            try
            {
                var root = new VisualElement();
                var studio = new Studio(root, Teams.Load(), "REG", null, () => { });
                studio.Show(Studio.Tab.Logo);
                var bench = (HockeyGM.Match.Design.LayerBench)typeof(Studio).GetField("_bench", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(studio);
                while (bench.Layers.Count > 2) bench.Layers.RemoveAt(0);
                DesignLayer Make(string shape, double w, double h)
                {
                    bench.Clear();
                    var l = new DesignLayer { Shape = shape, X = 50, Y = 50, W = w, H = h, Fill = DesignFill.Solid("1") };
                    if (shape == "text") l.Text = "REGINA";
                    Assert.That(bench.Add(l));
                    typeof(Studio).GetMethod("DrawSide", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(studio, null);
                    return bench.One;
                }
                Dial Find(string label) => root.Query<Dial>().ToList().FirstOrDefault(x => x.name == label);
                var text = Make("text", 60, 20);
                Assert.That(Find("Size"), Is.Not.Null, "letters have a size");
                Assert.That(Find("Bend"), Is.Not.Null);
                foreach (var shape in new[] { "square", "wolf", "mark.REG" })
                {
                    Make(shape, 40, 40);
                    Assert.That(Find("Size"), Is.Null, shape);
                    Assert.That(Find("Bend"), Is.Not.Null, shape);
                }
                // What the sliders do.
                object Call(string name, params object[] args) => typeof(Studio).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(studio, args);
                var (ratio, size) = (text.W / text.H, (double)Call("LetterSize", text));
                Call("Resize", text, size * 2);
                Assert.That((double)Call("LetterSize", text), Is.EqualTo(size * 2).Within(0.1));
                Assert.That(text.W / text.H, Is.EqualTo(ratio).Within(0.02), "the same shape, bigger");
            }
            finally
            {
                Designs.Folder = null;
            }
        }

        /// <summary>A layer in a gamepad's hands: one stick moves it, the other turns it or sizes it round its middle.</summary>
        [Test]
        public void ALayerIsMovedTurnedAndSizedWithTheSticks()
        {
            Designs.Folder = Path.Combine(_dir, "designs by pad");
            try
            {
                var root = new VisualElement();
                var studio = new Studio(root, Teams.Load(), "REG", null, () => { });
                studio.Show(Studio.Tab.Logo);
                Device.Use(pad: true);
                var bench = (HockeyGM.Match.Design.LayerBench)typeof(Studio).GetField("_bench", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(studio);
                var canvas = root.Q<LayerCanvas>();
                var top = bench.Shown.Last();
                Assert.That(studio.Holding, Is.False);
                canvas.Hold(true);
                Assert.That((studio.Holding, bench.One), Is.EqualTo((true, top)), "with nothing picked it takes the top one");
                var (x, y, w, h, r) = (top.X, top.Y, top.W, top.H, top.R ?? 0);
                for (var i = 0; i < 30; i++) canvas.Steer(new Vector2(1, 0.02f), Vector2.zero, 1 / 60f);
                Assert.That(top.X, Is.GreaterThan(x + 20));
                Assert.That(top.Y, Is.EqualTo(y).Within(2));
                Assert.That((top.W, top.R ?? 0), Is.EqualTo((w, r)));
                for (var i = 0; i < 30; i++) canvas.Steer(Vector2.zero, new Vector2(1, 0.3f), 1 / 60f);
                Assert.That((top.R ?? 0) - r, Is.EqualTo(60).Within(2));
                Assert.That(top.W, Is.EqualTo(w), "a thumb that isn't quite straight only turns it");
                (x, y) = (top.X, top.Y);
                for (var i = 0; i < 30; i++) canvas.Steer(Vector2.zero, new Vector2(0, 1), 1 / 60f);
                Assert.That(top.W, Is.GreaterThan(w * 1.4));
                Assert.That(top.W / top.H, Is.EqualTo(w / h).Within(0.02));
                Assert.That(new Vector2((float)(top.X - x), (float)(top.Y - y)).magnitude, Is.LessThan(0.7f), "round its middle");
                Assert.That(studio.Escape(), "back lets go of it first");
                Assert.That(studio.Holding, Is.False);
                Assert.That(studio.Escape(), Is.False, "and then leaves");
            }
            finally
            {
                Designs.Folder = null;
                Device.Use(pad: false);
            }
        }

        /// <summary>Writing without a keyboard: the letters go into the field, a capital first, and it can be undone.</summary>
        [Test]
        public void NamesAreWrittenWithABoardOfLetters()
        {
            var screen = new VisualElement();
            screen.AddToClassList("screen");
            var field = new TextField { maxLength = 6 };
            var changes = 0;
            field.RegisterValueChangedCallback(_ => changes++);
            screen.Add(field);
            var done = 0;
            var board = LetterBoard.Over(screen, field, "Name", () => done++);
            Assert.That(LetterBoard.Open, Is.SameAs(board));
            void Tap(string name)
            {
                var b = board.Q<Button>(name);
                Assert.That(b, Is.Not.Null, name);
                typeof(Clickable).GetMethod("SimulateSingleClick", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(b.clickable, new object[] { null, 0 });
            }
            foreach (var k in new[] { "key B", "key O", "Space", "key J", "key 9", "key A", "key A" }) Tap(k);
            Assert.That(field.value, Is.EqualTo("Bo J9a"), "capitals to begin a word, and no more than it holds");
            Tap("Delete");
            Assert.That(field.value, Is.EqualTo("Bo J9"));
            Tap("OK");
            Assert.That((LetterBoard.Open, done), Is.EqualTo(((LetterBoard)null, 1)));
        }

        /// <summary>What a team's players look like is chosen in the team editor, kept, and seen in a game.</summary>
        [Test]
        public void ALookIsChosenKeptAndWorn()
        {
            Designs.Folder = Path.Combine(_dir, "designs with looks");
            try
            {
                var teams = Teams.Load();
                var root = new VisualElement();
                var studio = new Studio(root, teams, "REG", null, () => { });
                studio.Show(Studio.Tab.Players);
                var team = teams.All[teams.IndexOf("REG")];
                Assert.That(root.Query<Button>(className: "man").ToList().Count, Is.EqualTo(team.Players.Count));
                var editor = root.Q<LookEditor>();
                var before = editor.Look.Write();
                foreach (LookEditor.Tab tab in System.Enum.GetValues(typeof(LookEditor.Tab))) editor.Show(tab);
                editor.Randomize();
                var look = editor.Look.Write();
                Assert.That(look, Is.Not.EqualTo(before));
                editor.Undo();
                Assert.That(editor.Look.Write(), Is.EqualTo(before));
                // On the stick's tab only the stick is changed, and on the others only he is.
                string Him() => editor.Look.Write().Split(';')[0];
                var him = Him();
                editor.Show(LookEditor.Tab.Stick);
                editor.Randomize();
                Assert.That((Him(), editor.Look.Write().Contains(";")), Is.EqualTo((him, true)));
                var stick = editor.Look.Write().Split(';')[1];
                editor.Show(LookEditor.Tab.Face);
                editor.Randomize();
                Assert.That((Him() == him, editor.Look.Write().Split(';')[1]), Is.EqualTo((false, stick)));
                look = editor.Look.Write();
                studio.Close();
                var changed = team.Players.Single(p => p.Look != null);
                Assert.That(changed.Look, Is.EqualTo(look));
                var game = teams.Exhibition(teams.IndexOf("REG"), (teams.IndexOf("REG") + 1) % teams.All.Count);
                Assert.That(HockeyGM.Match.Design.Look.Of(game.Home.Players.Single(p => p.Id == changed.Id)).Write(), Is.EqualTo(look), "in a game");
                Assert.That(Teams.Load().All.Single(t => t.Abbr == "REG").Players.Single(p => p.Look != null).Look, Is.EqualTo(look), "and the next time");
                // His own again is no choice at all.
                studio = new Studio(root = new VisualElement(), teams, "REG", null, () => { });
                studio.Show(Studio.Tab.Players);
                editor = root.Q<LookEditor>();
                editor.Reset();
                Assert.That(editor.Look.Write(), Does.EndWith(";" + stick), "the stick is chosen for itself");
                editor.Show(LookEditor.Tab.Stick);
                editor.Reset();
                studio.Close();
                Assert.That(team.Players.All(p => p.Look == null));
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
