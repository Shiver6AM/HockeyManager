#nullable enable
using System;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UIElements;

namespace HockeyGM.Game
{
    /// <summary>Your leagues' games: sign in with a code from the website, then play your team's next game for real.</summary>
    public sealed class LeagueScreen
    {
        private readonly MatchApp _app;
        private readonly LeagueAccount _account;
        private readonly Action _back, _playing;
        private readonly VisualElement _panel, _body, _foot;
        private readonly Label _note;
        private bool _busy;

        public LeagueScreen(VisualElement panel, MatchApp app, LeagueAccount account, Action back, Action playing)
        {
            (_app, _account, _back, _playing) = (app, account, back, playing);
            _panel = panel;
            _body = panel.Box("league");
            _note = panel.Text("", "league-note");
            _foot = panel.Box("foot");
            Draw();
            if (_account.SignedIn) Refresh();
        }

        private void Say(string text, bool trouble = false)
        {
            _note.text = text;
            _note.EnableInClassList("trouble", trouble);
        }

        /// <summary>Do something that takes a while: one thing at a time, and what goes wrong is said here.</summary>
        private async void Busy(string saying, Func<Task> work)
        {
            if (_busy) return;
            _busy = true;
            Say(saying);
            _body.SetEnabled(false);
            _foot.SetEnabled(false);
            try
            {
                await work();
            }
            catch (LeagueException e)
            {
                Say(e.Message, true);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                Say("Something went wrong. Try again.", true);
            }
            _busy = false;
            _body.SetEnabled(true);
            _foot.SetEnabled(true);
        }

        /// <summary>The screen before there's anything to list: signing in, or waiting for the list.</summary>
        private void Draw()
        {
            _body.Clear();
            _foot.Clear();
            _foot.Press("Back", _back);
            if (_account.SignedIn)
            {
                if (!_account.Website) _foot.Press("Sign out", () => Busy("Signing out...", async () =>
                {
                    await _account.SignOut();
                    Draw();
                    Say("");
                }));
                _foot.Press("Refresh", Refresh, "button first");
                return;
            }
            _body.Text("Play your team's next league game yourself, and the result counts.", "wrap");
            _body.Text("On the website, open your league, press Play at the top, and get a code.", "dim wrap");
            var website = Field("Website", "website", _account.Server, 200);
            var code = Field("Code", "code", "", 12);
            void Go() => Busy("Signing in...", async () =>
            {
                await _account.SignIn(website.value, code.value);
                await _account.Send();
                await List();
            });
            code.RegisterCallback<KeyDownEvent>(e =>
            {
                if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) Go();
            }, TrickleDown.TrickleDown);
            _foot.Press("Sign in", Go, "button main first");
        }

        private TextField Field(string label, string name, string value, int most)
        {
            var row = _body.Box("setting");
            row.Text(label, "setting-label");
            var field = row.Add(new TextField { value = value, name = name, maxLength = most }, "league-field");
            LetterBoard.Beside(field, label);
            return field;
        }

        private void Refresh() => Busy("Asking the website for your games...", async () =>
        {
            await _account.Send();
            await List();
        });

        private async Task List()
        {
            var rows = await _account.Games();
            if (_account.Website && !string.IsNullOrEmpty(Site.Here?.LeagueId)) rows = rows.Where(r => r.LeagueId == Site.Here!.LeagueId).ToList();
            Draw();
            if (!_account.Website) _body.Text($"Signed in as {_account.Name}", "dim");
            var list = _body.Add(new ScrollView(ScrollViewMode.Vertical), "list").contentContainer;
            if (rows.Count == 0) list.Text(_account.Website ? "You don't manage a team in this league yet." : "You don't manage a team in any league yet. Claim one on the website.", "wrap");
            foreach (var row in rows) Row(list, row);
            Say(_account.Note, _account.Trouble);
        }

        private static string LevelName(string level) => MatchApp.LevelNames[Math.Max(0, Array.IndexOf(MatchApp.Levels, level))];

        private void Row(VisualElement list, LeagueRow row)
        {
            var card = list.Box("league-card");
            var words = card.Box("league-words");
            words.Text(row.Name, "dim");
            words.Text(row.GameId < 0 ? row.Team : $"{row.Team}: {row.Opponent}", "league-game");
            var again = row.State == "playing";
            if (row.State != "ready" && !again)
            {
                words.Text(row.Why, "dim wrap");
                return;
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
                var setup = await _account.Open(row, level, length);
                if (_panel.parent == null) return; // he left this screen while it loaded: the game is there when he comes back
                _app.StartLeague(setup, new LeagueGame { LeagueId = row.LeagueId, LeagueName = row.Name, GameId = row.GameId });
                _playing();
            }), "button main");
        }
    }
}
