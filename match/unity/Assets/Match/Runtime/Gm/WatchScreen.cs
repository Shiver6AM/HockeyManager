#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using HockeyGM.Match.Sound;
using HockeyGM.Season;
using UnityEngine;
using UnityEngine.UIElements;

namespace HockeyGM.Game.Gm
{
    /// <summary>
    /// A game watched as it happens: the score and the clock, where every shot came from, what's being said, and the numbers so
    /// far. The league has played it already; this goes through it at the speed you like.
    /// </summary>
    public sealed class WatchScreen : LeaguePage<WatchedGame>
    {
        /// <summary>Seconds of the game in one of yours.</summary>
        private static readonly (string Name, float By)[] Speeds = { ("1×", 8), ("2×", 16), ("4×", 32), ("10×", 80), ("30×", 240) };
        private static int _speed = 1;

        public readonly double Id;
        public WatchScreen(double id) => Id = id;

        private Task<WatchedGame>? _asked;
        /// <summary>How far into the game it is, and how many of the plays have been told.</summary>
        private double _at;
        private int _told;
        /// <summary>Seconds of the game that have gone by, and the score then.</summary>
        public double At => _at;
        public (double Away, double Home) Score => (Now.AwayScore, Now.HomeScore);
        private bool _paused;
        private float _since;
        private PlayRow Now => Data.Plays[Math.Max(0, _told - 1)];
        private bool Over => Data != null && _told >= Data.Plays.Count && Shared is not { Done: false };
        private SharedWatch? Shared => Data?.Shared;
        /// <summary>The player decides how it goes. (A shared one belongs to whoever started it.)</summary>
        private bool Runs => Shared is not { Runs: false };
        private Task? _more;
        private float _asks;
        private string _company = "";
        private bool Held => Shared?.Paused ?? _paused;

        private Label? _clock, _period, _away, _home, _awayShots, _homeShots, _banner;
        private VisualElement? _plays, _tables, _progress, _periods;
        /// <summary>Whose shots and plays are shown: null follows the period being played, 0 is the whole game.</summary>
        private double? _only;
        private double _shownPeriod, _reached;
        private double Only => _only ?? Now.Period;
        private Button? _pause;
        private RinkChart? _rink;

        public override string Title => "Watching";
        public override string? Steps => Over || !Runs ? null : "Speed";
        public override string Press => "Select";
        public override string? Option => Data == null || Over || !Runs ? null : "Skip the period";
        public override bool Turns => false;

        // (Asked once: looking at it plays it, and the league says so.)
        protected override Task<WatchedGame> Read(ILeague league) => _asked ??= league.Watch(Id);

        public override void Step(int by)
        {
            if (!Runs) return;
            if (Shared != null)
            {
                var at = Mathf.Clamp(Array.FindIndex(Speeds, s => s.By == Shared.Pace) + by, 0, Speeds.Length - 1);
                Have("speed", Speeds[at].By / 8);
                return;
            }
            _speed = Mathf.Clamp(_speed + by, 0, Speeds.Length - 1);
            if (Data != null) Frame.Redraw();
        }

        public override void Opt()
        {
            if (Shared != null)
            {
                if (Runs) Have("skip-period");
                return;
            }
            var period = Now.Period;
            var to = Data.Plays.FindIndex(_told, p => p.Period > period || p.Kind == "final");
            Skip(to < 0 ? Data.Plays.Count : to + (Data.Plays[to].Kind == "final" ? 1 : 0));
        }

        private void Skip(int told)
        {
            _told = Mathf.Clamp(told, 1, Data.Plays.Count);
            _at = Now.T;
            Frame.Redraw();
        }

        /// <summary>From a line of text to the game itself: the same score, clock and penalties, and the AI plays it out.</summary>
        private void OnIce()
        {
            if (!_paused) Pause(); // (and it's still here if he comes back before the end)
            Frame.WatchOnIce(Id, Math.Floor(_at));
        }

        private void Pause()
        {
            if (Shared != null)
            {
                Have(Shared.Paused ? "resume" : "pause");
                return;
            }
            _paused = !_paused;
            if (_pause != null) _pause.text = _paused ? "Go on" : "Pause";
            if (!Over) Time();
        }

        // ------------------------------------------------------------------ what it sounds like, and goals

