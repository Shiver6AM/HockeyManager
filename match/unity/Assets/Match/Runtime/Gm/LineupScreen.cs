#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using HockeyGM.Match.View;
using HockeyGM.Season;
using UnityEngine;
using UnityEngine.UIElements;

namespace HockeyGM.Game.Gm
{
    /// <summary>
    /// Your lines, special units and systems. A spot is chosen on the left; who could play it, and what that would change, is on
    /// the right, where pressing somebody puts him there.
    /// </summary>
    public sealed class LineupScreen : LeaguePage<LineupPage>
    {
        public static readonly string[] Views = { "Even strength", "Power play", "Other units", "Systems" };
        private static int _view;

        private readonly Spot[] _spots = { new Spot(UnitKind.Line, 0, 0), new Spot(UnitKind.PowerPlay, 0, 0), new Spot(UnitKind.PenaltyKill, 0, 0) };
        private Spot Spot
        {
            get => _spots[Mathf.Min(_view, 2)];
            set => _spots[Mathf.Min(_view, 2)] = value;
        }
        /// <summary>Who's being thought about for it; and whether a gamepad is on the list of who could take it.</summary>
        private string? _maybe;
        private bool _choosing;
        /// <summary>The lines as they were before each change made here.</summary>
        private readonly List<Lines> _before = new List<Lines>();
        private VisualElement? _side, _about;
        private DataTable<LineupMan>? _who;

        public override string Title => "Lineup";
        public override string Tab => "Lineup";
        public override bool Turns => true;
        public override void Turn(int by) => Show(Mathf.Clamp(_view + by, 0, Views.Length - 1));
        public override string Press => _view == 3 ? "Play it this way" : _choosing ? "Put him there" : "Swap";
        public override string? Within => _choosing && _view < 3 ? "Back to the lines" : null;
        public override bool Sorts => _view < 3;
        public override void Sort(int by) => _who?.SortNext(by);
        public override string? Option => _view switch { 0 => "Tell the coach", 1 => "Formation", 2 => "Fill the best", _ => "Coach's picks" };

        protected override Task<LineupPage> Read(ILeague league) => league.Lineup();

        public void Show(int view)
        {
            if (view == _view) return;
            (_view, At, Scroll, _maybe, _choosing) = (view, null, Vector2.zero, null, false);
            Frame.Reframe();
        }

        public override IEnumerable<(string Strong, string Soft, bool Warn)> Facts
        {
            get
            {
                var r = Data.Numbers.Record;
                yield return (Words.Record(r), $"{Words.Place(r.DivisionRank)} in the {r.Team.Division}", false);
                yield return ("Set by", Data.Coach ? "your coach" : "you", false);
                if (Data.Trouble != null) yield return (Data.Trouble, "", true);
                else if (_view == 1 && Data.Numbers.PpPct is double pp) yield return (Percent(pp), $"{Words.Place(Data.Numbers.PpRank)} in the league", false);
                else if (_view == 2 && Data.Numbers.PkPct is double pk) yield return (Percent(pk), $"killed, {Words.Place(Data.Numbers.PkRank)} in the league", false);
            }
        }

        private static string Percent(double x) => (x * 100).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + "%";

        internal override void Draw(VisualElement into)
        {
            var page = into.Box("two-sheets lineup");
            var sheet = page.Box("roster");
            var bar = sheet.Views(Views, _view, Show);
            if (_view != 1) bar.Option(Option!, Opt);
            else bar.Option(Device.Pad ? Now(2).Name : $"Formation: {Now(2).Name}", Opt);
            _side = page.Box("roster side-sheet pad");
            if (_view == 3)
            {
                Systems(sheet);
                IceTime(_side);
                return;
            }
            if (_view == 0) Even(sheet);
            else if (_view == 1) PowerPlay(sheet);
            else Others(sheet);
            Beside();
        }

        private SystemChoice Now(int group) => Data.Systems[group].Choices.Find(c => c.On)!;

        // ------------------------------------------------------------------ the units

        private static string Id(Spot s) => $"spot {s.Kind} {s.Unit} {s.At}";

        /// <summary>A place on a unit, to press.</summary>
        private Button Cell(VisualElement row, Spot spot, string classes)
        {
            var cell = row.Press("", () => Pressed(spot), "spot " + classes + (spot.Equals(Spot) ? " chosen first" : ""));
            cell.name = Id(spot);
            cell.RegisterCallback<FocusInEvent>(_ =>
            {
                if (!Device.Pad) return;
                _choosing = false;
                Choose(spot);
            });
            return cell;
        }

