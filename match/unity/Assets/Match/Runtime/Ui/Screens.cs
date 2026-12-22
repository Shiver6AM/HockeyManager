#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HockeyGM.Match.Contract;
using HockeyGM.Match.Design;
using HockeyGM.Match.Sim;
using HockeyGM.Match.Sound;
using HockeyGM.Match.View;
using UnityEngine;
using UnityEngine.UIElements;

namespace HockeyGM.Game
{
    /// <summary>
    /// Everything that isn't play: the main menu, picking a game, settings, controls, replays, pause, the report between
    /// periods and at the end, and the replay's bar. One screen shows at a time; Back (or Esc) goes to the one before.
    /// </summary>
    public sealed class Screens
    {
        public enum Page
        {
            None,
            Main,
            Matchup,
            League,
            Design,
            Replays,
            Settings,
            Controls,
            Pause,
            Box,
            Intermission,
            Final,
        }

        private readonly MatchApp _app;
        private readonly VisualElement _root, _bar;
        private readonly Teams _teams;
        private readonly LeagueAccount _account;
        /// <summary>Where the final screen says how sending a league's result is going.</summary>
        private Label? _sending;
        private Studio? _studio;
        private readonly Stack<Page> _back = new Stack<Page>();
        private readonly List<(Button Button, float Speed)> _speeds = new List<(Button, float)>();
        private readonly Label _time;
        private readonly Slider _scrub;
        private readonly Button _play;

        public Page Open { get; private set; } = Page.None;

        public Screens(VisualElement parent, MatchApp app, Teams teams, LeagueAccount account)
        {
            _account = account;
            _app = app;
            _teams = teams;
            _root = parent.Box("screen");
            _root.Show(false);
            _bar = parent.Box("replay-bar");
            _bar.Show(false);
            _play = _bar.Press("Pause", () => _app.ReplayPaused = !_app.ReplayPaused, "segment");
            foreach (var s in new[] { 0.25f, 0.5f, 1f, 2f, 8f })
                _speeds.Add((_bar.Press($"{s}x", () => (_app.ReplaySpeed, _app.ReplayPaused) = (s, false), "segment"), s));
            _scrub = _bar.Add(new Slider(0, 1), "scrub");
            _scrub.RegisterValueChangedCallback(e => _app.ScrubTo(e.newValue));
            _time = _bar.Text("", "bar-text");
            _bar.Press("Exit", Leave, "segment");
        }

        /// <summary>The team editor, while it's open.</summary>
        public Studio? Studio => _studio;

        public void Update(float dt)
        {
            _studio?.Update(dt);
            if (_sending != null)
            {
                _sending.text = _account.Note;
                _sending.EnableInClassList("trouble", _account.Trouble);
            }
            var replay = _app.Current == MatchApp.Mode.Replay && Open == Page.None;
            _bar.Show(replay);
            if (!replay) return;
            _play.text = _app.ReplayPaused ? "Play" : "Pause";
            _scrub.highValue = Math.Max(1, _app.ReplayLength);
            _scrub.SetValueWithoutNotify((float)_app.ReplayTick);
            _time.text = $"{Hud.Clock((int)(_app.ReplayTick / 60))} / {Hud.Clock(_app.ReplayLength / 60)}";
            foreach (var (b, s) in _speeds) b.EnableInClassList("on", Mathf.Approximately(s, _app.ReplaySpeed));
        }

        /// <summary>Esc, or Start or B on a pad.</summary>
        public void Escape()
        {
            switch (Open)
            {
                case Page.None:
                    Go(Page.Pause);
                    break;
                case Page.Main:
                    break;
                case Page.Pause:
                    Close();
                    break;
                case Page.Intermission:
                    NextPeriod();
                    break;
                case Page.Final:
                    Leave();
                    break;
                default:
                    Back();
                    break;
            }
        }

        public void Go(Page page)
        {
            if (Open != Page.None) _back.Push(Open);
            Draw(page);
        }

        /// <summary>The screen before this one; opened straight from play, back to play.</summary>
        public void Back() => Draw(_back.Count > 0 ? _back.Pop() : _app.Current == MatchApp.Mode.Menu ? Page.Main : Page.None);

        public void Close()
        {
            _back.Clear();
            Draw(Page.None);
        }

        public void Leave()
        {
            _app.Stop();
            _app.StartDemo();
            _back.Clear();
            Draw(Page.Main);
        }

        private void NextPeriod()
        {
            _app.Continue();
            Close();
        }

