using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HockeyGM.Match;
using HockeyGM.Match.Contract;
using HockeyGM.Match.Sim;
using HockeyGM.Match.View;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;

namespace HockeyGM.Game.Tests
{
    /// <summary>The evening before a game: warming up, the people, the lights, the players coming out and the two goalies.</summary>
    public sealed class PreGameTests
    {
        private GameObject _root;
        private MatchApp _app;
        private GameUi _ui;
        private Camera _camera;

        [SetUp]
        public void SetUp()
        {
            Prefs.ReadOnly = true;
            _root = new GameObject("Evening test");
            _app = _root.AddComponent<MatchApp>();
            typeof(MatchApp).GetMethod("Awake", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(_app, null);
            (_app.Showtime, _app.EveningOf) = (true, 0);
            _ui = _root.AddComponent<GameUi>();
            _ui.Build(_app, new VisualElement());
            _ui.Screens.Close();
            _camera = Camera.main;
        }

        [TearDown]
        public void TearDown()
        {
            _app.Stop();
            Object.DestroyImmediate(_root);
            Prefs.ReadOnly = false;
        }

        private static MatchSetup Setup(bool played)
        {
            var s = ContractJson.ReadSetup(Fixtures.All()[0].Text);
            if (!played) return s;
            s.Home.Record = new TeamRecord { W = 31, L = 14, Otl = 5 };
            s.Away.Record = new TeamRecord { W = 24, L = 20, Otl = 6 };
            foreach (var p in s.Home.Players.Concat(s.Away.Players))
                p.Season = p.IsGoalie ? new SeasonLine { Gp = 34, W = 21, L = 9, Otl = 3, So = 4, Sa = 1000, Ga = 82, Toi = 34 * 3600 } : new SeasonLine { Gp = 50, G = 20, A = 31 };
            return s;
        }

        private void Start(bool played = true)
        {
            _app.NextSetup = Setup(played);
            _app.StartLive(false);
        }

        /// <summary>Whether he's in the picture, his chest at least.</summary>
        private bool Seen(PlayerFrame p)
        {
            var at = _camera.WorldToViewportPoint(Coords.ToUnity(p.Position) + Vector3.up * 1.1f);
            return at.z > 0.5f && at.x is > 0.02f and < 0.98f && at.y is > 0.02f and < 0.98f;
        }

        [Test]
        public void EveryPartHasSomethingInItAndTheGameHasntBegun()
        {
            Start();
            var (m, show) = (_app.Match, _app.Evening);
            var (tick, at) = (m.Tick, m.Players.Select(p => p.Position).ToArray());
            var (men, looks, parts, words) = (new Dictionary<PreGame.Part, int>(), new Dictionary<PreGame.Part, int>(), new List<PreGame.Part>(), new List<string>());
            Assert.That(show.Seconds, Is.InRange(45, 75), "all of it is about a minute");
            for (var t = 0; t < 80 * 30 && !show.Over; t++)
            {
                show.Step(_camera, 1 / 30f);
                if (show.Over) break;
                _ui.Tick(1 / 30f);
                if (parts.Count == 0 || parts[parts.Count - 1] != show.Now) parts.Add(show.Now);
                looks[show.Now] = looks.TryGetValue(show.Now, out var n) ? n + 1 : 1;
                if (show.Frame.Players.Any(p => p.OnIce && Seen(p))) men[show.Now] = men.TryGetValue(show.Now, out n) ? n + 1 : 1;
                if (_ui.Hud.Evening.Words != "") words.Add(_ui.Hud.Evening.Words);
                if (show.Now is PreGame.Part.Tunnel or PreGame.Part.Faceoff) continue;
                foreach (var p in show.Frame.Players.Where(p => p.OnIce))
                    Assert.That(HockeyGM.Match.Rink.RinkGeometry.Contains(p.Position, 0.3), $"{show.Now}: nobody's in the boards");
            }
            Assert.That(parts, Is.EqualTo(new[] { PreGame.Part.Building, PreGame.Part.Warmup, PreGame.Part.Crowd, PreGame.Part.Dark, PreGame.Part.Tunnel, PreGame.Part.Entrance, PreGame.Part.Lineups, PreGame.Part.Goalies, PreGame.Part.Faceoff }));
            foreach (var (part, share) in new[] { (PreGame.Part.Building, 0.95f), (PreGame.Part.Warmup, 0.95f), (PreGame.Part.Entrance, 0.85f), (PreGame.Part.Lineups, 0.95f), (PreGame.Part.Goalies, 0.99f), (PreGame.Part.Faceoff, 0.6f) })
                Assert.That(men.TryGetValue(part, out var seen) ? seen / (float)looks[part] : 0, Is.GreaterThanOrEqualTo(share), $"somebody in the picture: {part}");
            Assert.That(m.Tick, Is.EqualTo(tick));
            Assert.That(m.Players.Select(p => p.Position), Is.EqualTo(at), "nobody in the real game has moved");
            // Six names as they come out, both lineups, and both goalies' seasons.
            foreach (var i in show.Six(Side.Home)) Assert.That(words.Any(w => w.Contains($"{m.Players[i].Setup.FirstName} {m.Players[i].Setup.LastName} |")), m.Players[i].Setup.LastName);
            foreach (var g in new[] { m.Home.Goalie, m.Away.Goalie }) Assert.That(words, Does.Contain($"{m.Players[g].Setup.FirstName} {m.Players[g].Setup.LastName}: Record 21-9-3, Goals against 2.41, Saves .918, Shutouts 4"));
            Assert.That(words.Any(w => w.Contains("31-14-5")), "the home team's record");
        }

        [Test]
        public void TheManNamedInTheLineupIsTheOneInThePicture()
        {
            Start();
            var show = _app.Evening;
            while (show.Now != PreGame.Part.Lineups) show.Next();
            for (var t = 0; t < 6.8f * 30; t++)
            {
                show.Step(_camera, 1 / 30f);
                var at = _camera.WorldToViewportPoint(Coords.ToUnity(show.Frame.Players[show.Named].Position) + Vector3.up * 1.75f);
                Assert.That(at.z > 0 && at.x is > 0.02f and < 0.68f && at.y is > 0.1f and < 0.98f, $"his face, clear of the list: {at} at {show.Age:0.0}");
            }
        }

        [Test]
        public void WithoutASeasonAGoalieIsWhatHesGoodAt()
        {
            Start(played: false);
            var (m, show) = (_app.Match, _app.Evening);
            while (show.Now != PreGame.Part.Goalies) show.Next();
            show.Step(_camera, 0.02f);
            _ui.Tick(0.02f);
            var g = m.Players[m.Away.Goalie].Setup;
            Assert.That(_ui.Hud.Evening.Words, Does.StartWith($"{g.FirstName} {g.LastName}: Reflexes {g.Goalie.Reflexes:0}, "));
            Assert.That(PreGameHud.Record(m.Setup.Home), Is.Empty);
        }

        /// <summary>Whenever it's cut short, the building is as it was: lit, with the men on the benches and the puck on the ice.</summary>
        [Test]
        public void HoweverItEndsTheLightsAreOnAgain([Values(0, 3, 4, 5, 6, 7, 8)] int part)
        {
            Start();
            var show = _app.Evening;
            var arena = _root.GetComponentInChildren<ArenaView>(true);
            var suns = Object.FindObjectsByType<Light>(FindObjectsSortMode.None).Where(l => l.type == LightType.Directional).ToArray();
            while ((int)show.Now < part) show.Next();
            for (var k = 0; k < 60; k++) show.Step(_camera, 1 / 30f);
            if (part is 3 or 5 or 6 or 7) Assert.That(arena.House, Is.LessThan(0.3f), "dark");
            _app.EndShow();
            Assert.That(_app.Opening, Is.False);
            Assert.That(_app.Evening, Is.Null);
            Assert.That(arena.House, Is.EqualTo(1));
            Assert.That(suns.Any(l => l.enabled && l.intensity > 1.5f), "the lamps are up");
            Assert.That(_root.GetComponentsInChildren<Transform>(true).Any(t => t.name is "Light show" or "Warm-up pucks"), Is.False);
            Assert.That(_root.GetComponentsInChildren<Transform>(true).Where(t => t.name.StartsWith("Bench 0")).All(t => t.gameObject.activeSelf));
            _app.Hurry(30);
            Assert.That(_app.Match.Tick, Is.GreaterThan(0));
        }

        [Test]
        public void ItCanBeShortOrOnlyTheCard()
        {
            _app.EveningOf = 1;
            Start();
            Assert.That(_app.Evening.Now, Is.EqualTo(PreGame.Part.Dark));
            Assert.That(_app.Evening.Seconds, Is.LessThan(30));
            _app.Stop();
            _app.EveningOf = 2;
            Start();
            Assert.That((_app.Evening.Now, _app.Evening.Seconds), Is.EqualTo((PreGame.Part.Faceoff, 6f)));
            _ui.Tick(0.02f);
            Assert.That(_ui.Hud.ShowsCard);
            _app.Stop();
            // And nothing before a practice.
            _app.EveningOf = 0;
            _app.StartLive(true);
            Assert.That(_app.Evening, Is.Null);
        }
    }
}