        private void Choose(Spot spot)
        {
            if (spot.Equals(Spot) && _maybe == null) return;
            (Spot, _maybe) = (spot, null);
            Frame.Root.Query<Button>(className: "spot").ForEach(b => b.EnableInClassList("chosen", b.name == Id(spot)));
            Beside();
        }

        private void Pressed(Spot spot)
        {
            Choose(spot);
            // A gamepad goes to the best man who isn't there already.
            if (Device.Pad && _who != null && _who.Shown.FirstOrDefault(m => m.Player.Id != LineupPage.At(Data.Lines, spot)) is { } best) _who.Q<Button>(best.Player.Id)?.Focus();
        }

        public override void Out()
        {
            _choosing = false;
            Frame.Root.Q<Button>(Id(Spot))?.Focus();
        }

        private void Even(VisualElement sheet)
        {
            void Head(params string[] names)
            {
                var head = sheet.Box("unit-head");
                head.Text("Chemistry", "unit-kind");
                foreach (var n in names) head.Text(n, "unit-name");
            }
            Head("Left wing", "Center", "Right wing");
            for (var i = 0; i < 4; i++)
            {
                var row = Unit(sheet, UnitKind.Line, i, $"Line {i + 1}");
                for (var k = 0; k < 3; k++) Man(row, new Spot(UnitKind.Line, i, k));
            }
            Head("Left defense", "Right defense", "Goalies");
            for (var i = 0; i < 3; i++)
            {
                var row = Unit(sheet, UnitKind.Pair, i, $"Pair {i + 1}");
                for (var k = 0; k < 2; k++) Man(row, new Spot(UnitKind.Pair, i, k));
                if (i < 2) Man(row, new Spot(UnitKind.Goalie, 0, i));
                else Sitting(row.Box("spot-none"));
            }
        }

        /// <summary>A line or a pair: how it goes together.</summary>
        private VisualElement Unit(VisualElement sheet, UnitKind kind, int unit, string name)
        {
            var row = sheet.Box("unit");
            var chem = row.Box("unit-chem");
            var games = Data.GamesTogether(Data.Lines, kind, unit);
            var words = chem.Box("unit-words");
            words.Text(name, "strong");
            words.Text(Words.N(games), "unit-games");
            chem.tooltip = $"{Words.Some(games, "game")} together of late";
            var together = Data.Together(Data.Lines, kind, unit);
            chem.Text(together is { } t ? Words.Gain(t.Total) : "–", "unit-total " + Heat.OfPoints(together?.Total ?? 0));
            chem.Box("bar").Box("unit-fill").style.width = Length.Percent(Mathf.Clamp01((float)(games / Chemistry.FamiliarGames)) * 100);
            return row;
        }

        private void Man(VisualElement row, Spot spot)
        {
            var cell = Cell(row, spot, "wide");
            if (Data.Man(LineupPage.At(Data.Lines, spot)) is not { } m)
            {
                cell.Text("Nobody", "soft");
                return;
            }
            var p = m.Player;
            var face = cell.Box("spot-face");
            Frame.Portrait(face.Box("spot-photo"), p);
            var rated = Data.Skill(m, spot);
            face.Text(Words.N(rated), $"tag spot-tag {Heat.Of(rated)}");
            var words = cell.Box("spot-words");
            var top = words.Box("spot-line");
            top.Text(p.Name.Length > 14 ? $"{p.FirstName[0]}. {p.LastName}" : p.Name, "spot-name");
            top.Moved(p.Change);
            if (p.Injury != null) words.Text(Words.Out(p), "spot-text warn");
            else words.Text($"{p.Positions}, {Words.N(p.Age)}, {Words.Style(p).ToLowerInvariant()}", "spot-text");
            var foot = words.Box("spot-line");
            foot.Text(p.Goalie ? p.GoalieStats is { } g ? $"{Words.Pct(g.SavePct)} save" : "Hasn't played" : $"{Words.N(p.Skater?.G ?? 0)} G, {Words.N(p.Skater?.A ?? 0)} A", "spot-text");
            foot.Box("apart");
            if (m.Placed != null || m.PlacedAt != null) foot.Add(new Label("Told") { tooltip = "The coach has been told: " + Told(m).ToLowerInvariant() }, "spot-told");
            if (p.Grade != "") foot.Pot(p.Grade);
        }