        private void Draw(Page page)
        {
            if (_studio != null)
            {
                _studio.Close();
                _studio = null;
                if (_app.Current == MatchApp.Mode.Menu && page == Page.Main) _app.StartDemo(); // in the new jerseys
            }
            Open = page;
            _sending = null;
            _root.Clear();
            _root.Show(page != Page.None);
            _root.EnableInClassList("side", page == Page.Main);
            _app.Paused = page == Page.Design || (page != Page.None && _app.Current != MatchApp.Mode.Menu);
            switch (page)
            {
                case Page.Main: Main(); break;
                case Page.Matchup: Matchup(); break;
                case Page.League: _ = new LeagueScreen(Panel("LEAGUE GAME", "panel wide"), _app, _account, Back, Close); break;
                case Page.Design: DesignTeam(); break;
                case Page.Replays: Replays(); break;
                case Page.Settings: Settings(); break;
                case Page.Controls: Controls(); break;
                case Page.Pause: Pause(); break;
                case Page.Box: BoxPage(); break;
                case Page.Intermission: PeriodOver(); break;
                case Page.Final: GameOver(); break;
            }
            // So the keyboard and a pad can work it at once.
            _root.schedule.Execute(() => _root.Q<Button>(className: "first")?.Focus());
        }

        private VisualElement Panel(string title, string classes = "panel")
        {
            var p = _root.Box(classes);
            p.Text(title, "title");
            return p;
        }

        // ------------------------------------------------------------------ before the game

        private void Main()
        {
            var p = _root.Box("menu");
            p.Text("HOCKEY GM", "logo");
            p.Text("Playable match", "logo-sub");
            p.Press("Play a game", () => Go(Page.Matchup), "menu-button first");
            p.Press("League game", () => Go(Page.League), "menu-button");
            p.Press("Practice", () => Play(practice: true), "menu-button");
            if (Site.Here == null) p.Press("Design a team", () => Go(Page.Design), "menu-button"); // (the website has its own editor)
            p.Press("Replays", () => Go(Page.Replays), "menu-button");
            p.Press("Controls", () => Go(Page.Controls), "menu-button");
            p.Press("Settings", () => Go(Page.Settings), "menu-button");
            if (Site.Here != null) p.Press("Back to the website", Site.Leave, "menu-button");
            else if (!Application.isEditor) p.Press("Quit", Application.Quit, "menu-button");
            if (_app.Status != "") p.Text(_app.Status, "menu-status");
            else if (_account.Waiting().Count > 0) p.Text("A league game's result is still to be sent. Open League game to send it.", "menu-status");
        }

        /// <summary>Start the game the settings ask for.</summary>
        public void Play(bool practice)
        {
            var (mine, theirs) = (Math.Max(0, _teams.IndexOf(Prefs.Mine)), _teams.IndexOf(Prefs.Theirs));
            if (theirs < 0 || theirs == mine) theirs = (mine + 1) % _teams.All.Count;
            var home = Prefs.AtHome || practice;
            _app.Level = Prefs.Level;
            _app.PeriodMinutes = Prefs.Minutes;
            _app.You = home ? Side.Home : Side.Away;
            _app.NextSetup = _teams.Exhibition(home ? mine : theirs, home ? theirs : mine);
            var you = home ? _app.NextSetup.Home : _app.NextSetup.Away;
            if (Prefs.Third && !practice)
            {
                var d = Designs.Copy(Designs.For(you));
                if (home) d.Home = d.Third;
                else d.Away = d.Third;
                you.Design = d;
            }
            _app.StartLive(practice);
            Close();
        }

