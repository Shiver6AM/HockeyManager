#nullable enable
using System.IO;
using System.Linq;
using HockeyGM.Match;
using HockeyGM.Match.Contract;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Recording;
using HockeyGM.Match.Rink;
using HockeyGM.Match.Scripted;
using HockeyGM.Match.Sim;
using HockeyGM.Match.View;
using NUnit.Framework;
using UnityEngine;
using CoreMatch = HockeyGM.Match.Sim.Match;

namespace HockeyGM.Game.Tests
{
    /// <summary>Stage 4 inside Unity: the core compiles and runs here, and the gray box draws what it says.</summary>
    public class GrayBoxTests
    {
        private GameObject? _root;

        [TearDown]
        public void TearDown()
        {
            if (_root != null) Object.DestroyImmediate(_root);
            _root = null;
            // Roots made by the code under test; listed first, since destroying one destroys its children.
            var made = Object.FindObjectsByType<GameObject>(FindObjectsSortMode.None)
                .Where(g => g != null && g.transform.parent == null && g.name is "Rink" or "Match view" or "Match" or "Main Camera")
                .ToList();
            foreach (var go in made) if (go != null) Object.DestroyImmediate(go);
        }

        private static MatchSetup Setup() =>
            ContractJson.ReadSetup(File.ReadAllText(Path.Combine(MatchApp.FixturesDir(), "game-243.setup.json")));

        [Test]
        public void TheContractReadsInUnity()
        {
            var setup = Setup();
            Assert.That(setup.Home.Players.Count, Is.GreaterThan(18));
            var again = ContractJson.ReadSetup(ContractJson.Write(setup));
            Assert.That(again.Seed, Is.EqualTo(setup.Seed));
        }

        [Test]
        public void CoreCoordinatesMapToUnityWithZUp()
        {
            Assert.That(Coords.ToUnity(new Vec3(1, 2, 3)), Is.EqualTo(new Vector3(1, 3, 2)));
            var cam = new GameObject("cam").transform;
            _root = cam.gameObject;
            cam.position = new Vector3(0, 14, -30);
            cam.LookAt(Vector3.zero);
            // From the broadcast side, stick up is away from the camera (+y in the core) and right is +x.
            var up = Coords.StickToRink(Vector2.up, cam);
            var right = Coords.StickToRink(Vector2.right, cam);
            Assert.That(up.Y, Is.GreaterThan(0.99));
            Assert.That(right.X, Is.GreaterThan(0.99));
        }

        [Test]
        public void TheRinkIsBuiltToNhlSize()
        {
            var rink = RinkView.Build();
            var ice = rink.transform.Find("Ice").GetComponent<MeshFilter>().sharedMesh.bounds;
            Assert.That(ice.size.x, Is.EqualTo((float)RinkGeometry.Length).Within(0.01f));
            Assert.That(ice.size.z, Is.EqualTo((float)RinkGeometry.Width).Within(0.01f));
            foreach (var part in new[] { "Boards", "Glass", "Red lines", "Blue lines", "Creases", "Net +x", "Net -x" })
                Assert.That(rink.transform.Find(part), Is.Not.Null, part);
            Assert.That(rink.transform.Find("Net +x").childCount, Is.EqualTo(4)); // two posts, crossbar, netting
        }

        [Test]
        public void TheViewDrawsWhereTheCoreSays()
        {
            var m = new CoreMatch(Setup());
            var src = new WanderBot(m.Setup.Seed);
            var view = MatchView.Build(m);
            var a = new MatchFrame();
            var b = new MatchFrame();
            for (var t = 0; t < 400; t++)
            {
                var input = new TickInput();
                src.Produce(m, input);
                a.CopyFrom(b);
                m.Step(input);
                b.Capture(m);
            }
            view.Apply(b, b, 1f);
            foreach (var p in m.Players)
            {
                Assert.That(view.Player(p.Index).gameObject.activeSelf, Is.EqualTo(p.OnIce), p.Id);
                if (!p.OnIce) continue;
                var at = view.Player(p.Index).position;
                Assert.That(at.x, Is.EqualTo((float)p.Position.X).Within(1e-3f));
                Assert.That(at.z, Is.EqualTo((float)p.Position.Y).Within(1e-3f));
            }
            Assert.That(view.Puck.position.x, Is.EqualTo((float)m.Puck.Position.X).Within(1e-3f));

            // Halfway between two ticks, a skater is halfway between his positions.
            view.Apply(a, b, 0.5f);
            var s = m.Players.First(p => p.OnIce && !p.IsGoalie);
            var mid = (a.Players[s.Index].Position + b.Players[s.Index].Position) / 2;
            Assert.That(view.Player(s.Index).position.x, Is.EqualTo((float)mid.X).Within(1e-3f));
        }