        private void Sitting(VisualElement into)
        {
            var out23 = Data.Men.Where(m => LineupPage.Where(Data.Lines, m.Player.Id, UnitKind.Line) == null).ToList();
            into.Text(out23.Count == 0 ? "Everybody is dressed" : "Not dressed", "strong small");
            foreach (var m in out23.Take(3))
            {
                var row = into.Box("spot-line");
                row.Text(m.Player.Name, "spot-text");
                row.Box("apart");
                if (m.Player.Injury != null) row.Text(Words.Out(m.Player), "spot-text warn");
                else row.Text($"{m.Player.Pos}, {Words.N(m.Player.Overall)}", "spot-text");
            }
            if (out23.Count > 3) into.Text($"and {out23.Count - 3} more", "unit-games");
        }

        private void PowerPlay(VisualElement sheet)
        {
            for (var i = 0; i < 2; i++)
            {
                var head = sheet.Box("pp-head");
                head.Text($"Unit {i + 1}", "pp-title");
                head.Text(i == 0 ? "plays the first 70 seconds" : "the rest of it", "pp-soft");
                head.Box("apart");
                head.Text("Whole unit", "pp-soft");
                var all = Data.Suits(Data.Lines, UnitKind.PowerPlay, i);
                head.Text(Words.Gain(all), "pp-all " + Heat.OfPoints(all));
                var row = sheet.Box("pp-unit");
                for (var k = 0; k < 5; k++)
                {
                    var spot = new Spot(UnitKind.PowerPlay, i, k);
                    var cell = Cell(row, spot, "tall");
                    cell.Text(Label(spot), "strong");
                    if (Data.Man(LineupPage.At(Data.Lines, spot)) is not { } m) continue;
                    Frame.Portrait(cell.Box("pp-face").Box("spot-photo"), m.Player);
                    cell.Text(m.Player.Name, "pp-name");
                    var line = cell.Box("pp-line");
                    line.Text($"{m.Player.Positions}, ", "spot-text");
                    line.Text(Words.N(m.Player.Overall), "strong " + Heat.Of(m.Player.Overall));
                    line.Moved(m.Player.Change);
                    var fit = Data.Fit(m, spot) ?? 0;
                    cell.Text(Words.Gain(fit), "pp-fit " + Heat.OfPoints(fit));
                }
            }
        }

        private static readonly (UnitKind Kind, int Unit, string Name, string Note)[] Rows =
        {
            (UnitKind.PenaltyKill, 0, "Short-handed 1", "the first minute"), (UnitKind.PenaltyKill, 1, "Short-handed 2", ""), (UnitKind.FourOnFour, 0, "4 on 4, unit 1", ""), (UnitKind.FourOnFour, 1, "4 on 4, unit 2", ""),
            (UnitKind.Overtime, 0, "Overtime 1", "3 on 3"), (UnitKind.Overtime, 1, "Overtime 2", ""), (UnitKind.Overtime, 2, "Overtime 3", ""), (UnitKind.PowerPlayFour, 0, "4 on 3 power play", ""),
            (UnitKind.KillingThree, 0, "Killing with 3", "5 on 3, and 4 on 3"), (UnitKind.ExtraAttacker, 0, "Goalie pulled", "an extra attacker"), (UnitKind.Shootout, 0, "Shootout", "his skill at it"),
        };

        private void Others(VisualElement sheet)
        {
            foreach (var (kind, unit, name, note) in Rows)
            {
                var row = sheet.Box("other");
                var words = row.Box("other-words");
                words.Text(name, "strong");
                if (note != "") words.Text(note, "unit-games");
                var men = LineupPage.Unit(Data.Lines, kind, unit);
                if (men == null)
                {
                    row.Text("Your coach picks these on game day.", "spot-text");
                    continue;
                }
                for (var k = 0; k < men.Count; k++)
                {
                    var spot = new Spot(kind, unit, k);
                    var cell = Cell(row, spot, "short");
                    if (Data.Man(men[k]) is not { } m)
                    {
                        cell.Text("Nobody", "soft");
                        continue;
                    }
                    var top = cell.Box("spot-line");
                    top.Text(m.Player.LastName, "other-name");
                    if (kind == UnitKind.Shootout) top.Text(Words.N(Data.Skill(m, spot)), "other-fit " + Heat.Of(Data.Skill(m, spot)));
                    else if (Data.Fit(m, spot) is double fit) top.Text(Words.Gain(fit), "other-fit " + Heat.OfPoints(fit));
                    cell.Text($"{Label(spot)}, {m.Player.Pos}", "other-text");
                }
            }
            sheet.Text("Your backup starts about one game in eight, and the second night of two in a row.", "dim");
        }