        /// <summary>How long the goal is up over the ice.</summary>
        public const float GoalFor = 3.5f;
        private PlayRow? _goal;
        private float _goalFor;
        private VisualElement? _pop;
        private double _cheer;
        /// <summary>The goal that's up over the ice now, if there's one.</summary>
        public PlayRow? Shown => _goalFor > 0 ? _goal : null;

        /// <summary>The home team's building: busier late in a close one, and quiet while it's paused.</summary>
        internal override (double Buzz, double Cheer)? Noise
        {
            get
            {
                if (!Has || _told == 0) return null;
                var close = Math.Abs(Now.HomeScore - Now.AwayScore) <= 1 ? Math.Min(1, _at / 3600) : 0;
                return (Held || Over ? 0.15 : 0.3 + 0.35 * close, _cheer);
            }
        }

        /// <summary>One play, heard. At the faster speeds only what stops the game: the rest would be a rattle.</summary>
        private void Hear(PlayRow p)
        {
            void Say(Sfx s, float level) => Ui.Heard?.Invoke(s, level);
            var slow = (Shared?.Pace ?? Speeds[_speed].By) <= 16;
            switch (p.Kind)
            {
                case "goal":
                    if (p.Home == true)
                    {
                        Say(Sfx.Horn, 0.7f);
                        Say(Sfx.Roar, 0.9f);
                        _cheer = 1;
                    }
                    else Say(Sfx.Groan, 0.8f);
                    break;
                case "penalty": Say(Sfx.Whistle, 0.5f); break;
                case "fight": Say(Sfx.Roar, 0.45f); break;
                case "period-end" or "final": Say(Sfx.Buzzer, 0.55f); break;
                case "period-start": Say(Sfx.Drop, 0.6f); break;
                case "shot" when slow: Say(p.T % 2 < 1 ? Sfx.Pad : Sfx.Glove, 0.4f); break;
                case "block" when slow: Say(Sfx.Block, 0.35f); break;
                case "hit" when slow: Say(Sfx.Hit, 0.3f); break;
            }
        }

        /// <summary>Somebody who's dressed for it, by name.</summary>
        internal string? Named(string? id) => id != null && Data.Men.TryGetValue(id, out var m) ? m.Name : null;

        /// <summary>A goal: whose, who scored it and who set it up, over the ice for a few seconds.</summary>
        private void Pop()
        {
            _pop?.RemoveFromHierarchy();
            _pop = null;
            if (_goal is not { } g || _goalFor <= 0 || _rink == null) return;
            var team = (g.Home == true ? Data.Home : Data.Away).Team;
            var pop = _pop = _rink.Box("goal-pop");
            var top = pop.Box("goal-pop-top");
            top.Logo(team, "crest-side");
            top.Text("GOAL!", "goal-pop-word");
            pop.Text(Named(g.By) ?? team.City, "goal-pop-who");
            var from = g.Helped.Select(Named).OfType<string>().ToList();
            if (from.Count > 0) pop.Text($"from {string.Join(" and ", from)}", "goal-pop-how");
            pop.Text($"{Data.Away.Team.Abbr} {Words.N(g.AwayScore)}, {Data.Home.Team.Abbr} {Words.N(g.HomeScore)}", "goal-pop-how");
            pop.schedule.Execute(() => pop.AddToClassList("there")).ExecuteLater(20);
        }

        /// <summary>Have the website do it, for everybody who's watching, and see what came of it.</summary>
        private void Have(string what, double speed = 0)
        {
            var league = Frame.League;
            var game = Data;
            async Task Now()
            {
                await league.RunWatch(what, speed).ConfigureAwait(false);
                await league.WatchOn(game).ConfigureAwait(false);
            }
            Frame.Do(Now(), () =>
            {
                if (what == "end") Frame.Escape();
                else Frame.Redraw();
            });
        }

        /// <summary>A shared one, asked about every second or so: it's the website that says how far it is.</summary>
        private void Follow(float dt)
        {
            if (_more is { IsCompleted: true })
            {
                var failed = _more.IsFaulted;
                _more = null;
                _asks = failed ? 4 : Shared!.Paused ? 2 : 1;
                if (Shared!.Gone)
                {
                    Frame.Say($"{Shared.Host}'s simcast is over.");
                    Frame.Escape();
                    return;
                }
                if (!failed) _at = Shared.At;
                var company = $"{Shared.Paused} {Shared.Speed} {string.Join(",", Shared.Watching)}";
                if (_company != "" && _company != company) Frame.Reframe();
                _company = company;
            }
            else if (_more == null && !Over && (_asks -= dt) <= 0) _more = Frame.League.WatchOn(Data);
        }

