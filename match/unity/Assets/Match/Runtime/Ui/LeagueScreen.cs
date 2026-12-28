#nullable enable
using System;
using System.Linq;
using System.Threading.Tasks;
using HockeyGM.Season;
using UnityEngine;
using UnityEngine.UIElements;

namespace HockeyGM.Game
{
    /// <summary>A page that asks the website for something: signing in, one thing at a time, and a line for how it goes.</summary>
    public abstract class WebsitePage
    {
        protected readonly LeagueAccount Account;
        protected readonly VisualElement Body, Foot;
        private readonly Label _note;
        private bool _busy;

        protected WebsitePage(VisualElement panel, LeagueAccount account)
        {
            Account = account;
            Body = panel.Box("league");
            _note = panel.Text("", "league-note");
            Foot = panel.Box("foot");
        }

        protected void Say(string text, bool trouble = false)
        {
            _note.text = text;
            _note.EnableInClassList("trouble", trouble);
        }

        /// <summary>Do something that takes a while: one thing at a time, and what goes wrong is said here.</summary>
        protected async void Busy(string saying, Func<Task> work)
        {
            if (_busy) return;
            _busy = true;
            Say(saying);
            Body.SetEnabled(false);
            Foot.SetEnabled(false);
            try
            {
                await work();
            }
            catch (Exception e) when (e is LeagueException || e is InvalidOperationException)
            {
                Say(e.Message, true);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                Say("Something went wrong. Try again.", true);
            }
            _busy = false;
            Body.SetEnabled(true);
            Foot.SetEnabled(true);
        }

        protected TextField Field(string label, string name, string value, int most)
        {
            var row = Body.Box("setting");
            row.Text(label, "setting-label");
            var field = row.Add(new TextField { value = value, name = name, maxLength = most }, "league-field");
            LetterBoard.Beside(field, label);
            return field;
        }