        /// <summary>What a spot is called.</summary>
        private string Label(Spot s) => s.Kind switch
        {
            UnitKind.Line => new[] { "Left wing", "Center", "Right wing" }[s.At], UnitKind.Pair => new[] { "Left defense", "Right defense" }[s.At], UnitKind.Goalie => s.At == 0 ? "Starter" : "Backup",
            UnitKind.Shootout => "Shoots " + Data.Slots(s.Kind)![s.At].Label.ToLowerInvariant(),
            _ => Data.Slots(s.Kind)![s.At].Label.Replace("PK forward", "Forward").Replace("PK defense", "Defense").Replace("Flank (one-timer)", "Flank").Replace("Net front / bumper", "Net front"),
        };

        private static string Unit(Spot s) => s.Kind switch
        {
            UnitKind.Line => $"line {s.Unit + 1}", UnitKind.Pair => $"pair {s.Unit + 1}", UnitKind.Goalie => s.At == 0 ? "starter" : "backup", UnitKind.PowerPlay or UnitKind.FourOnFour => $"unit {s.Unit + 1}", UnitKind.PenaltyKill => $"kill {s.Unit + 1}",
            UnitKind.Overtime => $"overtime {s.Unit + 1}", UnitKind.PowerPlayFour => "the 4 on 3", UnitKind.KillingThree => "killing with 3", UnitKind.ExtraAttacker => "goalie pulled", _ => "the shootout",
        };

        // ------------------------------------------------------------------ who could play there

