using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using HockeyGM.Match;
using HockeyGM.Match.Contract;
using HockeyGM.Match.Sim;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace HockeyGM.Game.Tests
{
    /// <summary>
    /// Stage 13: a league's game in the desktop app, against a stand-in for the website on this computer. The website's own
    /// side is packages/server/test/phase48.test.ts, and the build plays a game with the real one (SmokeCheck's -league).
    /// </summary>
    public sealed class LeagueTests
    {
        /// <summary>Answers like the website does: what a test tells it to, call by call.</summary>
        internal sealed class Website : IDisposable
        {
            private readonly HttpListener _listener = new HttpListener();
            public readonly List<(string What, string Body, string Auth)> Asked = new List<(string, string, string)>();
            public readonly Dictionary<string, (int Status, string Text)> Answers = new Dictionary<string, (int, string)>();
            public string Url { get; }

            public Website()
            {
                var probe = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
                probe.Start();
                Url = $"http://localhost:{((IPEndPoint)probe.LocalEndpoint).Port}";
                probe.Stop();
                _listener.Prefixes.Add(Url + "/");
                _listener.Start();
                Task.Run(Serve);
            }

            public void Data(string what, string json) => Answers[what] = (200, $"{{\"result\":{{\"data\":{json}}}}}");
            public void No(string what, int status, string message) => Answers[what] = (status, new JObject { ["error"] = new JObject { ["message"] = message } }.ToString());

            private void Serve()
            {
                try
                {
                    while (true)
                    {
                        var c = _listener.GetContext();
                        var what = c.Request.Url.AbsolutePath;
                        if (what.StartsWith("/trpc/")) what = what.Substring("/trpc/".Length);
                        string body;
                        using (var r = new StreamReader(c.Request.InputStream, Encoding.UTF8)) body = r.ReadToEnd();
                        lock (Asked) Asked.Add((what, body, c.Request.Headers["Authorization"] ?? ""));
                        var (status, text) = Answers.TryGetValue(what, out var a) ? a : (404, "<html>nothing here</html>");
                        var bytes = Encoding.UTF8.GetBytes(text);
                        c.Response.StatusCode = status;
                        c.Response.OutputStream.Write(bytes, 0, bytes.Length);
                        c.Response.Close();
                    }
                }
                catch (Exception)
                {
                    // Closed.
                }
            }

            public void Dispose() => _listener.Close();
        }

        private string _dir;
        private Website _site;

        [SetUp]
        public void SetUp()
        {
            _dir = Path.Combine(Path.GetTempPath(), "hgm-league-" + Guid.NewGuid().ToString("N"));
            _site = new Website();
        }

        [TearDown]
        public void TearDown()
        {
            _site.Dispose();
            if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
        }

        /// <summary>Wait for an answer, giving the account its turn as the app does every frame.</summary>
        private static void Do(LeagueAccount a, Task t)
        {
            for (var i = 0; i < 4000 && !t.IsCompleted; i++)
            {
                a.Tick();
                System.Threading.Thread.Sleep(5);
            }
            Assert.That(t.IsCompleted, "no answer");
            t.GetAwaiter().GetResult();
        }

        private static LeagueException Fails(LeagueAccount a, Task t) => Assert.Throws<LeagueException>(() => Do(a, t));

        private LeagueAccount SignedIn()
        {
            _site.Data("play.link", "{\"token\":\"secret-token\",\"displayName\":\"Pat\"}");
            var a = new LeagueAccount(_dir);
            Do(a, a.SignIn(_site.Url, " abcd-2345 "));
            return a;
        }

        private static MatchSetup Setup() => ContractJson.ReadSetup(File.ReadAllText(Path.Combine(Fixtures.Dir, "game-243.setup.json")));

        [Test]
        public void OnlyASafeAddressIsUsed()
        {
            Assert.That(LeagueAccount.Address(" league.example.com/play/ "), Is.EqualTo("https://league.example.com"));
            Assert.That(LeagueAccount.Address("https://league.example.com:8443/x?y=1"), Is.EqualTo("https://league.example.com:8443"));
            Assert.That(LeagueAccount.Address("localhost:3001"), Is.EqualTo("http://localhost:3001"));
            foreach (var bad in new[] { "", "http://league.example.com", "ftp://x.com", "https://", "file:///c:/x", "not a site" })
                Assert.Throws<LeagueException>(() => LeagueAccount.Address(bad), bad);
        }

        [Test]
        public void SigningInIsRememberedAndSigningOutForgets()
        {
            var a = new LeagueAccount(_dir);
            Assert.That(a.SignedIn, Is.False);
            StringAssert.Contains("Sign in", Fails(a, a.Games()).Message);
            _site.No("play.link", 401, "That code isn't right");
            StringAssert.Contains("isn't right", Fails(a, a.SignIn(_site.Url, "nope")).Message);
            Assert.That(a.SignedIn, Is.False);

            a = SignedIn();
            Assert.That(JObject.Parse(_site.Asked.Last().Body)["code"]!.ToString(), Is.EqualTo("abcd-2345"));
            var later = new LeagueAccount(_dir);
            Assert.That((later.SignedIn, later.Name, later.Server), Is.EqualTo((true, "Pat", _site.Url)));

            _site.Data("play.mine", "{\"leagues\":[]}");
            Do(later, later.Games());
            Assert.That(_site.Asked.Last().Auth, Is.EqualTo("Bearer secret-token"));

            _site.Data("auth.logout", "{\"ok\":true}");
            Do(later, later.SignOut());
            Assert.That(_site.Asked.Last().What, Is.EqualTo("auth.logout"));
            StringAssert.DoesNotContain("secret-token", File.ReadAllText(Path.Combine(_dir, "account.json")));
            Assert.That(new LeagueAccount(_dir).SignedIn, Is.False);
        }

        [Test]
        public void SaysPlainlyWhatWentWrong()
        {
            var a = SignedIn();
            StringAssert.Contains("no Hockey GM", Fails(a, a.Games()).Message); // an ordinary web page
            _site.Answers["play.mine"] = (502, "<html>bad gateway</html>");
            StringAssert.Contains("having trouble", Fails(a, a.Games()).Message);
            _site.No("play.mine", 401, "Please log in");
            StringAssert.Contains("run out", Fails(a, a.Games()).Message);
            _site.Dispose();
            var e = Fails(a, a.Games());
            StringAssert.Contains("Can't reach", e.Message);
            Assert.That(e.Final, Is.False);
        }

        [Test]
        public void InsideTheWebsiteThePagesOwnSignInIsUsed()
        {
            _site.Data("play.mine", "{\"leagues\":[]}");
            var a = new LeagueAccount(_dir, _site.Url);
            Assert.That((a.SignedIn, a.Website, a.Server), Is.EqualTo((true, true, _site.Url)));
            Do(a, a.Games());
            Assert.That((_site.Asked.Last().What, _site.Asked.Last().Auth), Is.EqualTo(("play.mine", "")), "the browser sends its cookie, not us");
            _site.No("play.mine", 401, "Please log in");
            StringAssert.Contains("Go back to the website", Fails(a, a.Games()).Message);

            // Results are kept and sent the same way.
            var r = ContractJson.ReadResult(File.ReadAllText(Path.Combine(Fixtures.Dir, "game-243.result.json")));
            foreach (var id in new[] { 243, 244 }) a.Keep(new LeagueGame { LeagueId = "lg_1", LeagueName = "Friends", GameId = id }, r);
            _site.Data("play.submit", "{\"ok\":true,\"again\":false}");
            var sending = a.Send();
            Assert.That(a.Sending);
            Do(a, Task.WhenAll(sending, a.Send())); // (asked twice, sent once)
            Assert.That(a.Waiting(), Is.Empty);
            Assert.That((a.Sending, _site.Asked.Count(x => x.What == "play.submit")), Is.EqualTo((false, 2)));
        }

        [Test]
        public void ReadsGamesAndOpensOne()
        {
            var a = SignedIn();
            _site.Data("play.mine", @"{""leagues"":[{""leagueId"":""lg_1"",""name"":""Friends"",""season"":2026,
                ""team"":{""id"":""HAL"",""city"":""Halifax"",""name"":""Tidewater""},""rules"":{""minDifficulty"":""pro"",""minMinutes"":10,""hours"":2},
                ""next"":{""gameId"":243,""opponent"":{""id"":""MIL"",""city"":""Milwaukee""},""side"":""away"",""day"":4,""inDays"":0,""playoff"":false,""gameNumber"":null,
                ""state"":""playing"",""why"":null,""deadline"":""2026-12-22T18:30:00.000Z"",""difficulty"":""allstar"",""starts"":1}},
                {""leagueId"":""lg_2"",""name"":""Summer"",""season"":2026,""team"":{""id"":""REG"",""city"":""Regina"",""name"":""Wheat""},
                ""rules"":{""minDifficulty"":""rookie"",""minMinutes"":5,""hours"":3},""next"":null}]}");
            var asking = a.Games();
            Do(a, asking);
            var a0 = asking.Result;
            Assert.That(a0.Count, Is.EqualTo(2));
            Assert.That((a0[0].Opponent, a0[0].Home, a0[0].State, a0[0].Difficulty, a0[0].MinMinutes), Is.EqualTo(("at Milwaukee", false, "playing", "allstar", 10)));
            Assert.That(a0[0].Deadline, Is.EqualTo(new DateTime(2026, 12, 22, 18, 30, 0, DateTimeKind.Utc)));
            Assert.That((a0[1].GameId, a0[1].State), Is.EqualTo((-1, "no")));

            var setup = Setup();
            _site.Data("play.open", $"{{\"setup\":{ContractJson.Write(setup)},\"deadline\":\"2026-12-22T18:30:00.000Z\"}}");
            var opening = a.Open(a0[0], "allstar", 10);
            Do(a, opening);
            var got = opening.Result;
            Assert.That(ContractJson.Write(got), Is.EqualTo(ContractJson.Write(setup)));
            var asked = JObject.Parse(_site.Asked.Last().Body);
            Assert.That(asked["version"]!.ToString(), Is.EqualTo(CoreInfo.Version));
            Assert.That((int)asked["gameId"]!, Is.EqualTo(243));
        }

        [Test]
        public void ALeagueGameIsPlayedAsSetUpAndItsResultGetsThere()
        {
            Prefs.ReadOnly = true;
            var root = new GameObject("League test");
            try
            {
                var app = root.AddComponent<MatchApp>();
                typeof(MatchApp).GetMethod("Awake", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(app, null);
                app.NewSeeds = true;
                var account = SignedIn();
                var ui = root.AddComponent<GameUi>();
                ui.Build(app, new VisualElement(), account);

                var setup = Setup();
                (setup.ControlledSide, setup.Difficulty, setup.Rules.PeriodSeconds) = ("away", "allstar", 180);
                var (seed, id) = (setup.Seed, setup.MatchId);
                app.StartLeague(setup, new LeagueGame { LeagueId = "lg_1", LeagueName = "Friends", GameId = 243 });
                Assert.That(app.You, Is.EqualTo(Side.Away));
                ui.Screens.Escape();
                StringAssert.Contains("starts over", string.Join("\n", ui.Root.Query<Label>().ToList().Select(l => l.text)));
                ui.Screens.Escape();

                // The website is down when it ends: the result stays on this computer.
                _site.Answers["play.submit"] = (503, "asleep");
                for (var i = 0; i < 40 && !app.Match.IsOver; i++)
                {
                    app.Hurry(200000);
                    app.Continue();
                }
                Assert.That(app.Match.IsOver);
                ui.Tick(0.1f);
                ui.Tick(0.1f); // (once a game, not once a frame)
                for (var t = 0; t < 400 && !account.Trouble; t++)
                {
                    ui.Tick(0.01f);
                    System.Threading.Thread.Sleep(10);
                }
                StringAssert.Contains("not sent yet", account.Note);
                Assert.That(account.Waiting().Count, Is.EqualTo(1));
                Assert.That(_site.Asked.Count(x => x.What == "play.submit"), Is.EqualTo(1));
                ui.Screens.Go(Screens.Page.Final);
                ui.Tick(0.1f);
                StringAssert.Contains("not sent yet", ui.Root.Q<Label>(className: "league-note").text);
                Assert.That(ui.Root.Q<Button>("Friends' leagues"), Is.Not.Null);
                ui.Screens.Leave();
                Assert.That(app.League, Is.Null);
                StringAssert.Contains("still to be sent", ui.Root.Q<Label>(className: "menu-status").text);

                // The next run sends it.
                _site.Data("play.submit", "{\"ok\":true,\"again\":false}");
                var next = new LeagueAccount(_dir);
                Do(next, next.Send());
                StringAssert.Contains("has the result", next.Note);
                Assert.That(next.Waiting(), Is.Empty);
                var sent = JObject.Parse(_site.Asked.Last().Body);
                Assert.That((sent["leagueId"]!.ToString(), (int)sent["gameId"]!), Is.EqualTo(("lg_1", 243)));
                var r = ContractJson.ReadResult(sent["result"]!.ToString());
                Assert.That((r.Seed, r.MatchId, r.Difficulty, r.ControlledSide), Is.EqualTo((seed, id, "allstar", "away")));
            }
            finally
            {
                Object.DestroyImmediate(root);
                Prefs.ReadOnly = false;
            }
        }

        [Test]
        public void ARefusedResultIsKeptAsideAndNotSentAgain()
        {
            var a = SignedIn();
            var r = ContractJson.ReadResult(File.ReadAllText(Path.Combine(Fixtures.Dir, "game-243.result.json")));
            a.Keep(new LeagueGame { LeagueId = "lg_1", LeagueName = "Friends", GameId = 243 }, r);
            _site.No("play.submit", 409, "The league is simming right now");
            Do(a, a.Send());
            Assert.That(a.Waiting().Count, Is.EqualTo(1), "busy isn't a refusal");
            _site.No("play.submit", 400, "The league has already simmed this day");
            Do(a, a.Send());
            StringAssert.Contains("already simmed", a.Note);
            Assert.That(a.Waiting(), Is.Empty);
            Assert.That(Directory.GetFiles(Path.Combine(_dir, "refused")).Length, Is.EqualTo(1));

            // A result for another website waits for you to sign in there.
            a.Keep(new LeagueGame { LeagueId = "lg_1", LeagueName = "Friends", GameId = 244 }, r);
            Do(a, a.SignOut());
            var asked = _site.Asked.Count;
            Do(a, a.Send());
            Assert.That(_site.Asked.Count, Is.EqualTo(asked));
            StringAssert.Contains("Sign in to", a.Note);
            Assert.That(a.Waiting().Count, Is.EqualTo(1));
        }
    }
}