        private void Matchup()
        {
            var p = Panel("PLAY A GAME", "panel wide");
            var sides = p.Box("versus");
            var cards = new VisualElement[2];
            int Index(int k) => Math.Max(0, _teams.IndexOf(k == 0 ? Prefs.Mine : Prefs.Theirs));
            void Choose(int k, int i)
            {
                if (k == 0) Prefs.Mine = _teams.All[i].Abbr;
                else Prefs.Theirs = _teams.All[i].Abbr;
            }
            void Turn(int k, int by)
            {
                var n = _teams.All.Count;
                var i = Index(k);
                do i = (i + by + n) % n;
                while (i == Index(1 - k)); // nobody plays himself
                Choose(k, i);
                Fill(k);
            }
            void Fill(int k)
            {
                var card = cards[k];
                card.Clear();
                var t = _teams.All[Index(k)];
                card.style.borderTopColor = Ui.OnDark(Ui.Colour(t, 0, Color.gray));
                card.Text(k == 0 ? "YOUR TEAM" : "OPPONENT", "team-role");
                var row = card.Box("team-row");
                row.Press("<", () => Turn(k, -1), "arrow");
                row.Badge(t);
                row.Press(">", () => Turn(k, 1), "arrow");
                card.Text(t.City, "team-city");
                card.Text(t.Name.ToUpperInvariant(), "team-name");
                card.Text($"Overall {Teams.Overall(t)}", "team-overall");
                var best = t.Players.Where(o => !o.IsGoalie).OrderByDescending(o => o.Overall).First();
                card.Text($"{best.FirstName} {best.LastName}, {best.Pos}", "dim");
                var goalie = t.Players.FirstOrDefault(o => o.Id == t.StartingGoalie);
                if (goalie != null) card.Text($"{goalie.FirstName} {goalie.LastName}, G", "dim");
            }
            if (Index(0) == Index(1)) Choose(1, (Index(0) + 1) % _teams.All.Count);
            cards[0] = sides.Box("team-card");
            sides.Text("VS", "vs");
            cards[1] = sides.Box("team-card");
            Fill(0);
            Fill(1);
            p.Pick("Difficulty", MatchApp.LevelNames, Math.Max(0, Array.IndexOf(MatchApp.Levels, Prefs.Level)), i => Prefs.Level = MatchApp.Levels[i]);
            p.Pick("Periods", MatchApp.PeriodChoices.Select(n => $"{n} min").ToArray(), Math.Max(0, Array.IndexOf(MatchApp.PeriodChoices, Prefs.Minutes)), i => Prefs.Minutes = MatchApp.PeriodChoices[i]);
            p.Pick("You play", new[] { "At home", "Away" }, Prefs.AtHome ? 0 : 1, i => Prefs.AtHome = i == 0);
            p.Pick("You wear", new[] { "Usual jersey", "Third jersey" }, Prefs.Third ? 1 : 0, i => Prefs.Third = i == 1);
            var foot = p.Box("foot");
            foot.Press("Back", Back);
            if (Site.Here == null) foot.Press("Design your team", () => Go(Page.Design));
            foot.Press("Drop the puck", () => Play(practice: false), "button main first");
        }

        private void DesignTeam()
        {
            var t = _teams.All[Math.Max(0, _teams.IndexOf(Prefs.Mine))];
            var numbers = KitCheck.Numbers(t);
            (string, string) Who(PlayerSetup p) => (p.LastName, numbers[p.Id].ToString());
            var stage = new KitStage(1000, 1000, Who(t.Players.Where(o => !o.IsGoalie).OrderByDescending(o => o.Overall).First()), Who(t.Players.First(o => o.IsGoalie)));
            _studio = new Studio(_root, _teams, t.Abbr, stage, Back);
        }

        private void Replays()
        {
            var p = Panel("REPLAYS");
            var files = Directory.Exists(_app.RecordTo)
                ? Directory.GetFiles(_app.RecordTo, "*.hgmr").OrderByDescending(File.GetLastWriteTimeUtc).Take(30).ToList()
                : new List<string>();
            var list = p.Add(new ScrollView(ScrollViewMode.Vertical), "list").contentContainer;
            if (files.Count == 0) list.Text("Games you play are kept here. Play one first.", "dim");
            foreach (var f in files)
            {
                list.Press(Path.GetFileNameWithoutExtension(f), () =>
                {
                    _app.StartReplay(f);
                    if (_app.Current == MatchApp.Mode.Replay) Close();
                    else Leave(); // the menu says what went wrong
                }, f == files[0] ? "list-button first" : "list-button");
            }
            p.Box("foot").Press("Back", Back);
        }

        private void Settings()
        {
            var p = Panel("SETTINGS");
            p.Pick("Camera", MatchApp.ViewNames, (int)_app.View, i => _app.View = (GameView)i);
            p.Pick("Names on the ice", new[] { "Everyone", "Your team", "Off" }, (int)Prefs.Names, i => Prefs.Names = (Names)i);
            p.Pick("Skill stick speed", Prefs.StickNames, Prefs.Stick, i => Prefs.Stick = i);
            p.Pick("Effects", Prefs.VolumeNames, Prefs.Loudness(SoundGroup.Rink), i => Prefs.Loudness(SoundGroup.Rink, i));
            p.Pick("Crowd", Prefs.VolumeNames, Prefs.Loudness(SoundGroup.Crowd), i => Prefs.Loudness(SoundGroup.Crowd, i));
            p.Pick("Horn song and organ", Prefs.VolumeNames, Prefs.Loudness(SoundGroup.Music), i => Prefs.Loudness(SoundGroup.Music, i));
            p.Pick("Replays and intros", new[] { "On", "Off" }, Prefs.Broadcast ? 0 : 1, i => Prefs.Broadcast = i == 0);
            p.Pick("Key reminders", new[] { "On", "Off" }, Prefs.Hints ? 0 : 1, i => Prefs.Hints = i == 0);
            if (!Application.isEditor)
                p.Pick("Window", new[] { "Full screen", "Window" }, Screen.fullScreen ? 0 : 1, i =>
                {
                    if (Site.Here != null)
                    {
                        Screen.fullScreen = i == 0;
                        return;
                    }
                    var r = Screen.currentResolution;
                    if (i == 0) Screen.SetResolution(r.width, r.height, FullScreenMode.FullScreenWindow);
                    else Screen.SetResolution(r.width * 3 / 4, r.height * 3 / 4, FullScreenMode.Windowed);
                });
            p.Text("In a game, V changes the camera and the mouse wheel zooms.", "dim note");
            p.Box("foot").Press("Back", Back, "button first");
        }