        public override IEnumerable<(string Strong, string Soft, bool Warn)> Facts
        {
            get
            {
                yield return ($"{Data.Game.Away.City} at {Data.Game.Home.City}", "", false);
                if (Data.Series != null) yield return (Data.Series, "", false);
                if (Shared is { } s) yield return ($"{s.Host}'s simcast", "watching: " + string.Join(", ", s.Watching), false);
            }
        }

        // ------------------------------------------------------------------ as it goes

        internal override void Tick(float dt)
        {
            if (_clock?.panel == null) return;
            _cheer = Math.Max(0, _cheer - dt / 5);
            _rink?.Step(dt);
            if (_goalFor > 0 && (_goalFor -= dt) <= 0.4f)
            {
                _pop?.RemoveFromClassList("there"); // (it fades)
                if (_goalFor <= 0) Pop();
            }
            if (Over) return;
            if (_told == 0) _told = 1;
            if (Shared != null) Follow(dt);
            if (!Held) _at += Math.Min(dt, 0.1f) * (Shared?.Pace ?? Speeds[_speed].By);
            var was = _told;
            while (_told < Data.Plays.Count && Data.Plays[_told].T <= _at) _told++;
            _since += dt;
            Time();
            if (was == _told) return;
            for (var i = was; i < _told; i++)
            {
                if (_told - was <= 8 || i == _told - 1) Hear(Data.Plays[i]); // (after a skip, only how it stands now)
                if (Data.Plays[i].Kind == "goal") (_goal, _goalFor) = (Data.Plays[i], GoalFor);
            }
            if (_goalFor == GoalFor) Pop();
            // (A new period starts a clean sheet, unless another one is being looked at.)
            if (Only != _shownPeriod || Now.Period != _reached) Retell();
            else
                for (var i = was; i < _told; i++) Tell(Data.Plays[i], true);
            Scored();
            _rink!.Upto(_told, Only);
            if (Over) Frame.Reframe();
            else if (_since > 1) Numbers();
        }

        /// <summary>The plays from the start of what's shown, and the periods there are to look at.</summary>
        private void Retell()
        {
            (_shownPeriod, _reached) = (Only, Now.Period);
            _plays!.Clear();
            for (var i = 0; i < _told; i++) Tell(Data.Plays[i]);
            _periods!.Clear();
            var now = Now.Period;
            foreach (var period in Enumerable.Range(1, (int)now).Select(p => (double)p).Append(0))
            {
                var p = period;
                var b = _periods.Press(p == 0 ? "All" : p <= 3 ? Words.Place((int)p) : p == 4 ? "OT" : $"{Words.N(p - 3)}OT", () =>
                {
                    _only = p == Now.Period ? (double?)null : p;
                    Retell();
                    _rink!.Upto(_told, Only);
                    if (Device.Pad) _periods.Q<Button>($"period {Words.N(p)}")?.Focus();
                }, "choice-word" + (p == Only ? " on" : ""));
                (b.name, b.tooltip) = ($"period {Words.N(p)}", p == 0 ? "Every period" : p == now ? "The period being played: it follows the game" : "");
            }
        }

        private bool Long(PlayRow p) => p.Period > 3 && Data.Playoffs;

        private void Time()
        {
            var now = Now;
            // (The clock counts down, as it does over the ice.)
            var length = now.Period <= 3 || Long(now) ? 1200 : 300;
            var into = Math.Min(length, now.Clock + Math.Max(0, _at - now.T));
            if (now.Kind == "period-end") into = length;
            _clock!.text = Over ? "Final" : Words.Time(Math.Max(0, length - into));
            _period!.text = Over ? now.Period > 3 ? "after overtime" : "" : Held ? "Paused" : WatchedGame.Named(now.Period, Data.Playoffs);
            _period.EnableInClassList("held", Held && !Over);
            if (_progress != null) _progress.style.width = Length.Percent(100 * (float)(Shared?.Shown ?? Math.Min(1, _at / Math.Max(1, Data.Plays[^1].T))));
            _banner!.text = Banner(now, Math.Max(0, _at - now.T));
            _banner.EnableInClassList("there", _banner.text != "");
        }

