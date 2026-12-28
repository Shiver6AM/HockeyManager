using System.IO;
using System.Linq;
using System.Reflection;
using HockeyGM.Match;
using HockeyGM.Match.Sim;
using HockeyGM.Match.Sound;
using HockeyGM.Match.View;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;

namespace HockeyGM.Game.Tests
{
    /// <summary>Stage 14: goals shown again, the opening, the goal light, the boxes and the sounds.</summary>
    public sealed class ShowTests
    {
        private GameObject _root;
        private MatchApp _app;
        private GameUi _ui;

        [SetUp]
        public void SetUp()
        {
            Prefs.ReadOnly = true;
            _root = new GameObject("Show test");
            _app = _root.AddComponent<MatchApp>();
            typeof(MatchApp).GetMethod("Awake", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(_app, null);
            _app.Showtime = true;
            _ui = _root.AddComponent<GameUi>();
            _ui.Build(_app, new VisualElement());
            _ui.Screens.Close();
            _app.StartLive(practice: false);
        }

        [TearDown]
        public void TearDown()
        {
            _app.Stop();
            Object.DestroyImmediate(_root);
            Prefs.ReadOnly = false;
        }

        [Test]
        public void TheGoalLightsAreNeverTakenForTheBuildingsLamps()
        {
            var goals = _root.GetComponentsInChildren<Light>(true).Where(l => l.name == "Glow").ToArray();
            Assert.That(goals.Length, Is.EqualTo(2));
            Assert.That(goals.All(l => l.type == LightType.Point && !l.enabled), "a small red one behind each net, off until there's a goal");
            Assert.That(goals.All(l => l.color.r > 0.9f && l.color.g < 0.2f));
            var suns = Object.FindObjectsByType<Light>(FindObjectsSortMode.None).Where(l => l.type == LightType.Directional && l.enabled).ToArray();
            Assert.That(suns.Any(l => l.intensity > 1.5f), "the lamps are up");
        }

        [Test]
        public void AGoalIsShownAgainAndTheGameWaits()
        {
            Assert.That(_app.Opening, "a game opens with its card");
            _ui.Tick(0.02f);
            Assert.That(_ui.Hud.ShowsCard);
            var shown = false;
            var lit = false;
            for (var seed = 1u; seed < 9 && !shown; seed++)
            {
                _app.NextSetup = HockeyGM.Match.Contract.ContractJson.ReadSetup(File.ReadAllText(Path.Combine(Fixtures.Dir, "game-243.setup.json")));
                _app.NextSetup.Seed = seed;
                _app.StartLive(practice: false);
                while (!shown && !_app.Match.IsOver)
                {
                    shown = _app.Hurry(600, forGoals: true);
                    if (_app.PeriodOver) _app.Continue();
                }
            }
            Assert.That(shown, "a goal in eight games");
            Assert.That(_app.Opening, Is.False);
            var m = _app.Match;
            var (tick, hash) = (m.Tick, m.StateHash());
            _ui.Tick(0.02f);
            Assert.That(_ui.Hud.ShowsReplay);

            var replay = (GoalReplay)typeof(MatchApp).GetField("_replay", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(_app);
            var view = _root.GetComponentInChildren<MatchView>();
            var cam = Camera.main;
            var seconds = 0f;
            var ticks = 0;
            var last = -1;
            while (replay.On && seconds < 30)
            {
                replay.Step(view, cam, 1 / 30f);
                if (replay.Frame is { } f)
                {
                    Assert.That(f.Tick, Is.GreaterThanOrEqualTo(last));
                    if (f.Tick != last) ticks++;
                    last = f.Tick;
                    _app.Trim.Show(f, m, 1 / 30f);
                    lit |= _app.Trim.Lit(f.Puck.X > 0 ? 1 : -1);
                    var at = cam.WorldToViewportPoint(view.Puck.position);
                    if (f.Scorer < 0) Assert.That(at.z > 0 && at.x > -0.1f && at.x < 1.1f && at.y > -0.1f && at.y < 1.1f, $"the puck is in the picture (it's at {at})");
                }
                seconds += 1 / 30f;
            }
            Assert.That(seconds, Is.InRange(1.5f, 12f), "seconds long");
            Assert.That(ticks, Is.GreaterThan(40));
            Assert.That(lit, "the goal light");
            Assert.That((m.Tick, m.StateHash()), Is.EqualTo((tick, hash)), "the match itself didn't move");
            _app.EndShow();
            Assert.That(_app.Replaying, Is.False);
        }

        [Test]
        public void PenaltyBoxesAndScoreboardsFollowTheGame()
        {
            var trim = _app.Trim;
            var boxed = 0;
            for (var n = 0; n < 900 && !_app.Match.IsOver; n++)
            {
                _app.Hurry(60);
                if (_app.PeriodOver) _app.Continue();
                var m = _app.Match;
                trim.Show(_app.Frame, m, 1);
                Assert.That(trim.InTheBox(Side.Home), Is.EqualTo(Mathf.Min(2, m.Home.Box.Count)));
                Assert.That(trim.InTheBox(Side.Away), Is.EqualTo(Mathf.Min(2, m.Away.Box.Count)));
                boxed += m.Home.Box.Count + m.Away.Box.Count;
            }
            Assert.That(boxed, Is.GreaterThan(0), "somebody sits");
            for (var i = 0; i < 200 && !trim.Reads.EndsWith(Hud.Clock(_app.Frame.ClockLeft)) && !trim.Reads.EndsWith("Final"); i++)
            {
                System.Threading.Thread.Sleep(10);
                trim.Show(_app.Frame, _app.Match, 0.01f);
            }
            Assert.That(trim.Reads, Does.StartWith($"{_app.Match.Away.Score} {_app.Match.Home.Score} "));
        }

        [Test]
        public void TheScorerPutsHisArmsUp()
        {
            var view = _root.GetComponentInChildren<MatchView>();
            var f = new MatchFrame();
            f.Capture(_app.Match);
            var who = System.Array.FindIndex(f.Players, p => p.OnIce);
            while (_app.Match.Players[who].IsGoalie || !f.Players[who].OnIce) who++;
            for (var i = 0; i < 60; i++) view.Apply(f, f, 1, dt: 1 / 60f);
            var before = view.Figure(who).Motion.BladeAt.y;
            f.Scorer = who;
            for (var i = 0; i < 60; i++) view.Apply(f, f, 1, dt: 1 / 60f);
            var motion = view.Figure(who).Motion;
            Assert.That(motion.BladeAt.y, Is.GreaterThan(before + 1), "his stick is in the air");
            Assert.That(motion.HandGap, Is.LessThan(0.25f), "in his hands");
        }

        [Test]
        public void AHandComesOffTheStickAndGoesBack()
        {
            var view = _root.GetComponentInChildren<MatchView>();
            var f = new MatchFrame();
            f.Capture(_app.Match);
            var who = System.Array.FindIndex(f.Players, p => p.OnIce);
            while (_app.Match.Players[who].IsGoalie || !f.Players[who].OnIce) who++;
            float Apart(float off)
            {
                f.Players[who].HandOff = off;
                for (var i = 0; i < 90; i++) view.Apply(f, f, 1, dt: 1 / 60f);
                Assert.That(view.Figure(who).Motion.HandGap, Is.LessThan(0.06f), "the other stays on it");
                return Vector3.Distance(view.Figure(who).Model.At(Bone.HandL), view.Figure(who).Model.At(Bone.HandR));
            }
            var both = Apart(0);
            Assert.That(both, Is.LessThan(0.58f), "the low one no more than halfway down the shaft");
            Assert.That(Apart(1), Is.GreaterThan(0.45f).And.GreaterThan(both + 0.1f));
            Assert.That(Apart(0), Is.EqualTo(both).Within(0.05f));
        }

        [Test]
        public void TheMixNeverGoesOverTheTop()
        {
            // A goal: three loud things at once.
            var gain = 1f;
            for (var block = 0; block < 20; block++)
            {
                var d = new float[2048];
                for (var i = 0; i < d.Length; i++) d[i] = 2.4f * Mathf.Sin(i * 0.05f + block);
                gain = Ceiling.Hold(d, 2, gain, 48000);
                Assert.That(d.Skip(200).Max(Mathf.Abs), Is.LessThan(0.96f));
            }
            Assert.That(gain, Is.EqualTo(0.94f / 2.4f).Within(0.01f));
            // And back to how it was, not at once.
            var quiet = new float[2048];
            Assert.That(gain = Ceiling.Hold(quiet, 2, gain, 48000), Is.LessThan(0.5f));
            for (var block = 0; block < 120; block++) gain = Ceiling.Hold(quiet, 2, gain, 48000);
            Assert.That(gain, Is.GreaterThan(0.99f));
        }

        [Test]
        public void TheRecordingsAreThereWithTheirCredits()
        {
            var takes = Resources.LoadAll<AudioClip>("Sounds");
            Assert.That(takes.Length, Is.GreaterThan(35));
            foreach (var c in takes)
            {
                Assert.That(System.Enum.TryParse<Sfx>(c.name.Split(' ')[0], out _), c.name);
                Assert.That(c.channels, Is.EqualTo(1));
                Assert.That(c.length, Is.InRange(0.12f, c.name.StartsWith("Murmur") || c.name.StartsWith("Cheer") ? 70 : 20));
            }
            Assert.That(Resources.Load<TextAsset>("Sounds/Credits").text, Does.Contain("freesound.org").And.Contain("public domain"));
        }

        [Test]
        public void EverySoundReachesTheAudioSystem()
        {
            var booth = SoundBooth.Build(_root.transform);
            booth.CollectAll();
            Assert.That(booth.Ready, Is.EqualTo(SoundBank.All.Length));
            Assert.That(booth.Recorded, Is.GreaterThanOrEqualTo(20));
            booth.Say(Sfx.Whistle, 1);
            booth.Tick(0.5, 1, 0.1f);
            Assert.That(booth.Started, Is.EqualTo(1));
            booth.Cut();
        }
    }
}
