using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using HockeyGM.Match;
using HockeyGM.Match.Online;
using HockeyGM.Match.Sim;
using HockeyGM.Match.View;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace HockeyGM.Game.Tests
{
    /// <summary>Stage S13: a room opened and joined from the screens, and a match played over this computer's own network.</summary>
    public sealed class OnlineTests
    {
        private GameObject _root;
        private MatchApp _app;
        private GameUi _ui;
        private string _dir;
        private LeagueTests.Website _site;
        private Door _door;
        private OnlineMatch _friend;
        private string[] _tellers;

        [SetUp]
        public void SetUp()
        {
            Prefs.ReadOnly = true;
            Device.Use(pad: false);
            (_tellers, OnlineRoom.Tellers) = (OnlineRoom.Tellers, Array.Empty<string>());
            _dir = Path.Combine(Path.GetTempPath(), "hgm-online-" + Guid.NewGuid().ToString("N"));
            _site = new LeagueTests.Website();
            _site.Data("play.link", "{\"token\":\"secret-token\",\"displayName\":\"Pat\"}");
            _site.Data("online.leave", "null");
            _root = new GameObject("Online test");
            _app = _root.AddComponent<MatchApp>();
            typeof(MatchApp).GetMethod("Awake", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(_app, null);
            _app.RecordTo = Path.Combine(_dir, "games");
            _ui = _root.AddComponent<GameUi>();
            _ui.Build(_app, new VisualElement(), new LeagueAccount(Path.Combine(_dir, "account")));
            _ui.Screens.Go(Screens.Page.Main);
            _door = new Door();
        }

        [TearDown]
        public void TearDown()
        {
            _ui.Screens.Quit();
            _app.Stop();
            _friend?.Dispose();
            _friend = null;
            _door.Dispose();
            Object.DestroyImmediate(_root);
            _site.Dispose();
            OnlineRoom.Tellers = _tellers;
            Prefs.ReadOnly = false;
            if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
        }

        private Button Find(string name) => _ui.Root.Query<Button>().ToList().Find(b => b.name == name || b.text == name);
        private string Words(string cls) => string.Join("\n", _ui.Root.Query<Label>(className: cls).ToList().Select(l => l.text));

        private static void Press(Button b)
        {
            Assert.That(b, Is.Not.Null);
            using var e = NavigationSubmitEvent.GetPooled();
            e.target = b;
            typeof(Clickable).GetMethod("SimulateSingleClick", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(b.clickable, new object[] { e, 0 });
        }

        /// <summary>A sixtieth of a second on both computers.</summary>
        private void Frame()
        {
            if (_app.Online != null) typeof(MatchApp).GetMethod("OnlineUpdate", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(_app, new object[] { (float)CoreInfo.Dt });
            _ui.Tick((float)CoreInfo.Dt);
            if (_friend == null) return;
            _friend.Listen(CoreInfo.Dt);
            if (_friend.Started) _friend.Tick(Pad.Of(new PadState { Move = new HockeyGM.Match.Maths.Vec2(1, 0) }, false));
        }

        private IEnumerator Until(Func<bool> done, string what)
        {
            var end = DateTime.UtcNow.AddSeconds(40);
            while (!done())
            {
                Assert.That(DateTime.UtcNow, Is.LessThan(end), "waited too long for " + what);
                for (var i = 0; i < 4 && !done(); i++) Frame();
                yield return null;
            }
        }

        private string At(Door d) => $"\"127.0.0.1:{d.Port}\"";
        private static string Seat(string side, string name, string code, string at) =>
            $"{{\"side\":\"{side}\",\"position\":null,\"name\":{(name == "" ? "null" : $"\"{name}\"")},\"here\":{(name == "" ? "false" : "true")},\"code\":\"{code}\",\"addresses\":[{at}]}}";
        private static string Room(int seat, params string[] seats) => $"{{\"room\":\"QWERTY\",\"seat\":{seat},\"seats\":[{string.Join(",", seats)}]}}";

        private IEnumerator SignedIn()
        {
            Press(Find("Play online"));
            _ui.Root.Q<TextField>("website").value = _site.Url;
            _ui.Root.Q<TextField>("code").value = "abcd-2345";
            Press(Find("Sign in"));
            yield return Until(() => Find("Open a room") != null, "signing in");
        }

        [UnityTest]
        public IEnumerator AFriendsLeagueIsJoinedWithItsCodeAndRunHere()
        {
            var league = HockeyGM.Season.LeagueMaker.Create(new HockeyGM.Season.NewLeague { Seed = 5, Name = "Thursday", Start = "season" });
            league.Teams["ATL"].Controller = new HockeyGM.Season.TeamController { Kind = "human", UserId = "another" };
            league.Teams["HAL"].Controller = new HockeyGM.Season.TeamController { Kind = "human", UserId = "me" };
            string About(int version, bool ready) => $"\"about\":{{\"version\":{version},\"now\":1000,\"name\":\"Thursday\",\"inviteCode\":\"ABC\",\"commissioner\":false,\"canAdvance\":false,\"ready\":{(ready ? "true" : "false")},"
                + "\"early\":false,\"nextAdvanceAt\":null,\"unread\":0,\"members\":[{\"name\":\"Sam\",\"teamId\":\"ATL\",\"ready\":false,\"me\":false},{\"name\":\"Pat\",\"teamId\":\"HAL\",\"ready\":false,\"me\":true}],"
                + "\"playing\":[],\"next\":null,\"job\":null}";
            var text = Newtonsoft.Json.JsonConvert.SerializeObject(HockeyGM.Season.LeagueFile.ToJson(league));
            _site.Data("play.mine", "{\"leagues\":[]}");
            _site.Data("leagues.mine", "[]");
            _site.Data("leagues.join", "{\"id\":\"F1\"}");
            _site.Data("sim.setReady", "{\"ok\":true}");
            _site.Answers["/api/leagues/F1/mirror"] = (200, $"{{\"pieces\":[\"a\"],\"text\":{{\"a\":{text}}},{About(1, false)}}}");

            Press(Find("Friends' leagues"));
            _ui.Root.Q<TextField>("website").value = _site.Url;
            _ui.Root.Q<TextField>("code").value = "abcd-2345";
            Press(Find("Sign in"));
            yield return Until(() => Find("Join with a code") != null, "signing in");
            Press(Find("Join with a code"));
            _ui.Root.Q<TextField>("invite").value = " ABC ";
            Press(Find("Join"));
            yield return Until(() => Find("I'm ready") != null, "the league");
            lock (_site.Asked) StringAssert.Contains("\"ABC\"", _site.Asked.Last(a => a.What == "leagues.join").Body);
            StringAssert.Contains("Not ready yet: Sam.", Words("home-waits"));
            Assert.That(Find("Watch"), Is.Null, "those are watched on the website");

            // Saying so is asked of the website, and what it answers is what's shown.
            _site.Answers["/api/leagues/F1/mirror"] = (200, $"{{\"pieces\":null,\"text\":{{}},{About(1, true)}}}");
            Press(Find("I'm ready"));
            yield return Until(() => Find("Not ready after all") != null, "being ready");
            lock (_site.Asked) Assert.That(_site.Asked.Any(a => a.What == "sim.setReady"));
        }

        [UnityTest]
        public IEnumerator ARoomIsOpenedAndTheGamePlayedWithAFriend()
        {
            yield return SignedIn();
            _site.Data("online.open", Room(0, Seat("home", "Pat", "00000000000000a1", ""), Seat("away", "", "00000000000000b2", "")));
            _site.Data("online.look", Room(0, Seat("home", "Pat", "00000000000000a1", ""), Seat("away", "", "00000000000000b2", "")));
            Press(Find("Open a room"));
            yield return Until(() => Words("online-code") == "QWERTY", "the room");
            Assert.That(Find("Drop the puck").enabledSelf, Is.False, "nobody to play yet");
            StringAssert.Contains("Waiting for them", Words("online-state"));

            // Sam joins.
            _site.Data("online.look", Room(0, Seat("home", "Pat", "00000000000000a1", ""), Seat("away", "Sam", "00000000000000b2", At(_door))));
            var room = (OnlineRoom)typeof(Screens).GetField("_room", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(_ui.Screens);
            _friend = new OnlineMatch(_door, new[] { new IPEndPoint(IPAddress.Loopback, room.Port) }, 0xb2);
            yield return Until(() => Find("Drop the puck").enabledSelf, "Sam");
            StringAssert.Contains("Sam", Words("league-game"));
            Press(Find("Drop the puck"));
            yield return Until(() => _app.Match != null && _app.Online != null && _app.Match.PeriodTicks > 60 && _friend.Started, "the game");
            Assert.That((_ui.Screens.Open, _app.Current, _app.Controlled >= 0), Is.EqualTo((Screens.Page.None, MatchApp.Mode.Live, true)));
            var others = _root.GetComponentInChildren<MatchView>().Others;
            Assert.That(others.Single().Name, Is.EqualTo("Sam"));

            // Either can pause it, and the other is told who.
            _friend.Pauses = true;
            yield return Until(() => Words("hud-waiting") == "Sam has paused the game", "Sam's pause");
            var at = _app.Match.Tick;
            for (var i = 0; i < 30; i++) Frame();
            Assert.That(_app.Match.Tick, Is.EqualTo(at));
            _friend.Pauses = false;
            yield return Until(() => _app.Match.Tick > at && Words("hud-waiting") == "", "going on");
            _ui.Screens.Escape();
            _app.Paused = true;
            yield return Until(() => _friend.Halt == Halt.Paused && _friend.Who == 0, "his own pause");
            Press(Find("Leave the game"));
            yield return Until(() => _friend.Trouble != null, "Sam hears it's over");
            Assert.That((_ui.Screens.Open, _app.Online), Is.EqualTo((Screens.Page.Main, (OnlineRoom)null)));
        }

        [UnityTest]
        public IEnumerator AFriendsGameIsJoinedWithACode()
        {
            var setup = Teams.Load().Exhibition(0, 1);
            setup.ControlledSide = null;
            setup.Rules.PeriodSeconds = 60;
            setup.People = new System.Collections.Generic.List<HockeyGM.Match.Contract.Person> { new() { Side = "home" }, new() { Side = "home" } };
            _friend = new OnlineMatch(_door, setup, 0, new ulong[] { 1, 0xb2 });
            yield return SignedIn();
            _site.No("online.join", 400, "There's no game with that code. It may have ended.");
            _ui.Root.Q<TextField>("room").value = "abcdef";
            Press(Find("Join"));
            yield return Until(() => Words("league-note").Contains("no game with that code"), "the refusal");

            var there = Room(1, Seat("home", "Sam", "00000000000000a1", At(_door)), Seat("home", "Pat", "00000000000000b2", ""));
            _site.Data("online.join", there);
            _site.Data("online.look", there);
            _ui.Root.Q<TextField>("room").value = "qwe-rty";
            Press(Find("Join"));
            yield return Until(() => _friend.Here(1) && Words("online-state").Contains("Connected"), "getting in");
            StringAssert.Contains("both on the same team", Words("dim"));
            _friend.Start();
            yield return Until(() => _app.Online != null && _app.Match.PeriodTicks > 120, "the game");
            Assert.That((_app.You, _app.Person.Side), Is.EqualTo((Side.Home, Side.Home)));

            // Between periods it waits for both of them.
            yield return Until(() => _ui.Screens.Open == Screens.Page.Intermission, "the first period's end");
            yield return Until(() => _friend.Halt == Halt.Paused, "the host waiting");
            Press(Find("Next period"));
            var at = _app.Match.Tick;
            yield return Until(() => _app.Match.Tick > at + 60, "the second");
            _friend.Leave();
            yield return Until(() => _ui.Screens.Open == Screens.Page.Main, "the end of it");
            StringAssert.Contains("host has left", Words("menu-status"));
        }
    }
}
