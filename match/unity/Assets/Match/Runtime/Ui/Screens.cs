#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using HockeyGM.Game.Gm;
using HockeyGM.Game.Pro;
using HockeyGM.Match.Contract;
using HockeyGM.Match.Design;
using HockeyGM.Match.Sim;
using HockeyGM.Match.Sound;
using HockeyGM.Match.View;
using HockeyGM.Season;
using UnityEngine;
using UnityEngine.InputSystem;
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
            Leagues,
            Season,
            Careers,
            Career,
            Matchup,
            League,
            Online,
            Design,
            Shots,
            Replays,
            Settings,
            Controls,
            First,
            Pause,
            Box,
            Intermission,
            Final,
            Update,
        }

        private readonly MatchApp _app;
        private readonly VisualElement _root, _bar, _prompts;
        private readonly Dictionary<Page, string> _left = new Dictionary<Page, string>();
        private string _prompted = "";
        private float _settle;
        private readonly Teams _teams;
        private readonly LeagueAccount _account;
        /// <summary>Where the final screen says how sending a league's result is going.</summary>
        private Label? _sending;
        /// <summary>The main menu's line about a newer version, if there is one.</summary>
        private Button? _update;
        /// <summary>The newer version being put in, and where the page says how that's going.</summary>
        private Updater? _updater;
        private Action? _updating;
        private Studio? _studio;
        /// <summary>The team of a league it's opened for.</summary>
        private Teams? _designing;
        private MoveStudio? _shots;
        /// <summary>Where solo leagues are kept. Null where there can't be any (in a browser).</summary>
        private readonly SaveFolder? _saves;
        private LeaguesScreen? _leagues;
        /// <summary>Where pro careers are kept, apart from the leagues.</summary>
        private readonly SaveFolder? _careers;
        private CareersScreen? _careerList;
        private OnlineScreen? _online;
        /// <summary>The room he's in, before the game online and during it.</summary>
        private OnlineRoom? _room;
        private bool _background;
        /// <summary>How long the intermission has been on, online.</summary>
        private float _between;
        /// <summary>The last league that was open, being saved.</summary>
        private Task _closing = Task.CompletedTask;
        private ILeague? _league;
        /// <summary>The result of the game just played for it, being put into it.</summary>
        private Task? _booking;
        private readonly Stack<Page> _back = new Stack<Page>();
        private readonly List<(Button Button, float Speed)> _speeds = new List<(Button, float)>();
        private readonly Label _time;
        /// <summary>For a game that's only watched: how fast it goes.</summary>
        private readonly VisualElement _watch;
        private readonly List<(Button Button, float Speed)> _paces = new List<(Button, float)>();
        private readonly Slider _scrub;
        private readonly Button _play;

        public Page Open { get; private set; } = Page.None;

        public Screens(VisualElement parent, MatchApp app, Teams teams, LeagueAccount account, SaveFolder? saves = null, SaveFolder? careers = null)
        {
            _careers = careers;
            _saves = saves;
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
            _watch = parent.Box("replay-bar watch-bar");
            _watch.Show(false);
            _prompts = parent.Box("prompts");
            _prompts.Show(false);
            // A list follows whoever goes down it with a pad.
            _root.RegisterCallback<FocusInEvent>(e =>
            {
                if (Device.Pad && e.target is VisualElement at && at.GetFirstAncestorOfType<ScrollView>() is { } list) list.ScrollTo(at);
            });
            _root.RegisterCallback<NavigationMoveEvent>(Step, TrickleDown.TrickleDown);
        }

        /// <summary>
        /// From button to button. Up and down go to the next row of them, whatever its buttons are under, and land on its main
        /// button if it has one; left and right stay in the row. (Left to itself the interface goes to whatever is nearest at an
        /// angle, which on a page of settings skips rows and goes round in circles.)
        /// </summary>
        private void Step(NavigationMoveEvent e)
        {
            if (e.target is not VisualElement from || !(from is Button or LayerCanvas) || _studio is { Holding: true }) return;
            var by = e.direction switch
            {
                NavigationMoveEvent.Direction.Up => new Vector2(0, -1),
                NavigationMoveEvent.Direction.Down => new Vector2(0, 1),
                NavigationMoveEvent.Direction.Left => new Vector2(-1, 0),
                NavigationMoveEvent.Direction.Right => new Vector2(1, 0),
                _ => Vector2.zero,
            };
            if (by == Vector2.zero || by.y == 0 && (_studio == null && from.parent.ClassListContains("segments") || from is Dial)) return; // (a setting changes its own)
            e.StopPropagation();
            _root.focusController?.IgnoreEvent(e);
            if (Open == Page.Season && Rows.Step(from, by) is { } inRow)
            {
                inRow.Focus();
                return;
            }
            var others = Scope.Query<VisualElement>().Where(b => b is Button or LayerCanvas && b != from && !b.ClassListContains("row-act") && b.focusable && b.enabledInHierarchy && b.resolvedStyle.display != DisplayStyle.None).ToList()
                .Select(b => (b, b.worldBound, b.ClassListContains("first"))).ToList();
            (Open is Page.Season or Page.Career || _studio != null || _shots != null || LetterBoard.Open != null ? Across(from.worldBound, others, by) : Next(from.worldBound, others, by))?.Focus();
        }

        /// <summary>What the arrows go round: the screen, or what's open on top of a league's page.</summary>
        private VisualElement Scope => LetterBoard.Open is { } board ? board : _studio != null ? _studio.Scope : Open == Page.Season && Season != null ? Season.Scope : Open == Page.Career && Career != null ? Career.Scope : _root;

        /// <summary>
        /// The button a step lands on where there are columns side by side: the nearest that way in line with this one, and
        /// only then the nearest of the rest that way.
        /// </summary>
        public static T? Across<T>(Rect from, IReadOnlyList<(T Button, Rect At, bool Main)> others, Vector2 by) where T : class
        {
            var side = by.y == 0;
            float Gap(Rect r) => side ? by.x > 0 ? r.xMin - from.xMax : from.xMin - r.xMax : by.y > 0 ? r.yMin - from.yMax : from.yMin - r.yMax;
            float Off(Rect r) => side ? Mathf.Max(0, r.yMin - from.yMax, from.yMin - r.yMax) : Mathf.Max(0, r.xMin - from.xMax, from.xMin - r.xMax);
            return others.Where(o => Gap(o.At) > -2).OrderBy(o => Off(o.At) > 0 ? 1 : 0).ThenBy(o => Gap(o.At) + 2 * Off(o.At))
                .ThenBy(o => (o.At.center - from.center).sqrMagnitude).FirstOrDefault().Button;
        }

        /// <summary>The button a step from here lands on, if there's one that way. Up and down go round from the last row to the first.</summary>
        public static T? Next<T>(Rect from, IReadOnlyList<(T Button, Rect At, bool Main)> others, Vector2 by) where T : class
        {
            bool Beside(Rect a, Rect b) => Mathf.Abs(a.center.y - b.center.y) < Mathf.Max(a.height, b.height) * 0.5f;
            if (by.y == 0)
                return others.Where(o => Beside(o.At, from) && (o.At.center.x - from.center.x) * by.x > 1).OrderBy(o => Mathf.Abs(o.At.center.x - from.center.x)).FirstOrDefault().Button;
            var beyond = others.Where(o => !Beside(o.At, from) && (o.At.center.y - from.center.y) * by.y > 0).OrderBy(o => Mathf.Abs(o.At.center.y - from.center.y)).ToList();
            // Past the last row is the first again.
            if (beyond.Count == 0) beyond = others.Where(o => !Beside(o.At, from)).OrderByDescending(o => Mathf.Abs(o.At.center.y - from.center.y)).ToList();
            if (beyond.Count == 0) return null;
            var row = beyond.Where(o => Beside(o.At, beyond[0].At)).ToList();
            return row.OrderBy(o => o.Main ? -1 : Mathf.Abs(o.At.center.x - from.center.x)).First().Button;
        }

        /// <summary>Which device the prompts are for has changed.</summary>
        public void Redevice()
        {
            _prompted = "";
            if (Open == Page.Controls || Open == Page.Settings) Draw(Open); // they say what the buttons do
            if (Open == Page.Season) Season?.Redevice();
            if (Open == Page.Career) Career?.Redevice();
        }

        /// <summary>
        /// A gamepad in a menu, once a frame: the right stick scrolls, and there's always something to press. Returns false just
        /// after a report has come up by itself, when a press was most likely meant for the game.
        /// </summary>
        public bool PadIn(float scroll, float dt)
        {
            if (Open == Page.None) return false;
            if (_studio == null && _shots == null && Mathf.Abs(scroll) > 0.2f && (Open == Page.Season ? Season?.Scrolls : Open == Page.Career ? Career?.Scrolls : _root.Q<ScrollView>()) is { } list) list.scrollOffset += new Vector2(0, -scroll * 1400 * dt);
            if (Time.unscaledTime < _settle) return false;
            if (_root.focusController is { } focus && !(focus.focusedElement is VisualElement on && Scope.Contains(on) && (_studio == null || on is Button or LayerCanvas or TextField)))
            {
                FocusFirst();
            }
            return true;
        }

        private void FocusFirst(string? name = null)
        {
            if (LetterBoard.Open is { } board)
            {
                board.Land();
                return;
            }
            if (_studio != null)
            {
                _studio.Land();
                return;
            }
            if (Open == Page.Career && Career != null)
            {
                Career.Land();
                return;
            }
            if (Open == Page.Season && Season is not { Drawn: true }) return; // (it finds its own place when it's there)
            // (On a league's page, that's the page's own first thing, not the bar over it.)
            if (name == null && Open == Page.Season && (Season!.Main?.Query<Button>(className: "first").Where(b => b.focusable).First() ?? Season.Main?.Query<Button>().Where(b => b.focusable).First()) is { } main)
            {
                main.Focus();
                return;
            }
            var at = Scope;
            ((name == null ? null : at.Q<Button>(name)) ?? at.Query<Button>(className: "first").Where(b => b.focusable).First() ?? at.Query<Button>().Where(b => b.focusable).First())?.Focus();
        }

        /// <summary>The row of buttons along the bottom, for whoever has a gamepad.</summary>
        private void Prompts()
        {
            var replay = _app.Current == MatchApp.Mode.Replay && Open == Page.None;
            // (A league's pages have a bar of their own.)
            var what = Device.Pad && Open is not (Page.Season or Page.Career) && LetterBoard.Open == null && (Open != Page.None || replay) ? $"{Open} {replay} {Device.Sony} {_studio?.Mode}" : "none";
            if (what == _prompted) return;
            _prompted = what;
            _prompts.Clear();
            _prompts.Show(what != "none");
            _prompts.EnableInClassList("high", replay);
            if (what == "none") return;
            if (replay)
            {
                _prompts.Hint(PadKeys.A, "Play or pause");
                _prompts.Hint(PadKeys.LB | PadKeys.RB, "Speed");
                _prompts.Hint(PadKeys.Left | PadKeys.Right, "Back and forward");
                _prompts.Hint(PadKeys.Up, "Camera");
                _prompts.Hint(PadKeys.Start, "Menu");
                return;
            }
            if (_studio != null)
            {
                _studio.Hints(_prompts);
                return;
            }
            if (_shots != null)
            {
                _shots.Hints(_prompts);
                return;
            }
            _prompts.Hint(PadKeys.A, "Select");
            if (Open is Page.Settings or Page.Matchup or Page.Controls) _prompts.Hint(PadKeys.Left | PadKeys.Right, "Change");
            if (Open is Page.Controls or Page.Box or Page.Replays or Page.Intermission or Page.Final)
            {
                _prompts.Text(Device.Sony ? "R" : "RS", "cap");
                _prompts.Text("Scroll", "hint-words");
            }
            if (Open != Page.Main) _prompts.Hint(PadKeys.B, Open switch { Page.Pause => "Resume", Page.Intermission => "Play on", Page.Final => Career != null ? "What the coach saw" : Season != null ? "Back to the league" : "Main menu", _ => "Back" });
        }

        /// <summary>The team editor, while it's open.</summary>
        public Studio? Studio => _studio;
        /// <summary>The shot studio, while it's open.</summary>
        public MoveStudio? MoveStudio => _shots;

        public void Update(float dt)
        {
            _studio?.Update(dt);
            _shots?.Update(dt);
            _leagues?.Update();
            _careerList?.Update();
            Room(dt);
            if (Open == Page.Season) Season?.Update(dt);
            if (Open == Page.Career) Career?.Update(dt);
            Prompts();
            Newer();
            _updating?.Invoke();
            if (_sending != null)
            {
                var (words, trouble) = _app.League?.Solo == true ? Booked : (_account.Note, _account.Trouble);
                _sending.text = words;
                _sending.EnableInClassList("trouble", trouble);
            }
            Watching(dt);
            var replay = _app.Current == MatchApp.Mode.Replay && Open == Page.None;
            _bar.Show(replay);
            if (!replay) return;
            _play.text = _app.ReplayPaused ? "Play" : "Pause";
            _scrub.highValue = Math.Max(1, _app.ReplayLength);
            _scrub.SetValueWithoutNotify((float)_app.ReplayTick);
            _time.text = $"{Hud.Clock((int)(_app.ReplayTick / 60))} / {Hud.Clock(_app.ReplayLength / 60)}";
            foreach (var (b, s) in _speeds) b.EnableInClassList("on", Mathf.Approximately(s, _app.ReplaySpeed));
        }

        private bool? _watchPad;

        /// <summary>The speeds, while a game is watched. (A pad's shoulder buttons go through them.)</summary>
        private void Watching(float dt)
        {
            var on = _app.Watching && Open == Page.None && _app.Match is { IsOver: false } && !_app.Replaying && !_app.Opening;
            _watch.Show(on);
            // (Nobody has to press anything for the next period, as nobody is playing.)
            if (_app.Watching && Open == Page.Intermission && (_between += dt) > 12) NextPeriod();
            else if (_app.Watching && Open != Page.Intermission) _between = 0;
            if (!on) return;
            if (_watchPad != Device.Pad)
            {
                _watchPad = Device.Pad;
                _watch.Clear();
                _paces.Clear();
                if (Device.Pad) _watch.Cap(PadKeys.LB);
                foreach (var s in MatchApp.WatchSpeeds)
                {
                    var b = _watch.Press($"{s}×", () => (_app.WatchSpeed, _app.ToTheEnd) = (s, false), "segment");
                    b.focusable = false;
                    _paces.Add((b, s));
                }
                if (Device.Pad) _watch.Cap(PadKeys.RB);
                else
                {
                    var end = _watch.Press("To the end", () => _app.ToTheEnd = true, "segment");
                    end.focusable = false;
                    _paces.Add((end, 0));
                }
            }
            foreach (var (b, s) in _paces) b.EnableInClassList("on", _app.ToTheEnd ? s == 0 : Mathf.Approximately(s, _app.WatchSpeed));
        }

        /// <summary>The room, once a frame: the start of the game for whoever joined it, and the end of it when it can't go on.</summary>
        private void Room(float dt)
        {
            if (_room is not { } room) return;
            var playing = _app.Online == room;
            room.Update(dt, playing);
            if (room.Trouble is { } trouble && _app.Match is not { IsOver: true })
            {
                Leave();
                if (Season != null) Season.Say(trouble + ".");
                else
                {
                    _app.Say(trouble + ".");
                    Draw(Page.Main);
                }
                return;
            }
            // (Somebody who has walked away in an intermission doesn't keep the others for good.)
            _between = playing && Open == Page.Intermission ? _between + dt : 0;
            if (_between > (room.Many ? 30 : 60)) NextPeriod();
            if (playing) return;
            _online?.Update();
            if (!room.Match.Started) return;
            room.Begin();
            _app.StartOnline(room);
            Close();
        }

        private void Take(OnlineRoom room)
        {
            _room = room;
            // (Somebody looks away to send a friend the code, and the others can't have their game stop for it.)
            (_background, Application.runInBackground) = (Application.runInBackground, true);
        }

        private void LeaveRoom()
        {
            // A friends' league doesn't wait for a game that never started.
            if (_room is { Hosting: true, League: { Solo: false } g } r && !r.Match.Started && _league is { } l && l.Id == g.LeagueId) Season?.Do(l.CallOff(g.GameId));
            // (Whoever joined and leaves half way keeps their place, to come back to it.)
            _room?.Leave(keep: _app.Online == _room && _app.Match is { IsOver: false });
            if (_room != null) Application.runInBackground = _background;
            _room = null;
        }

        /// <summary>Esc, or Start or B on a pad.</summary>
        public void Escape()
        {
            if (LetterBoard.Open is { } board)
            {
                board.Close(true);
                return;
            }
            switch (Open)
            {
                case Page.None when _app.Current == MatchApp.Mode.Film:
                    _app.EndFilm();
                    break;
                case Page.None:
                    Go(Page.Pause);
                    break;
                case Page.Main:
                    break;
                case Page.Design when _studio!.Escape():
                    break;
                case Page.Leagues when _leagues!.Escape():
                    break;
                case Page.Careers when _careerList!.Escape():
                    break;
                case Page.Career when Career != null:
                    Career.Escape();
                    break;
                case Page.Season when Season != null:
                    Season.Escape();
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
            Leaving();
            if (Open != Page.None) _back.Push(Open);
            Draw(page);
        }

        /// <summary>The screen before this one; opened straight from play, back to play.</summary>
        public void Back()
        {
            var to = _back.Count > 0 ? _back.Pop() : _app.Current == MatchApp.Mode.Menu ? Page.Main : Page.None;
            Draw(to, _left.TryGetValue(to, out var name) ? name : null);
        }

        /// <summary>Remember what was pressed here, so coming back lands on it again.</summary>
        private void Leaving()
        {
            if (Open != Page.None && _root.focusController?.focusedElement is Button b && _root.Contains(b)) _left[Open] = b.name;
        }

        public void Close()
        {
            _back.Clear();
            Draw(Page.None);
        }

        public void Leave()
        {
            LeaveRoom();
            var early = _app.Watching && _app.Match is { IsOver: false };
            _app.Stop();
            _app.StartDemo();
            _back.Clear();
            if (Career != null)
            {
                _back.Push(Page.Main);
                Draw(Page.Career);
                return;
            }
            if (Season != null)
            {
                // The game was that league's, which has been open all along.
                _back.Push(Page.Main);
                if (!early) Season.Tab("Home"); // (stopped watching: back to where it was asked for)
                Draw(Page.Season);
                return;
            }
            Draw(Page.Main);
        }

        private void NextPeriod()
        {
            _app.Continue();
            Close();
        }

        private void Draw(Page page, string? at = null)
        {
            if (_studio != null)
            {
                _studio.Close();
                _studio = null;
                Season?.Again(); // (a team there may look different now)
                if (_app.Current == MatchApp.Mode.Menu && page == Page.Main) _app.StartDemo(); // in the new jerseys
            }
            _shots?.Dispose();
            _shots = null;
            Open = page;
            Crashes.Where = _app.Current == MatchApp.Mode.Menu || _app.Match is not { } m ? page.ToString() : $"{page}, {_app.Current}, {m.Setup.Away.Abbr} at {m.Setup.Home.Abbr}";
            _sending = null;
            _update = null;
            _updating = null;
            _updater?.Stop(); // (backed out of it)
            _updater = null;
            _leagues = null;
            _careerList = null;
            _online = null;
            if (page is Page.Main or Page.Season or Page.League && _app.Online == null) LeaveRoom(); // (backed out of it)
            _root.Clear();
            _root.Show(page != Page.None);
            _root.EnableInClassList("side", page == Page.Main);
            _app.Hidden = page is Page.Season or Page.Career or Page.Shots;
            _app.Paused = page is Page.Design or Page.Season or Page.Career or Page.Shots || (page != Page.None && _app.Current != MatchApp.Mode.Menu);
            switch (page)
            {
                case Page.Main: Main(); break;
                case Page.Leagues: _leagues = new LeaguesScreen(Panel("LEAGUES", "panel wide"), _saves!, _closing, Enter, Back); break;
                case Page.Season: _root.Add(Season!.Root); break;
                case Page.Careers: _careerList = new CareersScreen(Panel("PRO CAREER", "panel wide"), _careers!, _closing, EnterCareer, Back); break;
                case Page.Career: _root.Add(Career!.Root); break;
                case Page.Matchup: Matchup(); break;
                case Page.League: _ = new LeagueScreen(Panel(Site.Here != null ? "LEAGUE GAME" : "FRIENDS' LEAGUES", "panel wide"), _app, _account, Back, Close, Site.Here != null ? null : OpenFriends, Enter, room => Lobby(() => OnlineRoom.Join(_account, room))); break;
                case Page.Online:
                    OnlineScreen? asking = null;
                    asking = _online = new OnlineScreen(Panel("PLAY ONLINE", "panel wide online"), _account, _room, TeamCards, OnlineSetup, r =>
                    {
                        if (_online == null || _online != asking)
                        {
                            r.Leave(keep: false); // (he has left the page meanwhile)
                            return false;
                        }
                        Take(r);
                        return true;
                    }, () => _room?.Match.Start(), Leave, Back);
                    break;
                case Page.Design: DesignTeam(); break;
                case Page.Shots: ShotsPage(); break;
                case Page.Replays: Replays(); break;
                case Page.Settings: Settings(); break;
                case Page.Controls: Controls(); break;
                case Page.First: FirstGame(); break;
                case Page.Pause: Pause(); break;
                case Page.Box: BoxPage(); break;
                case Page.Intermission: PeriodOver(); break;
                case Page.Final: GameOver(); break;
                case Page.Update: UpdatePage(); break;
            }
            // So the keyboard and a pad can work it at once.
            var waits = Device.Pad && page is Page.Intermission or Page.Final;
            _settle = waits ? Time.unscaledTime + 0.8f : 0;
            if (page is not (Page.Leagues or Page.Season or Page.Careers or Page.Career)) _root.schedule.Execute(() => FocusFirst(at)).ExecuteLater(waits ? 800 : 0);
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
            p.Text("Run a team. Play its games.", "logo-sub");
            var first = " first";
            if (_saves != null)
            {
                p.Press("Leagues", () => Go(Page.Leagues), "menu-button first");
                first = "";
            }
            if (_careers != null) p.Press("Pro career", () => Go(Page.Careers), "menu-button");
            p.Press("Play a game", () => Go(Page.Matchup), "menu-button" + first);
            p.Press("Friends' leagues", () => Go(Page.League), "menu-button");
            if (Site.Here == null) p.Press("Play online", () => Go(Page.Online), "menu-button");
            p.Press("Practice", () => Shown(() => Play(practice: true)), "menu-button");
            if (Site.Here == null) p.Press("Design a team", () => Go(Page.Design), "menu-button"); // (the website has its own editor)
            if (Site.Here == null) p.Press("Animation studio", () => Go(Page.Shots), "menu-button");
            p.Press("Replays", () => Go(Page.Replays), "menu-button");
            p.Press("Controls", () => Go(Page.Controls), "menu-button");
            p.Press("Settings", () => Go(Page.Settings), "menu-button");
            if (Site.Here != null) p.Press("Back to the website", Site.Leave, "menu-button");
            else if (!Application.isEditor) p.Press("Quit", Application.Quit, "menu-button");
            if (_app.Status != "") p.Text(_app.Status, "menu-status");
            else if (_account.Waiting().Count > 0) p.Text("A league game's result is still to be sent. Open Friends' leagues to send it.", "menu-status");
            UpdateCheck.AtMenu();
            Newer();
        }

        /// <summary>Say beside the main menu that there's a newer version, whenever the answer comes. Pressed, it's put in; one the game can't put in itself is shown on GitHub.</summary>
        private void Newer()
        {
            if (_update != null || Open != Page.Main || UpdateCheck.Newer is not { } newer) return;
            var itself = newer.Whole && (Updater.Can || Application.isEditor);
            if (itself && UpdateCheck.AtOnce)
            {
                Go(Page.Update);
                return;
            }
            _update = _root.Q(className: "menu")?.Press(itself ? $"Version {newer.Version} is out. Update now" : $"Version {newer.Version} is out. See it on GitHub.",
                () =>
                {
                    if (itself) Go(Page.Update);
                    else Application.OpenURL(newer.Page);
                }, "menu-update");
        }

        /// <summary>The newer version going in, with what's new in it to read meanwhile. It has begun already.</summary>
        private void UpdatePage()
        {
            var newer = UpdateCheck.Newer!;
            var p = Panel($"VERSION {newer.Version}", "panel update");
            var doing = p.Text("", "update-doing");
            var bar = p.Box("bar tall");
            var fill = bar.Box("bar-fill update-fill");
            if (newer.Notes != "") p.Add(new ScrollView(ScrollViewMode.Vertical), "list update-notes").contentContainer.Text(newer.Notes, "update-note");
            var foot = p.Box("foot");
            var again = foot.Press("Try again", Start, "button main first");
            var stop = foot.Press("Cancel", Back);
            Start();
            _updating = Show;
            Show();

            void Start()
            {
                _updater?.Stop();
                _updater = Updater.Can ? Updater.Begin(_app.gameObject, newer) : null;
            }

            void Show()
            {
                if (_updater == null) return;
                doing.text = _updater.Doing;
                doing.EnableInClassList("trouble", _updater.Wrong);
                bar.Show(!_updater.Wrong);
                fill.style.width = Length.Percent(100 * _updater.Share);
                again.Show(_updater.Wrong);
                stop.SetEnabled(!_updater.Leaving);
            }
        }

        // ------------------------------------------------------------------ a league

        /// <summary>The league that's open, with its pages. It stays open while its games are played.</summary>
        public LeagueView? Season { get; private set; }

        /// <summary>What the page that's open sounds like, if it's more than a menu (<see cref="LeaguePage.Noise"/>).</summary>
        internal (double Buzz, double Cheer)? Noise => Open == Page.Season ? Season?.Page.Noise : null;

        /// <summary>Into a league: its first page, or choosing a team if it has none yet.</summary>
        public void Enter(ILeague league)
        {
            _league = league;
            Season = new LeagueView(league, Exit, SettingsOf) { PlayGame = PlayOwn, WatchGame = Watch };
            // (A league of your own needs nothing but the internet for it. A friends' one is on the website anyway.)
            if (Site.Here == null && (league is LocalLeague || _account.SignedIn)) (Season.PlayTogether, Season.JoinRoom) = (PlayTogether, room => Lobby(() => OnlineRoom.Join(_account, room)));
            if (league is LocalLeague) (Season.CopySave, Season.DeleteSave) = (CopyLeague, DeleteLeague);
            if (league is LocalLeague) Season.DesignTeam = (team, skater, goalie) =>
            {
                _designing = _teams.JustThis(team, (skater.LastName, skater.Id), (goalie.LastName, goalie.Id));
                Go(Page.Design);
            };
            // (On the website a team's own manager designs it, and it goes to everybody in the league.)
            else if (Site.Here == null) Season.DesignTeam = (team, skater, goalie) =>
            {
                _designing = _teams.JustThis(team, (skater.LastName, skater.Id), (goalie.LastName, goalie.Id), Season.Kept(team));
                Go(Page.Design);
            };
            _back.Clear();
            _back.Push(Page.Main);
            Draw(Page.Season);
        }

        /// <summary>The pro career that's open, with its league behind it. It stays open while its games are played.</summary>
        public CareerView? Career { get; private set; }

        /// <summary>Into a pro career.</summary>
        public void EnterCareer(LocalLeague league)
        {
            _league = league;
            Career = new CareerView(league, ExitCareer, PlayHis) { Film = ShowFilm, Staged = ShowScene, Around = LookAround };
            if (_saves != null && _careers != null)
            {
                Career.Found = (after, chair) => (chair ? _saves : _careers).Away(s => s.Found(after));
                Career.Into = (after, chair) =>
                {
                    Shut();
                    if (chair) Enter(after);
                    else EnterCareer(after);
                };
            }
            _back.Clear();
            _back.Push(Page.Main);
            Draw(Page.Career);
        }

        /// <summary>The league he plays in, to look at, and back to his page. It's the same league, so it stays open.</summary>
        private void LookAround()
        {
            if (_league == null) return;
            Season = new LeagueView(_league, () =>
            {
                Season?.Close();
                Season = null;
                Draw(Page.Career);
            }, SettingsOf, true);
            Draw(Page.Season);
        }

        private void ExitCareer()
        {
            Shut();
            _back.Clear();
            _back.Push(Page.Main);
            Draw(Page.Careers);
        }

        /// <summary>Clips from his own games, and then back to the page he was on.</summary>
        private void ShowFilm(IReadOnlyList<string> clips)
        {
            _app.StartFilm(clips, FromTheIce);
            Close();
        }

        /// <summary>Back to his page, from something that was filmed.</summary>
        private void FromTheIce()
        {
            _app.StartDemo();
            _back.Clear();
            _back.Push(Page.Main);
            Draw(Page.Career);
        }

        /// <summary>A scene of a career's that's filmed on the ice (<see cref="CareerView.Staged"/>).</summary>
        private void ShowScene(HockeyGM.Season.Moment m, string from)
        {
            if (m.Kind == "net") _app.StartAlone(from, m.Title, m.Text, FromTheIce);
            else
            {
                var setup = Dressed(from);
                _app.StartStage(m.Kind, setup, setup.People![0].PlayerId!, m.Title, m.Text, FromTheIce, m.Kind == "banner" ? m.Name : "",
                    m.Said.Count == 0 ? null : new StageFilm.Talk { WithId = m.With ?? "", Title = m.Title, Lines = m.Said });
            }
            Close();
        }

        /// <summary>A career's next game, on the ice: only his own shifts are his to play.</summary>
        private void PlayHis(string json, string? star, string? move, HockeyGM.Season.Moment? walk)
        {
            if (_league is not { } league) return;
            var setup = Dressed(json);
            Shown(() =>
            {
                _booking = null;
                void Game() => _app.StartCareer(setup, new LeagueGame { LeagueId = league.Id, LeagueName = league.Name, GameId = setup.Game.Id, Solo = true, Career = true }, star, move);
                // (The match makes its own of the setup, so the walk out to it can have the same one.)
                if (walk != null) _app.StartStage(walk.Kind, setup, setup.People![0].PlayerId!, walk.Title, walk.Text, Game);
                else Game();
                Close();
            });
        }

        /// <summary>Open a friends' league. What of it needn't be sent again is kept beside the sign-in.</summary>
        private async Task<ILeague> OpenFriends(string id)
        {
            var folder = System.IO.Path.Combine(_account.Folder ?? Application.temporaryCachePath, "friends", string.Concat(id.Split(System.IO.Path.GetInvalidFileNameChars())));
            return await ServerLeague.Open(_account.ForLeagues(), id, folder, HockeyGM.Match.CoreInfo.Version, () => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        }

        /// <summary>A game of the open league, its teams in what was designed for them here: that goes before the league's own in a league on this computer.</summary>
        private MatchSetup Dressed(string json)
        {
            var setup = ContractJson.ReadSetup(json);
            if (_league is not LocalLeague) return setup;
            Designs.Wear(setup.Home);
            Designs.Wear(setup.Away);
            return setup;
        }

        /// <summary>Play the open league's next game on the ice. The league waits behind it, and isn't changed until there's a result.</summary>
        private void PlayOwn(string json)
        {
            if (_league is not { } league) return;
            var setup = Dressed(json);
            Shown(() => PlayOwn(league, setup));
        }

        private void PlayOwn(ILeague league, MatchSetup setup)
        {
            _booking = null;
            _app.StartLeague(setup, new LeagueGame { LeagueId = league.Id, LeagueName = league.Name, GameId = setup.Game.Id, Solo = league is LocalLeague });
            Close();
        }

        /// <summary>Watch a game of the open league, played by the AI. From a simcast, the page it was left on is there again if it isn't watched to the end.</summary>
        private void Watch(string json, bool taken)
        {
            if (_league is not { } league) return;
            var setup = Dressed(json);
            var mine = Season?.Overview?.MyTeam?.Id;
            _booking = null;
            _app.StartWatched(setup, new LeagueGame { LeagueId = league.Id, LeagueName = league.Name, GameId = setup.Game.Id, Solo = league is LocalLeague, Watched = true, Taken = taken },
                mine == setup.Home.Id ? Side.Home : mine == setup.Away.Id ? Side.Away : (Side?)null);
            Close();
        }

        /// <summary>Play it online: a room is opened for it, and the puck is dropped from there. The league that's on this computer lets anybody help its manager.</summary>
        private Task PlayTogether(string json, List<Person> people)
        {
            if (_league is not { } league) return Task.CompletedTask;
            var setup = Dressed(json);
            var solo = league is LocalLeague;
            if (solo)
            {
                people[0].Name = OnlineScreen.Known(_account);
                setup.People = people;
                _app.TuneUp(setup.Rules.Sliders);
            }
            return Lobby(() => OnlineRoom.Open(_account, setup, new LeagueGame { LeagueId = league.Id, LeagueName = league.Name, GameId = setup.Game.Id, Solo = solo }));
        }

        /// <summary>Into a room for a league's game, from whichever page that was asked on.</summary>
        private async Task Lobby(Func<Task<OnlineRoom>> find)
        {
            var (from, league) = (Open, _league);
            OnlineRoom room;
            try
            {
                room = await find();
            }
            catch (LeagueException e) when (from == Page.Season)
            {
                throw new InvalidOperationException(e.Message, e);
            }
            Take(room);
            if (Open == from && _league == league)
            {
                _booking = null;
                Go(Page.Online);
            }
            else LeaveRoom(); // (he has gone somewhere else meanwhile)
        }

        /// <summary>The game just played goes into the league that's open.</summary>
        public void Book(MatchResult result)
        {
            if (_app.Career is { } his && Career != null) _booking = Career.Book(ContractJson.Write(result), his.Write(), _app.Cutting is { } reel && _app.Match is { } over ? goals => reel.Finish(over, goals) : null);
            else if (_league != null) _booking = _app.League?.Watched == true ? _league.BookWatched(ContractJson.Write(result)) : _league.BookOwnGame(ContractJson.Write(result));
        }

        /// <summary>How that's going, and whether it went wrong.</summary>
        private (string Words, bool Trouble) Booked => _booking is not { } b ? ("", false)
            : !b.IsCompleted ? ("Putting it in the league...", false)
            : b.IsFaulted ? ($"{b.Exception!.GetBaseException().Message}. {(_app.League?.Taken == true ? "The simcast's result counts." : "The game is still there to be played.")}", true)
            : _app.League?.Career == true ? ("", false) : ("It's in the league, and counts once the day is finished.", false);

        /// <summary>Close the league that's open and go back to the list of them. It saves on the way.</summary>
        public void Exit()
        {
            var friends = _league is ServerLeague;
            Shut();
            _back.Clear();
            _back.Push(Page.Main);
            Draw(friends ? Page.League : Page.Leagues);
        }

        /// <summary>Copy the league that's open. It's closed meanwhile, so the copy has everything, and opened again.</summary>
        private void CopyLeague()
        {
            if (_league is not { } league || _saves == null) return;
            var (id, name) = (league.Id, league.Name);
            Shut();
            _closing.Wait(10000);
            var said = "";
            try
            {
                var copy = $"{(name.Length > 50 ? name.Substring(0, 50) : name)} (copy)";
                _saves.Copy(id, copy);
                said = $"Saved as {copy}. This is still {name}.";
            }
            catch (Exception e) when (e is SaveException or System.IO.IOException or UnauthorizedAccessException)
            {
                said = e.Message;
            }
            try
            {
                Enter(_saves.Open(id));
            }
            catch (SaveException e)
            {
                Debug.LogException(e);
                Exit();
                return;
            }
            Season!.Go(new SettingsScreen());
            Season.Say(said);
        }

        /// <summary>Delete the league that's open, and go back to the list.</summary>
        private void DeleteLeague()
        {
            if (_league is not { } league || _saves == null) return;
            var id = league.Id;
            Shut();
            _closing.Wait(10000);
            try
            {
                _saves.Delete(id);
            }
            catch (Exception e) when (e is SaveException or System.IO.IOException or UnauthorizedAccessException)
            {
                Debug.LogException(e);
            }
            Exit();
        }

        private void Shut()
        {
            Season?.Close();
            Season = null;
            Career?.Close();
            Career = null;
            try
            {
                _booking?.Wait(10000); // (a game that has just ended)
            }
            catch (AggregateException e)
            {
                Debug.LogException(e.GetBaseException());
            }
            _booking = null;
            if (_league != null) _closing = _league.Close();
            _league = null;
        }

        /// <summary>The game is closing: see the league safely onto the disk first.</summary>
        public void Quit()
        {
            var room = _room != null;
            LeaveRoom();
            if (room) _account.Finish(2000);
            Shut();
            try
            {
                _closing.Wait(10000);
            }
            catch (AggregateException e)
            {
                Debug.LogException(e.GetBaseException());
            }
        }

        /// <summary>How large the league's screens are drawn: the text size in the settings.</summary>
        public float Scale => Open is Page.Leagues or Page.Season or Page.Careers or Page.Career or Page.Settings ? Prefs.TextScale : 1;

        /// <summary>A gamepad's shortcuts and the keyboard's, where there are any.</summary>
        public void Shortcuts(Gamepad? pad, Keyboard? keys)
        {
            if (LetterBoard.Open is { } board)
            {
                if (pad != null && Device.Pad) board.Keys(pad);
                return;
            }
            if (Open == Page.Season) Season?.Keys(pad, keys);
            if (Open == Page.Career) Career?.Keys(pad);
            if (_studio != null && pad != null && Device.Pad) _studio.Keys(pad, Time.unscaledDeltaTime);
            _shots?.Keys(pad, keys, Time.unscaledDeltaTime);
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

        /// <summary>The game somebody hosts, as it's been chosen: he's the first of its people.</summary>
        private MatchSetup OnlineSetup()
        {
            var (mine, theirs) = (Math.Max(0, _teams.IndexOf(Prefs.Mine)), _teams.IndexOf(Prefs.Theirs));
            if (theirs < 0 || theirs == mine) theirs = (mine + 1) % _teams.All.Count;
            var home = Prefs.AtHome;
            var setup = _teams.Exhibition(home ? mine : theirs, home ? theirs : mine);
            var (here, there) = home ? ("home", "away") : ("away", "home");
            setup.ControlledSide = null;
            setup.People = OnlineScreen.People(here, there, OnlineScreen.Known(_account), Prefs.Mates, Prefs.Rivals, Prefs.Place);
            setup.Difficulty = Prefs.Level;
            _app.TuneUp(setup.Rules.Sliders);
            setup.Rules.PeriodSeconds = Prefs.Minutes * 60;
            setup.Seed = unchecked((uint)DateTime.UtcNow.Ticks);
            return setup;
        }

        private void Matchup()
        {
            var p = Panel("PLAY A GAME", "panel wide");
            TeamCards(p);
            p.Pick("Difficulty", MatchApp.LevelNames, Math.Max(0, Array.IndexOf(MatchApp.Levels, Prefs.Level)), i => Prefs.Level = MatchApp.Levels[i]);
            p.Pick("Periods", MatchApp.PeriodChoices.Select(n => $"{n} min").ToArray(), Math.Max(0, Array.IndexOf(MatchApp.PeriodChoices, Prefs.Minutes)), i => Prefs.Minutes = MatchApp.PeriodChoices[i]);
            p.Pick("You play", new[] { "At home", "Away" }, Prefs.AtHome ? 0 : 1, i => Prefs.AtHome = i == 0);
            p.Pick("You wear", new[] { "Usual jersey", "Third jersey" }, Prefs.Third ? 1 : 0, i => Prefs.Third = i == 1);
            var foot = p.Box("foot");
            foot.Press("Back", Back);
            if (Site.Here == null) foot.Press("Design your team", () => Go(Page.Design));
            foot.Press("Drop the puck", () => Shown(() => Play(practice: false)), "button main first");
        }

        /// <summary>The two teams, each with arrows to choose another.</summary>
        private void TeamCards(VisualElement p)
        {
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
                cards[k].Q<Button>(by < 0 ? "<" : ">").Focus(); // (the card was made again)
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
        }

        private void DesignTeam()
        {
            var teams = _designing ?? _teams;
            _designing = null;
            var t = teams.All[Math.Max(0, teams.IndexOf(Prefs.Mine))];
            var numbers = KitCheck.Numbers(t);
            (string, string) Who(PlayerSetup p) => (p.LastName, numbers[p.Id].ToString());
            var stage = new KitStage(1000, 1000, Who(t.Players.Where(o => !o.IsGoalie).OrderByDescending(o => o.Overall).First()), Who(t.Players.First(o => o.IsGoalie)));
            _studio = new Studio(_root, teams, t.Abbr, stage, Back);
        }

        private void ShotsPage()
        {
            var t = _teams.All[Math.Max(0, _teams.IndexOf(Prefs.Mine))];
            var him = t.Players.Where(o => !o.IsGoalie).OrderByDescending(o => o.Overall).First();
            var keeper = t.Players.First(o => o.IsGoalie);
            var numbers = KitCheck.Numbers(t);
            _root.Add(_shots = new MoveStudio(t, him, numbers[him.Id].ToString(), keeper, numbers[keeper.Id].ToString(), Back));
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
            var panel = Panel("SETTINGS");
            var p = panel.Add(new ScrollView(ScrollViewMode.Vertical), "list settings").contentContainer;
            for (var i = 0; i < 3; i++) SettingsOf(p, i);
            panel.Box("foot").Press("Back", Back, "button first");
        }

        /// <summary>The game's own settings, a part at a time: the game, its sound, its controls. A league's settings have them too.</summary>
        private void SettingsOf(VisualElement p, int part)
        {
            if (part == 1)
            {
                p.Pick("Effects", Prefs.VolumeNames, Prefs.Loudness(SoundGroup.Rink), i => Prefs.Loudness(SoundGroup.Rink, i));
                p.Pick("Crowd", Prefs.VolumeNames, Prefs.Loudness(SoundGroup.Crowd), i => Prefs.Loudness(SoundGroup.Crowd, i));
                p.Pick("Horn song and organ", Prefs.VolumeNames, Prefs.Loudness(SoundGroup.Music), i => Prefs.Loudness(SoundGroup.Music, i));
                return;
            }
            if (part == 2)
            {
                p.Pick("Mouse skill stick", Prefs.StickNames, Prefs.Stick, i => Prefs.Stick = i);
                p.Pick("Controller", SchemeNames, (int)Prefs.Scheme, i => Prefs.Scheme = (PadScheme)i);
                p.Pick("Vibration", new[] { "On", "Off" }, Prefs.Vibration ? 0 : 1, i =>
                {
                    Prefs.Vibration = i == 0;
                    Rumble.Kick(0.5f, 0.5f, 0.25f); // so he feels what he's turned on
                });
                p.Pick("Button reminders", new[] { "On", "Off" }, Prefs.Hints ? 0 : 1, i => Prefs.Hints = i == 0);
                p.Text(Device.Pad ? "In a game, up on the d-pad changes the camera, and left and right zoom." : "In a game, V changes the camera and the mouse wheel zooms.", "dim note");
                p.Text(Device.Pad ? "In a pro career the d-pad is for what your skills let you call. Then only down changes the camera." : "In a pro career I, J, K and L are for what your skills let you call.", "dim note");
                return;
            }
            if (_saves != null) p.Pick("Text size in leagues", Prefs.TextNames, Prefs.TextSize, i => Prefs.TextSize = i);
            VisualElement angle = null!;
            p.Pick("Camera", MatchApp.ViewNames, (int)_app.View, i =>
            {
                _app.View = (GameView)i;
                Angle();
            });
            angle = p.Box("angle");
            Angle();

            // Each view keeps its own angle; straight down has none.
            void Angle()
            {
                angle.Clear();
                var (least, most) = GameCamera.Tilts(_app.View);
                if (least < most) angle.Add(new Dial("Camera angle", least, most, Math.Round(_app.Tilt), 1, v => _app.Tilt = (float)v, v => $"{v:0}\u00b0"));
            }
            p.Pick("Graphics", Quality.Names, Prefs.Graphics, i =>
            {
                Prefs.Graphics = i;
                Quality.Apply();
            });
            p.Pick("Names on the ice", new[] { "Everyone", "Your team", "Off" }, (int)Prefs.Names, i => Prefs.Names = (Names)i);
            p.Pick("Games you watch", MatchApp.LevelNames, Math.Max(0, Array.IndexOf(MatchApp.Levels, Prefs.WatchLevel)), i => Prefs.WatchLevel = MatchApp.Levels[i]);
            p.Pick("Pre-game show", PreGame.Lengths, Prefs.Evening, i => Prefs.Evening = i);
            p.Pick("Replays and intros", new[] { "On", "Off" }, Prefs.Broadcast ? 0 : 1, i => Prefs.Broadcast = i == 0);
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
            Physics(p.Box("physics"));
            if (Site.Here != null) return;
            p.Pick("Look for new versions", new[] { "On", "Off" }, Prefs.Updates ? 0 : 1, i => Prefs.Updates = i == 0);
            var crashes = p.Box("setting");
            crashes.Text("Crash reports", "setting-label");
            crashes.Press("Open the folder", Crashes.Show, "small-button");
            crashes.Text("They stay on this computer.", "dim");
        }

        // ------------------------------------------------------------------ the first game

        /// <summary>What he's about to play, until he's seen how.</summary>
        private Action? _then;

        /// <summary>Into a game; before the very first one, the few controls it takes to play it.</summary>
        private void Shown(Action play)
        {
            if (Prefs.ShownGame)
            {
                play();
                return;
            }
            _then = play;
            Go(Page.First);
        }

        /// <summary>What it takes to play a first game, out of <see cref="Keys"/>.</summary>
        private static readonly string[] Few = { "Skate and aim", "Snap or wrist shot", "Slap shot", "Shoot (hold: slap shot)", "Pass (hold: saucer)", "Body check", "Poke check", "Switch player", "Skate all out (tires him)" };

        private void FirstGame()
        {
            var p = Panel("YOUR FIRST GAME", "panel first-game");
            p.Text("You play whoever has the puck. Without it, switch to the man you want. This is all you need to start:", "dim");
            var table = p.Box("table");
            foreach (var (what, mouse, words, act) in Keys)
            {
                if (Array.IndexOf(Few, what) < 0) continue;
                // One way to shoot is enough to start with: the stick where the layout is about it, or else the button.
                var stick = Device.Pad && Prefs.Scheme == PadScheme.SkillStick;
                if (stick ? act == PadActs.Shoot : act == PadActs.None && what.Contains("shot")) continue;
                var row = table.Box("row");
                row.Text(what, "cell wide");
                if (Device.Pad) PadCell(row, words, act);
                else row.Text(mouse, "cell key");
            }
            p.Text(Device.Pad ? $"The rest is under Controls: press {Device.Name(PadKeys.Select)} in a game." : "The rest is under Controls: press H in a game.", "dim note");
            var foot = p.Box("foot");
            foot.Press("Practice first", () => On(() => Play(practice: true)));
            foot.Press("Play", () => On(_then), "button main first");

            void On(Action? go)
            {
                Prefs.ShownGame = true;
                _then = null;
                (go ?? (() => Play(practice: false)))();
            }
        }

        /// <summary>The sliders over how hard a game is and how it plays, each in per cent of normal.</summary>
        private void Physics(VisualElement p)
        {
            p.Clear();
            p.Text("DIFFICULTY", "section");
            p.Text(_app.Current == MatchApp.Mode.Live ? "This game keeps what it started with; the next one takes the new settings." : "100% is normal. For your own games and leagues; in a friends' league everybody's are the same.", "dim note");
            void One(string name, float least, float most, float now, Action<float> set, string help)
            {
                p.Box("angle").Add(new Dial(name, Math.Round(least * 100), Math.Round(most * 100), Math.Round(now * 100), 10, v => set((float)v / 100), v => v <= 0 ? "Off" : $"{v:0}%"));
                if (help != "") p.Text(help, "dim note under");
            }
            foreach (var t in _app.Tunings.Where(t => t.Level)) One(t.Name, t.Least, t.Most, _app.Tuned(t), v => _app.Tune(t, v), t.Help);
            p.Text("PHYSICS", "section");
            foreach (var t in _app.Tunings.Where(t => !t.Level)) One(t.Name, t.Least, t.Most, _app.Tuned(t), v => _app.Tune(t, v), t.Help);
            One("Stick, arm and leg contact", 0, 2, _app.Contact, v => _app.Contact = v, "Off, they pass through each other.");
            p.Box("setting").Press("Back to normal", () =>
            {
                foreach (var t in _app.Tunings) _app.Tune(t, 1);
                _app.Contact = 1;
                Physics(p);
                p.Query<Button>().Last()?.Focus();
            }, "small-button");
        }

        public static readonly string[] SchemeNames = { "Skill stick", "Buttons" };

        /// <summary>What there is to do, how on a mouse and keyboard, and on a gamepad: in words, or whichever button it is in the layout chosen.</summary>
        /// <summary>A fight has the same buttons whatever the layout.</summary>
        private static readonly (string What, string Mouse, PadKeys Key, string Pad)[] FightKeys =
        {
            ("At a whistle: ask the nearest man to fight", "Hold Q", PadKeys.Y, "Hold it"),
            ("Asked to fight: drop the gloves (do nothing and he skates away)", "Q", PadKeys.Y, ""),
            ("Fighting: pull him about and push him back", "W A S D", PadKeys.None, "Left stick"),
            ("...take hold of him", "Hold Space", PadKeys.LT, "Hold it"),
            ("...chin down, tie him up", "Hold Z", PadKeys.RT, "Hold it"),
            ("...punch over the top (a tucked chin stops it)", "Right button", PadKeys.A, "or right stick up"),
            ("...punch from underneath (gets round a tucked chin)", "Left button", PadKeys.B, "or right stick down"),
        };

        private static readonly (string What, string Mouse, string Pad, PadActs Act)[] Keys =
        {
            ("Skate and aim", "W A S D, and the cursor aims", "Left stick", PadActs.None),
            ("Pick a corner, shot started", "The cursor, over the net", "Left stick: up is high", PadActs.None),
            ("Skate all out at once (held over, he does after a moment)", "Hold Left Shift", "", PadActs.Hustle),
            ("Handle the puck (his left and right)", "Hold middle button, move mouse", "Right stick, left and right", PadActs.None),
            ("Snap or wrist shot", "Middle button, mouse up", "Right stick up", PadActs.None),
            ("Slap shot", "Middle button, mouse down, then up", "Right stick down, then up", PadActs.None),
            ("Backhand", "Middle button, to his backhand, then up", "Right stick to his backhand, then up", PadActs.None),
            ("Toe drag", "Middle button, forehand, roll it down", "Right stick to his forehand, roll it down", PadActs.None),
            ("Toe drag and shoot", "The same, then up", "then down, then up", PadActs.Toe),
            ("Fake a shot", "Middle button, mouse down, let go", "Right stick down, then let go", PadActs.None),
            ("Shoot (hold: slap shot)", "Right button", "", PadActs.Shoot),
            ("One-timer", "Right button as the pass comes", "Right stick up as the pass comes", PadActs.None),
            ("Pass (hold: saucer)", "Left button", "", PadActs.Pass),
            ("Saucer pass", "R", "", PadActs.Saucer),
            ("Flip it over everybody: out, or in", "B", "", PadActs.Flip),
            ("Protect the puck", "Z", "", PadActs.Protect),
            ("Switch player", "E or Tab", "", PadActs.Switch),
            ("Body check", "Space", "", PadActs.Check),
            ("Pin him on the boards", "Keep Space down, up against him", "Keep the check button down", PadActs.None),
            ("Poke check", "Left button or F", "", PadActs.Poke),
            ("Stick out in one hand", "Hold either, aim with the mouse", "Hold it, right stick moves it", PadActs.Poke),
            ("Stick lift", "C", "", PadActs.Lift),
            ("Block a shot", "B", "", PadActs.Block),
            ("Skate backward", "X", "", PadActs.Backskate),
            ("Call for the puck", "Q", "", PadActs.Call),
            ("Your goalie, with the puck: skate", "W A S D", "Left stick", PadActs.None),
            ("...pass it", "Left button", "", PadActs.Pass),
            ("...fire it out", "Right button", "Right stick up", PadActs.Shoot),
            ("...cover it for a whistle", "Z", "", PadActs.Protect),
            ("Faceoff: pick and go", "W A S D, then left button", "Flick the right stick as it lands", PadActs.None),
            ("Faceoff: pick first", "W A S D before the drop", "Hold the left stick, then A", PadActs.None),
            ("Camera and zoom", "V, mouse wheel", "D-pad", PadActs.None),
            ("Pause", "Esc", Start, PadActs.None),
        };
        private const string Start = "Menu or Options";

        /// <summary>How something is done on a gamepad: its button in the layout chosen, or words.</summary>
        private static void PadCell(VisualElement row, string words, PadActs act)
        {
            var (with, without) = (PadLayout.KeyFor(Prefs.Scheme, act, true), PadLayout.KeyFor(Prefs.Scheme, act, false));
            var pad = row.Box("cell-pad");
            if (act != PadActs.None && (with != PadKeys.None || without != PadKeys.None))
            {
                pad.Cap(with != PadKeys.None ? with : without);
                // The same button does something else for a man with the puck, or for one without.
                if (words == "" && with != without) pad.Text(with != PadKeys.None ? "with the puck" : "without the puck", "cell-note");
                if (act == PadActs.Check && Prefs.Scheme == PadScheme.SkillStick) pad.Text("or flick the right stick", "cell-note");
            }
            else if (act == PadActs.Saucer) pad.Text("Hold the pass button", "cell-note");
            if (words != "") pad.Text(words == Start ? Device.Name(PadKeys.Start) : words, "cell-words");
        }

        private void Controls()
        {
            var p = Panel("CONTROLS", "panel wide");
            var list = p.Add(new ScrollView(ScrollViewMode.Vertical), "list tall");
            p.Insert(1, p.Pick("Controller", SchemeNames, (int)Prefs.Scheme, i =>
            {
                Prefs.Scheme = (PadScheme)i;
                Fill();
            }));
            Fill();
            p.Box("foot").Press("Back", Back, "button first");

            void Fill()
            {
                var at = list.scrollOffset;
                list.contentContainer.Clear();
                var table = list.contentContainer.Box("table");
                var head = table.Box("row head");
                head.Text("", "cell wide");
                head.Text("Controller", "cell key");
                head.Text("Mouse and keyboard", "cell key");
                foreach (var (what, mouse, words, act) in Keys)
                {
                    var (with, without) = (PadLayout.KeyFor(Prefs.Scheme, act, true), PadLayout.KeyFor(Prefs.Scheme, act, false));
                    if (act == PadActs.Toe && with == PadKeys.None) continue; // a layout with another use for that click
                    var row = table.Box("row");
                    row.Text(what, "cell wide");
                    PadCell(row, words, act);
                    row.Text(mouse, "cell key");
                }
                foreach (var (what, mouse, key, words) in FightKeys)
                {
                    var row = table.Box("row");
                    row.Text(what, "cell wide");
                    var pad = row.Box("cell-pad");
                    if (key != PadKeys.None) pad.Cap(key);
                    if (words != "") pad.Text(words, "cell-words");
                    row.Text(mouse, "cell key");
                }
                list.scrollOffset = at;
            }
        }

        // ------------------------------------------------------------------ during and after

        private void Pause()
        {
            var p = Panel("PAUSED", "panel slim");
            p.Press("Resume", Close, "menu-button first");
            if (_app.Watching)
                p.Press("To the end", () =>
                {
                    _app.ToTheEnd = true;
                    Close();
                }, "menu-button");
            p.Press("Box score", () => Go(Page.Box), "menu-button");
            if (!_app.Watching) p.Press("Controls", () => Go(Page.Controls), "menu-button");
            p.Press("Settings", () => Go(Page.Settings), "menu-button");
            p.Press(_app.Current == MatchApp.Mode.Replay ? "Leave the replay" : "Leave the game", Leave, "menu-button");
            if (_app.Online != null) p.Text(_app.Online.Hosting ? "The game waits for you. It runs on your computer: if you leave, it's over for both of you." : "The game waits for you. If you leave, the computer plays for you until you join again with the same code.", "dim wrap note");
            if (_app.League is { Watched: true } seen) p.Text(seen.Taken ? "If you leave, it ends as it did in the simcast." : "If you leave before the end, the game is still there to be played.", "dim wrap note");
            else if (_app.League is { Career: true }) p.Text("If you leave, the game starts over from the opening faceoff when you come back.", "dim wrap note");
            else if (_app.League != null) p.Text("This is a league game. If you leave, it starts over from the opening faceoff when you come back.", "dim wrap note");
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
            if (_app.Online != null) p.Text(_app.Online.Many ? "The next period starts when everybody's ready, or after half a minute." : "The next period starts when you're both ready, or after a minute.", "dim wrap");
            p.Box("foot").Press("Next period", NextPeriod, "button main first");
        }

        private void GameOver()
        {
            var m = _app.Match!;
            var how = m.ShootoutWinner.HasValue ? "FINAL, SHOOTOUT" : m.Period > m.Setup.Rules.Periods ? "FINAL, OVERTIME" : "FINAL";
            var p = Panel(how, "panel wide");
            Report.Build(p, m);
            var league = _app.League != null;
            var solo = _app.League?.Solo == true;
            if (league) _sending = p.Text(solo ? Booked.Words : _account.Note, "league-note");
            var foot = p.Box("foot");
            if (Career != null)
            {
                foot.Press("What the coach saw", Leave, "button main first");
                return;
            }
            if (!league || Season == null) foot.Press("Main menu", Leave, _app.Online != null ? "button main first" : "button");
            var online = _app.Online != null;
            if (_app.RecordingPath != "") foot.Press("Watch the replay", () =>
            {
                LeaveRoom();
                _app.StartReplay(_app.RecordingPath);
                if (_app.Current == MatchApp.Mode.Replay) Close();
                else Leave();
            });
            if (league && Season != null) foot.Press("Back to the league", Leave, "button main first");
            else if (league && Site.Here != null) foot.Press("Back to the league", Site.Leave, "button main first");
            else if (league)
                foot.Press("Friends' leagues", () =>
                {
                    Leave();
                    Go(Page.League);
                }, "button main first");
            else if (!online) foot.Press("Play again", () => Play(practice: false), "button main first");
        }
    }
}