        private void Beside()
        {
            var (side, spot) = (_side!, Spot);
            side.Clear();
            var here = Data.Man(LineupPage.At(Data.Lines, spot));
            var special = !spot.Dresses;
            var what = Label(spot).ToLowerInvariant();
            side.Text(spot.Kind == UnitKind.Goalie ? spot.At == 0 ? "Who starts in goal?" : "Who's the backup?" : spot.Kind == UnitKind.Shootout ? $"Who {what}?" : $"Who plays {what} {(spot.Kind is UnitKind.KillingThree or UnitKind.ExtraAttacker ? "with the " + (spot.Kind == UnitKind.KillingThree ? "three killing" : "goalie pulled") : $"{(spot.Kind == UnitKind.Overtime ? "in" : "on")} {(spot.Kind == UnitKind.PenaltyKill ? "penalty " : "")}{Unit(spot)}")}?", "side-title");
            side.Text(here == null ? "Nobody is there now." : special && Better(here, spot) is { } job ? $"{here.Player.Name} does. The {job} suits him better." : $"{here.Player.Name} {(special ? "does" : "is there now")}. The best come first.", "who-text");

            var men = Data.For(Data.Lines, spot);
            if (spot.Kind is UnitKind.Line or UnitKind.Pair)
            {
                // Forwards for the lines and defensemen for the pairs, unless there aren't enough of them.
                bool Suits(LineupMan m) => m == here || (spot.Kind == UnitKind.Pair ? m.Player.Positions.Split('/').Contains("D") : m.Player.Positions.Split('/').Any(x => x != "D"));
                if (men.Count(m => m.Ready && Suits(m)) >= (spot.Kind == UnitKind.Pair ? 6 : 12)) men = men.Where(Suits).ToList();
            }
            string Now(LineupMan m) => m.Player.Injury != null ? m.Player.DayToDay ? "Day to day" : $"{Words.Some(m.Player.DaysOut, "day")}" : LineupPage.Where(Data.Lines, m.Player.Id, spot.Kind) is { } at ? Words.First(Unit(at)) : special ? "" : "Sitting out";
            var columns = new List<Column<LineupMan>> { Named(special ? 120 : 188) };
            if (!special) columns.Add(new Column<LineupMan> { Title = "Pos", Help = "Every position he plays, his best first", Width = 88, Left = true, Text = m => m.Player.Positions });
            else columns.Add(new Column<LineupMan> { Title = "Pos", Width = 44, Left = true, Text = m => m.Player.Pos });
            if (!special) columns.Add(Cells.Age<LineupMan>(m => m.Player));
            else columns.Add(Cells.Overall<LineupMan>(m => m.Player));
            columns.Add(new Column<LineupMan>
            {
                Title = special ? "Skill" : spot.Kind == UnitKind.Goalie ? "OVR" : "As " + new[] { "LW", "C", "RW", "D" }[spot.Kind == UnitKind.Pair ? 3 : spot.At], Help = special ? "How good he is at what the spot asks for" : "His overall playing there",
                Width = 62, Tags = true, By = m => Data.Skill(m, spot), Draw = (cell, m) => cell.Tag(Data.Skill(m, spot)),
            });
            if (!special) columns.Add(Cells.Potential<LineupMan>(m => m.Player));
            if (spot.Kind <= UnitKind.Pair) columns.Add(Points("Chem", "The line's chemistry with him there", m => Data.Together(LineupPage.Put(Data.Lines, spot, m.Player.Id), spot.Kind, spot.Unit)?.Total ?? 0));
            else if (spot.Kind == UnitKind.Goalie) columns.Add(Cells.Number<LineupMan>("SV%", "Save percentage", m => m.Player.GoalieStats?.SavePct ?? 0, m => Words.Pct(m.Player.GoalieStats?.SavePct), 62));
            else if (spot.Kind != UnitKind.Shootout) columns.Add(Points("Fit", "What the spot does for him, in rating points", m => Data.Fit(m, spot) ?? 0));
            columns.Add(new Column<LineupMan> { Title = "Now on", Width = special ? 112 : 92, Left = true, Text = Now, Class = m => m.Player.Injury != null ? "warn small" : "small" });
            var table = _who = new DataTable<LineupMan>(special ? "who plays special" : "who plays", columns, men, m => m.Player.Id, (m, _) => Put(m), m => m == here);
            table.Stepped = m =>
            {
                if (!Device.Pad) return;
                _choosing = true;
                Maybe(m.Player.Id);
            };
            // (With a mouse, whoever it's over.)
            table.RegisterCallback<PointerOverEvent>(e =>
            {
                if (Device.Pad) return;
                var row = e.target as VisualElement;
                while (row != null && !row.ClassListContains("opens")) row = row.parent;
                if (row != null) Maybe(row.name);
            });
            side.Add(table, "who-plays");
            _about = side.Box("who-about");
            About();
            if (_before.Count > 0)
            {
                side.Box("apart");
                side.Box("side-foot").Press("Undo the last change", Undo, "solid").name = "undo";
            }
        }

        private static Column<LineupMan> Named(int width) => new Column<LineupMan>
        {
            Title = "Name", Width = width, Left = true, ByName = m => $"{m.Player.LastName} {m.Player.FirstName}", Text = m => width < 150 ? m.Player.LastName : m.Player.Name, Class = _ => "strong",
        };

        private static Column<LineupMan> Points(string title, string help, Func<LineupMan, double> of) => new Column<LineupMan>
        {
            Title = title, Help = help, Width = 62, By = of, Text = m => Words.Gain(of(m)), Class = m => "strong " + Heat.OfPoints(of(m)),
        };

        /// <summary>Another spot of the unit's that would suit him clearly better.</summary>
        private string? Better(LineupMan m, Spot spot)
        {
            if (m.Player.Goalie || Data.Fit(m, spot) is not double now) return null;
            var best = Enumerable.Range(0, Data.Slots(spot.Kind)!.Count).Select(k => new Spot(spot.Kind, spot.Unit, k)).OrderByDescending(s => Data.Fit(m, s)).First();
            return Data.Fit(m, best) > now + 0.5 && Label(best) != Label(spot) ? Label(best).ToLowerInvariant() : null;
        }

        private void Maybe(string id)
        {
            var here = LineupPage.At(Data.Lines, Spot);
            var maybe = id == here ? null : id;
            if (maybe == _maybe) return;
            _maybe = maybe;
            About();
        }