        /// <summary>"Halifax power play, 5 on 4, 1:12", or who has pulled their goalie.</summary>
        private string Banner(PlayRow now, double gone)
        {
            if (Over) return "";
            var (h, a) = (now.HomeBox.Where(s => s > gone).ToList(), now.AwayBox.Where(s => s > gone).ToList());
            var full = now.Period > 3 && !Data.Playoffs ? 3 : 5;
            if (h.Count != a.Count)
            {
                var (up, short_) = h.Count < a.Count ? (Data.Home, a) : (Data.Away, h);
                var (more, fewer) = (Math.Max(3, full - Math.Min(h.Count, a.Count)), Math.Max(3, full - Math.Max(h.Count, a.Count)));
                if (full == 3) (more, fewer) = (3 + Math.Abs(h.Count - a.Count), 3);
                return $"{up.Team.City} power play, {more} on {fewer}, {Words.Time(short_.Min() - gone)}";
            }
            if (now.HomePulled is bool pulled) return $"{(pulled ? Data.Home : Data.Away).Team.City} have pulled their goalie";
            return h.Count > 0 ? $"{full - h.Count} on {full - h.Count}, {Words.Time(h.Concat(a).Min() - gone)}" : "";
        }

        private void Scored()
        {
            var now = Now;
            (_away!.text, _home!.text) = (Words.N(now.AwayScore), Words.N(now.HomeScore));
            (_awayShots!.text, _homeShots!.text) = (Words.Some(now.AwayShots, "shot"), Words.Some(now.HomeShots, "shot"));
        }

        /// <param name="fresh">It has just happened: it lights up as it comes in.</param>
        private void Tell(PlayRow p, bool fresh = false)
        {
            if (Only != 0 && p.Period != Only) return;
            var row = new VisualElement { pickingMode = PickingMode.Ignore };
            row.AddToClassList("play");
            var big = p.Kind is "goal" or "shootout" or "final" ? " play-goal" : p.Kind is "penalty" or "fight" or "injury" ? " play-warn" : p.Kind is "period-start" or "period-end" ? " strong" : "";
            var length = p.Period <= 3 || Long(p) ? 1200 : 300;
            row.Text($"{(p.Period > 3 ? "OT" : Words.Place((int)p.Period))}  {Words.Time(Math.Max(0, length - p.Clock))}", "play-when long");
            if (p.Home is bool home) row.Logo((home ? Data.Home : Data.Away).Team, "crest-play");
            else row.Box("crest crest-play");
            var words = row.Text(p.Kind is "goal" or "period-end" or "final" ? $"{p.Text} ({Data.Away.Team.Abbr} {Words.N(p.AwayScore)}, {Data.Home.Team.Abbr} {Words.N(p.HomeScore)})" : p.Text, "play-words" + big);
            // (A row stays one line high whatever its words need, unless it's told.)
            words.RegisterCallback<GeometryChangedEvent>(_ =>
                row.style.minHeight = Mathf.Max(34, words.MeasureTextSize(words.text, words.contentRect.width, VisualElement.MeasureMode.Exactly, 0, VisualElement.MeasureMode.Undefined).y + 8));
            _plays!.Insert(0, row);
            if (fresh)
            {
                row.AddToClassList("fresh");
                row.schedule.Execute(() => row.RemoveFromClassList("fresh")).ExecuteLater(80);
            }
            if (_plays.childCount > 400) _plays.RemoveAt(400);
        }

        // ------------------------------------------------------------------ the page

