#nullable enable
using System.Linq;
using System.Reflection;
using HockeyGM.Match.Contract;
using NUnit.Framework;
using UnityEngine;

namespace HockeyGM.Game.Tests
{
    /// <summary>Scenes the players act out (stage 5 of docs/pro-career-plan.md): how they move in them, and that the building is itself again after.</summary>
    public sealed class StageFilmTests
    {
        private GameObject _root = null!;
        private MatchApp _app = null!;
        private Camera _camera = null!;
        private const float Dt = 1 / 30f;

        [SetUp]
        public void SetUp()
        {
            Prefs.ReadOnly = true;
            _root = new GameObject("Scenes test");
            _app = _root.AddComponent<MatchApp>();
            typeof(MatchApp).GetMethod("Awake", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(_app, null);
            _camera = (Camera)typeof(MatchApp).GetField("_camera", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(_app);
        }

        [TearDown]
        public void TearDown()
        {
            _app.Stop();
            Object.DestroyImmediate(_root);
            Prefs.ReadOnly = false;
        }

        private (MatchView View, int Him) Start(string kind, System.Action? done = null)
        {
            var setup = ContractJson.ReadSetup(Fixtures.All()[0].Text);
            var him = setup.Home.Lines.Forwards[3][1];
            _app.StartStage(kind, setup, him, "Title", "Words", done ?? (() => { }));
            return ((MatchView)typeof(MatchApp).GetField("_view", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(_app), _app.Match!.IndexOf(him));
        }

        /// <summary>Alone he goes round and stops, upright; and his number goes up to the roof while they stand behind him. No joint past what it does.</summary>
        [TestCase("skate")]
        [TestCase("banner")]
        public void TheLastTwo(string kind)
        {
            var (view, him) = Start(kind);
            var m = view.Figure(him).Model;
            float past = 0, near = 9, low = 99, high = 0;
            var last = Vector3.zero;
            for (var t = 0; !_app.Stage!.Over; t++)
            {
                last = view.Player(him).position;
                _app.Stage.Step(_camera, Dt);
                if (t < 5) continue;
                foreach (var b in new[] { Bone.FootL, Bone.FootR, Bone.UpperArmL, Bone.UpperArmR, Bone.ForearmL, Bone.ForearmR }) past = Mathf.Max(past, m.Past(b));
                for (var i = 0; i < view.Count; i++)
                    if (view.Player(i).gameObject.activeSelf) near = Mathf.Min(near, Vector3.Distance(_camera.transform.position, view.Figure(i).Model.Where(Bone.Chest)));
                if (kind != "banner") continue;
                var y = _root.GetComponentsInChildren<Transform>().First(x => x.name == "Banner").position.y;
                (low, high) = (Mathf.Min(low, y), Mathf.Max(high, y));
            }
            Assert.That(past, Is.LessThan(1), "degrees past what a joint does");
            Assert.That(near, Is.GreaterThan(0.9f), "nobody in the camera's way");
            Assert.That(m.Where(Bone.Head).y, Is.GreaterThan(1.5f * m.Root.lossyScale.y), "he's up straight at the end");
            Assert.That(Vector3.Distance(last, view.Player(him).position), Is.LessThan(0.01f), "and stands still");
            Assert.That(Enumerable.Range(0, view.Count).Count(i => view.Player(i).gameObject.activeSelf), kind == "skate" ? (NUnit.Framework.Constraints.IResolveConstraint)Is.EqualTo(1) : Is.GreaterThan(8));
            if (kind == "banner") Assert.That((low < 3, high > 13), Is.EqualTo((true, true)), $"from {low:0.0} to {high:0.0}");
        }

        /// <summary>Two of them sit and talk: on the bench, not through it, bareheaded, no joint past what it does; and in the next match they have their helmets on.</summary>
        [TestCase("talk")]
        [TestCase("office")]
        public void TwoOfThemTalk(string kind)
        {
            var desk = kind == "office"; // (the coach isn't one of the players)
            var setup = ContractJson.ReadSetup(Fixtures.All()[0].Text);
            var (him, with) = (setup.Home.Lines.Forwards[3][1], setup.Home.Lines.Forwards[0][0]);
            var talk = new StageFilm.Talk { WithId = desk ? "" : with, Title = "Him", Lines = { (true, "Your father broke my nose in my first game."), (false, "He goes back to his tape.") } };
            _app.StartStage(kind, setup, him, "Him", "", () => { }, "", talk);
            var view = (MatchView)typeof(MatchApp).GetField("_view", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(_app);
            var stage = _app.Stage!;
            var men = new[] { stage.Sitter(0).Model, stage.Sitter(1).Model };
            Assert.That(stage.Seconds, Is.InRange(8, 38));
            var said = new System.Collections.Generic.List<string>();
            float past = 0, near = 9, low = 9, high = 0, quick = 0;
            var was = men.Select(m => m.Where(Bone.Head)).ToArray();
            for (var t = 0; !stage.Over; t++)
            {
                stage.Step(_camera, Dt);
                if (stage.Line is { Text: { Length: > 0 } text } && said.LastOrDefault() != text) said.Add(text);
                for (var k = 0; k < 2; k++)
                {
                    var m = men[k];
                    if (t < 5)
                    {
                        was[k] = m.Where(Bone.Head);
                        continue;
                    }
                    foreach (Bone b in System.Enum.GetValues(typeof(Bone))) past = Mathf.Max(past, m.Past(b));
                    near = Mathf.Min(near, Vector3.Distance(_camera.transform.position, m.Where(Bone.Head)));
                    var hips = m.Where(Bone.Hips).y;
                    (low, high) = (Mathf.Min(low, hips), Mathf.Max(high, hips));
                    quick = Mathf.Max(quick, Vector3.Distance(was[k], m.Where(Bone.Head)) / Dt);
                    was[k] = m.Where(Bone.Head);
                }
            }
            Assert.That(said, Is.EqualTo(talk.Lines.Select(l => l.Text)));
            Assert.That(past, Is.LessThan(1), "degrees past what a joint does");
            Assert.That(near, Is.GreaterThan(0.4f), "the camera's in nobody's face");
            Assert.That(new[] { low, high }, Is.All.EqualTo(0.6f).Within(0.08f), "on the bench");
            Assert.That(quick, Is.LessThan(0.9f), "nobody's head jerks round");
            Assert.That(Enumerable.Range(0, view.Count).Count(i => view.Player(i).gameObject.activeSelf), Is.EqualTo(desk ? 1 : 2));
            // (Bare for this, and dressed again after.)
            var bare = men[0].Skin!.sharedMesh.name;
            Assert.That(bare, Does.Contain("without a hat"));
            stage.Dispose();
            Assert.That(men[0].Skin!.sharedMesh.name, Does.Not.Contain("without a hat"));
        }

        /// <summary>Upright, one foot down at a time and that one still, no joint past what it can do, and nobody in the camera's way.</summary>
        [Test]
        public void HeWalksOutOnHisFeet()
        {
            var (view, him) = Start("walk");
            var m = view.Figure(him).Model;
            var was = new Vector3[2];
            float slid = 0, stooped = 9, past = 0, near = 9;
            for (var t = 0; !_app.Stage!.Over; t++)
            {
                _app.Stage.Step(_camera, Dt);
                var feet = new[] { m.Where(Bone.FootL), m.Where(Bone.FootR) };
                if (t > 5)
                {
                    var low = feet[0].y < feet[1].y ? 0 : 1;
                    slid = Mathf.Max(slid, Mathf.Abs(feet[low].x - was[low].x));
                    stooped = Mathf.Min(stooped, m.Where(Bone.Head).y);
                    foreach (var b in new[] { Bone.FootL, Bone.FootR, Bone.UpperArmL, Bone.UpperArmR, Bone.ForearmL, Bone.ForearmR }) past = Mathf.Max(past, m.Past(b));
                }
                for (var i = 0; i < view.Count; i++)
                    if (view.Player(i).gameObject.activeSelf) near = Mathf.Min(near, Vector3.Distance(_camera.transform.position, view.Figure(i).Model.Where(Bone.Chest)));
                was = feet;
            }
            Assert.That(slid, Is.LessThan(0.02f), "the lower foot stays where it is");
            Assert.That(stooped, Is.GreaterThan(1.5f * m.Root.lossyScale.y), "he's up straight");
            Assert.That(past, Is.LessThan(1), "degrees past what a joint does");
            Assert.That(near, Is.GreaterThan(0.9f), "nobody walks into the camera");
        }

        /// <summary>It's over his head and between his hands all the way round, and his stick is somebody else's trouble.</summary>
        [Test]
        public void TheCupIsInHisHands()
        {
            var (view, him) = Start("cup");
            var m = view.Figure(him).Model;
            Assert.That(m.Stick.gameObject.activeSelf, Is.False);
            var cup = _app.GetComponentsInChildren<Transform>().First(t => t.name == "The Cup");
            var (low, off, past) = (9f, 0f, 0f);
            while (!_app.Stage!.Over)
            {
                _app.Stage.Step(_camera, Dt);
                if (_app.Stage.Age < 1.5f) continue;
                var (l, r) = (m.Where(Bone.HandL), m.Where(Bone.HandR));
                low = Mathf.Min(low, Mathf.Min(l.y, r.y) - m.Where(Bone.Head).y);
                off = Mathf.Max(off, Vector3.Distance(cup.position, (l + r) / 2));
                foreach (var b in new[] { Bone.UpperArmL, Bone.UpperArmR, Bone.ForearmL, Bone.ForearmR }) past = Mathf.Max(past, m.Past(b));
            }
            Assert.That(low, Is.GreaterThan(0.1f), "over his head");
            Assert.That(off, Is.LessThan(0.1f));
            Assert.That(past, Is.LessThan(1), "degrees past what a joint does");
        }

        /// <summary>A scene leaves nothing behind it: the lights are up, the crowd is in, and what was to come after comes.</summary>
        [Test]
        public void TheBuildingIsItselfAgain()
        {
            var sky = RenderSettings.ambientSkyColor;
            var done = 0;
            Start("walk", () => done++);
            Assert.That(RenderSettings.ambientSkyColor.r, Is.LessThan(sky.r / 2), "it's darker in there");
            _app.EndFilm();
            Assert.That((done, RenderSettings.ambientSkyColor, _app.Stage), Is.EqualTo((1, sky, (StageFilm?)null)));
            Assert.That(_app.GetComponentsInChildren<Transform>(true).Any(t => t.name == "Set"), Is.False);
        }
    }
}