        private void About()
        {
            var (box, spot) = (_about!, Spot);
            box.Clear();
            var now = Data.Lines;
            var next = _maybe == null ? null : LineupPage.Put(now, spot, _maybe);
            if (spot.Kind <= UnitKind.Pair)
            {
                if (next != null)
                {
                    var from = LineupPage.Where(now, _maybe!, spot.Kind);
                    var head = box.Box("swap-row swap-head");
                    head.Text(from == null ? "If he comes in" : "If you swap them", "swap-what");
                    head.Text("Overall", "swap-overall");
                    head.Text("Chemistry", "swap-chem");
                    Changed(spot);
                    if (from is { } f && f.Kind <= UnitKind.Pair && (f.Kind, f.Unit) != (spot.Kind, spot.Unit)) Changed(f);
                    void Changed(Spot s)
                    {
                        var row = box.Box("swap-row");
                        row.Text(Words.First(Unit(s)), "swap-what strong");
                        var overall = row.Box("swap-overall");
                        overall.Tag(Data.Overall(now, s.Kind, s.Unit));
                        overall.Add(new Turned(), "turned");
                        overall.Tag(Data.Overall(next!, s.Kind, s.Unit));
                        var chem = row.Box("swap-chem");
                        foreach (var (lines, last) in new[] { (now, false), (next!, true) })
                        {
                            var c = Data.Together(lines, s.Kind, s.Unit)?.Total ?? 0;
                            chem.Text(Words.Gain(c), "strong " + Heat.OfPoints(c));
                            if (!last) chem.Add(new Turned(), "turned");
                        }
                    }
                }
                var of = next ?? now;
                if (Data.Together(of, spot.Kind, spot.Unit) is { } t)
                {
                    var games = Data.GamesTogether(of, spot.Kind, spot.Unit);
                    box.Said(Words.First(Unit(spot)) + (next == null ? "'s chemistry" : " with him"), Words.Gain(t.Total), Heat.OfPoints(t.Total));
                    box.Said("How their styles go together", Words.Gain(t.Style), Heat.OfPoints(t.Style));
                    box.Said(games == 0 ? "They haven't played together" : $"{Words.Some(games, "game")} together so far", Words.Gain(t.Familiarity), Heat.OfPoints(t.Familiarity));
                }
                box.Text("Chemistry is in rating points, for everyone on the line. The bar fills as they play together, over about 15 games.", "who-text soft");
                return;
            }
            if (spot.Kind == UnitKind.Goalie)
            {
                box.Text("Your backup starts about one game in eight, and the second night of two in a row.", "who-text soft");
                return;
            }
            box.Text(Words.RoleHelp[(int)Data.Slots(spot.Kind)![spot.At].Role] + ".", "who-text");
            if (spot.Kind == UnitKind.Shootout) return;
            if (next != null)
            {
                var head = box.Box("swap-row swap-head");
                head.Text(LineupPage.Where(now, _maybe!, spot.Kind) == null ? "If he comes in" : "If they swap", "swap-what");
                head.Text("Whole unit", "swap-chem");
                foreach (var u in new[] { spot.Unit, LineupPage.Where(now, _maybe!, spot.Kind)?.Unit ?? spot.Unit }.Distinct())
                {
                    var row = box.Box("swap-row");
                    row.Text(Words.First(Unit(new Spot(spot.Kind, u, 0))), "swap-what strong");
                    var chem = row.Box("swap-chem");
                    var (a, b) = (Data.Suits(now, spot.Kind, u), Data.Suits(next, spot.Kind, u));
                    chem.Text(Words.Gain(a), "strong " + Heat.OfPoints(a));
                    chem.Add(new Turned(), "turned");
                    chem.Text(Words.Gain(b), "strong " + Heat.OfPoints(b));
                }
            }
            box.Text("Skill is how good he is at it. Fit is what the spot does for him, in rating points: above zero, it suits him better than his other jobs.", "who-text soft");
        }

        /// <summary>An arrow from what it was to what it would be.</summary>
        private sealed class Turned : VisualElement
        {
            public Turned() => generateVisualContent += c =>
            {
                var (r, p) = (contentRect, c.painter2D);
                (p.strokeColor, p.lineWidth) = (resolvedStyle.color, 2);
                p.BeginPath();
                p.MoveTo(new Vector2(r.xMin, r.center.y));
                p.LineTo(new Vector2(r.xMax, r.center.y));
                p.MoveTo(new Vector2(r.xMax - 5, r.center.y - 5));
                p.LineTo(new Vector2(r.xMax, r.center.y));
                p.LineTo(new Vector2(r.xMax - 5, r.center.y + 5));
                p.Stroke();
            };
        }