        internal override void Draw(VisualElement into)
        {
            if (_told == 0) (_told, _at) = Shared == null ? (1, 0) : (Math.Max(1, Data.Plays.Count), Shared.At); // (joined on the way: what's gone by isn't news)
            var page = into.Box("two-sheets");
            var sheet = page.Box("roster watch");
            var top = sheet.Box("watch-top");
            (Label Goals, Label Shots) Side(RecordInfo t, bool home)
            {
                var goals = home ? top.Text("", "game-goals") : null; // (each team's are next to the clock)
                var club = top.Box("watch-club" + (home ? " home-side" : ""));
                club.Logo(t.Team, "crest-side");
                var words = club.Box("game-club-words");
                words.Text(t.Team.City, "game-city");
                var shots = words.Text("", "who-text");
                return (goals ?? top.Text("", "game-goals"), shots);
            }
            (_away, _awayShots) = Side(Data.Away, false);
            var middle = top.Box("watch-clock");
            _clock = middle.Text("", "watch-time");
            _period = middle.Text("", "who-text");
            (_home, _homeShots) = Side(Data.Home, true);
            _banner = sheet.Box("watch-banner").Text("", "watch-said");

            _rink = sheet.Add(new RinkChart(Data), "rink whole");
            Pop();
            var key = sheet.Box("rink-key split");
            key.Text($"Full circle: a goal. Ring: a save. Cross: wide or blocked. {Data.Away.Team.Abbr} shoot left, {Data.Home.Team.Abbr} right.", "dim");
            key.Box("apart");
            _periods = key.Box("speeds");

            var does = sheet.Box("watch-does");
            _progress = null;
            if (Over)
            {
                does.Press("Done", () => Frame.Escape(), "solid first");
                does.Text("It counts just as you saw it, once the league moves on past this day.", "who-text beside");
            }
            else if (!Runs)
            {
                _pause = null;
                does.Text($"{Shared!.Host} started it, and decides how fast it goes.", "who-text");
                does.Box("apart");
                does.Press("Leave", () => Frame.Escape(), "solid first").name = "leave";
                _progress = sheet.Box("bar watch-progress").Box("watch-gone");
            }
            else
            {
                _pause = does.Press(Held ? "Go on" : "Pause", Pause, "solid first");
                _pause.style.flexShrink = 0;
                _pause.name = "pause";
                var speeds = does.Box("speeds");
                if (Device.Pad) speeds.Cap(Match.View.PadKeys.LB);
                for (var i = 0; i < Speeds.Length; i++)
                {
                    var k = i;
                    var b = speeds.Press(Speeds[i].Name, () => Step(k - Array.FindIndex(Speeds, s => s.By == (Shared?.Pace ?? Speeds[_speed].By))), "view" + (Speeds[i].By == (Shared?.Pace ?? Speeds[_speed].By) ? " on" : ""));
                    (b.name, b.focusable) = ($"speed {i}", !Device.Pad);
                }
                if (Device.Pad) speeds.Cap(Match.View.PadKeys.RB);
                does.Press("Skip the period", Opt, "solid").name = "skip";
                does.Press("To the end", () =>
                {
                    if (Shared != null) Have("skip-end");
                    else Skip(Data.Plays.Count);
                }, "solid").name = "to the end";
                if (Shared != null) does.Press("End it", () => Have("end"), "solid").name = "end";
                if (Frame.Watches)
                {
                    var ice = does.Press("Watch in 3D", OnIce, "solid");
                    (ice.name, ice.tooltip) = ("on the ice", "The AI plays the rest of it on the ice, from this second. If you see it out, that's how it ends.");
                }
                does.Box("apart");
                does.Press("Leave", () => Frame.Escape(), "solid").name = "leave";
                _progress = sheet.Box("bar watch-progress").Box("watch-gone");
            }

            var side = page.Box("roster side-sheet pad watch-side");
            side.Text("Play by play", "section");
            _plays = side.Add(new ScrollView(ScrollViewMode.Vertical) { horizontalScrollerVisibility = ScrollerVisibility.Hidden, verticalScrollerVisibility = ScrollerVisibility.Auto }, "plays").contentContainer;
            Retell();
            _rink.Upto(_told, Only);
            // (Under both of them: everybody who has dressed, and the whole width for it.)
            _tables = into.Box("roster watch-below").Box("game-men");
            Time();
            Scored();
            Numbers();
        }

        /// <summary>A man's game so far.</summary>
        private sealed class Line
        {
            public PlayerRef Player = null!;
            public int G, A, Sog, Hits, Blk, Pim, Sa, Ga;
            public double Pm, Toi;
        }

