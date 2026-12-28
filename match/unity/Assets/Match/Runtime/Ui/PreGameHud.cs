#nullable enable
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using HockeyGM.Match.Contract;
using HockeyGM.Match.Design;
using HockeyGM.Match.Sim;
using HockeyGM.Match.View;
using UnityEngine;
using UnityEngine.UIElements;
using CoreMatch = HockeyGM.Match.Sim.Match;

namespace HockeyGM.Game
{
    /// <summary>What's written over the evening before a game: who's playing, a name as he skates out, both lineups, and what each goalie has done.</summary>
    public sealed class PreGameHud
    {
        private readonly VisualElement _root, _shade, _title, _titleCrest, _name, _nameStrip, _line, _lineCrest, _lineRows, _goalie, _goalieHead, _goalieCrest, _tiles, _keys;
        private readonly Label _kicker, _main, _sub, _nameNumber, _nameText, _nameSub, _lineTeam, _goalieKicker, _goalieName, _goalieSub, _goalieNote;
        private readonly List<(VisualElement Row, int Man)> _rows = new List<(VisualElement, int)>();
        private PreGame? _of;
        private (PreGame.Part, Side) _part;
        private int _named = -2;
        private bool _pad;

        /// <summary>What it says now (tests read this).</summary>
        public string Words { get; private set; } = "";

        public PreGameHud(VisualElement root)
        {
            _shade = root.Box("pre-shade");
            _root = root.Box("pre");
            _title = _root.Box("pre-title");
            _titleCrest = _title.Box("pre-crest");
            var words = _title.Box("pre-words");
            _kicker = words.Text("", "pre-kicker");
            _main = words.Text("", "pre-main");
            _sub = words.Text("", "pre-sub");

            _name = _root.Box("pre-name");
            _nameStrip = _name.Box("pre-strip");
            _nameNumber = _nameStrip.Text("", "pre-number");
            var who = _name.Box("pre-who");
            _nameText = who.Text("", "pre-main small");
            _nameSub = who.Text("", "pre-sub");

            _line = _root.Box("pre-line");
            var head = _line.Box("pre-line-head");
            _lineCrest = head.Box("pre-line-crest");
            _lineTeam = head.Text("", "pre-line-team");
            _lineRows = _line.Box("pre-line-rows");

            _goalie = _root.Box("pre-goalie");
            _goalieHead = _goalie.Box("pre-goalie-head");
            _goalieCrest = _goalieHead.Box("pre-goalie-crest");
            var g = _goalieHead.Box("pre-words");
            _goalieKicker = g.Text("", "pre-kicker");
            _goalieName = g.Text("", "pre-main");
            _goalieSub = g.Text("", "pre-sub");
            _tiles = _goalie.Box("pre-tiles");
            _goalieNote = _goalie.Text("", "pre-note");
            _keys = _root.Box("pre-keys");
            _root.Show(false);
            _shade.Show(false);
        }

        private static string N(double v) => v.ToString("0", CultureInfo.InvariantCulture);
        /// <summary>.914, as it's always written.</summary>
        public static string Share(double v) => v >= 1 ? "1.000" : v.ToString(".000", CultureInfo.InvariantCulture);

        /// <summary>Won, lost, and lost in overtime.</summary>
        public static string Record(TeamSetup t) => t.Record is { } r && r.W + r.L + r.Otl > 0 ? $"{N(r.W)}-{N(r.L)}-{N(r.Otl)}" : "";

        /// <summary>
        /// A goalie's season as it goes on the screen: won-lost, average, saves and shutouts. Without one (the first game of a season, or
        /// one that's in no league) it's what he's good at.
        /// </summary>
        public static List<(string Name, string Value, double? Rating)> Season(PlayerSetup p, out string note)
        {
            var o = new List<(string, string, double?)>();
            if (p.Season is { Gp: > 0, Sa: > 0 } s)
            {
                var (saves, average) = (1 - s.Ga / s.Sa, s.Toi > 0 ? s.Ga * 3600 / s.Toi : 0);
                o.Add(("Record", $"{N(s.W)}-{N(s.L)}-{N(s.Otl)}", null));
                o.Add(("Goals against", average.ToString("0.00", CultureInfo.InvariantCulture), null));
                o.Add(("Saves", Share(saves), null));
                o.Add(("Shutouts", N(s.So), null));
                note = $"{N(s.Gp)} {(s.Gp == 1 ? "game" : "games")} this season, {N(s.Sa)} shots faced";
                return o;
            }
            note = "";
            if (p.Goalie is not { } r) return o;
            foreach (var (name, v) in new[] { ("Reflexes", r.Reflexes), ("Positioning", r.Positioning), ("Rebounds", r.Rebounds), ("Composure", r.Mental) }) o.Add((name, N(v), v));
            return o;
        }