        // ------------------------------------------------------------------ doing it

        private void Put(LineupMan m)
        {
            if (LineupPage.At(Data.Lines, Spot) == m.Player.Id) return;
            Play(LineupPage.Put(Data.Lines, Spot, m.Player.Id));
        }

        private void Play(Lines next)
        {
            var (was, coach) = (Data.Lines, Data.Coach);
            (At, _maybe, _choosing) = (Id(Spot), null, false);
            Frame.Root.Q<Button>(Id(Spot))?.Focus();
            Frame.Do(Frame.League.SetLines(next), () =>
            {
                _before.Add(was);
                if (coach) Frame.Say("You set the lines from now on. Your coach only fills in for the injured.");
            });
        }

        private void Undo()
        {
            var to = _before[^1];
            At = Id(Spot);
            Frame.Do(Frame.League.SetLines(to), () => _before.RemoveAt(_before.Count - 1));
        }

        public override void Opt()
        {
            if (_view == 0) Orders();
            else if (_view == 1)
            {
                var all = Data.Systems[2].Choices;
                Frame.Do(Frame.League.SetSystem("pp", all[(all.FindIndex(c => c.On) + 1) % all.Count].Id));
            }
            else if (_view == 2)
            {
                var was = Data.Lines;
                Frame.Do(Frame.League.FillInUnits(), () => _before.Add(was));
            }
            else Frame.Do(Frame.League.CoachPicksSystems());
        }

        private static readonly (string? Id, string Name)[] ForLines = { (null, "Any"), ("L1", "1"), ("L2", "2"), ("L3", "3"), ("L4", "4"), ("top6", "Top six"), ("top9", "Top nine"), ("bottom6", "Bottom six"), ("scratch", "Sit out") },
            ForPairs = { (null, "Any"), ("P1", "1"), ("P2", "2"), ("P3", "3"), ("top4", "Top four"), ("scratch", "Sit out") }, ForGoal = { (null, "Any"), ("G1", "Starter"), ("G2", "Backup"), ("scratch", "Sit out") };
        private static readonly string?[] At3 = { null, "C", "LW", "RW" };

        private static string Told(LineupMan m)
        {
            var where = m.Placed switch { null => "", "scratch" => "Sit him out", "G1" => "He starts", "G2" => "He's the backup", "top6" => "Top six", "top9" => "Top nine", "bottom6" => "Bottom six", "top4" => "Top four", { } s => (s[0] == 'L' ? "Line " : "Pair ") + s[1] };
            return m.PlacedAt == null ? where : where == "" ? $"At {Words.Position(m.PlacedAt)}" : $"{where}, at {Words.Position(m.PlacedAt)}";
        }

        /// <summary>Who sets the lines, and what the coach has to know about the man in the spot.</summary>
        private void Orders()
        {
            var panel = Frame.OpenAsk("Your coach and the lines");
            panel.AddToClassList("wide");
            panel.Pick("Set by", new[] { "Your coach", "You" }, Data.Coach ? 0 : 1, i => Frame.Do(i == 0 ? Frame.League.CoachSetsLines() : Frame.League.SetLines(Data.Lines)));
            if (Data.Man(LineupPage.At(Data.Lines, Spot)) is { } m)
            {
                var p = m.Player;
                panel.Text($"Where he should play {p.Name}", "section spaced");
                var places = p.Goalie ? ForGoal : p.Pos == "D" ? ForPairs : ForLines;
                var (placed, at) = (m.Placed, m.PlacedAt);
                void Tell()
                {
                    var told = Frame.League.Place(p.Id, placed, at);
                    Frame.Do(told, () => Frame.Say(told.Result + (Data.Coach ? "" : " He goes by it when he sets the lines.")));
                }
                panel.Pick(p.Goalie ? "In goal" : p.Pos == "D" ? "Pair" : "Line", places.Select(x => x.Name).ToList(), Math.Max(0, Array.FindIndex(places, x => x.Id == m.Placed)), i =>
                {
                    placed = places[i].Id;
                    Tell();
                });
                if (!p.Goalie && p.Pos != "D")
                    panel.Pick("Position", new[] { "Any", "Center", "Left wing", "Right wing" }, Math.Max(0, Array.IndexOf(At3, m.PlacedAt)), i =>
                    {
                        at = At3[i];
                        Tell();
                    });
            }
            panel.Text("He sets the lines before every game, and plays people where you've told him to. Change anything by hand and they're yours to set.", "ask-words spaced");
            var foot = panel.Box("ask-foot");
            foot.Press("Best lines now", () =>
            {
                var was = Data.Lines;
                Frame.Shut();
                Frame.Do(Frame.League.FillInLines(), () => _before.Add(was));
            }, "solid").name = "best";
            foot.Press("Done", () => Frame.Shut(), "solid first").name = "done";
            Frame.LandOn("done");
        }