        private void Numbers()
        {
            _since = 0;
            var men = Data.Men.ToDictionary(m => m.Key, m => new Line { Player = m.Value });
            Line? Of(string? id) => id != null && men.TryGetValue(id, out var l) ? l : null;
            for (var i = 0; i < _told; i++)
            {
                var p = Data.Plays[i];
                var (by, to) = (Of(p.By), Of(p.To));
                switch (p.Kind)
                {
                    case "goal":
                        if (by != null) (by.G, by.Sog) = (by.G + 1, by.Sog + 1);
                        foreach (var a in p.Helped)
                            if (Of(a) is { } helped) helped.A++;
                        if (to != null) (to.Sa, to.Ga) = (to.Sa + 1, to.Ga + 1);
                        break;
                    case "shot":
                        if (by != null) by.Sog++;
                        if (to != null) to.Sa++;
                        break;
                    case "block": if (to != null) to.Blk++; break;
                    case "hit": if (by != null) by.Hits++; break;
                    case "penalty": if (by != null) by.Pim += (int)p.Minutes; break;
                    case "fight":
                        if (by != null) by.Pim += 5;
                        if (to != null) to.Pim += 5;
                        break;
                }
            }
            _tables!.Clear();
            foreach (var (t, ids) in new[] { (Data.Away, Data.AwayMen), (Data.Home, Data.HomeMen) })
            {
                var side = _tables.Box("game-side");
                var all = ids.Where(men.ContainsKey).Select(id => men[id]).ToList();
                static Column<Line> N(string title, string help, Func<Line, double> of, string style = "", int width = 46) => new Column<Line> { Title = title, Help = help, Width = width, Text = l => of(l) == 0 ? "" : Words.N(of(l)), Class = _ => style };
                foreach (var l in all.Where(l => Over && Data.Ended.ContainsKey(l.Player.Id))) (l.Pm, l.Toi) = Data.Ended[l.Player.Id];
                var columns = new List<Column<Line>>
                {
                    new Column<Line> { Title = t.Team.City, Heading = t.Team.City, Width = 190, Left = true, Text = l => l.Player.Name, Class = _ => "strong" }, new Column<Line> { Title = "Pos", Width = 44, Left = true, Text = l => l.Player.Pos },
                    N("G", "Goals", l => l.G, "", 30), N("A", "Assists", l => l.A, "", 30), N("P", "Points", l => l.G + l.A, "strong", 30),
                };
                if (Over) columns.Add(new Column<Line> { Title = "+/−", Width = 40, Text = l => l.Pm == 0 ? "" : Words.Signed(l.Pm), Class = l => Heat.OfGain(l.Pm) });
                columns.AddRange(new[] { N("Shots", "Shots on goal", l => l.Sog, "", 50), N("Hits", "", l => l.Hits, "", 40), N("Blk", "Shots blocked", l => l.Blk, "", 36), N("PIM", "Penalty minutes", l => l.Pim, "", 38) });
                if (Over) columns.Add(new Column<Line> { Title = "Ice", Help = "Ice time", Width = 56, Text = l => Words.Time(l.Toi) });
                side.Add(new DataTable<Line>("watching", columns, all.Where(l => l.Player.Pos != "G").OrderByDescending(l => l.G + l.A).ThenByDescending(l => l.G).ThenByDescending(l => l.Sog).ThenByDescending(l => l.Hits + l.Blk).ToList(), l => l.Player.Id, tall: 27));
                side.Add(new DataTable<Line>("watching goalies", new List<Column<Line>>
                {
                    new Column<Line> { Title = "Goalies", Width = 234, Left = true, Text = l => l.Player.Name, Class = _ => "strong" }, new Column<Line> { Title = "Shots", Help = "Shots against", Width = 60, Text = l => $"{l.Sa}" }, new Column<Line> { Title = "Saves", Width = 60, Text = l => $"{l.Sa - l.Ga}" },
                    new Column<Line> { Title = "GA", Help = "Goals against", Width = 50, Text = l => $"{l.Ga}" }, new Column<Line> { Title = "SV%", Help = "Save percentage", Width = 60, Text = l => l.Sa > 0 ? Words.Pct(1 - (double)l.Ga / l.Sa) : "–" },
                }, all.Where(l => l.Player.Pos == "G" && l.Sa > 0).ToList(), l => l.Player.Id, tall: 27), "after");
            }
        }
    }

    /// <summary>A rink from above with every shot of a game on it, as if the home team attacked the right end all night.</summary>
    internal sealed class RinkChart : VisualElement
    {
        private static readonly Color Ice = new Color32(0xE9, 0xEE, 0xF3, 255), Red = new Color32(0xC8, 0x4A, 0x55, 255), Blue = new Color32(0x3F, 0x66, 0xB8, 255), Crease = new Color32(0xB9, 0xD6, 0xF0, 255), Boards = new Color32(0x6B, 0x7A, 0x8C, 255);
        private readonly WatchedGame _game;
        private readonly Color _home, _away;
        private int _told;
        private double _only;
        /// <summary>The shots, over the ice and the badge on it.</summary>
        private readonly VisualElement _shots;
        private readonly Label _said;
        /// <summary>The latest shot, and how long it has been there.</summary>
        private int _last = -1;
        private float _since = 9;
        private const float Ripples = 1.1f;