        [Test]
        public void AHarnessRecordingReplaysAndScrubsInUnity()
        {
            var setup = Setup();
            using var ms = new MemoryStream();
            MatchRunner.Play(setup, new IInputSource[] { new WanderBot(setup.Seed), new PlaceholderDirector(setup.Seed) }, ms);
            var cursor = new ReplayCursor(new MemoryStream(ms.ToArray()));
            cursor.Seek(30000);
            var there = cursor.Match.StateHash();
            cursor.Seek(1000);
            cursor.Seek(30000);
            Assert.That(cursor.Match.StateHash(), Is.EqualTo(there));
            cursor.Seek(cursor.TickCount);
            Assert.That(cursor.Match.IsOver, Is.True);
        }

        [Test]
        public void TheLiveGameRunsOnTheTeamAiAroundYou()
        {
            _root = new GameObject("Match");
            _root.AddComponent<Camera>();
            var app = _root.AddComponent<MatchApp>();
            typeof(MatchApp).GetMethod("Awake", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(app, null);
            app.StartLive(practice: false);
            var m = app.Match!;
            var moving = 0;
            for (var t = 0; t < 900; t++)
            {
                app.StepLive(m, new PadState());
                moving = System.Math.Max(moving, m.Players.Count(p => p.OnIce && !p.IsGoalie && p.Velocity.Length > 0.5));
            }
            Assert.That(app.Controlled, Is.GreaterThanOrEqualTo(0));
            // Everyone else on the ice has a role from the AI, and your skater's intent is yours (idle here).
            var overlay = Object.FindAnyObjectByType<DebugOverlay>();
            Assert.That(overlay.Source, Is.Not.Null);
            while (m.Phase != MatchPhase.Play) app.StepLive(m, new PadState());
            app.StepLive(m, new PadState());
            foreach (var p in m.Players.Where(p => p.OnIce && !p.IsGoalie))
            {
                Assert.That(overlay.Source!.Describe(m, p.Index, out var note), Is.True);
                Assert.That(note.Role, Is.Not.EqualTo("None"), p.Id);
            }
            Assert.That(moving, Is.GreaterThan(4), "the AI skates");
        }

        /// <summary>A live game is kept as a recording at the level picked, and plays back.</summary>
        [Test]
        public void ALiveGameIsRecordedAndPlaysBack()
        {
            _root = new GameObject("Match");
            _root.AddComponent<Camera>();
            var app = _root.AddComponent<MatchApp>();
            typeof(MatchApp).GetMethod("Awake", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(app, null);
            var dir = Path.Combine(Path.GetTempPath(), "hgm-test-" + System.Guid.NewGuid().ToString("N"));
            try
            {
                app.RecordTo = dir;
                app.Level = "superstar";
                app.StartLive(practice: false);
                var m = app.Match!;
                Assert.That(m.Level(Side.Away).Name, Is.EqualTo("superstar"));
                Assert.That(m.Level(Side.Home).Name, Is.EqualTo("pro"));
                for (var t = 0; t < 600; t++) app.StepLive(m, new PadState());
                var hash = m.StateHash();
                app.Stop();
                app.StartReplay(app.RecordingPath);
                Assert.That(app.Current, Is.EqualTo(MatchApp.Mode.Replay), app.Status);
                var cursor = new ReplayCursor(new MemoryStream(File.ReadAllBytes(app.RecordingPath)));
                cursor.Seek(600);
                Assert.That(cursor.Match.StateHash(), Is.EqualTo(hash));
            }
            finally
            {
                app.Stop();
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            }
        }

        /// <summary>Stage 4's exit check, through the app's live mode: carry, pass to a still teammate, score on the empty net.</summary>
        [Test]
        public void LivePracticeCarryPassAndScore()
        {
            _root = new GameObject("Match");
            _root.AddComponent<Camera>();
            var app = _root.AddComponent<MatchApp>();
            // EditMode doesn't call Awake on AddComponent for a MonoBehaviour without ExecuteAlways; call the setup path directly.
            typeof(MatchApp).GetMethod("Awake", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(app, null);
            app.StartLive(practice: true);
            var m = app.Match!;
            while (m.Phase != MatchPhase.Play) app.StepLive(m, new PadState());
            Assert.That(app.Controlled, Is.EqualTo(m.Puck.Carrier), "you get the puck off the draw");

            var k = 0;
            foreach (var o in m.Players.Where(p => p.OnIce && p.Side == Side.Away))
            {
                o.Position = new Vec2(-25 + 3 * k++, -RinkGeometry.HalfWidth + 1.5);
                o.Blade = o.Position;
            }
            var sign = m.AttackSign(Side.Home);
            var me = m.Players[app.Controlled];
            var mate = m.Players.First(p => p.OnIce && p.Side == Side.Home && !p.IsGoalie && p != me && p.Setup.Pos != "D");
            mate.Position = new Vec2(sign * 6, 6); // onside: a pass into the zone to a man already in it is offside
            mate.Facing = sign > 0 ? System.Math.PI : 0;

            for (var t = 0; t < 60; t++) app.StepLive(m, new PadState { Move = new Vec2(sign, 0) });
            app.StepLive(m, new PadState { Move = (mate.Position - me.Position).Normalized(), Pass = true });
            for (var t = 0; t < 150 && app.Controlled != mate.Index; t++) app.StepLive(m, new PadState());
            Assert.That(app.Controlled, Is.EqualTo(mate.Index), "control follows the pass");

            var goal = RinkGeometry.Net(sign).GoalCentre;
            for (var t = 0; t < 300 && System.Math.Abs(goal.X - mate.Position.X) > 9; t++) app.StepLive(m, new PadState { Move = (goal - mate.Position).Normalized() });
            for (var t = 0; t < 3; t++) app.StepLive(m, new PadState { Shoot = true });
            for (var t = 0; t < 120 && m.Phase == MatchPhase.Play; t++) app.StepLive(m, new PadState());
            Assert.That(m.Stoppage, Is.EqualTo(StoppageReason.InNet));
        }

        /// <summary>Stage 8: the skill stick through the app. Skate in, pull the puck back, flick it into the empty net.</summary>
        [Test]
        public void LivePracticeSkillStickFlickScores()
        {
            _root = new GameObject("Match");
            _root.AddComponent<Camera>();
            var app = _root.AddComponent<MatchApp>();
            typeof(MatchApp).GetMethod("Awake", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(app, null);
            app.StartLive(practice: true);
            var m = app.Match!;
            while (m.Phase != MatchPhase.Play) app.StepLive(m, new PadState());
            var k = 0;
            foreach (var o in m.Players.Where(p => p.OnIce && p.Side == Side.Away))
            {
                o.Position = new Vec2(-25 + 3 * k++, -RinkGeometry.HalfWidth + 1.5);
                o.Blade = o.Position;
            }
            var sign = m.AttackSign(Side.Home);
            var me = m.Players[app.Controlled];
            var goal = RinkGeometry.Net(sign).GoalCentre;
            for (var t = 0; t < 400 && System.Math.Abs(goal.X - me.Position.X) > 9; t++) app.StepLive(m, new PadState { Move = (goal - me.Position).Normalized() });
            Assert.That(m.Puck.Carrier, Is.EqualTo(me.Index));
            Assert.That(app.PassTarget, Is.GreaterThanOrEqualTo(0), "a pass target is shown");

            // Pull it back with the skill stick, then flick it at the net.
            var toNet = (goal - me.Position).Normalized();
            for (var t = 0; t < 30; t++) app.StepLive(m, new PadState { StickMode = true, Stick = toNet * -1 });
            foreach (var s in new[] { -0.3, 0.3, 0.9, 1.0, 1.0 }) app.StepLive(m, new PadState { StickMode = true, Stick = toNet * s });
            for (var t = 0; t < 120 && m.Phase == MatchPhase.Play; t++) app.StepLive(m, new PadState());
            Assert.That(m.Stoppage, Is.EqualTo(StoppageReason.InNet));
            Assert.That(Hud.Strength(m, Side.Home), Does.StartWith("5 on 5"));
        }
    }
}
