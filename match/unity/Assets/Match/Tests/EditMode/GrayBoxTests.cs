#nullable enable
using System.IO;
using System.Collections.Generic;
using System.Linq;
using HockeyGM.Match;
using HockeyGM.Match.Contract;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Physics;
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

        internal static MatchSetup Setup() =>
            ContractJson.ReadSetup(File.ReadAllText(Path.Combine(Fixtures.Dir, "game-243.setup.json")));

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

        /// <summary>Overhead and Broadcast can be set to look down more or less, each on its own; wherever they're set, the puck stays in the picture and W still skates up it.</summary>
        [Test]
        public void EachViewKeepsItsOwnAngle([Values(GameView.Overhead, GameView.Broadcast)] GameView view, [Values(0f, 0.5f, 1f)] float along)
        {
            _root = new GameObject("cam");
            var cam = _root.AddComponent<Camera>();
            cam.aspect = 16f / 9;
            var game = _root.AddComponent<GameCamera>();
            var other = view == GameView.Overhead ? GameView.Broadcast : GameView.Overhead;
            var was = game.Tilt(other);
            game.View = view;
            game.Snap(Vector3.zero);
            var (least, most) = GameCamera.Tilts(view);
            var to = Mathf.Lerp(least, most, along);
            game.Tilt(view, to); // without waiting for the next frame: a paused game shows it
            Assert.That(cam.transform.eulerAngles.x, Is.EqualTo(to).Within(0.5f));
            Assert.That(game.Tilt(other), Is.EqualTo(was));
            foreach (var x in new[] { -28f, 0f, 28f })
                foreach (var z in new[] { -12f, 0f, 12f })
                {
                    game.Snap(new Vector3(x, 0, z));
                    var at = cam.WorldToViewportPoint(new Vector3(x, 0, z));
                    Assert.That(at.z, Is.GreaterThan(0));
                    Assert.That(at.x, Is.InRange(0.02f, 0.98f), $"puck at {x}, {z}");
                    Assert.That(at.y, Is.InRange(0.02f, 0.98f), $"puck at {x}, {z}");
                }
            var up = Coords.StickToRink(Vector2.up, cam.transform);
            Assert.That(view == GameView.Overhead ? up.X : up.Y, Is.GreaterThan(0.99));
            game.Tilt(view, 200);
            Assert.That(game.Tilt(view), Is.EqualTo(most));
            game.Tilt(GameView.TopDown, 40);
            Assert.That(game.Tilt(GameView.TopDown), Is.EqualTo(90));
        }

        /// <summary>From above your team attacks up the screen whichever way that is, and W skates that way.</summary>
        [Test]
        public void FromAboveYourTeamAttacksUpTheScreen([Values(GameView.Overhead, GameView.TopDown)] GameView view, [Values(1, -1)] int attack)
        {
            _root = new GameObject("cam");
            var cam = _root.AddComponent<Camera>();
            cam.aspect = 16f / 9;
            var game = _root.AddComponent<GameCamera>();
            game.View = view;
            game.Snap(Vector3.zero, attack);
            var theirs = cam.WorldToViewportPoint(new Vector3(attack * 8, 0, 0));
            var ours = cam.WorldToViewportPoint(new Vector3(-attack * 8, 0, 0));
            Assert.That(theirs.y, Is.GreaterThan(ours.y + 0.3f));
            Assert.That(theirs.x, Is.EqualTo(0.5f).Within(0.01f));
            var up = Coords.StickToRink(Vector2.up, cam.transform);
            var right = Coords.StickToRink(Vector2.right, cam.transform);
            Assert.That(up.X * attack, Is.GreaterThan(0.99));
            Assert.That(right.Y * attack, Is.LessThan(-0.99));
            // The whole width of the rink is in the picture.
            foreach (var z in new[] { -1f, 1f })
                Assert.That(cam.WorldToViewportPoint(new Vector3(0, 0, z * (float)RinkGeometry.HalfWidth)).x, Is.InRange(0f, 1f));
        }

        /// <summary>The puck is its real size (the owner, 2026-12-23) and its shadow is what you see: 18 to 30 pixels across on a 900-line screen, from every camera.</summary>
        [Test]
        public void ThePuckIsItsRealSizeAndItsShadowShows([Values] GameView view)
        {
            var m = new CoreMatch(Setup());
            _root = new GameObject("cam");
            var cam = _root.AddComponent<Camera>();
            cam.aspect = 16f / 9;
            var game = _root.AddComponent<GameCamera>();
            game.View = view;
            game.Snap(Vector3.zero);
            var drawn = MatchView.Build(m, _root.transform);
            var f = new MatchFrame();
            f.Capture(m);
            drawn.Apply(f, f, 1, camera: cam);
            Assert.That(drawn.PuckDrawn, Is.EqualTo((float)(2 * PuckState.Radius)).Within(1e-4f));
            var side = cam.transform.right * drawn.ShadowDrawn / 2;
            var px = (cam.WorldToViewportPoint(drawn.Puck.position + side).x - cam.WorldToViewportPoint(drawn.Puck.position - side).x) * 1600;
            Assert.That(px, Is.InRange(18f, 30f));
        }

        /// <summary>Drawing a shot back puts the mark in the mouth of the net, where the stick aims it, and it goes when the shot does.</summary>
        [Test]
        public void TheAimMarkIsOnTheNet()
        {
            var m = new CoreMatch(Setup());
            _root = new GameObject("view");
            var view = MatchView.Build(m, _root.transform);
            var f = new MatchFrame();
            f.Capture(m);
            view.Apply(f, f, 1, dt: 1 / 60f);
            Assert.That(view.Aim.On, Is.False);
            var spot = new HockeyGM.Match.View.NetSpot(0.5, 0.9).On(RinkGeometry.Net(1));
            view.Apply(f, f, 1, dt: 1 / 60f, aim: spot);
            Assert.That(view.Aim.On, Is.True);
            Assert.That((view.Aim.At - Coords.ToUnity(spot)).magnitude, Is.LessThan(0.1f));
            view.Apply(f, f, 1, dt: 1 / 60f);
            Assert.That(view.Aim.On, Is.False);
        }

        /// <summary>Tight on the boards at the camera's end the puck is marked through them; out from them, and at the far end, it isn't.</summary>
        [Test]
        public void ThePuckIsMarkedBehindTheNearBoards()
        {
            var m = new CoreMatch(Setup());
            _root = new GameObject("view");
            var view = MatchView.Build(m, _root.transform);
            var camera = new GameObject("camera").AddComponent<Camera>();
            camera.transform.SetParent(_root.transform);
            var g = camera.gameObject.AddComponent<GameCamera>();
            float At(double x, double y, GameView from, int attack)
            {
                var f = new MatchFrame();
                f.Capture(m);
                f.Puck = new Vec3(x, y, 0.02);
                g.View = from;
                g.Snap(Coords.ToUnity(f.Puck), attack);
                view.Apply(f, f, 1, camera: camera);
                return view.Behind.Shown;
            }
            var end = RinkGeometry.HalfLength - 0.2;
            Assert.That(At(-end, 4, GameView.Overhead, 1), Is.EqualTo(1));
            Assert.That(At(end, 4, GameView.Overhead, 1), Is.EqualTo(0));
            Assert.That(At(end, 4, GameView.Overhead, -1), Is.EqualTo(1));
            Assert.That(At(-end + 3, 4, GameView.Overhead, 1), Is.EqualTo(0));
            Assert.That(At(0, -RinkGeometry.HalfWidth + 0.2, GameView.Broadcast, 1), Is.EqualTo(1));
            Assert.That(At(-end, 4, GameView.TopDown, 1), Is.EqualTo(0));
        }

        /// <summary>Edges read: a skater told to turn back turns his skates across, leans back against the stop, and throws snow.</summary>
        [Test]
        public void AHardStopShowsInTheSkaterYouSee()
        {
            var m = new CoreMatch(Setup());
            while (m.Phase != MatchPhase.Play) m.Step(new TickInput());
            var p = m.Players.First(q => q.OnIce && !q.IsGoalie && q.Side == Side.Home);
            var view = MatchView.Build(m);
            var a = new MatchFrame();
            var b = new MatchFrame();
            p.Position = new Vec2(-10, 9);
            p.Velocity = new Vec2(8, 0);
            p.Facing = 0;
            b.Capture(m);
            float lean = 0, across = 0, dig = 0;
            for (var t = 0; t < 40 && m.Phase == MatchPhase.Play; t++)
            {
                var input = new TickInput();
                input.SetIntent(p.Index, SkaterIntent.Skate(new Vec2(-1, 0), 1, IntentButtons.Direct));
                a.CopyFrom(b);
                m.Step(input);
                b.Capture(m);
                view.Apply(a, b, 1, dt: 1 / 60f);
                var f = view.Figure(p.Index);
                (lean, across, dig) = (Mathf.Max(lean, f.LeanAngle), Mathf.Max(across, f.SkatesAcross), Mathf.Max(dig, f.Dig));
            }
            Assert.That(lean, Is.GreaterThan(30f)); // on video they sit back 35 to 40
            Assert.That(across, Is.GreaterThan(60f));
            Assert.That(dig, Is.GreaterThan(0.3f));
        }

        /// <summary>
        /// Stage 9's promises, over a minute of AI hockey: the stick's blade is where the core has it, both hands
        /// are on the stick, nobody's skates go through the ice, and no motion jumps to the next.
        /// </summary>
        [Test]
        public void PlayersMoveSmoothlyWithTheStickWhereTheCoreHasIt()
        {
            var setup = Setup();
            var m = new CoreMatch(setup);
            var ai = new HockeyGM.Match.AI.TeamAI(setup);
            var view = MatchView.Build(m);
            _root = view.gameObject;
            MatchFrame a = new MatchFrame(), b = new MatchFrame();
            b.Capture(m);
            var watched = new[] { Bone.Head, Bone.HandL, Bone.HandR, Bone.FootL, Bone.FootR, Bone.ShinL, Bone.ShinR };
            var last = new Dictionary<(int, Bone), Vector3>();
            int frames = 0, playing = 0, off = 0, loose = 0, under = 0, jumps = 0;
            float worst = 0;
            var fastest = "";
            var where = new Dictionary<string, int>();
            float[] seen = new float[4]; // stride, crossover, backward, stop
            for (var t = 0; t < 60 * 60; t++)
            {
                var input = new TickInput();
                ai.Produce(m, input);
                a.CopyFrom(b);
                m.Step(input);
                b.Capture(m);
                view.Apply(a, b, 1, dt: 1 / 60f);
                foreach (var p in m.Players)
                {
                    var f = view.Figure(p.Index);
                    var was = a.Players[p.Index];
                    if (!p.OnIce || !was.OnIce || m.Phase != MatchPhase.Play || Vec2.Distance(was.Position, p.Position) > 0.5)
                    {
                        foreach (var j in watched) last.Remove((p.Index, j));
                        continue;
                    }
                    frames++;
                    var up = f.Motion.StopWeight;
                    seen = new[] { Mathf.Max(seen[0], f.Motion.StrideWeight), Mathf.Max(seen[1], Mathf.Abs(f.Motion.CrossWeight)), Mathf.Max(seen[2], f.Motion.BackWeight), Mathf.Max(seen[3], up) };
                    if (!p.IsGoalie && p.Action == ActionKind.None && p.DownTicks == 0)
                    {
                        var blade = f.Model.Root.TransformPoint(f.Motion.BladeAt);
                        // Handling it, the blade hops from one side of the puck to the other; with nothing to do, he carries the stick his own way.
                        // (With the puck across the rink his hands take their time.)
                        if (f.Motion.OwnStick < 0.05f && Vec2.Distance(p.Blade, m.Puck.Position.XY) < 2)
                        {
                            playing++;
                            if (Vector3.Distance(blade, Coords.ToUnity(p.Blade)) > (m.Puck.Carrier == p.Index ? 0.18f : 0.12f)) off++;
                        }
                        if (f.Motion.HandGap > 0.06f) loose++;
                    }
                    foreach (var j in watched)
                    {
                        var at = f.Model.Root.TransformPoint(f.Model.At(j));
                        if ((j == Bone.FootL || j == Bone.FootR) && at.y < 0.10f && p.DownTicks == 0 && !p.IsGoalie) under++;
                        at -= f.Root.position; // his body's own movement, not how fast he's skating
                        if (last.TryGetValue((p.Index, j), out var before))
                        {
                            var v = (at - before).magnitude * 60;
                            if (v > worst) (worst, fastest) = (v, $"{j} of {p.Setup.Pos} doing {p.Action}, stop {f.Motion.StopWeight:0.0}, along {f.Motion.Along:0}");
                            if (v > (ActionSpec.Of(p.Action).IsShot ? 15 : 12)) // (hands go this fast through a shot: ShotTests)
                            {
                                jumps++;
                                var what = $"{j} {p.Action} {p.ActionPhase} {p.ActionTicks}";
                                where[what] = where.TryGetValue(what, out var had) ? had + 1 : 1;
                            }
                        }
                        last[(p.Index, j)] = at;
                    }
                }
            }
            var line = $"{frames} frames: blade off {off} of {playing}, hand off the stick {loose}, skate under the ice {under}, jumps {jumps}, fastest {worst:0.0} m/s ({fastest}); most stride {seen[0]:0.0}, crossover {seen[1]:0.0}, backward {seen[2]:0.0}, stop {seen[3]:0.0}; jumps in {string.Join(", ", where.OrderByDescending(w => w.Value).Take(12).Select(w => $"{w.Key} x{w.Value}"))}";
            Debug.Log("MOTION " + line);
            Assert.That(playing, Is.GreaterThan(frames * 0.03), line);
            // (Nearly all of them are the match taking the blade across him in a tick or two, at the same dozen moments whatever he looks like: 62 before 0.48.0, 65 with it.)
            Assert.That(off, Is.LessThan(playing * 0.035), line);
            Assert.That(loose, Is.LessThan(frames * 0.02), line);
            Assert.That(under, Is.LessThan(frames * 0.002), line);
            Assert.That(jumps, Is.LessThan(frames * 0.0005), line);
            Assert.That(Mathf.Min(seen[0], seen[1], seen[2], seen[3]), Is.GreaterThan(0.5f), line);
        }

        /// <summary>
        /// Stage 15.10: flattened, he goes down the way he was hit, holds together, stays on the ice and off the boards, looks
        /// the same at any frame rate, and is on his feet when the match says so.
        /// </summary>
        [Test]
        public void AFlattenedManFallsTheWayHeWasHitAndGetsUp([Values(30, 60, 240)] int rate)
        {
            _root = new GameObject("Men");
            foreach (var push in new[] { new Vector3(0, 0, -7), new Vector3(7, 0, 0), new Vector3(-6, 0, 3), new Vector3(1, 0, 7) })
            {
                var f = new SkaterFigure("19", false, 1, 1.85f, 0.4f, _root.transform, null);
                f.Show(true);
                const float hitAt = 0.5f, lasts = 2.4f, wall = 0.6f;
                float stretch = 0, lowest = 1, through = 0;
                var fell = Vector3.zero;
                var down = 9f;
                for (var k = 0; k < (hitAt + lasts + 1) * rate; k++)
                {
                    var t = k / (float)rate;
                    var hit = t >= hitAt;
                    var after = t - hitAt;
                    f.Draw(Vector3.zero, System.Math.PI / 2, new MotionInput
                    {
                        Dt = 1f / rate, Blade = new Vector3(-0.42f, 0, 0.78f), Down = hit && after < lasts, DownLeft = lasts - after,
                        Knock = hit ? new Knock { Kind = KnockKind.Ragdoll, Ticks = (int)(after * 60), Lift = 0.8, Spin = 2, Force = 1.8 } : default, KnockPush = push,
                        Wall = Vector3.left, WallOff = wall,
                    });
                    if (!f.Motion.Doll.Live) continue;
                    stretch = Mathf.Max(stretch, f.Motion.Doll.Stretch);
                    if (f.Motion.Doll.HeadHeight < 0.45f && f.Motion.Doll.HipHeight < 0.45f) down = Mathf.Min(down, after);
                    if (after < 0.35f) fell = f.Model.At(Bone.Head) - f.Model.At(Bone.Hips);
                    if (f.Motion.Limp < 0.99f) continue;
                    foreach (var j in new[] { Bone.Head, Bone.Hips, Bone.ShinL, Bone.ShinR, Bone.HandL, Bone.HandR, Bone.FootL, Bone.FootR })
                    {
                        lowest = Mathf.Min(lowest, f.Model.At(j).y);
                        through = Mathf.Max(through, f.Model.At(j).x - wall);
                    }
                }
                var line = $"{rate} fps, pushed {push}: down after {down:0.00} s, head went {fell}, bones out by {stretch * 100:0.0} cm, lowest {lowest:0.00} m, {through:0.00} m through the boards, hips {f.Model.At(Bone.Hips).y:0.00} m up at the end";
                Debug.Log("RAGDOLL " + line);
                Assert.That(down, Is.LessThan(1.2f), line);
                if (push.x < 5) Assert.That(Vector3.Dot(new Vector3(fell.x, 0, fell.z), push.normalized), Is.GreaterThan(0.2f), line); // (the boards hold the other one up)
                Assert.That(stretch, Is.LessThan(0.05f), line);
                Assert.That(lowest, Is.GreaterThan(-0.02f), line);
                Assert.That(through, Is.LessThan(0.08f), line);
                Assert.That(f.Motion.Doll.Live, Is.False, line);
                Assert.That(f.Model.At(Bone.Hips).y, Is.GreaterThan(0.8f), line);
            }
        }

        /// <summary>The core's maths rounds the same here as in .NET (core.tests checks the same number), so recordings travel.</summary>
        [Test]
        public void TheCoresMathsMatchesDotNet() => Assert.That(DetMath.Fingerprint().ToString("x"), Is.EqualTo("ca4814ac0bac205c"));

        [Test]
        public void TheRinkIsBuiltToNhlSize()
        {
            var rink = RinkView.Build();
            var ice = rink.transform.Find("Ice").GetComponent<MeshFilter>().sharedMesh.bounds;
            Assert.That(ice.size.x, Is.EqualTo((float)RinkGeometry.Length).Within(0.01f));
            Assert.That(ice.size.z, Is.EqualTo((float)RinkGeometry.Width).Within(0.01f));
            foreach (var part in new[] { "Boards", "Glass", "Red lines", "Blue lines", "Creases", "Net +x", "Net -x" })
                Assert.That(rink.transform.Find(part), Is.Not.Null, part);
            var net = rink.transform.Find("Net +x").Cast<Transform>().Select(p => p.name).ToList();
            Assert.That(net, Is.EquivalentTo(new[] { "Posts and crossbar", "Base", "Shelf", "Netting" }));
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
            for (var t = 0; t < 150 && m.Puck.Carrier != mate.Index; t++) app.StepLive(m, new PadState());
            Assert.That(m.Puck.Carrier, Is.EqualTo(mate.Index), "and he takes it");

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
            var mate = m.Players.Where(p => p.OnIce && p.Side == Side.Home && !p.IsGoalie && p != me).OrderBy(p => Vec2.Distance(p.Position, me.Position)).First();
            app.StepLive(m, new PadState { Move = (mate.Position - me.Position).Normalized() });
            Assert.That(app.PassTarget, Is.GreaterThanOrEqualTo(0), "a pass target is shown when he points at one");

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