        private static readonly (string What, string Mouse, string Pad)[] Keys =
        {
            ("Skate", "W A S D", "Left stick"),
            ("Aim", "Mouse cursor", "Left stick"),
            ("Faceoff: how to take it", "W A S D, before the drop", "Left stick, before the drop"),
            ("Faceoff: go for the puck", "Left or right button as it lands", "A or RT as it lands"),
            ("Pass (hold: saucer)", "Left button", "A"),
            ("Shoot (hold: slap shot)", "Right button", "RT"),
            ("One-timer", "Right button as the pass comes", "RT as the pass comes"),
            ("Skill stick", "Hold middle button, move mouse", "Right stick"),
            ("Shoot off the skill stick", "Pull back, flick forward", "Pull back, flick forward"),
            ("Poke check", "Left button or F", "A or X"),
            ("Stick out in one hand", "Hold either, aim with the mouse", "Hold either, aim with the stick"),
            ("Sweep the puck away", "Swing it across the puck", "Swing it across the puck"),
            ("Body check", "Space", "B"),
            ("Stick lift", "C", "LB"),
            ("Block a shot", "B", "D-pad down"),
            ("Protect the puck", "Left Shift", "Click left stick"),
            ("Skate backward", "X", "LT"),
            ("Call for the puck", "Q", "Y"),
            ("Switch player", "E or Tab", "RB"),
            ("Camera and zoom", "V, mouse wheel", ""),
            ("Pause", "Esc", "Start"),
        };

        private void Controls()
        {
            var p = Panel("CONTROLS", "panel wide");
            var table = p.Add(new ScrollView(ScrollViewMode.Vertical), "list tall").contentContainer.Box("table");
            void Row(string what, string mouse, string pad, string classes)
            {
                var row = table.Box(classes);
                row.Text(what, "cell wide");
                row.Text(mouse, "cell key");
                row.Text(pad, "cell key");
            }
            Row("", "Mouse and keyboard", "Gamepad", "row head");
            foreach (var (what, mouse, pad) in Keys) Row(what, mouse, pad, "row");
            p.Box("foot").Press("Back", Back, "button first");
        }

        // ------------------------------------------------------------------ during and after

        private void Pause()
        {
            var p = Panel("PAUSED", "panel slim");
            p.Press("Resume", Close, "menu-button first");
            p.Press("Box score", () => Go(Page.Box), "menu-button");
            p.Press("Controls", () => Go(Page.Controls), "menu-button");
            p.Press("Settings", () => Go(Page.Settings), "menu-button");
            p.Press(_app.Current == MatchApp.Mode.Replay ? "Leave the replay" : "Leave the game", Leave, "menu-button");
            if (_app.League != null) p.Text("This is a league game. If you leave, it starts over from the opening faceoff when you come back.", "dim wrap note");
        }

        private void BoxPage()
        {
            var p = Panel("BOX SCORE", "panel wide");
            if (_app.Match != null) Report.Build(p, _app.Match);
            p.Box("foot").Press("Back", Back, "button first");
        }

        private void PeriodOver()
        {
            var m = _app.Match!;
            var p = Panel($"END OF THE {Hud.Period(m.Period - 1, false).ToUpperInvariant()}", "panel wide");
            Report.Build(p, m);
            p.Box("foot").Press("Next period", NextPeriod, "button main first");
        }

        private void GameOver()
        {
            var m = _app.Match!;
            var how = m.ShootoutWinner.HasValue ? "FINAL, SHOOTOUT" : m.Period > m.Setup.Rules.Periods ? "FINAL, OVERTIME" : "FINAL";
            var p = Panel(how, "panel wide");
            Report.Build(p, m);
            var league = _app.League != null;
            if (league) _sending = p.Text(_account.Note, "league-note");
            var foot = p.Box("foot");
            foot.Press("Main menu", Leave);
            foot.Press("Watch the replay", () =>
            {
                _app.StartReplay(_app.RecordingPath);
                if (_app.Current == MatchApp.Mode.Replay) Close();
                else Leave();
            });
            if (league && Site.Here != null) foot.Press("Back to the league", Site.Leave, "button main first");
            else if (league)
                foot.Press("League games", () =>
                {
                    Leave();
                    Go(Page.League);
                }, "button main first");
            else foot.Press("Play again", () => Play(practice: false), "button main first");
        }
    }
}