        public RinkChart(WatchedGame game)
        {
            _game = game;
            (_home, _away) = Colours(game.Home.Team, game.Away.Team);
            generateVisualContent += Paint;
            this.Logo(game.Home.Team, "rink-crest");
            _shots = this.Box("rink-shots");
            _shots.generateVisualContent += Shots;
            _said = this.Text("", "chart-note");
            RegisterCallback<PointerMoveEvent>(e => Point(e.localPosition));
            RegisterCallback<PointerLeaveEvent>(_ => Point(null));
        }

        /// <summary>The latest shot ripples for a second.</summary>
        public void Step(float dt)
        {
            if (_since > Ripples) return;
            _since += dt;
            _shots.MarkDirtyRepaint();
        }

        private float Scale => Mathf.Min((contentRect.width - 6) / 200, (contentRect.height - 6) / 85);
        private bool Marks(PlayRow p) => p.X != null && p.Y != null && p.Kind is "goal" or "shot" or "miss" or "block" && (_only == 0 || p.Period == _only);
        private Vector2 Where(PlayRow p) => contentRect.center + new Vector2((float)p.X!.Value, (float)p.Y!.Value) * ((p.Period % 2 == 0 ? -1 : 1) * Scale);

        /// <summary>With the mouse on a shot, what it was.</summary>
        private void Point(Vector2? at)
        {
            PlayRow? near = null;
            var least = 16f;
            if (at is { } m)
                foreach (var p in _game.Plays.Take(_told).Where(Marks))
                    if (Vector2.Distance(Where(p), m) is var d && d <= least) (near, least) = (p, d);
            _said.EnableInClassList("there", near != null);
            if (near == null) return;
            _said.text = $"{WatchedGame.Named(near.Period, _game.Playoffs)}, {Words.Time(near.Clock)} in. {near.Text}";
            var (to, right) = (Where(near), Where(near).x > contentRect.center.x);
            (_said.style.top, _said.style.left, _said.style.right) = (Mathf.Max(0, to.y - 44), right ? StyleKeyword.Auto : to.x + 12, right ? contentRect.width - to.x + 12 : StyleKeyword.Auto);
        }

        /// <param name="only">The period whose shots are shown, or 0 for all of them.</param>
        public void Upto(int told, double only)
        {
            (_told, _only) = (told, only);
            var last = -1;
            for (var i = 0; i < told; i++)
                if (Marks(_game.Plays[i])) last = i;
            if (last != _last) (_last, _since) = (last, 0);
            _shots.MarkDirtyRepaint();
        }

        /// <summary>Each team's own colour, dark enough to be seen on the ice, and the visitors' other one when the two are close.</summary>
        private static (Color Home, Color Away) Colours(TeamInfo home, TeamInfo away)
        {
            static Color Dark(string hex)
            {
                var c = Shapes.Parse(hex, Color.gray);
                var bright = 0.299f * c.r + 0.587f * c.g + 0.114f * c.b;
                return bright > 0.55f ? Color.Lerp(Color.black, c, 0.55f / bright) : c;
            }
            static float Apart(Color a, Color b) => Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b);
            var h = Dark(home.Colors.Item1);
            foreach (var hex in new[] { away.Colors.Item1, away.Colors.Item2, "#D9822B", "#7A3FB0" })
                if (Dark(hex) is var c && Apart(c, h) > 0.6f) return (h, c);
            return (h, new Color(0.45f, 0.47f, 0.5f));
        }