        /// <summary>The man who leads it in points, if anybody has any.</summary>
        private static string Leader(TeamSetup t)
        {
            var best = t.Players.Where(p => !p.IsGoalie && p.Season != null).OrderByDescending(p => p.Season!.G + p.Season.A).ThenByDescending(p => p.Season!.G).FirstOrDefault();
            return best?.Season is { } s && s.G + s.A > 0 ? $"{best.LastName} {N(s.G)} G, {N(s.A)} A" : "";
        }

        private static string Place(PlayerSetup p) => p.Pos switch { "G" => "Goalie", "D" => "Defence", "C" => "Centre", "LW" => "Left wing", "RW" => "Right wing", _ => p.Pos };

        private static int Number(CoreMatch m, int i) => KitCheck.Numbers(m.Players[i].Side == Side.Home ? m.Setup.Home : m.Setup.Away)[m.Players[i].Setup.Id];

        public void Update(MatchApp app)
        {
            var show = app.Evening;
            var on = show is { Over: false } && show.Parts > 1 && app.Match != null;
            _root.Show(on && show!.Now != PreGame.Part.Faceoff);
            _shade.Show(on && (show!.Black > 0.003f || show.White > 0.003f));
            if (!on)
            {
                (_of, Words) = (null, "");
                return;
            }
            var m = app.Match!;
            _shade.style.opacity = Mathf.Max(show!.Black, show.White);
            _shade.style.backgroundColor = show.White > show.Black ? new Color(0.93f, 0.97f, 1) : Color.black;
            if (_of != show || _part != (show.Now, show.Turn) || _named != show.Named)
            {
                (_of, _part, _named) = (show, (show.Now, show.Turn), show.Named);
                Say(show, m);
            }
            if (_keys.childCount > 0 && _pad == Device.Pad) return;
            _pad = Device.Pad;
            _keys.Clear();
            if (_pad)
            {
                _keys.Hint(PadKeys.A, "Next");
                _keys.Hint(PadKeys.B, "To the faceoff");
            }
            else
            {
                _keys.Text("Space", "cap");
                _keys.Text("Next", "hint-words");
                _keys.Text("Enter", "cap");
                _keys.Text("To the faceoff", "hint-words");
            }
        }

        private void Say(PreGame show, CoreMatch m)
        {
            var (home, away) = (m.Setup.Home, m.Setup.Away);
            var part = show.Now;
            _title.EnableInClassList("up", part is PreGame.Part.Building or PreGame.Part.Warmup or PreGame.Part.Dark);
            _name.EnableInClassList("up", part == PreGame.Part.Entrance && show.Named >= 0);
            _line.EnableInClassList("up", part == PreGame.Part.Lineups);
            _goalie.EnableInClassList("up", part == PreGame.Part.Goalies);
            if (part is not (PreGame.Part.Lineups or PreGame.Part.Goalies)) Words = "";
            void Title(TeamSetup? t, string kicker, string main, string sub)
            {
                _titleCrest.Show(t != null);
                if (t != null) _titleCrest.style.backgroundImage = Background.FromTexture2D(Designs.Logo(Designs.For(t)));
                _title.style.borderLeftColor = Ui.OnDark(Ui.Colour(t ?? home, 0, Color.gray));
                (_kicker.text, _main.text, _sub.text) = (kicker, main, sub);
                _sub.Show(sub != "");
                Words = $"{kicker} | {main} | {sub}";
            }
            string Both(string a, string h) => a == "" && h == "" ? "" : $"{away.Abbr} {(a == "" ? "0-0-0" : a)}   {home.Abbr} {(h == "" ? "0-0-0" : h)}";
            switch (part)
            {
                case PreGame.Part.Building:
                    Title(home, m.Setup.Game.Playoff ? "Tonight, in the play-offs" : "Tonight", $"{away.City} at {home.City}", Both(Record(away), Record(home)));
                    break;
                case PreGame.Part.Warmup:
                    var (a, h) = (Leader(away), Leader(home));
                    Title(null, "Warm-up", $"{away.Name}, {home.Name}", a == "" && h == "" ? "" : string.Join("     ", new[] { a, h }.Where(x => x != "")));
                    break;
                case PreGame.Part.Dark:
                    Title(home, home.City, home.Name, Record(home));
                    break;
                case PreGame.Part.Entrance when show.Named >= 0:
                    var p = m.Players[show.Named].Setup;
                    _nameStrip.style.backgroundColor = Ui.Colour(home, 0, Color.gray);
                    var paint = Ui.Colour(home, 0, Color.gray);
                    _nameNumber.style.color = 0.3f * paint.r + 0.59f * paint.g + 0.11f * paint.b > 0.62f ? new Color(0.05f, 0.08f, 0.15f) : Color.white;
                    (_nameNumber.text, _nameText.text, _nameSub.text) = (Number(m, show.Named).ToString(CultureInfo.InvariantCulture), $"{p.FirstName} {p.LastName}", Place(p));
                    Words = $"{_nameNumber.text} | {_nameText.text} | {_nameSub.text}";
                    break;
                case PreGame.Part.Lineups:
                    Lineup(show, m);
                    break;
                case PreGame.Part.Goalies:
                    Goalie(m, show.Turn == Side.Home ? m.Home : m.Away);
                    break;
            }
        }

