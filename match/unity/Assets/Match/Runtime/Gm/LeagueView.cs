#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using HockeyGM.Match.Design;
using HockeyGM.Match.Sound;
using HockeyGM.Match.View;
using HockeyGM.Season;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace HockeyGM.Game.Gm
{
    /// <summary>
    /// A league that's open, and the frame around every page of it: the club's dressing room behind it, the rail of pages, and a
    /// bar along the bottom with moving the league on, the inbox and search (or a gamepad's buttons for them). It keeps where you've been, so Back works as in a browser. Everything it shows comes from
    /// <see cref="ILeague"/>, on another thread, so nothing here waits: <see cref="Update"/> takes answers as they arrive.
    /// </summary>
    public sealed class LeagueView
    {
        /// <summary>While the league is being moved on, the page is drawn again this often (seconds).</summary>
        private const float Refresh = 1.2f;

        /// <summary>These are on the rail only while they're happening. The rest of the year they're views of Schedule and Free agents.</summary>
        internal const string Playoffs = "Playoffs", ReSign = "Re-sign";

        /// <summary>Whether the rail has this page now.</summary>
        internal bool On(string name) => name switch { Playoffs => Overview?.Phase == "playoffs", ReSign => Overview is { OffseasonStage: "re-sign", MyTeam: not null }, _ => true };

        /// <summary>The pages there will be. Those without a page yet are shown faintly, so the rail is laid out for all of them.</summary>
        private static readonly (string Group, string Name, Func<LeagueView, LeaguePage>? Make)[] Rail =
        {
            ("", "Home", _ => new HomeScreen()),
            ("Team", "My team", v => new TeamScreen(v.Overview!.MyTeam!.Id)),
            ("Team", "Lineup", _ => new LineupScreen()),
            ("Team", "Staff", _ => new StaffScreen()),
            ("League", "Standings", _ => new StandingsScreen()),
            ("League", "Schedule", v => new ScheduleScreen(v.On(Playoffs) ? false : null)),
            ("League", Playoffs, _ => new ScheduleScreen(true)),
            ("League", "Players", _ => new PlayersScreen()),
            ("League", "News", _ => new NewsScreen()),
            ("Moves", "Trades", _ => new TradesScreen()),
            ("Moves", ReSign, _ => new FreeAgentsScreen("re-sign", true)),
            ("Moves", "Free agents", v => new FreeAgentsScreen(v.Overview!.OffseasonStage)),
            ("Moves", "Draft", v => v.Overview!.OffseasonStage == "fantasy-draft" ? new FantasyScreen() : new DraftScreen()),
        };

        public readonly ILeague League;
        public readonly VisualElement Root = new VisualElement();
        public LeagueOverview? Overview { get; private set; }
        public LeaguePage Page { get; private set; }
        /// <summary>The league has answered, and there's a page to look at.</summary>
        public bool Drawn => Overview != null;

        private readonly Action _leave;
        /// <summary>Fills in the game's own settings: the game, its sound or its controls.</summary>
        internal readonly Action<VisualElement, int> GameSettings;
        /// <summary>Copy this league's save, or delete it. Whoever opened it does that.</summary>
        internal Action? CopySave, DeleteSave;
        /// <summary>Open the team editor on this team, with two of its men to wear it. In a friends' league that's the player's own team.</summary>
        internal Action<TeamInfo, PlayerInfo, PlayerInfo>? DesignTeam;

        /// <summary>For the team editor in a friends' league: what the player's team wears there, and how a new design gets to the others.</summary>
        internal (HockeyGM.Match.Contract.TeamDesign? Worn, bool Unsent, Action<HockeyGM.Match.Contract.TeamDesign?> Keep) Kept(TeamInfo team)
        {
            var unsent = Designs.Held(League.Id, out var d);
            return (unsent ? d : Designs.Made(team.Abbr), unsent, Send);
        }

        private void Send(HockeyGM.Match.Contract.TeamDesign? design)
        {
            if (League is not ServerLeague site) return;
            async Task Sending()
            {
                try
                {
                    await site.SaveDesign(design == null ? null : HockeyGM.Match.Contract.ContractJson.Write(design), design == null ? new List<string>() : DesignCode.PicturesIn(design), Pictures.Packed);
                }
                catch (InvalidOperationException e)
                {
                    throw new InvalidOperationException($"{e.Message.TrimEnd('.')}. Your design isn't lost: press Design again, then Done.", e);
                }
                Designs.Sent(site.Id);
            }
            Designs.Hold(site.Id, design);
            Say("Sending your design to the league...");
            Do(Sending(), () => Say("Everyone in the league sees your design now."));
        }

        /// <summary>What the league's teams wear, with the pictures in it that aren't on this computer yet.</summary>
        private async Task<Dictionary<string, string>> Wardrobe()
        {
            var made = await League.Designs();
            if (League is ServerLeague site) await Pictures.Fetch(made.Values.Select(json => Designs.Read(json, out _)).OfType<HockeyGM.Match.Contract.TeamDesign>(), site.Picture);
            return made;
        }

        /// <summary>Start the match for the team's own game, from its MatchSetup. Whoever opened the league does that. Null where there's no ice.</summary>
        internal Action<string>? PlayGame;
        /// <summary>Watch the AI play a game, from its MatchSetup, and whether it was taken up from its simcast.</summary>
        internal Action<string, bool>? WatchGame;

        /// <summary>One of today's games in 3D, the AI playing both teams: from its opening faceoff, or from this many seconds into its simcast.</summary>
        internal void WatchOnIce(double gameId, double? from = null)
        {
            if (_watching is { IsCompleted: false } || WatchGame == null) return;
            var asked = _watching = League.WatchOnIce(gameId, from);
            Do(asked, () => WatchGame(asked.Result, from != null));
        }

        private Task<string>? _watching;
        /// <summary>Whether games can be watched in 3D here. (In a friends' league only your own, from where it's played.)</summary>
        internal bool Watches => WatchGame != null && Overview?.Friends == null;
        /// <summary>The same with friends, or against the other manager, on their own computers: a room is opened for it. Null for whoever isn't signed in to the website.</summary>
        internal Func<string, List<HockeyGM.Match.Contract.Person>, Task>? PlayTogether;
        /// <summary>Into the room the other manager has opened for it.</summary>
        internal Func<string, Task>? JoinRoom;
        private readonly List<LeaguePage> _back = new List<LeaguePage>();
        private readonly List<(Task Task, Action? Then)> _doing = new List<(Task, Action?)>();
        private readonly VisualElement _behind, _picture, _rail, _brand, _top, _facts, _side, _strip, _fill, _foot, _hints, _over, _tip;
        private readonly Label _title, _date, _stripText, _say, _tipText;
        private readonly Button _goBack, _inbox, _sim, _more;
        private readonly TextField _search;
        private readonly ScrollView _content;
        private readonly Dictionary<string, Button> _tabs = new Dictionary<string, Button>();
        private readonly Room _room = new Room();
        /// <summary>The two teams' best men, for a page about their game.</summary>
        internal readonly Faceoff Faceoff = new Faceoff();
        private readonly Portraits _faces = new Portraits(320), _large = new Portraits(720);
        private readonly List<(VisualElement On, Portraits.Sitter Who, Portraits By)> _portraits = new List<(VisualElement, Portraits.Sitter, Portraits)>();
        private LookEditor? _looks;
        private string _footed = "";

        private Task<LeagueOverview>? _asking;
        private double _designs;
        private HashSet<string> _offers = new HashSet<string>();
        private double _unread;
        private Task? _askingPage;
        private bool _stale = true;
        /// <summary>Counts down once the mouse button is let go: a page isn't drawn again under a press, or before the press has been heard.</summary>
        private int _held;
        private bool Pressing => _held > 0;
        private float _since, _saidFor, _typed = -1;
        private AdvanceProgress? _shown;
        private string? _trouble;
        private Task<AdvanceProgress>? _advancing;

        /// <summary>What's open over the page: "", "sim", "ask", "look", "inbox" or "search".</summary>
        public string Over { get; private set; } = "";
        private VisualElement? _panel;
        private Task<PlayerPage?>? _askingSide;
        /// <summary>Whose sheet is beside the page, and everyone in the table with him, in order.</summary>
        private string _chosen = "";
        private IReadOnlyList<string> _beside = Array.Empty<string>();

        /// <summary>A player's look at the league from his career: the league's own pages, and nothing on them to do.</summary>
        internal readonly bool Looking;

        public LeagueView(ILeague league, Action leave, Action<VisualElement, int> settings, bool looking = false)
        {
            (League, _leave, GameSettings, Looking) = (league, leave, settings, looking);
            Designs.In(null, league is LocalLeague);
            Root.AddToClassList("gm");
            _picture = Root.Box("room-picture");
            _behind = Root.Box("behind");
            _rail = Root.Box("rail");
            _brand = _rail.Box("rail-brand");
            // (Its pages scroll if the text is too large for all of them.)
            var pages = _rail.Add(new ScrollView(ScrollViewMode.Vertical) { horizontalScrollerVisibility = ScrollerVisibility.Hidden, verticalScrollerVisibility = ScrollerVisibility.Hidden }, "rail-pages");
            var group = "";
            foreach (var (of, name, make) in Rail)
            {
                if (Looking && of != "League") continue;
                if (of != group) pages.Text(group = of, "rail-group");
                if (make == null)
                {
                    var later = pages.Text(name, "rail-item later");
                    (later.pickingMode, later.tooltip) = (PickingMode.Position, "Still to come");
                    continue;
                }
                _tabs[name] = Railed(pages, name, () => Tab(name));
            }
            if (!Looking) _tabs["Settings"] = Railed(_rail, "Settings", () => Tab("Settings"));
            Railed(_rail, Looking ? "Back to your career" : "Leave league", leave);

            var main = Root.Box("gm-main");
            _top = main.Box("top");
            _goBack = _top.Press("‹", () => Escape(), "top-back");
            _title = _top.Text("", "top-title");
            _facts = _top.Box("top-facts");
            _date = _top.Text("", "top-date");
            var body = main.Box("gm-body");
            _content = body.Add(new ScrollView(ScrollViewMode.Vertical) { horizontalScrollerVisibility = ScrollerVisibility.Hidden }, "gm-page");
            _side = body.Box("side");
            _side.Show(false);
            _strip = main.Box("strip");
            _fill = _strip.Box("strip-fill");
            _stripText = _strip.Text("", "strip-text");
            _foot = main.Box("foot-bar");
            _hints = _foot.Box("foot-hints");
            _sim = _foot.Press("Sim 1 day", Quick, "foot-button go");
            _more = _foot.Press("More", () => Toggle("sim", OpenSim), "foot-button more");
            _inbox = _foot.Press("Inbox", () => Toggle("inbox", OpenInbox), "foot-button inbox");
            _foot.Box("apart");
            _search = _foot.Add(new TextField(), "foot-search");
            _search.textEdition.placeholder = "Search players and teams";
            _search.RegisterValueChangedCallback(_ => _typed = 0.12f);
            _search.RegisterCallback<KeyDownEvent>(Typing, TrickleDown.TrickleDown);
            _over = Root.Box("over");
            _say = Root.Text("", "say");
            _tip = Root.Box("tip");
            _tipText = _tip.Text("", "tip-text");
            _strip.Show(false);
            _over.Show(false);
            _say.Show(false);
            _tip.Show(false);

            // (Large text leaves less room: then the pages take what the picture had.)
            Root.RegisterCallback<GeometryChangedEvent>(_ => Root.EnableInClassList("snug", Root.layout.height < 1000));
            Root.RegisterCallback<PointerOverEvent>(e => Tip(e.target as VisualElement));
            Root.RegisterCallback<PointerLeaveEvent>(_ => Tip(null));
            Root.RegisterCallback<FocusInEvent>(e => Tip(Device.Pad ? e.target as VisualElement : null));
            League.Changed += Stale;
            Page = Looking ? new StandingsScreen { Frame = this } : (LeaguePage)new HomeScreen { Frame = this };
        }

        private static Button Railed(VisualElement under, string name, Action act)
        {
            var b = under.Press(name, act, "rail-item");
            b.focusable = false; // (the shoulder buttons go through them, so the d-pad stays on the page)
            return b;
        }

        private void Stale() => _stale = true;

        /// <summary>Stop looking at the league. (Closing it is up to whoever opened it.)</summary>
        public void Close()
        {
            League.Changed -= Stale;
            Designs.In(null, true);
            _room.Dispose();
            Faceoff.Dispose();
            _faces.Dispose();
            _large.Dispose();
            _looks?.Dispose();
            _looks = null;
        }

        // ------------------------------------------------------------------ from page to page

        public void Go(LeaguePage page)
        {
            Leaving();
            _back.Add(Page);
            if (_back.Count > 50) _back.RemoveAt(0);
            Turn(page);
        }

        private void Turn(LeaguePage page)
        {
            Shut();
            Page = page;
            page.Frame = this;
            _askingPage = null;
            _asking = null;
            _stale = true;
            Beside(null);
        }

        /// <summary>A page of the rail's. Going to one starts afresh: Back from it leads home.</summary>
        public void Tab(string name)
        {
            if (Overview == null) return;
            if (name == "My team" && Overview.MyTeam == null)
            {
                if (Page is not PickTeamScreen) Go(new PickTeamScreen());
                return;
            }
            if (Page.Tab == name && Over == "") return;
            Leaving();
            _back.Clear();
            if (name != "Home" && !Looking) _back.Add(new HomeScreen());
            Turn(name == "Settings" ? new SettingsScreen() : Rail.First(r => r.Name == name).Make!(this));
        }

        public void OpenTeam(string id)
        {
            if (Page is TeamScreen { Id: var now } && now == id) Shut();
            else Go(new TeamScreen(id));
        }

        private void Leaving()
        {
            Page.Scroll = _content.scrollOffset;
            Page.At = Focused(_content) is { } on ? Rows.Name(on) : null;
        }

        private static VisualElement? Focused(VisualElement within) =>
            within.focusController?.focusedElement is VisualElement e && e != within && within.Contains(e) ? e : null;

        /// <summary>Close what's open over the page, or go back a page. At the first one, leave the league.</summary>
        public void Escape()
        {
            if (Over == "look") Looked();
            else if (Over != "") Shut();
            else if (Page.Within != null && Drawn) Page.Out();
            else if (_back.Count > 0)
            {
                var to = _back[^1];
                _back.RemoveAt(_back.Count - 1);
                Turn(to);
            }
            else _leave();
        }

        /// <summary>Where the arrows and the d-pad go: what's open on top, or the page and the bar above it.</summary>
        public VisualElement Scope => _panel ?? Root;
        /// <summary>The page itself, unless something is open over it.</summary>
        public VisualElement? Main => _panel == null ? _content : null;
        public ScrollView? Scrolls => Over == "look" ? null : _panel != null ? _panel.Q<ScrollView>() : _content;

        /// <summary>The shortcuts on a gamepad, and Ctrl+F.</summary>
        public void Keys(Gamepad? pad, Keyboard? keys)
        {
            if (keys != null && keys.ctrlKey.isPressed && keys.fKey.wasPressedThisFrame) _search.Focus();
            if (pad == null || !Device.Pad) return;
            var by = pad.rightShoulder.wasPressedThisFrame ? 1 : pad.leftShoulder.wasPressedThisFrame ? -1 : 0;
            var turn = pad.rightTrigger.wasPressedThisFrame ? 1 : pad.leftTrigger.wasPressedThisFrame ? -1 : 0;
            if (_looks != null)
            {
                _looks.Keys(pad, Time.unscaledDeltaTime);
                return;
            }
            if (pad.buttonNorth.wasPressedThisFrame)
            {
                if (!Looking) Toggle("sim", OpenSim);
            }
            else if (pad.buttonWest.wasPressedThisFrame && Rows.Main(Focused(Scope)) is { } does)
            {
                Ui.Pressed?.Invoke();
                does.Act();
            }
            else if (pad.buttonWest.wasPressedThisFrame && Over == "" && Page.Option != null && Page.Has) Page.Opt();
            else if (pad.buttonWest.wasPressedThisFrame)
            {
                if (!Looking) Toggle("inbox", OpenInbox);
            }
            else if (Over != "") return;
            else if (pad.selectButton.wasPressedThisFrame) Ask();
            else if (by != 0 && Page.Steps != null) Page.Step(by);
            else if (by != 0)
            {
                var tabs = _tabs.Keys.Where(On).ToList();
                Tab(tabs[(tabs.IndexOf(Page.Tab) + by + tabs.Count) % tabs.Count]);
            }
            else if (turn != 0) Page.Turn(turn);
            else if (Page.Sorts && pad.rightStickButton.wasPressedThisFrame) Page.Sort(0);
            else if (Page.Sorts && Mathf.Abs(pad.rightStick.y.ReadValue()) < 0.5f)
            {
                if (pad.rightStick.right.wasPressedThisFrame) Page.Sort(1);
                else if (pad.rightStick.left.wasPressedThisFrame) Page.Sort(-1);
            }
        }

        /// <summary>The bar along the bottom: a gamepad's buttons and what they do, or things to press with a mouse.</summary>
        private void Foot()
        {
            var (o, running) = (Overview, _shown is { Running: true });
            var what = $"{Device.Pad} {Device.Sony} {Over} {Follows} {ReadyWords} {Page.GetType()} {Drawn} {(Drawn ? Page.Press + Page.Within + Page.Turns + Page.Sorts + Page.SortWords + Page.Steps + Page.Option : "")} {_back.Count > 0} {o?.UnreadNotices} {o?.Phase} {o?.CanAdvance} {running} {Draft?.Words} {(Device.Pad ? Rows.Main(Focused(Scope))?.Words : "")}";
            if (what == _footed) return;
            _footed = what;
            foreach (var e in new VisualElement[] { _sim, _more, _inbox, _search }) e.Show(!Device.Pad && (!Looking || e == _search));
            _hints.Clear();
            _hints.Show(Device.Pad);
            var news = o?.UnreadNotices > 0 ? $"Inbox, {o.UnreadNotices} new" : "Inbox";
            if (!Device.Pad)
            {
                if (Looking) return;
                _sim.text = running ? "Stop" : Draft?.Words ?? (Follows ? ReadyWords : o?.Phase == "offseason" ? "Next step" : "Sim 1 day");
                _sim.SetEnabled(o is { CanAdvance: true } || Follows && !running);
                _more.Show(!running);
                _inbox.text = news;
                return;
            }
            if (_looks != null)
            {
                _looks.Hints(_hints);
                return;
            }
            var does = Rows.Main(Focused(Scope));
            if (Over == "") _hints.Hint(PadKeys.A, Drawn ? Page.Press : "Select");
            else _hints.Hint(PadKeys.A, "Select");
            if (does != null) _hints.Hint(PadKeys.X, does.Words);
            if (Over == "")
            {
                if (Drawn && Page.Turns) _hints.Hint(PadKeys.LT | PadKeys.RT, "View");
                if (Drawn && Page.Sorts)
                {
                    _hints.Text(Device.Sony ? "R" : "RS", "cap");
                    _hints.Text(Page.SortWords, "hint-words");
                }
                _hints.Hint(PadKeys.LB | PadKeys.RB, Drawn && Page.Steps is { } steps ? steps : "Section");
                if (!Looking) _hints.Hint(PadKeys.Y, running ? "Stop" : Follows ? "Ready" : "Move the league on");
                if (does == null && Drawn && Page.Option is { } option) _hints.Hint(PadKeys.X, option);
                else if (does == null && !Looking) _hints.Hint(PadKeys.X, news);
                _hints.Hint(PadKeys.Select, "Search");
            }
            _hints.Hint(PadKeys.B, Over != "" ? "Close" : Drawn && Page.Within is { } within ? within : _back.Count > 0 ? "Back" : Looking ? "Your career" : "Leave league");
        }

        /// <summary>A gamepad has been picked up, or put down.</summary>
        internal void Redevice()
        {
            if (Drawn) DrawFrame();
            Redraw();
        }

        // ------------------------------------------------------------------ keeping up

        public void Update(float dt)
        {
            Logos.Tick();
            if (_room.Step()) Hang();
            if (Faceoff.Step()) Backdrop();
            Foot();
            _looks?.Tick(dt);
            if (Page.Has && Over == "") Page.Tick(dt);
            if (_looks == null && (_faces.Step() | _large.Step())) Portray();
            // (Asked of the mouse itself: a button being pressed keeps the release of it from everything round it.)
            _held = Mouse.current is { } mouse && mouse.leftButton.isPressed ? 3 : Math.Max(0, _held - 1);
            for (var i = _doing.Count - 1; i >= 0; i--)
            {
                var (task, then) = _doing[i];
                if (!task.IsCompleted) continue;
                _doing.RemoveAt(i);
                if (task.IsFaulted) Say(Why(task.Exception!));
                else then?.Invoke();
                _stale = true;
            }
            if (_saidFor > 0 && (_saidFor -= dt) <= 0) _say.Show(false);
            if (_typed >= 0 && (_typed -= dt) < 0) Look();

            if (!ReferenceEquals(_shown, League.Progress)) Strip(League.Progress!);
            else if (League.Trouble != _trouble) Strip();
            _since += dt;
            if (_shown is { Running: true } && _since > Refresh) _stale = true;

            if (_stale && _asking == null && !Pressing)
            {
                (_stale, _since) = (false, 0);
                _asking = League.Overview();
                _askingPage = Page.Ask(League);
            }
            if (_asking is { IsCompleted: true } && _askingPage is { IsCompleted: true } && !Pressing)
            {
                var (o, p) = (_asking, _askingPage);
                (_asking, _askingPage) = (null, null);
                if (o.IsFaulted || p.IsFaulted)
                {
                    Say(Why((o.Exception ?? p.Exception)!));
                    return;
                }
                var opened = Overview == null;
                Overview = o.Result;
                if (Overview.Designs != _designs)
                {
                    var now = _designs = Overview.Designs;
                    var made = Wardrobe();
                    Do(made, () =>
                    {
                        if (now == _designs) Designs.In(made.Result, League is LocalLeague); // (or there are newer ones on their way)
                    });
                }
                // One that came while another page was open would run out unseen.
                if (!opened && Page is not (HomeScreen or TradesScreen) && Overview.TradeOffers.Find(x => !_offers.Contains(x.Id)) is { } offer)
                    Say($"{offer.From.City} {(offer.FromAi ? "called" : "sent an offer")} about a trade: see Trades.");
                // (A chime for anything that has come since the last look.)
                if (!opened && !Looking && _shown is not { Running: true } && (Overview.UnreadNotices > _unread || Overview.TradeOffers.Any(x => !_offers.Contains(x.Id)))) Ui.Heard?.Invoke(Sfx.Chime, 1.6f);
                _unread = Overview.UnreadNotices;
                _offers = new HashSet<string>(Overview.TradeOffers.Select(x => x.Id));
                if (opened && Overview.MyTeam == null && !Looking)
                {
                    // Nobody to manage yet: that comes first.
                    Go(new PickTeamScreen());
                    return;
                }
                Page.Take(p);
                DrawFrame();
                DrawPage();
                if (Page.Side && _chosen != "") _askingSide ??= League.PlayerPage(_chosen);
            }
            if (_askingSide is { IsCompleted: true })
            {
                var asked = _askingSide;
                _askingSide = null;
                Sheet(asked);
            }
        }

        private static string Why(AggregateException e)
        {
            var why = e.GetBaseException();
            if (why is InvalidOperationException || why is SaveException) return why.Message;
            Debug.LogException(why);
            return "Something went wrong. Try again.";
        }

        /// <summary>Do something to the league: a refusal is shown, and the page is drawn again after.</summary>
        internal void Do(Task task, Action? then = null) => _doing.Add((task, then));

        /// <summary>The page needs something it hasn't asked for yet.</summary>
        internal void Again()
        {
            (_asking, _askingPage) = (null, null);
            _stale = true;
        }

        /// <summary>A line at the bottom for a few seconds.</summary>
        public void Say(string text)
        {
            _say.text = text;
            _say.Show(true);
            _saidFor = 6;
        }

        private void DrawFrame()
        {
            var o = Overview!;
            _brand.Clear();
            if (o.MyTeam != null)
            {
                _brand.Logo(o.MyTeam, "crest-rail");
                var words = _brand.Box("rail-words");
                words.Text(o.MyTeam.City, "rail-city");
                words.Text(o.MyTeam.Name, "rail-name");
            }
            else _brand.Text(o.Name, "rail-league");
            foreach (var (name, b) in _tabs)
            {
                b.Show(On(name));
                b.EnableInClassList("on", Page.Tab == name);
            }
            if (_tabs.TryGetValue("My team", out var mine)) mine.text = o.MyTeam == null ? "Choose a team" : "My team";
            if (_tabs.TryGetValue("Trades", out var trades)) trades.text = o.TradeOffers.Count > 0 ? $"Trades ({o.TradeOffers.Count})" : "Trades";
            trades?.EnableInClassList("asking", o.TradeOffers.Count > 0);
            _title.text = Page.Title;
            Crashes.Where = $"Season, {Page.Title}";
            Tell();
            _goBack.Show(!Device.Pad && _back.Count > 0 && Page.Tab == "");
            _date.text = o.Phase == "offseason" ? o.StageLabel : Words.Date(o.Season, o.Day);
            foreach (var shape in new[] { "aside", "centre" }) Root.EnableInClassList(shape, Page.Shape == shape);
            // (The days go by too fast to paint each one.)
            if (Page.Has && (!Running || !_picture.ClassListContains("there"))) _room.Want(Page.Room);
            Hang();
            Backdrop();
        }

        /// <summary>What's said beside the title, which a page with a clock has said again every second.</summary>
        internal void Tell()
        {
            _facts.Clear();
            foreach (var (strong, soft, warn) in Page.Has ? Page.Facts : Array.Empty<(string, string, bool)>())
            {
                var f = _facts.Box("top-fact");
                if (strong != "") f.Text(strong, "top-strong" + (warn ? " warn" : ""));
                f.Text(soft, "top-soft");
            }
            // The last weeks before it, on every page. (Trades says so itself.)
            if (Overview is { Phase: "regular-season", DaysToDeadline: >= 0 and <= 21 } o && Page is not TradesScreen)
            {
                var f = _facts.Box("top-fact");
                f.Text(o.DaysToDeadline == 0 ? "Today" : Words.Some(o.DaysToDeadline!.Value, "day"), "top-strong" + (o.DaysToDeadline <= 3 ? " warn" : ""));
                f.Text(o.DaysToDeadline == 0 ? "is the trade deadline" : "to the trade deadline", "top-soft");
            }
        }

        /// <summary>
        /// Put up the picture of the room the page wants. While it's being painted the last one stays, if it's this club's from
        /// the same place, or it's dark.
        /// </summary>
        private void Hang()
        {
            if (!Page.Has) return; // still being asked for: what's up stays up
            var want = Page.Room;
            var place = want == null ? "" : $"{want.From} {want.Team.Id}";
            if (_room.Picture is RenderTexture p)
            {
                _picture.style.backgroundImage = Background.FromRenderTexture(p);
                _picture.EnableInClassList("higher", want!.From == "team");
                _picture.userData = place;
            }
            _picture.EnableInClassList("there", want != null && _picture.userData as string == place);
        }

        private void Backdrop()
        {
            if (!Page.Has) return;
            _behind.Clear();
            if (Page.Room == null) Page.Behind(_behind);
        }

        private void DrawPage()
        {
            var into = _content.contentContainer;
            // (Drawn again, it stays where it was.)
            var same = into.childCount > 0 && ReferenceEquals(into.userData, Page);
            if (same) Leaving();
            into.Clear();
            into.userData = Page;
            _side.Show(Page.Side && _side.childCount > 0);
            Page.Draw(into);
            if (Page is HomeScreen && Overview?.MyTeam != null) Welcome();
            _content.scrollOffset = Page.Scroll;
            var (at, page) = (Page.At, Page);
            _content.schedule.Execute(() =>
            {
                if (!ReferenceEquals(page, Page)) return;
                _content.scrollOffset = page.Scroll;

                if (Over != "" || same && at == null || Focused(_search) != null) return;
                var to = (at == null ? null : Rows.Find(into, at)) ?? into.Q<Button>(className: "first") ?? into.Query<Button>().ToList().Find(b => !b.ClassListContains("view"));
                if (to != null && (same || Device.Pad)) to.Focus();
                _content.scrollOffset = page.Scroll;
            });
        }

        /// <summary>The league is being moved on.</summary>
        internal bool Running => _shown is { Running: true };

        /// <summary>The page has changed how it's laid out, or what's behind it.</summary>
        internal void Reframe()
        {
            DrawFrame();
            if (!Page.Has) return; // still being asked for: it's drawn when the league answers
            _content.contentContainer.Clear();
            DrawPage();
        }

        /// <summary>The page has changed what it shows without needing anything more from the league.</summary>
        internal void Redraw()
        {
            if (Page.Has && _content.contentContainer.childCount > 0) DrawPage();
        }

        // ------------------------------------------------------------------ moving the league on

        private void Quick()
        {
            if (_shown is { Running: true }) League.CancelAdvance();
            else if (Draft is { } draft) draft.Act();
            else if (Follows) SayReady();
            else Advance(AdvanceTarget.For(1));
        }

        /// <summary>While there's a draft on, the next step is a pick, on its own page.</summary>
        private (string Words, Action Act)? Draft => Overview is not { Phase: "offseason", OffseasonStage: "draft" or "fantasy-draft" } ? null
            : (Page.Has ? Page.Moves : null) ?? ("Go to the draft", () => Tab("Draft"));

        /// <summary>To where the summer's next thing is done. Null while there's nothing.</summary>
        internal (string Words, Action Act)? Doing(SummerNext next) => next.Where switch
        {
            SummerNext.Place.Draft => ("Go to the draft", () => Tab("Draft")),
            SummerNext.Place.Own => ("Your expiring contracts", () => Tab(ReSign)),
            SummerNext.Place.FreeAgents => ("Go to the free agents", () => Tab("Free agents")),
            SummerNext.Place.Team => ("Go to your team", () => Tab("My team")),
            _ => null,
        };

        /// <summary>The places it can be moved on to from here.</summary>
        public static List<(string Words, AdvanceTarget To)> Targets(LeagueOverview o)
        {
            var t = new List<(string, AdvanceTarget)>();
            if (o.Phase == "offseason")
            {
                // (A step of a draft would pick for the player: that's done on its own page.)
                if (o.OffseasonStage is not ("draft" or "fantasy-draft")) t.Add(("Next step", AdvanceTarget.For(1)));
                if (o.OffseasonStage is not ("free-agency" or "training-camp")) t.Add(("To free agency", AdvanceTarget.Until(AdvanceTarget.FreeAgency)));
                if (o.OffseasonStage != "training-camp") t.Add(("To training camp", AdvanceTarget.Until(AdvanceTarget.TrainingCamp)));
                t.Add(("To next season", AdvanceTarget.Until(AdvanceTarget.NextSeason)));
                return t;
            }
            t.Add(("1 day", AdvanceTarget.For(1)));
            t.Add(("1 week", AdvanceTarget.For(7)));
            if (o.Phase == "regular-season")
            {
                t.Add(("1 month", AdvanceTarget.For(30)));
                if (o.DaysToDeadline is > 0) t.Add(("To the trade deadline", AdvanceTarget.Until(AdvanceTarget.TradeDeadline)));
                t.Add(("To the playoffs", AdvanceTarget.Until(AdvanceTarget.Playoffs)));
            }
            t.Add(("To the end of the playoffs", AdvanceTarget.Until(AdvanceTarget.EndOfSeason)));
            return t;
        }

        public void Advance(AdvanceTarget to)
        {
            Shut();
            _advancing = League.Advance(to);
            Do(_advancing);
        }

        internal void OpenSim()
        {
            if (_shown is { Running: true })
            {
                if (!Follows) League.CancelAdvance();
                return;
            }
            if (Overview is not { } o || !o.CanAdvance && !Follows) return;
            var p = Lay("sim", "pop pop-sim");
            p.Text(Follows ? "The next day" : "Move the league on", "section");
            if (Draft is { } draft)
            {
                p.Press(draft.Words, () =>
                {
                    Shut();
                    draft.Act();
                }, "pop-item first");
                p.Text("Any further, and your scouts draft for you.", "pop-note");
            }
            if (o.CanAdvance)
                foreach (var (words, to) in Targets(o)) p.Press(words, () => Advance(to), "pop-item" + (p.childCount == 1 ? " first" : ""));
            if (o.Friends is { } friends)
            {
                p.Press(ReadyWords, () =>
                {
                    Shut();
                    SayReady();
                }, "pop-item" + (p.childCount == 1 ? " first" : "")).name = "ready";
                foreach (var g in friends.Playing.Where(g => g.Mine || o.CanAdvance))
                    p.Press(g.Mine ? "Let the sim play your game" : $"Let the sim play {g.By}'s game", () => Sure("Let the sim play it?", $"What {(g.Mine ? "you have" : $"{g.By} has")} played of it won't count.", "Let the sim play it", () => Do(League.GiveToSim(g.Id))), "pop-item").name = $"sim game {Words.N(g.Id)}";
                foreach (var line in Waiting()) p.Text(line, "pop-note");
            }
            Land();
        }

        private void Strip(AdvanceProgress p)
        {
            var was = _shown;
            _shown = p;
            Strip();
            if (p.Status == "failed") Say($"That didn't work, and the league is back as it was last saved. ({p.Error})");
            else if (was?.Running == true && !p.Running && (p.Status == "cancelled" || p.Done > 1))
                Say($"{(p.Status == "cancelled" ? "Stopped early. " : "")}{Words.Some(p.Games, "game")} played, {Words.Some(Math.Round(p.Done), "day")}.");
            if (was?.Running != p.Running && Overview != null && _content.contentContainer.childCount > 0) Reframe();
        }

        /// <summary>The line under the page: how far a sim has got, or what's wrong with keeping the league.</summary>
        private void Strip()
        {
            _trouble = League.Trouble;
            var p = _shown is { Running: true } ? _shown : null;
            _strip.Show(p != null || _trouble != null);
            _fill.style.width = Length.Percent((float)(p?.Fraction ?? 0) * 100);
            _stripText.text = p != null ? $"Simming to {p.Label}  ·  {(p.Phase == "offseason" ? "off-season" : Words.Date(p.Season, p.Day))}  ·  {p.Games} games played" : _trouble ?? "";
        }

        // ------------------------------------------------------------------ friends

        /// <summary>In a friends' league it's the commissioner, or the schedule, that moves the league on. The others say they're ready.</summary>
        private bool Follows => Overview is { CanAdvance: false, Friends: not null };

        private string ReadyWords => Overview?.Friends?.Ready == true ? "Not ready after all" : "I'm ready";

        private void SayReady()
        {
            var ready = Overview?.Friends?.Ready != true;
            Do(League.SetReady(ready), () => Say(ready ? "The others can see you're ready." : "The others can see you aren't ready yet."));
        }

        /// <summary>Something that moves the league on, or what there is instead for somebody who can't do that.</summary>
        internal (string Words, Action Act) Onward(string words, Action act) => Follows ? (ReadyWords, SayReady) : (words, act);

        /// <summary>Who and what a friends' league is waiting for, a line each.</summary>
        internal IEnumerable<string> Waiting()
        {
            if (Overview?.Friends is not { } f) yield break;
            foreach (var g in f.Playing) yield return g.Mine ? "The league is waiting for the game you started." : $"{g.By} is playing a game now. The league waits for it.";
            var not = f.Members.Where(m => m.TeamId != null && !m.Ready && !m.Me).Select(m => m.Name).ToList();
            if (f.Members.Count(m => m.TeamId != null) > 1) yield return not.Count == 0 ? "Everybody else is ready." : $"Not ready yet: {string.Join(", ", not)}.";
            if (f.NextAdvance is double at) yield return $"The league moves on by itself {DateTimeOffset.FromUnixTimeMilliseconds((long)at).ToLocalTime():ddd h:mm tt}{(f.Early ? ", or once everybody is ready" : "")}.";
            else if (Follows) yield return "The commissioner moves the league on.";
        }

        // ------------------------------------------------------------------ over the page

        private void Toggle(string what, Action open)
        {
            if (Over == what) Shut();
            else open();
        }

        /// <summary>A panel over the page. Pressing anywhere else closes it.</summary>
        private VisualElement Lay(string what, string classes)
        {
            Shut(false);
            Over = what;
            _over.Show(true);
            var scrim = _over.Add(new VisualElement(), what is "ask" or "inbox" ? "scrim dark" : "scrim");
            scrim.RegisterCallback<PointerDownEvent>(e =>
            {
                e.StopPropagation();
                Shut();
            });
            // (Centred by its box, so it stays in the middle as it fills up.)
            var into = what == "ask" ? _over.Box("ask-box") : _over;
            return _panel = into.Add(new VisualElement(), classes);
        }

        private string? _from;

        /// <summary>Close it, and go back to what opened it.</summary>
        internal void Shut(bool back = true)
        {
            if (Over == "")
            {
                _from = (Focused(Root) as Button)?.name;
                return;
            }
            var typed = Over == "search";
            Over = "";
            _panel = null;
            _looks?.Dispose();
            _looks = null;
            Root.RemoveFromClassList("looking");
            _over.Clear();
            _over.Show(false);
            if (typed) _search.SetValueWithoutNotify("");
            if (back && _from != null) Root.Query<Button>().ToList().Find(b => b.name == _from)?.Focus();
        }

        /// <summary>Start on the panel's main button.</summary>
        private void Land(string? name = null)
        {
            var p = _panel!;
            p.schedule.Execute(() =>
            {
                if (p != _panel) return;
                ((name == null ? null : p.Query<Button>().ToList().Find(b => b.name == name)) ?? p.Q<Button>(className: "first") ?? p.Q<Button>())?.Focus();
            });
        }

        /// <summary>His own page.</summary>
        /// <param name="beside">The players to go through from there, in order.</param>
        public void OpenPlayer(string id, IReadOnlyList<string>? beside = null) => Go(new PlayerScreen(id, beside ?? new[] { id }));

        /// <summary>A game: how it went, or who's playing.</summary>
        public void OpenGame(double id) => Go(new GameScreen(id));

        /// <summary>From one player's page to another's: Back still goes to where the first was opened.</summary>
        internal void Swap(LeaguePage page) => Turn(page);

        // ------------------------------------------------------------------ beside the page

        /// <summary>
        /// A row of the page's table was pressed. With a mouse that chooses him, and again opens his page; a gamepad chooses
        /// whoever it steps onto, so pressing opens it at once.
        /// </summary>
        internal void PressRow(string id, IReadOnlyList<string> beside)
        {
            if (!Page.Side || Device.Pad || id == _chosen) OpenPlayer(id, beside);
            else Choose(id, beside);
        }

        internal string Chosen => _chosen;

        /// <summary>Show him beside the table.</summary>
        internal void Choose(string id, IReadOnlyList<string> beside)
        {
            _beside = beside;
            Mark(id);
            if (_chosen == id && _side.childCount > 0) return;
            _chosen = id;
            _askingSide = League.PlayerPage(id);
        }

        /// <summary>Whoever was chosen before, if he's still in the table, or the first in it.</summary>
        internal void Keep(IReadOnlyList<string> all)
        {
            if (all.Count == 0) Beside(null);
            else Choose(all.Contains(_chosen) ? _chosen : all[0], all);
        }

        private void Mark(string id)
        {
            foreach (var row in _content.Query(className: "data-row").ToList()) row.EnableInClassList("chosen", row.name == id);
        }

        private void Beside(Task<PlayerPage?>? asked)
        {
            _side.Clear();
            _askingSide = asked;
            if (asked == null) _chosen = "";
            _side.Show(false);
        }

        private void Sheet(Task<PlayerPage?> asked)
        {
            if (!Page.Side) return;
            if (asked.IsFaulted || asked.Result == null)
            {
                Beside(null);
                return;
            }
            var at = Focused(_side)?.name;
            _side.Show(true);
            PlayerCard.Draw(_side, asked.Result, this, _beside);
            if (at != null) _side.Query<Button>().ToList().Find(b => b.name == at)?.Focus();
        }

        // ------------------------------------------------------------------ asking first

        /// <summary>A question over the page, or something to settle. Whoever opens it puts in what it says and its buttons.</summary>
        internal VisualElement OpenAsk(string title)
        {
            var p = Lay("ask", "ask");
            p.Text(title, "ask-title");
            return p;
        }

        /// <summary>Make sure, and then do it.</summary>
        internal void Sure(string title, string words, string yes, Action act)
        {
            var p = OpenAsk(title);
            p.Text(words, "ask-words");
            var foot = p.Box("ask-foot");
            foot.Press("Cancel", () => Shut(), "solid");
            foot.Press(yes, () =>
            {
                Shut();
                act();
            }, "solid first").name = "yes";
            Land();
        }

        internal void LandOn(string name) => Land(name);

        /// <summary>The first time he runs a team: where everything is, once.</summary>
        internal void Welcome()
        {
            if (Prefs.ShownLeague || Over != "" || Overview?.Friends != null) return;
            Prefs.ShownLeague = true;
            var p = OpenAsk("Your team");
            void Line(string what, string words)
            {
                var row = p.Box("welcome");
                row.Text(what, "welcome-what");
                row.Text(words, "welcome-words");
            }
            Line("Home", "Your next game. Play it yourself in 3D, or have it simmed.");
            Line("Lineup", "Who plays with whom, and your team's systems. Auto-fill picks the best lines for you.");
            Line("Moves", "Trades, free agents and the draft.");
            Line("Moving on", Device.Pad ? $"{Device.Name(PadKeys.Y)} moves the league on, by a day or to any date." : "The button at the bottom moves the league on, by a day or to any date.");
            Line("Saving", "It saves by itself, after everything you do.");
            p.Box("ask-foot").Press("Got it", () => Shut(), "solid first");
            Land();
        }

        // ------------------------------------------------------------------ what he looks like

        internal static Look LookOf(PlayerInfo p) => Match.Design.Look.Read(p.Look) ?? OwnLook(p);
        private static Look OwnLook(PlayerInfo p) => Match.Design.Look.Of(p.Id, (int)p.Age);
        private static HockeyGM.Match.Contract.TeamDesign Clothes(PlayerInfo p) => p.Team != null ? Room.DesignOf(p.Team) : Designs.Parts.Default("", new[] { "#1c2a44", "#b7c4da" });

        /// <summary>His portrait goes here, once it's been taken: a small one from close to, or a large one of his head and shoulders.</summary>
        internal void Portrait(VisualElement on, PlayerInfo p, bool large = false)
        {
            var by = large ? _large : _faces;
            _portraits.RemoveAll(x => x.On == on || x.On.panel == null);
            _portraits.Add((on, new Portraits.Sitter { Design = Clothes(p), Team = p.Team?.Name ?? "", Name = p.LastName, Goalie = p.Goalie, Look = LookOf(p), Near = large ? 1.15f : 1.75f, Turn = 20 }, by));
            _faces.Drop();
            _large.Drop();
            Portray();
        }

        private void Portray()
        {
            foreach (var p in _portraits)
            {
                if (p.By.Of(p.Who) is not { } picture) continue;
                p.On.style.backgroundImage = Background.FromRenderTexture(picture);
                p.On.AddToClassList("there");
            }
        }

        internal void OpenLook(PlayerInfo p)
        {
            Shut(false);
            Over = "look";
            Root.AddToClassList("looking");
            _over.Show(true);
            _looks = new LookEditor(new LookEditor.Subject
            {
                First = p.FirstName, Last = p.LastName, Line = $"{p.Positions}, {Words.N(p.Age)}" + (p.Team == null ? "" : $", {p.Team.City}"), Team = p.Team?.Name ?? "",
                Design = Clothes(p), Goalie = p.Goalie, Now = LookOf(p), Own = OwnLook(p),
            }, look => Do(League.SetLook(p.Id, look)), Looked);
            _over.Add(_looks);
            _panel = _looks;
        }

        /// <summary>Done with his looks: keep them, and go back to the page.</summary>
        private void Looked()
        {
            _looks?.Keep();
            Shut();
        }

        /// <summary>One thing you've been told. Press it for the page it's about; the names in it go to the players.</summary>
        internal void Told(VisualElement into, Notice n)
        {
            void Him(string id) => OpenPlayer(id, n.Players.Select(x => x.Id).ToList());
            var to = About(n.Link);
            if (to == null && n.Players.Count > 0) to = () => Him(n.Players[0].Id);
            var row = to != null ? into.Press("", to, "notice opens") : into.Box("notice");
            row.name = $"notice {Words.N(n.Id)}";
            if (!n.Read) row.AddToClassList("unread");
            row.Add(new NoticeSign(n.Kind));
            row.Text(n.Text, "notice-text");
            var foot = row.Box("notice-foot");
            foot.Text(Words.Ago(n.At, DateTimeOffset.UtcNow), "dim");
            if (n.Link?.StartsWith("/player/") != true) foreach (var p in n.Players.Take(4)) foot.Link(p.Name, () => Him(p.Id), "notice-name");
        }

        /// <summary>The page the website would open for this, or null if there's none here.</summary>
        private Action? About(string? link)
        {
            if (string.IsNullOrEmpty(link) || Overview == null) return null;
            var parts = link!.Split('/');
            return parts[1] switch
            {
                "player" when parts.Length > 2 => () => OpenPlayer(parts[2], new[] { parts[2] }),
                "team" when parts.Length > 2 => () => Go(new TeamScreen(parts[2])),
                "trades" => () => Tab("Trades"),
                "draft" => () => Tab("Draft"),
                "free-agents" => () => Tab("Free agents"),
                "waivers" => () => Go(FreeAgentsScreen.On(Overview.OffseasonStage, true)),
                "re-sign" => () => Go(FreeAgentsScreen.On(Overview.OffseasonStage, false)),
                _ => null,
            };
        }

        private void OpenInbox()
        {
            var p = Lay("inbox", "drawer");
            p.Text("Inbox", "title");
            var asked = League.Notices(60);
            Do(asked, () =>
            {
                if (_panel != p) return;
                var list = p.Add(new ScrollView(ScrollViewMode.Vertical), "drawer-list").contentContainer;
                if (asked.Result.Count == 0) list.Text("Nothing yet. Injuries, offers and results that matter to you turn up here.", "dim wrap");
                foreach (var n in asked.Result) Told(list, n);
                p.Box("foot").Press("Close", () => Shut(), "button first");
                Land();
                if (asked.Result.Any(n => !n.Read)) Do(League.MarkRead());
            });
        }

        // ------------------------------------------------------------------ search

        private void Typing(KeyDownEvent e)
        {
            var first = Over == "search" ? _panel?.Q<Button>() : null;
            if (e.keyCode == KeyCode.DownArrow && first != null)
            {
                e.StopPropagation();
                first.Focus();
            }
            else if (e.keyCode is KeyCode.Return or KeyCode.KeypadEnter && first != null)
            {
                e.StopPropagation();
                using var press = NavigationSubmitEvent.GetPooled();
                press.target = first;
                first.SendEvent(press);
            }
        }

        /// <summary>Type into the search, as a person would.</summary>
        public void Search(string text)
        {
            _search.SetValueWithoutNotify(text);
            Look();
        }

        /// <summary>Search with a gamepad: letters on the left, whoever they find on the right.</summary>
        private void Ask()
        {
            _search.SetValueWithoutNotify("");
            LetterBoard.Over(Root.parent, _search, "Search players and teams", () => _panel?.Q<Button>()?.Focus(), "searching");
        }

        private void Look()
        {
            _typed = -1;
            var text = _search.value.Trim();
            if (text == "")
            {
                if (Over == "search") Shut(false);
                return;
            }
            var asked = League.Search(text);
            _doing.Add((asked, () =>
            {
                if (_search.value.Trim() != text) return;
                if (Over != "search")
                {
                    Lay("search", "pop pop-search");
                    _over.Q(className: "scrim").AddToClassList("over-foot"); // (so there's still a way to type)
                }
                var p = _panel!;
                p.Clear();
                var found = asked.Result;
                foreach (var t in found.Teams)
                {
                    var row = p.Press("", () => OpenTeam(t.Id), "found");
                    row.name = $"found {t.Id}";
                    row.Logo(t, "crest-row");
                    row.Text($"{t.City} {t.Name}", "found-name");
                }
                var all = found.Players.Select(x => x.Id).ToList();
                foreach (var x in found.Players)
                {
                    var row = p.Press("", () => OpenPlayer(x.Id, all), "found");
                    row.name = $"found {x.Id}";
                    if (x.Team != null) row.Logo(x.Team, "crest-row");
                    else row.Box("crest crest-row");
                    row.Text(x.Name, "found-name");
                    row.Text($"{x.Positions}, {Words.N(x.Age)}", "dim found-pos");
                    row.Overall(x);
                }
                if (p.childCount == 0) p.Text($"Nobody called \"{text}\".", "dim");
            }));
        }

        // ------------------------------------------------------------------ odds and ends

        /// <summary>What the thing pointed at means, if it says.</summary>
        private void Tip(VisualElement? at)
        {
            while (at != null && at != Root && string.IsNullOrEmpty(at.tooltip)) at = at.parent;
            var show = at != null && at != Root;
            _tip.Show(show);
            if (!show) return;
            // (A page that has only just been drawn isn't laid out yet.)
            if (float.IsNaN(at!.layout.width) || at.layout.width == 0)
            {
                _tip.Show(false);
                at.schedule.Execute(() =>
                {
                    if (at.panel != null && Focused(Root) == at) Tip(at);
                });
                return;
            }
            _tipText.text = at!.tooltip;
            var (r, w) = (Root.WorldToLocal(at.worldBound), Root.layout.width);
            var right = r.center.x > w * 0.6f;
            _tip.style.left = right ? StyleKeyword.Auto : new StyleLength(r.xMin);
            _tip.style.right = right ? new StyleLength(w - r.xMax) : StyleKeyword.Auto;
            var under = r.yMax < Root.layout.height * 0.8f;
            _tip.style.top = under ? new StyleLength(r.yMax + 8) : StyleKeyword.Auto;
            _tip.style.bottom = under ? StyleKeyword.Auto : new StyleLength(Root.layout.height - r.yMin + 8);
        }

        /// <summary>A team's colour, light enough to be seen on the dark.</summary>
        internal static Color Paint(TeamInfo t) => Ui.OnDark(Shapes.Parse(t.Colors.Item1, Color.gray));

        internal static Color Second(TeamInfo t) => Ui.OnDark(Shapes.Parse(t.Colors.Item2, Color.gray));
    }
}