        private void Paint(MeshGenerationContext ctx)
        {
            var p = ctx.painter2D;
            var (k, o) = (Scale, contentRect.center);
            Vector2 At(double x, double y) => o + new Vector2((float)x, (float)y) * k;
            void Round()
            {
                float w = 100, h = 42.5f, r = 28;
                p.BeginPath();
                p.MoveTo(At(-w + r, -h));
                p.LineTo(At(w - r, -h));
                p.ArcTo(At(w, -h), At(w, -h + r), r * k);
                p.LineTo(At(w, h - r));
                p.ArcTo(At(w, h), At(w - r, h), r * k);
                p.LineTo(At(-w + r, h));
                p.ArcTo(At(-w, h), At(-w, h - r), r * k);
                p.LineTo(At(-w, -h + r));
                p.ArcTo(At(-w, -h), At(-w + r, -h), r * k);
                p.ClosePath();
            }
            void Line(double x, double half, float thick, Color colour)
            {
                (p.lineWidth, p.strokeColor) = (thick * k, colour);
                p.BeginPath();
                p.MoveTo(At(x, -half));
                p.LineTo(At(x, half));
                p.Stroke();
            }
            void Ring(double x, double y, float r, float thick, Color colour)
            {
                (p.lineWidth, p.strokeColor) = (thick * k, colour);
                p.BeginPath();
                p.Arc(At(x, y), r * k, 0, 360);
                p.Stroke();
            }
            void Spot(Vector2 at, float r, Color colour) => Dot(p, at, r * k, colour);
            p.fillColor = Ice;
            Round();
            p.Fill();
            // (Eleven feet from the end, the corners have taken a little off the goal line.)
            foreach (var x in new[] { -89, 89 }) Line(x, 42.5 - 28 + Math.Sqrt(28 * 28 - 17 * 17), 0.35f, Red);
            foreach (var x in new[] { -25, 25 }) Line(x, 42.5, 1, Blue);
            Line(0, 42.5, 1, Red);
            Ring(0, 0, 15, 0.4f, Blue);
            foreach (var x in new[] { -69, 69 })
                foreach (var y in new[] { -22, 22 })
                {
                    Ring(x, y, 15, 0.4f, Red);
                    Spot(At(x, y), 1, Red);
                }
            foreach (var x in new[] { -20, 20 })
                foreach (var y in new[] { -22, 22 }) Spot(At(x, y), 1, Red);
            foreach (var d in new[] { -1, 1 })
            {
                (p.fillColor, p.strokeColor, p.lineWidth) = (Crease, Red, 0.35f * k);
                p.BeginPath();
                p.Arc(At(d * 89, 0), 6 * k, d > 0 ? 90 : -90, d > 0 ? 270 : 90);
                p.ClosePath();
                p.Fill();
                p.Stroke();
                (p.strokeColor, p.lineWidth) = (Boards, 0.6f * k);
                p.BeginPath();
                p.MoveTo(At(d * 89, -3));
                p.LineTo(At(d * 92.3, -3));
                p.LineTo(At(d * 92.3, 3));
                p.LineTo(At(d * 89, 3));
                p.Stroke();
            }
            (p.lineWidth, p.strokeColor) = (0.9f * k, Boards);
            Round();
            p.Stroke();
        }

        private static void Dot(Painter2D p, Vector2 at, float r, Color colour)
        {
            p.fillColor = colour;
            p.BeginPath();
            p.Arc(at, r, 0, 360);
            p.Fill();
        }

        private void Shots(MeshGenerationContext ctx)
        {
            var (p, k) = (ctx.painter2D, Scale);
            void Spot(Vector2 at, float r, Color colour) => Dot(p, at, r * k, colour);
            for (var pass = 0; pass < 2; pass++) // (goals on top)
                for (var i = 0; i < _told; i++)
                {
                    var play = _game.Plays[i];
                    if (!Marks(play) || play.Kind == "goal" != (pass == 1)) continue;
                    var (at, colour) = (Where(play), play.Home == true ? _home : _away);
                    if (i == _last)
                    {
                        if (_since < Ripples)
                        {
                            var out_ = _since / Ripples;
                            (p.lineWidth, p.strokeColor) = (0.7f * k * (1 - out_), new Color(colour.r, colour.g, colour.b, 1 - out_));
                            p.BeginPath();
                            p.Arc(at, (4.2f + 7 * out_) * k, 0, 360);
                            p.Stroke();
                        }
                        (p.lineWidth, p.strokeColor) = (0.5f * k, colour);
                        p.BeginPath();
                        p.Arc(at, 4.2f * k, 0, 360);
                        p.Stroke();
                    }
                    if (play.Kind == "goal")
                    {
                        Spot(at, 2.9f, Color.white);
                        Spot(at, 2.5f, colour);
                    }
                    else if (play.Kind == "shot")
                    {
                        (p.lineWidth, p.strokeColor) = (0.75f * k, colour);
                        p.BeginPath();
                        p.Arc(at, 1.5f * k, 0, 360);
                        p.Stroke();
                    }
                    else
                    {
                        (p.lineWidth, p.strokeColor) = (0.6f * k, colour);
                        var r = 1.1f * k;
                        foreach (var d in new[] { -1, 1 })
                        {
                            p.BeginPath();
                            p.MoveTo(at + new Vector2(-r, -r * d));
                            p.LineTo(at + new Vector2(r, r * d));
                            p.Stroke();
                        }
                    }
                }
        }
    }
}