        // ------------------------------------------------------------------ how they play

        private void Systems(VisualElement sheet)
        {
            var head = sheet.Box("way way-head");
            head.Text("", "way-name");
            head.Text("", "way-note");
            head.Text("Fit", "way-fit");
            head.Text("Worth", "way-worth");
            head.Text("", "way-pick");
            foreach (var g in Data.Systems)
            {
                sheet.Text(g.Name, "way-group");
                foreach (var c in g.Choices)
                {
                    var row = Way(sheet, g, c);
                    row.tooltip = c.Note;
                    row.Text(c.Note.Split(':', '.')[0] + ".", "way-note");
                    row.Box("way-fit").Tag(c.Fit);
                    row.Text(Words.Gain(c.Worth), "way-worth strong " + Heat.OfPoints(c.Worth));
                    row.Text(c.Best ? "Coach's pick" : "", "way-pick");
                }
            }
            sheet.Text("Fit is how good your healthy skaters are at what it asks for. Worth is what that does for everyone on the ice, in rating points.", "dim");
        }

        /// <summary>A way to play, to press: ticked if it's how they do.</summary>
        private Button Way(VisualElement into, SystemGroup g, SystemChoice c)
        {
            var row = into.Press("", () =>
            {
                if (!c.On) Frame.Do(Frame.League.SetSystem(g.Id, c.Id));
            }, "way opens" + (c.On ? " on" : ""));
            row.name = $"way {g.Id} {c.Id}";
            var name = row.Box("way-name");
            if (c.On) name.Add(new Heat.Tick(), "way-tick");
            name.Text(c.Name, "strong");
            return row;
        }

        private void IceTime(VisualElement side)
        {
            side.Text("Ice time", "side-title");
            foreach (var g in Data.IceTime)
            {
                var head = side.Box("way way-head");
                head.Text(g.Name, "soft");
                head.Text(g.Id == "forwards" ? "Minutes, line 1 to 4" : "Minutes, pair 1 to 3", "way-minutes soft");
                foreach (var c in g.Choices)
                {
                    var row = Way(side, g, c);
                    row.tooltip = c.Note;
                    row.Text(string.Join(" / ", c.Minutes.Select(Words.N)), "way-minutes strong");
                }
            }
            side.Text("Who sets the lines", "section spaced");
            var who = side.Press("", () => Frame.Do(Data.Coach ? Frame.League.SetLines(Data.Lines) : Frame.League.CoachSetsLines()), "way opens");
            who.name = "who sets";
            who.Text("Your coach, before each game", "way-name");
            who.Text(Data.Coach ? "On" : "Off", "way-minutes strong");
            side.Said("A better player is sitting out", Data.Better.Count == 0 ? "Nobody" : string.Join(", ", Data.Better.Take(2).Select(p => p.Name)) + (Data.Better.Count > 2 ? $" and {Data.Better.Count - 2} more" : ""), Data.Better.Count == 0 ? "" : "warn");
            side.Text("What you've told him", "section spaced");
            var told = Data.Men.Where(m => m.Placed != null || m.PlacedAt != null).ToList();
            foreach (var m in told.Take(6)) side.Said(m.Player.Name, Told(m));
            if (told.Count == 0) side.Text($"Nothing. {(Device.Pad ? "Press X" : "Use Tell the coach")} on any player under Even strength to give him a line, a pair or a position, or to sit him out.", "who-text");
            else side.Box("side-foot").Press("Forget all of it", () => Frame.Do(Frame.League.PlaceNobody()), "solid").name = "forget";
        }
    }
}