        private void Lineup(PreGame show, CoreMatch m)
        {
            var t = show.Turn == Side.Home ? m.Setup.Home : m.Setup.Away;
            var six = show.Six(show.Turn);
            if (_rows.Count == 0 || _rows[0].Man != six[0])
            {
                _rows.Clear();
                _lineRows.Clear();
                _lineCrest.style.backgroundImage = Background.FromTexture2D(Designs.Logo(Designs.For(t)));
                _lineTeam.text = $"{t.City} {t.Name}";
                _line.style.borderLeftColor = Ui.OnDark(Ui.Colour(t, 0, Color.gray));
                foreach (var i in six)
                {
                    var p = m.Players[i].Setup;
                    var row = _lineRows.Box("pre-row");
                    row.Text(Number(m, i).ToString(CultureInfo.InvariantCulture), "pre-row-number");
                    row.Text($"{p.FirstName} {p.LastName}", "pre-row-name");
                    row.Text(p.Pos, "pre-row-pos");
                    row.Text(p.Season is { } s && !p.IsGoalie ? $"{N(s.G)} G  {N(s.A)} A" : p.Season is { Sa: > 0 } g ? Share(1 - g.Ga / g.Sa) : "", "pre-row-line");
                    _rows.Add((row, i));
                }
            }
            foreach (var (row, i) in _rows) row.EnableInClassList("on", i == show.Named);
            Words = $"{_lineTeam.text}: {string.Join(", ", six.Select(i => m.Players[i].Setup.LastName))}";
        }

        private void Goalie(CoreMatch m, TeamState team)
        {
            var (t, p) = (team.Setup, m.Players[team.Goalie].Setup);
            _goalieHead.style.borderBottomColor = Ui.OnDark(Ui.Colour(t, 0, Color.gray));
            _goalieCrest.style.backgroundImage = Background.FromTexture2D(Designs.Logo(Designs.For(t)));
            (_goalieKicker.text, _goalieName.text) = ($"In goal for {t.City}", $"{p.FirstName} {p.LastName}");
            _goalieSub.text = $"No. {Number(m, team.Goalie)}   {(int)(p.HeightIn / 12)}'{(int)(p.HeightIn % 12)}\"   catches {(p.Shoots == "R" ? "right" : "left")}   age {p.Age}";
            _tiles.Clear();
            var season = Season(p, out var note);
            foreach (var (name, value, rating) in season)
            {
                var tile = _tiles.Box("pre-tile");
                var v = tile.Text(value, "pre-tile-value");
                if (rating is { } r) v.style.color = Heat(r); // (only what he's rated: a season's numbers are white, as everywhere)
                tile.Text(name, "pre-tile-name");
            }
            _goalieNote.text = note;
            _goalieNote.Show(note != "");
            Words = $"{_goalieName.text}: {string.Join(", ", season.Select(x => $"{x.Name} {x.Value}"))}";
        }

        /// <summary>The five colours a rating has everywhere else (<see cref="Gm.Heat"/>), light enough to read on the dark.</summary>
        private static Color Heat(double rating) => rating >= 80 ? new Color(0.36f, 0.86f, 0.52f) : rating >= 75 ? new Color(0.70f, 0.87f, 0.36f) : rating >= 70 ? new Color(0.98f, 0.82f, 0.32f) : rating >= 65 ? new Color(0.98f, 0.62f, 0.30f) : new Color(0.96f, 0.45f, 0.38f);
    }
}
