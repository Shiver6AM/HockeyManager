using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using HockeyGM.Match;
using HockeyGM.Match.Online;
using HockeyGM.Match.Scripted;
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
        private PretendRelay _relay;
        private RelayDesk.Http _http;
        /// <summary>The friend's side of a room: his way to the relay, the room if he hosts, and his questions if he doesn't.</summary>
        private Relay _way;
        private Lobby _lobby;
        private Caller _caller;

        [SetUp]
        public void SetUp()
        {
            Prefs.ReadOnly = true;
            Device.Use(pad: false);
            (_tellers, OnlineRoom.Tellers) = (OnlineRoom.Tellers, Array.Empty<string>());
            _relay = new PretendRelay();
            (_http, OnlineRoom.Http) = (OnlineRoom.Http, (m, u, h, b) => _relay.Web(m, u, h, b));
            (_way, _lobby, _caller) = (null, null, null);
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
            OnlineRoom.Http = _http;
            _relay.Dispose();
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
            _relay.Step(CoreInfo.Dt);
            _caller?.Wait(CoreInfo.Dt);
            _lobby?.Wait(CoreInfo.Dt);
            if (_friend == null)
            {
                _way?.Listen(CoreInfo.Dt, (_, _) => false);
                if (_way != null) _door.Listen((_, _) => { });
                return;
            }
            if (_lobby != null)
            {
                var seats = _lobby.News().Seats;
                for (var i = 1; i < seats.Count; i++) _friend.Reach(i, seats[i].At, seats[i].Code);
            }
            _friend.Listen(CoreInfo.Dt);
            if (_friend.Started) _friend.Tick(Pad.Of(new PadState { Move = new HockeyGM.Match.Maths.Vec2(1, 0) }, false));
        }

        private IEnumerator Until(Func<bool> done, string what)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            for (var gone = 0.0; !done();)
            {
                Assert.That(clock.Elapsed.TotalSeconds, Is.LessThan(40), "waited too long for " + what);
                for (var i = 0; i < 4 && !done(); i++)
                {
                    // (Getting into a room goes by the real clock. The relay forgets whoever says nothing for ten seconds, so until he's in, its time
                    // mustn't run ahead of that: an editor with nothing else to do goes round hundreds of times a second.)
                    if (_app.Online == null && gone > clock.Elapsed.TotalSeconds) break;
                    Frame();
                    gone += CoreInfo.Dt;
                }
                yield return null;
            }
        }

        private static T Now<T>(System.Threading.Tasks.Task<T> t) => t.IsCompleted ? t.Result : throw new InvalidOperationException("it isn't there at once");

        /// <summary>A friend types the code and has a place. His router lets nobody in, so it all goes by the relay, unless he's to be found.</summary>
        private IEnumerator Comes(string code, string name, bool found = false)
        {
            var place = Now(_relay.Desk().Join(code));
            _way = new Relay(_door.To(place.At), place);
            var caller = _caller = new Caller(_way.ToHost, place.Person, name);
            _way.Desk = (p, _) => caller.Hear(p);
            var asked = caller.Join(found ? new[] { new IPEndPoint(IPAddress.Loopback, _door.Port) } : Array.Empty<IPEndPoint>());
            yield return Until(() => asked.IsCompleted, name + "'s place");
            var news = asked.Result;
            _friend = new OnlineMatch(_door, found ? news.Seats[0].At : new System.Collections.Generic.List<IPEndPoint>(), news.Seats[news.Seat].Code) { Relay = _way };
        }

        /// <summary>A friend has a room of his own. Returns its code.</summary>
        private string Hosts(HockeyGM.Match.Contract.MatchSetup setup)
        {
            var place = Now(_relay.Desk().Open(8, "us-east1"));
            _lobby = new Lobby(place.Code, "Sam", setup.People.Select(p => (p.Side, p.Position)));
            _way = new Relay(_door.To(place.At), place) { Desk = _lobby.Hear };
            _friend = new OnlineMatch(_door, setup, 0, _lobby.News().Seats.Select(x => x.Code).ToList()) { Relay = _way };
            return place.Code;
        }

        private string At(Door d) => $"\"127.0.0.1:{d.Port}\"";
        private static string Seat(string side, string name, string code, string at, string kept = "", string place = "") =>
            $"{{\"side\":\"{side}\",\"position\":{(place == "" ? "null" : $"\"{place}\"")},\"keptFor\":{(kept == "" ? "null" : $"\"{kept}\"")},\"name\":{(name == "" ? "null" : $"\"{name}\"")},\"here\":{(name == "" ? "false" : "true")},\"code\":\"{code}\",\"addresses\":[{at}]}}";
        private static string Room(int seat, params string[] seats) => $"{{\"room\":\"QWERTY\",\"seat\":{seat},\"seats\":[{string.Join(",", seats)}]}}";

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
            Assert.That(Find("Watch in 3D"), Is.Null, "only one's own game is, there");

            // Saying so is asked of the website, and what it answers is what's shown.
            _site.Answers["/api/leagues/F1/mirror"] = (200, $"{{\"pieces\":null,\"text\":{{}},{About(1, true)}}}");
            Press(Find("I'm ready"));
            yield return Until(() => Find("Not ready after all") != null, "being ready");
            lock (_site.Asked) Assert.That(_site.Asked.Any(a => a.What == "sim.setReady"));
        }

        /// <summary>Whoever made a friends' league looks after who's in it, when it moves on, and what's traded.</summary>
        [UnityTest]
        public IEnumerator TheCommissionerLooksAfterAFriendsLeague()
        {
            var league = HockeyGM.Season.LeagueMaker.Create(new HockeyGM.Season.NewLeague { Seed = 5, Name = "Thursday", Start = "season" });
            league.Teams["ATL"].Controller = new HockeyGM.Season.TeamController { Kind = "human", UserId = "another" };
            league.Teams["HAL"].Controller = new HockeyGM.Season.TeamController { Kind = "human", UserId = "me" };
            league.Trades = new System.Collections.Generic.List<HockeyGM.Season.TradeProposal> { new HockeyGM.Season.TradeProposal { Id = "T9", Status = "awaiting-approval", FromTeam = "ATL", ToTeam = "QUE", Season = league.Season } };
            _site.Data("play.mine", "{\"leagues\":[]}");
            _site.Data("leagues.mine", "[]");
            _site.Data("leagues.join", "{\"id\":\"F4\"}"); _site.Data("sim.log", "[]");
            foreach (var what in new[] { "leagues.setCoCommissioner", "leagues.releaseTeam", "leagues.regenerateInvite", "leagues.updateAdvance", "trades.review" }) _site.Data(what, "{\"ok\":true}");
            _site.Answers["/api/leagues/F4/mirror"] = (200, $"{{\"pieces\":[\"a\"],\"text\":{{\"a\":{Newtonsoft.Json.JsonConvert.SerializeObject(HockeyGM.Season.LeagueFile.ToJson(league))}}},\"about\":{{\"version\":1,\"now\":1000,\"name\":\"Thursday\",\"inviteCode\":\"ABC\",\"commissioner\":true,\"canAdvance\":true,\"ready\":false,"
                + "\"early\":false,\"nextAdvanceAt\":null,\"unread\":0,\"members\":[{\"id\":\"u2\",\"name\":\"Sam\",\"teamId\":\"ATL\",\"ready\":false,\"me\":false,\"boss\":false,\"helps\":false},{\"id\":\"u1\",\"name\":\"Pat\",\"teamId\":\"HAL\",\"ready\":false,\"me\":true,\"boss\":true,\"helps\":false}],"
                + "\"playing\":[],\"next\":null,\"job\":null,\"clock\":null}}");

            Press(Find("Friends' leagues"));
            _ui.Root.Q<TextField>("website").value = _site.Url;
            _ui.Root.Q<TextField>("code").value = "abcd-2345";
            Press(Find("Sign in"));
            yield return Until(() => Find("Join with a code") != null, "signing in");
            Press(Find("Join with a code"));
            _ui.Root.Q<TextField>("invite").value = "ABC";
            Press(Find("Join"));
            yield return Until(() => _ui.Screens.Season is { Overview: not null } s && s.Page is HockeyGM.Game.Gm.HomeScreen { Has: true }, "the league");
            _ui.Screens.Season.Tab("Settings");
            yield return Until(() => Find("helper Sam") != null, "the settings");
            Assert.That(Find("helper Pat"), Is.Null, "he made it");
            IEnumerator Asks(string what, string of)
            {
                yield return Until(() =>
                {
                    lock (_site.Asked) return _site.Asked.Any(a => a.What == what);
                }, what);
                lock (_site.Asked) StringAssert.Contains(of, _site.Asked.Last(a => a.What == what).Body);
                yield return Until(() => Find("helper Sam") != null || _ui.Screens.Season.Page is HockeyGM.Game.Gm.TradesScreen, "the page again");
            }
            Press(Find("helper Sam"));
            yield return Asks("leagues.setCoCommissioner", "\"u2\"");
            Press(Find("take Sam"));
            Press(Find("yes"));
            yield return Asks("leagues.releaseTeam", "\"u2\"");
            Press(Find("new code"));
            Press(Find("yes"));
            yield return Asks("leagues.regenerateInvite", "F4");
            Press(Find("when"));
            Press(Find(HockeyGM.Season.LeagueClock.Usual[3].Words));
            yield return Asks("leagues.updateAdvance", "0 20 * * 0");
            _ui.Screens.Season.Tab("Trades");
            yield return Until(() => Find("Approve") != null, "the trade that waits");
            Press(Find("Approve"));
            yield return Asks("trades.review", "\"approve\":true");
        }

        /// <summary>A simcast somebody has started is joined from the home page: it goes as fast as they say, and ends when theirs does.</summary>
        [UnityTest]
        public IEnumerator AFriendsSimcastIsWatchedHere()
        {
            var league = HockeyGM.Season.LeagueMaker.Create(new HockeyGM.Season.NewLeague { Seed = 5, Name = "Thursday", Start = "season" });
            league.Teams["ATL"].Controller = new HockeyGM.Season.TeamController { Kind = "human", UserId = "another" };
            league.Teams["HAL"].Controller = new HockeyGM.Season.TeamController { Kind = "human", UserId = "me" };
            var game = league.Schedule.First(g => g.Day == league.Day);
            var scorer = league.Teams[game.Home].Roster.First(id => league.Players[id].Pos == "C");
            _site.Data("play.mine", "{\"leagues\":[]}");
            _site.Data("leagues.mine", "[]");
            _site.Data("leagues.join", "{\"id\":\"F3\"}");
            _site.Answers["/api/leagues/F3/mirror"] = (200, $"{{\"pieces\":[\"a\"],\"text\":{{\"a\":{Newtonsoft.Json.JsonConvert.SerializeObject(HockeyGM.Season.LeagueFile.ToJson(league))}}},\"about\":{{\"version\":1,\"now\":1000,\"name\":\"Thursday\",\"inviteCode\":\"ABC\",\"commissioner\":false,\"canAdvance\":false,\"ready\":false,"
                + "\"early\":false,\"nextAdvanceAt\":null,\"unread\":0,\"members\":[{\"name\":\"Sam\",\"teamId\":\"ATL\",\"ready\":false,\"me\":false},{\"name\":\"Pat\",\"teamId\":\"HAL\",\"ready\":false,\"me\":true}],\"playing\":[],\"next\":null,\"job\":null,"
                + $"\"simcast\":{{\"gameId\":{game.Id},\"host\":\"Sam\",\"live\":true,\"home\":{{\"city\":\"Halifax\"}},\"away\":{{\"city\":\"Ottawa\"}}}}}}}}");
            string State(int from, double at, bool done, string play, string who) => $"{{\"sid\":\"s\",\"gameId\":{game.Id},\"host\":\"Sam\",\"viewers\":[\"Sam\",\"Pat\"],\"speed\":1,\"paused\":false,\"done\":{(done ? "true" : "false")},\"progress\":0.1,\"playoff\":false,\"canControl\":false,"
                + $"\"from\":{from},\"plays\":[{play}],\"app\":{{\"at\":{at.ToString(System.Globalization.CultureInfo.InvariantCulture)},\"pace\":8,\"who\":[{who}],\"dressed\":{(from == 0 ? $"{{\"home\":[\"{scorer}\"],\"away\":[]}}" : "null")},\"ended\":null}}}}";
            string Play(int t, string kind, string side, int goals) => $"{{\"t\":{t},\"period\":1,\"clock\":{t},\"type\":\"{kind}\",\"side\":{side},\"text\":\"{kind}\",\"homeScore\":{goals},\"awayScore\":0,\"homeShots\":{goals},\"awayShots\":0}}";
            const string nobody = "{\"by\":null,\"to\":null,\"helped\":[],\"minutes\":0,\"home\":[],\"away\":[],\"pulled\":null}";
            _site.Data("simcast.state", State(0, 100, false, Play(0, "period-start", "null", 0), nobody));

            Press(Find("Friends' leagues"));
            _ui.Root.Q<TextField>("website").value = _site.Url;
            _ui.Root.Q<TextField>("code").value = "abcd-2345";
            Press(Find("Sign in"));
            yield return Until(() => Find("Join with a code") != null, "signing in");
            Press(Find("Join with a code"));
            _ui.Root.Q<TextField>("invite").value = "ABC";
            Press(Find("Join"));
            yield return Until(() => Find("Sam is showing Ottawa at Halifax: watch it") != null, "the league");
            Press(Find("Sam is showing Ottawa at Halifax: watch it"));
            yield return Until(() => _ui.Screens.Season?.Page is HockeyGM.Game.Gm.WatchScreen { Has: true }, "the simcast");
            var watch = (HockeyGM.Game.Gm.WatchScreen)_ui.Screens.Season.Page;
            Assert.That(watch.At, Is.GreaterThanOrEqualTo(100));
            Assert.That(Find("to the end"), Is.Null, "that is up to Sam");
            Assert.That(Find("Leave"), Is.Not.Null);

            _site.Data("simcast.state", State(1, 130, false, Play(120, "goal", "\"home\"", 1), nobody.Replace("\"by\":null", $"\"by\":\"{scorer}\"")));
            yield return Until(() => watch.Shown != null, "the goal");
            Assert.That(watch.Score, Is.EqualTo((0.0, 1.0)));

            _site.Data("simcast.state", "null");
            yield return Until(() => _ui.Screens.Season.Page is HockeyGM.Game.Gm.HomeScreen, "it to be over");
        }

        /// <summary>A friends' league is worn as its managers designed it, pictures and all, and the player's own team is designed from its page.</summary>
        [UnityTest]
        public IEnumerator AFriendsLeagueKeepsTheDesignsMadeHere()
        {
            var (folder, dir) = (Designs.Folder, Path.Combine(Path.GetTempPath(), $"hockeygm-designs-{Guid.NewGuid():N}"));
            Designs.Folder = dir;
            try
            {
                // A picture that's only in the league, and one that's only here.
                (string Id, string Packed) Painted(byte red)
                {
                    var r = new HockeyGM.Match.Design.Raster(40, 30);
                    for (var i = 0; i < r.Pixels.Length; i += 4) (r.Pixels[i], r.Pixels[i + 3]) = (red, 255);
                    Directory.CreateDirectory(dir);
                    var file = Path.Combine(dir, "badge.png");
                    File.WriteAllBytes(file, Pictures.Encode(r));
                    var id = Pictures.Import(file).Id;
                    return (id, Pictures.Packed(id));
                }
                HockeyGM.Match.Contract.TeamDesign With(string id, string colour)
                {
                    var d = Designs.Parts.Default("REG", new[] { colour, "#ffffff" });
                    d.Logo.Add(new HockeyGM.Match.Contract.DesignLayer { Shape = "image." + id, X = 50, Y = 50, W = 40, H = 30, Fill = new HockeyGM.Match.Contract.DesignFill { Kind = "solid", A = "0" } });
                    return d;
                }
                var (theirs, mine) = (Painted(200), Painted(90));
                Designs.Save("REG", With(mine.Id, "#a01020"));
                File.Delete(Path.Combine(dir, "pictures", theirs.Id + ".png"));
                ((System.Collections.IDictionary)typeof(Pictures).GetField("Known", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)).Clear();

                var league = HockeyGM.Season.LeagueMaker.Create(new HockeyGM.Season.NewLeague { Seed = 5, Name = "Thursday", Start = "season" });
                league.Teams["HAL"].Controller = new HockeyGM.Season.TeamController { Kind = "human", UserId = "me" };
                var json = HockeyGM.Season.LeagueFile.ToJson(league);
                json = json.Substring(0, json.Length - 1) + $",\"designs\":{{\"ATL\":{HockeyGM.Match.Contract.ContractJson.Write(With(theirs.Id, "#104080"))}}},\"designsRev\":1}}";
                _site.Data("play.mine", "{\"leagues\":[]}");
                _site.Data("leagues.mine", "[]");
                _site.Data("leagues.join", "{\"id\":\"F2\"}");
                _site.Data("design.picture", $"{{\"png\":\"{theirs.Packed}\"}}");
                _site.Data("design.missing", $"{{\"ids\":[\"{mine.Id}\"]}}");
                _site.Data("design.addPicture", "{}");
                _site.Answers["/api/leagues/F2/mirror"] = (200, $"{{\"pieces\":[\"a\"],\"text\":{{\"a\":{Newtonsoft.Json.JsonConvert.SerializeObject(json)}}},\"about\":{{\"version\":1,\"now\":1000,\"name\":\"Thursday\",\"inviteCode\":\"ABC\",\"commissioner\":false,\"canAdvance\":false,\"ready\":false,"
                    + "\"early\":false,\"nextAdvanceAt\":null,\"unread\":0,\"members\":[{\"name\":\"Pat\",\"teamId\":\"HAL\",\"ready\":false,\"me\":true}],\"playing\":[],\"next\":null,\"job\":null}}");
                Press(Find("Friends' leagues"));
                _ui.Root.Q<TextField>("website").value = _site.Url;
                _ui.Root.Q<TextField>("code").value = "abcd-2345";
                Press(Find("Sign in"));
                yield return Until(() => Find("Join with a code") != null, "signing in");
                Press(Find("Join with a code"));
                _ui.Root.Q<TextField>("invite").value = "ABC";
                Press(Find("Join"));
                yield return Until(() => Designs.Made("ATL") != null, "what the league wears");
                Assert.That(Pictures.Packed(theirs.Id), Is.EqualTo(theirs.Packed));
                Assert.That((Designs.Made("ATL").Palette[0], Designs.Made("REG")), Is.EqualTo(("#104080", (HockeyGM.Match.Contract.TeamDesign)null)), "nothing made here goes over it");
                Assert.That(Pictures.Keep(theirs.Id, mine.Packed), Is.False, "another picture under its name");

                // His own team, in a design he has already made. The website refuses it at first, and it's not lost.
                Press(Find("My team"));
                yield return Until(() => Find("uniforms") != null, "the team's page");
                Press(Find("uniforms"));
                Press(Find("My designs"));
                Press(Find("mine REG"));
                Assert.That(_ui.Screens.Studio.Design.Palette[0], Is.EqualTo("#a01020"));
                _site.No("design.save", 400, "Not now");
                _ui.Screens.Back();
                yield return Until(() => Words("say").Contains("Not now. Your design isn't lost"), "the refusal");
                Assert.That(Designs.Held("F2", out _));
                _site.Data("design.save", "{\"ok\":true}");
                yield return Until(() => Find("uniforms") != null, "the team's page again");
                Press(Find("uniforms"));
                Assert.That(_ui.Screens.Studio.Design.Palette[0], Is.EqualTo("#a01020"));
                _ui.Screens.Back();
                yield return Until(() => !Designs.Held("F2", out _), "the league to have it");
                lock (_site.Asked)
                {
                    StringAssert.Contains(mine.Packed, _site.Asked.Last(a => a.What == "design.addPicture").Body);
                    StringAssert.Contains("image." + mine.Id, _site.Asked.Last(a => a.What == "design.save").Body);
                }
                Assert.That(Designs.Saved("HAL"), Is.Null, "it's the league's, not this computer's");
            }
            finally
            {
                Designs.In(null, true);
                Designs.Folder = folder;
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            }
        }

        /// <summary>
        /// Stage S15: the league on this computer has its game played with a friend on the same team. Leaving before the end changes nothing, and
        /// what comes of it is the league's.
        /// </summary>
        [UnityTest]
        public IEnumerator ASoloLeaguesGameIsPlayedWithAFriend()
        {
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
            Press(Find("Open a room"));
            yield return Until(() => Words("online-code") != "", "the room");
            yield return Comes(Words("online-code"), "Sam");
            lock (_site.Asked) Assert.That(_site.Asked, Is.Empty, "the website has nothing to do with this league");
            yield return Until(() => Find("Drop the puck") is { enabledSelf: true }, "Sam");
            Press(Find("Drop the puck"));
            yield return Until(() => _app.Online != null && _app.Match.PeriodTicks > 60 && _friend.Started, "the game");
            var setup = _app.Match.Setup;
            Assert.That((_app.League.Solo, setup.ControlledSide, setup.People.Count, setup.People[0].Name), Is.EqualTo((true, mine, 2, OnlineScreen.Known(_ui.Account))));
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
            Press(Find("Play online"));
            Assert.That(Find("Sign in"), Is.Null, "nobody needs an account");
            Press(Find("Open a room"));
            yield return Until(() => Words("online-code") != "", "the room");
            Assert.That(RelayDesk.Could(Words("online-code")));
            Assert.That(Find("Drop the puck").enabledSelf, Is.False, "nobody to play yet");
            StringAssert.Contains("Free", Words("online-state"));
            StringAssert.Contains("The computer", Words("league-game"));

            // Sam joins, and his computer can be reached straight.
            yield return Comes(Words("online-code"), "Sam", found: true);
            yield return Until(() => Find("Drop the puck").enabledSelf, "Sam");
            StringAssert.Contains("Sam", Words("league-game"));
            Press(Find("Drop the puck"));
            yield return Until(() => _app.Match != null && _app.Online != null && _app.Match.PeriodTicks > 60 && _friend.Started, "the game");
            Assert.That((_ui.Screens.Open, _app.Current, _app.Controlled >= 0), Is.EqualTo((Screens.Page.None, MatchApp.Mode.Live, true)));
            Assert.That((_friend.ByRelay, _relay.Carried < 200), Is.EqualTo((false, true)), "the relay only introduces them");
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
                Press(Find("Play online"));
                Press(Find("Open a room"));
                yield return Until(() => Words("online-code") != "", "the room");
                var code = Words("online-code");
                Assert.That(Application.runInBackground, Is.True);
                var room = (OnlineRoom)typeof(Screens).GetField("_room", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(_ui.Screens);
                Assert.That((room.Match.Game.People.Count, room.Ready), Is.EqualTo((3, false)));

                // Alex joins and closes the program at once. Half a minute later nobody waits.
                yield return Comes(code, "Alex");
                (_way, _caller) = (null, null);
                _friend.Dispose();
                _friend = null;
                _door = new Door();
                yield return Comes(code, "Sam");
                yield return Until(() => room.Match.Here(2), "Sam's game");
                Assert.That(Find("Drop the puck").enabledSelf, Is.False, "Alex may still be on the way");
                ((Lobby)room.GetType().GetField("_keeper", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(room).GetType().GetField("_lobby", BindingFlags.NonPublic | BindingFlags.Instance)!
                    .GetValue(room.GetType().GetField("_keeper", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(room))).Wait(31);
                yield return Until(() => Find("Drop the puck").enabledSelf, "Sam, and not Alex");
                StringAssert.Contains("Gone quiet", Words("online-state"));

                // Sam goes, and somebody else has the place.
                _friend.Leave();
                _caller.Leave();
                yield return Until(() => !Find("Drop the puck").enabledSelf, "Sam to be gone");
                _friend.Dispose();
                (_friend, _door) = (null, new Door());
                yield return Comes(code, "Kim");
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

        /// <summary>A friends' league's game has its room on the website. When the two routers let nobody in, the relay's code in it gets him there.</summary>
        [UnityTest]
        public IEnumerator ALeaguesGameComesByTheRelayWhenItMust()
        {
            var setup = Teams.Load().Exhibition(0, 1);
            setup.ControlledSide = null;
            setup.People = new System.Collections.Generic.List<HockeyGM.Match.Contract.Person> { new() { Side = "home" }, new() { Side = "away" } };
            var code = Hosts(setup);
            var invited = _lobby.News().Seats[1].Code.ToString("x16");
            _lobby = null; // (the website has the room)
            var account = _ui.Account;
            var signed = account.SignIn(_site.Url, "abcd-2345");
            yield return Until(() => signed.IsCompleted, "signing in");
            var there = Room(1, Seat("home", "Sam", "", ""), Seat("away", "Pat", invited, "", "Pat")).Replace("\"seat\":1", $"\"seat\":1,\"relay\":\"{code}\"");
            _site.Data("online.join", there);
            _site.Data("online.look", there);
            var asked = OnlineRoom.Join(account, "QWERTY");
            yield return Until(() => asked.IsCompleted, "the room");
            var room = asked.Result;
            for (var i = 0; i < 60; i++) room.Update((float)CoreInfo.Dt, false);
            Assert.That(_relay.Asked.Contains("join"), Is.False, "the straight way is tried first");
            yield return Until(() =>
            {
                room.Update((float)CoreInfo.Dt, false);
                return room.Match.Here(1) && _friend.Here(1);
            }, "getting in by the relay");
            Assert.That((room.Match.ByRelay, room.Trouble), Is.EqualTo((true, (string)null)));
            room.Leave(keep: false);
        }

        [UnityTest]
        public IEnumerator AFriendsGameIsJoinedWithACode()
        {
            var setup = Teams.Load().Exhibition(0, 1);
            setup.ControlledSide = null;
            setup.Rules.PeriodSeconds = 60;
            setup.People = new System.Collections.Generic.List<HockeyGM.Match.Contract.Person> { new() { Side = "home" }, new() { Side = "home" }, new() { Side = "away" }, new() { Side = "away" } };
            var code = Hosts(setup);
            Press(Find("Play online"));
            _ui.Root.Q<TextField>("name").value = "Pat";
            _ui.Root.Q<TextField>("room").value = "bcdfgh";
            Press(Find("Join"));
            yield return Until(() => Words("league-note").Contains("no game with that code"), "the refusal");

            // The code as somebody might type it. His router lets nobody in: it comes by the relay.
            _ui.Root.Q<TextField>("room").value = code.Substring(0, 3).ToLowerInvariant() + "-" + code.Substring(3);
            Press(Find("Join"));
            yield return Until(() => _friend.Here(1) && Words("online-state").Contains("Connected"), "getting in");
            Assert.That(Words("league-game"), Is.EqualTo("Sam\nPat (you)\nThe computer\nThe computer"));

            // Another place is free: he takes it, and is somebody else to the host.
            Press(Find("Take 2"));
            yield return Until(() => _friend.Here(2) && !_friend.Here(1) && Words("online-state").Contains("Connected"), "the other place");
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
