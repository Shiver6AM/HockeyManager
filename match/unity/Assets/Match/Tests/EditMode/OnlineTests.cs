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
            _ui.Build(_app, new VisualElement(), new LeagueAccount(Path.Combine(_dir, "account")), new HockeyGM.Season.SaveFolder(Path.Combine(_dir, "leagues")));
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
            // (A league left open is closed, which takes a moment.)
            for (var n = 0; Directory.Exists(_dir); n++)
                try
                {
                    Directory.Delete(_dir, true);
                }
                catch (Exception e) when (n < 50 && e is IOException or UnauthorizedAccessException)
                {
                    System.Threading.Thread.Sleep(100);
                }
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
        private static string Seat(string side, string name, string code, string at, string kept = "", string place = "") =>
            $"{{\"side\":\"{side}\",\"position\":{(place == "" ? "null" : $"\"{place}\"")},\"keptFor\":{(kept == "" ? "null" : $"\"{kept}\"")},\"name\":{(name == "" ? "null" : $"\"{name}\"")},\"here\":{(name == "" ? "false" : "true")},\"code\":\"{code}\",\"addresses\":[{at}]}}";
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

        /// <summary>
        /// Stage S15: the league on this computer has its game played with a friend on the same team. Leaving before the end changes nothing, and
        /// what comes of it is the league's.
        /// </summary>
        [UnityTest]
        public IEnumerator ASoloLeaguesGameIsPlayedWithAFriend()
        {
            yield return SignedIn();
            Press(Find("Back"));
            Press(Find("Leagues"));
            yield return Until(() => Find("New league") != null, "the list");
            Press(Find("New league"));
            Press(Find("Make the league"));
            yield return Until(() => Find("pick HAL") != null, "teams to choose from");
            Press(Find("pick HAL"));
            yield return Until(() => Find("Manage this team") != null, "the team's page");
            Press(Find("Manage this team"));
            yield return Until(() => Find("Play it") != null || Find("Sim 1 day") is { enabledSelf: true }, "the home page");
            for (var i = 0; i < 10 && Find("Play it") == null; i++)
            {
                var day = _ui.Screens.Season.Overview.Day;
                Press(Find("Sim 1 day"));
                yield return Until(() => _ui.Screens.Season.Overview.Day > day && _ui.Screens.Season.League.Progress is not { Running: true } && _ui.Screens.Season.Page.Has, "a day");
                for (var n = 0; n < 5; n++) _ui.Tick(0.05f);
            }
            Press(Find("Play it"));
            yield return Until(() => Find("Drop the puck") != null, "who plays");
            Assert.That(_ui.Root.Query<Label>().ToList().Any(l => l.text == "Against"), Is.False, "nobody else has a team here");
            Press(Find("2 people"));
            string mine = null;
            yield return Until(() => Find("Open a room") != null, "the way to a room");
            mine = Words("tonight-when").Contains("at home") ? "home" : "away";
            _site.Data("online.open", Room(0, Seat(mine, "Pat", "00000000000000a1", ""), Seat(mine, "", "00000000000000b2", "")));
            _site.Data("online.look", Room(0, Seat(mine, "Pat", "00000000000000a1", ""), Seat(mine, "Sam", "00000000000000b2", At(_door))));
            Press(Find("Open a room"));
            yield return Until(() => Words("online-code") == "QWERTY", "the room");
            lock (_site.Asked) Assert.That(_site.Asked.Any(a => a.What.StartsWith("play.") && a.What != "play.link"), Is.False, "the website has nothing to do with this league");
            var room = (OnlineRoom)typeof(Screens).GetField("_room", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(_ui.Screens);
            _friend = new OnlineMatch(_door, new[] { new IPEndPoint(IPAddress.Loopback, room.Port) }, 0xb2);
            yield return Until(() => Find("Drop the puck") is { enabledSelf: true }, "Sam");
            Press(Find("Drop the puck"));
            yield return Until(() => _app.Online != null && _app.Match.PeriodTicks > 60 && _friend.Started, "the game");
            var setup = _app.Match.Setup;
            Assert.That((_app.League.Solo, setup.ControlledSide, setup.People.Count, setup.People[0].Name), Is.EqualTo((true, mine, 2, "Pat")));
            Assert.That(_friend.Game.Match.Setup.Seed, Is.EqualTo(setup.Seed));
            _ui.Screens.Leave();
            Assert.That(_ui.Screens.Open, Is.EqualTo(Screens.Page.Season));
            yield return Until(() => Find("Play it") != null, "the same game again");

            // What the two of them make of it counts as the manager's own. (Here the rest is played by the computer.)
            var end = new HockeyGM.Match.Sim.Match(setup, MatchOptions.Default);
            var (ai, input) = (new HockeyGM.Match.AI.TeamAI(end), new TickInput());
            for (var t = 0; t < 400000 && !end.IsOver; t++)
            {
                ai.Produce(end, input);
                end.Step(input);
            }
            Assert.That(end.IsOver);
            var result = ResultBuilder.Build(end);
            _ui.Screens.Book(result);
            var booking = (System.Threading.Tasks.Task)typeof(Screens).GetField("_booking", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(_ui.Screens);
            yield return Until(() => booking.IsCompleted, "the result to be booked"); // (asked straight away, the league may answer before it has it)
            var home = _ui.Screens.Season.League.Home();
            yield return Until(() => home.IsCompleted, "the league to have it");
            Assert.That((home.Result.Own.Done, home.Result.Own.HomeScore), Is.EqualTo((true, (double)result.HomeScore)));
        }

        /// <summary>And in a friends' league the other manager is waiting in a room to play you: one press, and your computer sends the result too.</summary>
        [UnityTest]
        public IEnumerator TheOtherManagersInvitationIsOnePress()
        {
            var league = HockeyGM.Season.LeagueMaker.Create(new HockeyGM.Season.NewLeague { Seed = 5, Name = "Thursday", Start = "season" });
            var game = league.Schedule.First(g => g.Day == league.Day);
            league.Teams[game.Away].Controller = new HockeyGM.Season.TeamController { Kind = "human", UserId = "another" };
            league.Teams[game.Home].Controller = new HockeyGM.Season.TeamController { Kind = "human", UserId = "me" };
            string About(int version, string next) => $"\"about\":{{\"version\":{version},\"now\":1000,\"name\":\"Thursday\",\"inviteCode\":\"ABC\",\"commissioner\":false,\"canAdvance\":false,\"ready\":false,"
                + $"\"early\":false,\"nextAdvanceAt\":null,\"unread\":0,\"members\":[{{\"name\":\"Sam\",\"teamId\":\"{game.Away}\",\"ready\":false,\"me\":false}},{{\"name\":\"Pat\",\"teamId\":\"{game.Home}\",\"ready\":false,\"me\":true}}],"
                + $"\"playing\":[],\"next\":{{\"gameId\":{game.Id},\"rival\":\"Sam\",{next}}},\"job\":null}}";
            var text = Newtonsoft.Json.JsonConvert.SerializeObject(HockeyGM.Season.LeagueFile.ToJson(league));
            _site.Data("play.mine", "{\"leagues\":[]}");
            _site.Data("leagues.mine", "[]");
            _site.Data("leagues.join", "{\"id\":\"F1\"}");
            _site.Answers["/api/leagues/F1/mirror"] = (200, $"{{\"pieces\":[\"a\"],\"text\":{{\"a\":{text}}},{About(1, "\"state\":\"invited\",\"why\":\"Sam wants to play this one against you, online\",\"online\":false,\"room\":\"QWERTY\"")}}}");
            Press(Find("Friends' leagues"));
            _ui.Root.Q<TextField>("website").value = _site.Url;
            _ui.Root.Q<TextField>("code").value = "abcd-2345";
            Press(Find("Sign in"));
            yield return Until(() => Find("Join with a code") != null, "signing in");
            Press(Find("Join with a code"));
            _ui.Root.Q<TextField>("invite").value = "ABC";
            Press(Find("Join"));
            yield return Until(() => Find("Join Sam") != null, "the invitation");
            StringAssert.Contains("Sam wants to play this one", Words("own-words"));

            var setup = Teams.Load().Exhibition(0, 1);
            setup.ControlledSide = null;
            setup.People = new System.Collections.Generic.List<HockeyGM.Match.Contract.Person> { new() { Side = "away", Name = "Sam" }, new() { Side = "home" } };
            _friend = new OnlineMatch(_door, setup, 0, new ulong[] { 1, 0xb2 });
            var there = Room(1, Seat("away", "Sam", "00000000000000a1", At(_door)), Seat("home", "Pat", "00000000000000b2", "", "Pat")).Replace("\"seat\":1", $"\"seat\":1,\"league\":{{\"leagueId\":\"F1\",\"gameId\":{game.Id},\"name\":\"Thursday\"}}");
            _site.Data("online.join", there);
            _site.Data("online.look", there);
            Press(Find("Join Sam"));
            yield return Until(() => _friend.Here(1) && Words("online-state").Contains("Connected"), "getting in");
            _friend.Start();
            yield return Until(() => _app.Online != null && _app.Match.PeriodTicks > 30, "the game");
            Assert.That((_app.League.LeagueId, (double)_app.League.GameId, _app.League.Solo, _app.You), Is.EqualTo(("F1", game.Id, false, Side.Home)));
            _friend.Leave();
            yield return Until(() => _ui.Screens.Open == Screens.Page.Season, "back in the league when Sam goes");

            // It has been played, and Sam's result came first.
            _site.Answers["/api/leagues/F1/mirror"] = (200, $"{{\"pieces\":null,\"text\":{{}},{About(1, "\"state\":\"agree\",\"why\":\"Played. Sam's result is 3-2 for you\",\"online\":false,\"room\":null")}}}");
            _site.Data("play.answer", "{\"ok\":true}");
            _site.Data("play.release", "{\"ok\":true}");
            Press(Find("Not this time") ?? Find("That's right"));
            yield return Until(() => Find("That's right") != null, "the result");
            StringAssert.Contains("3-2 for you", Words("own-words"));
            Press(Find("That's right"));
            yield return Until(() => _site.Asked.Any(a => a.What == "play.answer"), "the answer");
            lock (_site.Asked) StringAssert.Contains("\"agreed\":true", _site.Asked.Last(a => a.What == "play.answer").Body);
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
            StringAssert.Contains("Free", Words("online-state"));
            StringAssert.Contains("The computer", Words("league-game"));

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

        /// <summary>
        /// Somebody who closed the program in the lobby isn't waited for; and when they're back, the place has another invitation. Meanwhile
        /// the game goes on while its window isn't the one in front.
        /// </summary>
        [UnityTest]
        public IEnumerator NobodyWaitsForSomebodyWhoClosedTheGame()
        {
            var (background, rivals) = (Application.runInBackground, Prefs.Rivals);
            void Against(int people) => (Prefs.ReadOnly, Prefs.Rivals, Prefs.ReadOnly) = (false, people, true);
            Against(2);
            try
            {
                yield return SignedIn();
                string Now(string sam, string code) => Room(0, Seat("home", "Pat", "00000000000000a1", ""), Seat("away", sam, code, At(_door)),
                    Seat("away", "Alex", "00000000000000c3", "").Replace("\"here\":true", "\"here\":false"));
                _site.Data("online.open", Now("Sam", "00000000000000b2"));
                _site.Data("online.look", Now("Sam", "00000000000000b2"));
                Press(Find("Open a room"));
                yield return Until(() => Words("online-code") == "QWERTY", "the room");
                Assert.That(Application.runInBackground, Is.True);
                StringAssert.Contains("Gone quiet", Words("online-state"));
                var room = (OnlineRoom)typeof(Screens).GetField("_room", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(_ui.Screens);
                Assert.That((room.Match.Game.People.Count, room.Ready), Is.EqualTo((3, false)));
                _friend = new OnlineMatch(_door, new[] { new IPEndPoint(IPAddress.Loopback, room.Port) }, 0xb2);
                yield return Until(() => Find("Drop the puck").enabledSelf, "Sam, and not Alex");

                // Sam goes, and somebody else has the place.
                _friend.Leave();
                _friend = null;
                _site.Data("online.look", Now("Kim", "00000000000000d4"));
                yield return Until(() => !Find("Drop the puck").enabledSelf, "Sam to be gone");
                using var door = new Door();
                _friend = new OnlineMatch(door, new[] { new IPEndPoint(IPAddress.Loopback, room.Port) }, 0xd4);
                yield return Until(() => Find("Drop the puck").enabledSelf, "Kim");
                Press(Find("Drop the puck"));
                yield return Until(() => _app.Online != null && _app.Match.PeriodTicks > 60 && _friend.Started, "the game");
                _ui.Screens.Leave();
                Assert.That(Application.runInBackground, Is.EqualTo(background));
            }
            finally
            {
                Against(rivals);
            }
        }

        [UnityTest]
        public IEnumerator AFriendsGameIsJoinedWithACode()
        {
            var setup = Teams.Load().Exhibition(0, 1);
            setup.ControlledSide = null;
            setup.Rules.PeriodSeconds = 60;
            setup.People = new System.Collections.Generic.List<HockeyGM.Match.Contract.Person> { new() { Side = "home" }, new() { Side = "home" }, new() { Side = "away" }, new() { Side = "away" } };
            _friend = new OnlineMatch(_door, setup, 0, new ulong[] { 1, 0xb2, 0xc3, 0xd4 });
            yield return SignedIn();
            _site.No("online.join", 400, "There's no game with that code. It may have ended.");
            _ui.Root.Q<TextField>("room").value = "abcdef";
            Press(Find("Join"));
            yield return Until(() => Words("league-note").Contains("no game with that code"), "the refusal");

            var host = Seat("home", "Sam", "00000000000000a1", At(_door));
            var there = Room(1, host, Seat("home", "Pat", "00000000000000b2", ""), Seat("away", "", "", ""), Seat("away", "", "", "", "Lou"));
            _site.Data("online.join", there);
            _site.Data("online.look", there);
            _ui.Root.Q<TextField>("room").value = "qwe-rty";
            Press(Find("Join"));
            yield return Until(() => _friend.Here(1) && Words("online-state").Contains("Connected"), "getting in");
            Assert.That(Words("league-game"), Is.EqualTo("Sam\nPat (you)\nThe computer\nLou"));

            // Another place is free: he takes it, and is somebody else to the host. The one kept for Lou he can't have.
            Assert.That((Find("Take 2") != null, Find("Take 3")), Is.EqualTo((true, (Button)null)));
            var moved = Room(2, host, Seat("home", "", "", ""), Seat("away", "Pat", "00000000000000c3", ""), Seat("away", "", "", "", "Lou"));
            _site.Data("online.sit", moved);
            _site.Data("online.look", moved);
            Press(Find("Take 2"));
            yield return Until(() => _friend.Here(2) && !_friend.Here(1) && Words("online-state").Contains("Connected"), "the other place");
            _site.Data("online.sit", there);
            _site.Data("online.look", there);
            Press(Find("Take 1"));
            yield return Until(() => _friend.Here(1) && !_friend.Here(2) && Words("online-state").Contains("Connected"), "the first place again");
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
