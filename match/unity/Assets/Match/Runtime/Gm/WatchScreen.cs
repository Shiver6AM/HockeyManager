#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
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
        private bool _paused;
        private float _since;
        private PlayRow Now => Data.Plays[Math.Max(0, _told - 1)];
        private bool Over => Data != null && _told >= Data.Plays.Count;

        private Label? _clock, _period, _away, _home, _awayShots, _homeShots, _banner;
        private VisualElement? _plays, _tables;
        private Button? _pause;
        private RinkChart? _rink;

        public override string Title => "Watching";
        public override string? Steps => Over ? null : "Speed";
        public override string Press => "Select";
        public override string? Option => Data == null || Over ? null : "Skip the period";
        public override bool Turns => false;

        // (Asked once: looking at it plays it, and the league says so.)
        protected override Task<WatchedGame> Read(ILeague league) => _asked ??= league.Watch(Id);

        public override void Step(int by)
        {
            _speed = Mathf.Clamp(_speed + by, 0, Speeds.Length - 1);
            if (Data != null) Frame.Redraw();
        }

        public override void Opt()
        {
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

        private void Pause()
        {
            _paused = !_paused;
            if (_pause != null) _pause.text = _paused ? "Go on" : "Pause";
        }

        public override IEnumerable<(string Strong, string Soft, bool Warn)> Facts
        {
            get
            {
                yield return ($"{Data.Game.Away.City} at {Data.Game.Home.City}", "", false);
                if (Data.Series != null) yield return (Data.Series, "", false);
            }
        }

        // ------------------------------------------------------------------ as it goes

        internal override void Tick(float dt)
        {
            if (_clock?.panel == null || Over) return;
            if (_told == 0) _told = 1;
            if (!_paused) _at += Math.Min(dt, 0.1f) * Speeds[_speed].By;
            var was = _told;
            while (_told < Data.Plays.Count && Data.Plays[_told].T <= _at)
            {
                Tell(Data.Plays[_told]);
                _told++;
            }
            _since += dt;
            Time();
            if (was == _told) return;
            Score();
            _rink!.Upto(_told);
            if (Over) Frame.Reframe();
            else if (_since > 0.25f) Numbers();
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
            _period!.text = Over ? now.Period > 3 ? "after overtime" : "" : WatchedGame.Named(now.Period, Data.Playoffs);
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

        private void Score()
        {
            var now = Now;
            (_away!.text, _home!.text) = (Words.N(now.AwayScore), Words.N(now.HomeScore));
            (_awayShots!.text, _homeShots!.text) = (Words.Some(now.AwayShots, "shot"), Words.Some(now.HomeShots, "shot"));
        }

        private void Tell(PlayRow p)
        {
            var row = new VisualElement { pickingMode = PickingMode.Ignore };
            row.AddToClassList("play");
            var big = p.Kind is "goal" or "shootout" or "final" ? " play-goal" : p.Kind is "penalty" or "fight" or "injury" ? " play-warn" : p.Kind is "period-start" or "period-end" ? " strong" : "";
            var length = p.Period <= 3 || Long(p) ? 1200 : 300;
            row.Text(Words.Time(Math.Max(0, length - p.Clock)), "play-when");
            row.Text(p.Text, "play-words" + big);
            _plays!.Insert(0, row);
            if (_plays.childCount > 60) _plays.RemoveAt(60);
        }

        // ------------------------------------------------------------------ the page

        internal override void Draw(VisualElement into)
        {
            if (_told == 0) _told = 1;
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

            _rink = sheet.Add(new RinkChart(Data), "rink");
            _rink.Upto(_told);
            var key = sheet.Box("rink-key");
            key.Text($"A full circle is a goal, a ring a save, a cross wide or blocked. {Data.Away.Team.City} shoot to the left, {Data.Home.Team.City} to the right.", "dim");
            _tables = sheet.Box("game-men");

            var side = page.Box("roster side-sheet pad watch-side");
            var does = side.Box("side-does");
            if (Over)
            {
                does.Press("Done", () => Frame.Escape(), "solid first");
                side.Text("The rest of the day's games are played when you move the league on.", "who-text");
            }
            else
            {
                _pause = does.Press(_paused ? "Go on" : "Pause", Pause, "solid first");
                _pause.name = "pause";
                does.Press("To the end", () => Skip(Data.Plays.Count), "solid").name = "to the end";
                if (!Device.Pad) does.Press("Skip the period", Opt, "solid").name = "skip";
                var speeds = side.Box("speeds");
                if (Device.Pad) speeds.Cap(Match.View.PadKeys.LB);
                for (var i = 0; i < Speeds.Length; i++)
                {
                    var k = i;
                    var b = speeds.Press(Speeds[i].Name, () => Step(k - _speed), "view" + (i == _speed ? " on" : ""));
                    (b.name, b.focusable) = ($"speed {i}", !Device.Pad);
                }
                if (Device.Pad) speeds.Cap(Match.View.PadKeys.RB);
            }
            side.Text("Play by play", "section spaced");
            _plays = side.Add(new ScrollView(ScrollViewMode.Vertical) { horizontalScrollerVisibility = ScrollerVisibility.Hidden, verticalScrollerVisibility = ScrollerVisibility.Hidden }, "plays").contentContainer;
            for (var i = Math.Max(0, _told - 60); i < _told; i++) Tell(Data.Plays[i]);
            Time();
            Score();
            Numbers();
        }

        /// <summary>A man's game so far.</summary>
        private sealed class Line
        {
            public PlayerRef Player = null!;
            public int G, A, Sog, Hits, Blk, Pim, Sa, Ga;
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
                static Column<Line> N(string title, Func<Line, double> of, string style = "") => new Column<Line> { Title = title, Width = 48, Text = l => Words.N(of(l)), Class = _ => style };
                side.Add(new DataTable<Line>("watching", new List<Column<Line>>
                {
                    new Column<Line> { Title = t.Team.City, Heading = t.Team.City, Width = 210, Left = true, Text = l => l.Player.Name, Class = _ => "strong" }, new Column<Line> { Title = "Pos", Width = 46, Left = true, Text = l => l.Player.Pos },
                    N("G", l => l.G, "strong"), N("A", l => l.A, "strong"), N("P", l => l.G + l.A, "strong"), new Column<Line> { Title = "Shots", Width = 66, Text = l => Words.N(l.Sog) }, N("Hits", l => l.Hits), N("Blk", l => l.Blk), N("PIM", l => l.Pim),
                }, all.Where(l => l.Player.Pos != "G").OrderByDescending(l => l.G + l.A).ThenByDescending(l => l.G).ThenByDescending(l => l.Sog).ThenByDescending(l => l.Hits + l.Blk).Take(7).ToList(), l => l.Player.Id, tall: 27));
                foreach (var g in all.Where(l => l.Player.Pos == "G" && l.Sa > 0)) side.Text($"{g.Player.Name} has saved {g.Sa - g.Ga} of {g.Sa}", "who-text goalie-said");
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

        public RinkChart(WatchedGame game)
        {
            _game = game;
            pickingMode = PickingMode.Ignore;
            (_home, _away) = Colours(game.Home.Team, game.Away.Team);
            generateVisualContent += Paint;
        }

        public void Upto(int told)
        {
            _told = told;
            MarkDirtyRepaint();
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
            var k = Mathf.Min((contentRect.width - 6) / 200, (contentRect.height - 6) / 85);
            var o = contentRect.center;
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
            void Spot(Vector2 at, float r, Color colour)
            {
                p.fillColor = colour;
                p.BeginPath();
                p.Arc(at, r * k, 0, 360);
                p.Fill();
            }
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
            var last = -1;
            for (var i = 0; i < _told; i++)
                if (_game.Plays[i].X != null) last = i;
            for (var pass = 0; pass < 2; pass++) // (goals on top)
                for (var i = 0; i < _told; i++)
                {
                    var play = _game.Plays[i];
                    if (play.X is not double x || play.Y is not double y || play.Kind is not ("goal" or "shot" or "miss" or "block") || play.Kind == "goal" != (pass == 1)) continue;
                    var turned = play.Period % 2 == 0 ? -1 : 1;
                    var (at, colour) = (At(x * turned, y * turned), play.Home == true ? _home : _away);
                    if (i == last)
                    {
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
            (p.lineWidth, p.strokeColor) = (0.9f * k, Boards);
            Round();
            p.Stroke();
        }
    }
}