        /// <summary>The website's address and a code from it.</summary>
        protected void SignIn(Func<Task> then)
        {
            var website = Field("Website", "website", Account.Server, 200);
            var code = Field("Code", "code", "", 12);
            void Go() => Busy("Signing in...", async () =>
            {
                await Account.SignIn(website.value, code.value);
                await Account.Send();
                await then();
            });
            code.RegisterCallback<KeyDownEvent>(e =>
            {
                if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) Go();
            }, TrickleDown.TrickleDown);
            Foot.Press("Sign in", Go, "button main first");
        }
    }

    /// <summary>
    /// The leagues you're in on the website: sign in with a code from there, then open one to run your team, or go straight to playing its next
    /// game. (Inside the website itself there are only the games.)
    /// </summary>
    public sealed class LeagueScreen : WebsitePage
    {
        private readonly MatchApp _app;
        private readonly Action _back, _playing;
        private readonly VisualElement _panel;
        private readonly Func<string, Task<ILeague>>? _open;
        private readonly Action<ILeague> _enter;
        private readonly Func<string, Task> _join;

        /// <param name="open">Opens a league by its id. Null where they can't be.</param>
        /// <param name="enter">Goes into one that's open.</param>
        /// <param name="join">Goes into the room another manager has opened to play you.</param>
        public LeagueScreen(VisualElement panel, MatchApp app, LeagueAccount account, Action back, Action playing, Func<string, Task<ILeague>>? open, Action<ILeague> enter, Func<string, Task> join) : base(panel, account)
        {
            (_app, _back, _playing, _open, _enter, _join) = (app, back, playing, open, enter, join);
            _panel = panel;
            Draw();
            if (Account.SignedIn) Refresh();
        }

        /// <summary>The screen before there's anything to list: signing in, or waiting for the list.</summary>
        private void Draw()
        {
            Body.Clear();
            Foot.Clear();
            Foot.Press("Back", _back);
            if (Account.SignedIn)
            {
                if (!Account.Website) Foot.Press("Sign out", () => Busy("Signing out...", async () =>
                {
                    await Account.SignOut();
                    Draw();
                    Say("");
                }));
                if (_open != null) Foot.Press("Join with a code", Join);
                Foot.Press("Refresh", Refresh, "button first");
                return;
            }
            Body.Text(_open != null ? "Run your team in a league with friends, and play its games yourself." : "Play your team's next league game yourself, and the result counts.", "wrap");
            Body.Text("Sign in on the website. Its first page has a code for you, under your leagues.", "dim wrap");
            SignIn(List);
        }

        /// <summary>Into a friend's league: the commissioner has the code, on the league's page and in its settings here.</summary>
        private void Join()
        {
            Body.Clear();
            Foot.Clear();
            Say("");
            Body.Text("Type the league's invite code. Whoever made the league has it.", "wrap");
            var code = Field("Invite code", "invite", "", 20);
            void Go() => Busy("Joining the league...", async () => await Open(await Account.Join(code.value)));
            code.RegisterCallback<KeyDownEvent>(e =>
            {
                if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) Go();
            }, TrickleDown.TrickleDown);
            Foot.Press("Back", Refresh);
            Foot.Press("Join", Go, "button main first");
        }

        private async Task Open(string id)
        {
            Say("Getting the league...");
            var league = await _open!(id);
            if (_panel.parent == null) _ = league.Close(); // (he has left this screen meanwhile)
            else _enter(league);
        }

        private void Refresh() => Busy("Asking the website for your games...", async () =>
        {
            await Account.Send();
            await List();
        });

        private async Task List()
        {
            var rows = _open != null ? await Account.Leagues() : await Account.Games();
            if (Account.Website && !string.IsNullOrEmpty(Site.Here?.LeagueId)) rows = rows.Where(r => r.LeagueId == Site.Here!.LeagueId).ToList();
            Draw();
            if (!Account.Website) Body.Text($"Signed in as {Account.Name}", "dim");
            var list = Body.Add(new ScrollView(ScrollViewMode.Vertical), "list").contentContainer;
            if (rows.Count == 0) list.Text(Account.Website ? "You don't manage a team in this league yet." : "You aren't in a league yet. Join a friend's with its invite code, or start one on the website.", "wrap");
            foreach (var row in rows) Row(list, row);
            Say(Account.Note, Account.Trouble);
        }

        private static string LevelName(string level) => MatchApp.LevelNames[Math.Max(0, Array.IndexOf(MatchApp.Levels, level))];

        private void Row(VisualElement list, LeagueRow row)
        {
            var card = list.Box("league-card");
            var words = card.Box("league-words");
            words.Text(row.Name, "dim");
            if (row.Team != "") words.Text(row.GameId < 0 ? row.Team : $"{row.Team}: {row.Opponent}", "league-game");
            var again = row.State == "playing";
            if (row.State != "ready" && !again)
            {
                words.Text(row.Why, "dim wrap");
                if (row.State == "invited" && row.Room != "" && _open != null) card.Press($"Join {row.Rival}", () => Busy("Looking for the game...", () => _join(row.Room)), "button");
                if (row.State == "agree")
                    foreach (var (says, agreed) in new[] { ("That's right", true), ("Give it to the sim", false) })
                        card.Press(says, () => Busy("Telling the league...", async () =>
                        {
                            await Account.Answer(row, agreed);
                            await List();
                        }), "button");
                Opens();
                return;
            }
            void Opens()
            {
                if (_open != null) card.Press("Open", () => Busy("Getting the league...", () => Open(row.LeagueId)), "button main").name = $"open {row.LeagueId}";
            }
            // The levels and lengths the commissioner allows, starting from the ones you used last.
            var levels = MatchApp.Levels.Skip(Math.Max(0, Array.IndexOf(MatchApp.Levels, row.MinDifficulty))).ToArray();
            var minutes = MatchApp.PeriodChoices.Where(m => m >= row.MinMinutes).ToArray();
            var level = again ? row.Difficulty : levels.Contains(Prefs.Level) ? Prefs.Level : levels[0];
            var length = minutes.Contains(Prefs.Minutes) ? Prefs.Minutes : minutes[0];
            if (again)
            {
                var until = row.Deadline == null ? "" : $", and the league waits until {row.Deadline.Value.ToLocalTime():h:mm tt}";
                words.Text($"You started this one on {LevelName(level)}. It starts over from the opening faceoff{until}.", "dim wrap");
            }
            else
            {
                words.Pick("Difficulty", levels.Select(LevelName).ToArray(), Array.IndexOf(levels, level), i => Prefs.Level = level = levels[i]);
                words.Pick("Periods", minutes.Select(m => $"{m} min").ToArray(), Array.IndexOf(minutes, length), i => Prefs.Minutes = length = minutes[i]);
                words.Text($"Once you start, the league waits up to {row.Hours:0.#} hours for the result.", "dim wrap");
            }
            card.Press(again ? "Start over" : "Play it", () => Busy("Getting the game...", async () =>
            {
                var setup = await Account.Open(row, level, length);
                await Pictures.Fetch(new[] { setup.Home.Design, setup.Away.Design }.OfType<HockeyGM.Match.Contract.TeamDesign>(),
                    async id => (string?)(await Account.Question("design.picture", new Newtonsoft.Json.Linq.JObject { ["leagueId"] = row.LeagueId, ["id"] = id }, false))["png"]);
                if (_panel.parent == null) return; // he left this screen while it loaded: the game is there when he comes back
                _app.StartLeague(setup, new LeagueGame { LeagueId = row.LeagueId, LeagueName = row.Name, GameId = row.GameId });
                _playing();
            }), _open == null ? "button main" : "button");
            Opens();
        }
    }
}
