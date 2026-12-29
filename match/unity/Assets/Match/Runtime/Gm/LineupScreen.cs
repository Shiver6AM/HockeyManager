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
    /// Your lines, special units, what the coach has been told and the systems, laid out as on the website. Press a player and then
    /// where he goes, or drag him there: it's done at once. A line of text over the lines says how a unit goes together, and what a
    /// swap would change before it's made.
    /// </summary>
    public sealed class LineupScreen : LeaguePage<LineupPage>
    {
        public static readonly string[] Views = { "Lines & special teams", "Other situations", "Player placement", "Systems" };
        private static int _view;

        /// <summary>A card on the page: a spot and who's in it, or somebody who isn't dressed.</summary>
        private sealed class Place
        {
            public Spot? At;
            public string? Id;
            public Button Card = null!;
            public string Name => Card.name;
        }

        private readonly List<Place> _places = new List<Place>();
        /// <summary>Who has been picked up, and the card that's pointed at or that a gamepad is on.</summary>
        private Place? _picked, _on;
        /// <summary>The card the mouse went down on, where, and whether he's being dragged from it.</summary>
        private Place? _held;
        private Vector2 _from;
        private bool _drags;
        /// <summary>Changed lines the league hasn't taken yet, or won't take as they are: two men hurt at once are replaced one after the other.</summary>
        private Lines? _draft;
        private Task? _saving;
        /// <summary>The lines as they were before each change made here.</summary>
        private readonly List<Lines> _before = new List<Lines>();
        private VisualElement? _about;
        private DataTable<LineupMan>? _table;

        private Lines Now => _draft ?? Data.Lines;
        private bool Refused => _draft != null && _saving is { IsFaulted: true };
        private bool OnLines => _view < 2;

        public override string Title => "Lineup";
        public override string Tab => "Lineup";
        public override bool Turns => true;
        public override void Turn(int by) => Show(Mathf.Clamp(_view + by, 0, Views.Length - 1));
        public override string Press => _view switch { 3 => "Play it this way", 2 => "Open", _ => _picked == null ? "Pick him up" : "Put him here" };
        public override string? Within => OnLines && _picked != null ? "Put him down" : null;
        public override bool Sorts => _view == 2;
        public override void Sort(int by) => _table?.SortNext(by);
        public override string? Option => _view == 3 ? "Coach's picks" : OnLines && Data?.Man(_on?.Id) != null ? "Stats and skills" : null;

        protected override Task<LineupPage> Read(ILeague league) => league.Lineup();

        internal override void Take(Task asked)
        {
            var was = Data?.Lines;
            base.Take(asked);
            // (The lines have been changed some other way since: what was refused no longer matters.)
            if (Refused && was != null && !LineupPage.Same(was, Data!.Lines)) _draft = null;
        }

        public void Show(int view)
        {
            if (view == _view) return;
            (_view, At, Scroll, _picked, _on) = (view, null, Vector2.zero, null, null);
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
                else if (OnLines)
                {
                    if (Data.Numbers.PpPct is double pp) yield return (Percent(pp), $"power play, {Words.Place(Data.Numbers.PpRank)}", false);
                    if (Data.Numbers.PkPct is double pk) yield return (Percent(pk), $"penalty kill, {Words.Place(Data.Numbers.PkRank)}", false);
                }
            }
        }

        private static string Percent(double x) => (x * 100).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + "%";

        internal override void Draw(VisualElement into)
        {
            var sheet = into.Box("two-sheets").Box("roster lineup");
            var bar = sheet.Views(Views, _view, Show);
            _places.Clear();
            if (_view == 2) Placements(sheet);
            else if (_view == 3)
            {
                bar.Option(Option!, Opt);
                Ways(sheet);
            }
            else if (Now.Forwards.Count < 4 || Now.Defense.Count < 3 || Now.Goalies.Count < 2) sheet.Text("No lines yet: they're set once the roster is built.", "dim");
            else
            {
                Over(sheet);
                Scratches(sheet);
                if (_view == 0) Main(sheet);
                else Others(sheet);
                // (The page has been drawn again: the same cards, if the same men are on them.)
                Place? Again(Place? x) => x == null ? null : _places.Find(p => p.Name == x.Name && p.Id == x.Id);
                (_picked, _on, _held) = (Again(_picked), Again(_on), null);
                Mark();
            }
        }

        // ------------------------------------------------------------------ over the lines

        private void Over(VisualElement sheet)
        {
            var row = sheet.Box("lines-bar");
            row.Press($"Assistant coach manages my lines: {(Data.Coach ? "on" : "off")}", () =>
            {
                var was = Data.Lines;
                if (Data.Coach) Frame.Do(Frame.League.SetLines(was));
                else Frame.Do(Frame.League.CoachSetsLines(), () => Changed(was));
            }, "solid").name = "coach";
            row.Press(_view == 0 ? "Auto-fill best lineup" : "Auto-fill these units", () =>
            {
                var was = Data.Lines;
                Frame.Do(_view == 0 ? Frame.League.FillInLines() : Frame.League.FillInUnits(), () => Changed(was));
            }, "solid").name = "best";
            var undo = row.Press("Undo", Undo, "solid");
            undo.name = "undo";
            undo.SetEnabled(_draft != null || _before.Count > 0);
            row.Text(Data.Coach ? "Rebuilt before every game: injured players out, returning players back in. Moving anybody turns this off."
                : "You're setting the lines. Injured players are still swapped out, but returning ones stay scratched until you put them back in.", "lines-note");
            void Changed(Lines was)
            {
                _draft = null;
                _before.Add(was);
            }
            if (Refused) sheet.Text($"Not used yet: {_saving!.Exception!.GetBaseException().Message}. Make the other change it needs, or undo this one.", "lines-warn");
            if (Data.SittingOut.Count > 0)
                sheet.Text("Better players are sitting out: " + string.Join("; ", Data.SittingOut.Select(x => $"{x.Out.Player.Name} ({Words.N(x.Out.Player.Overall)}) is scratched while {x.In.Player.Name} ({Words.N(x.In.Player.Overall)}) dresses")) + ".", "lines-warn");
            var hurt = Data.Men.Where(m => m.Player.Injury != null && LineupPage.Where(Now, m.Player.Id, UnitKind.Line) != null).Select(m => m.Player.Name).ToList();
            if (hurt.Count > 0) sheet.Text($"Injured and in the lineup: {string.Join(", ", hurt)}. They'll be swapped for your best healthy scratch at game time.", "lines-warn");
            _about = sheet.Box("lines-about");
        }

        /// <summary>One line about the card that's pointed at: how his line goes together, or what putting whoever is picked up there would change.</summary>
        private void About()
        {
            var box = _about!;
            box.Clear();
            void Points(string what, double by)
            {
                box.Text(what, "about-what");
                box.Text(Words.Gain(by), "strong " + Heat.OfPoints(by));
            }
            if (_picked != null && _on != null && Going(_picked, _on) is { } go)
            {
                var (now, next) = (Now, LineupPage.Move(Now, go.From, go.To, go.Id));
                var other = Data.Man(LineupPage.At(now, go.To));
                box.Text(go.From == null ? $"{Data.Man(go.Id)!.Player.Name} in for {other?.Player.Name ?? "nobody"}" : $"{Data.Man(go.Id)!.Player.Name} for {other?.Player.Name ?? "nobody"}", "strong");
                var units = new List<Spot> { go.To };
                if (go.From is { } f && f.Dresses == go.To.Dresses && (f.Kind, f.Unit) != (go.To.Kind, go.To.Unit)) units.Add(f);
                foreach (var u in units.Where(u => u.Kind != UnitKind.Goalie && u.Kind != UnitKind.Shootout))
                {
                    if (u.Kind <= UnitKind.Pair)
                    {
                        box.Text($"{Words.First(Unit(u))}: overall", "about-what");
                        box.Tag(Data.Overall(now, u.Kind, u.Unit));
                        box.Add(new Turned(), "turned");
                        box.Tag(Data.Overall(next, u.Kind, u.Unit));
                    }
                    var (a, b) = u.Kind <= UnitKind.Pair ? (Data.Together(now, u.Kind, u.Unit)?.Total ?? 0, Data.Together(next, u.Kind, u.Unit)?.Total ?? 0) : (Data.Suits(now, u.Kind, u.Unit), Data.Suits(next, u.Kind, u.Unit));
                    Points(u.Kind <= UnitKind.Pair ? "chemistry" : $"{Words.First(Unit(u))}, the whole unit", a);
                    box.Add(new Turned(), "turned");
                    box.Text(Words.Gain(b), "strong " + Heat.OfPoints(b));
                }
                return;
            }
            if (Data.Man(_on?.Id) is not { } m)
            {
                box.Text(Device.Pad ? "Pick a player up, then put him where he goes." : "Press a player, then where he goes, or drag him there. It's done at once. The i on a card has his stats and situational skills.", "soft");
                return;
            }
            var p = m.Player;
            box.Text(p.Name, "strong");
            if (_on!.At is not { } spot || spot.Kind == UnitKind.Goalie) box.Text($"{p.Positions}, {Words.N(p.Age)}, {p.Archetype.ToLowerInvariant()}. {(p.Projection == "" ? "" : Words.First(p.Projection) + ".")}", "about-what");
            else if (spot.Kind <= UnitKind.Pair)
            {
                if (Off(m, spot) is { } off) box.Text(off, "about-what warn");
                if (Data.Together(Now, spot.Kind, spot.Unit) is not { } t) return;
                Points($"{Words.First(Unit(spot))}'s chemistry", t.Total);
                Points("how their styles go together", t.Style);
                Points("knowing each other", t.Familiarity);
                foreach (var id in LineupPage.Unit(Now, spot.Kind, spot.Unit)!)
                    if (id != p.Id && Data.Man(id) is { } mate) box.Text($"{Words.Some(Data.GamesTogether(p.Id, id), "game")} with {mate.Player.Name.Substring(mate.Player.Name.IndexOf(' ') + 1)}", "about-what");
                box.Text("(it takes about 15)", "about-what soft");
            }
            else
            {
                box.Text($"{Label(spot)}: skill", "about-what");
                box.Tag(Data.Skill(m, spot));
                if (Data.Fit(m, spot) is double fit) Points("rating points for him there", fit);
                box.Text(Words.RoleHelp[(int)Data.Slots(spot.Kind)![spot.At].Role] + "." + (Better(m, spot) is { } job ? $" The {job} suits him better." : ""), "about-what soft");
            }
        }

        /// <summary>What's wrong with him there, if he isn't at home in it.</summary>
        private static string? Off(LineupMan m, Spot spot)
        {
            var plays = m.Player.Positions.Split('/');
            if (spot.Kind == UnitKind.Pair) return plays.Contains("D") ? null : "a forward playing defense, which costs him a lot";
            if (spot.Kind != UnitKind.Line) return null;
            var want = LineupPage.Wings[spot.At];
            return plays.Contains(want) ? null : m.Player.Pos == "D" ? "a defenseman playing forward, which costs him a lot" : $"out of position at {Words.Position(want)}, which costs him a little";
        }

        // ------------------------------------------------------------------ the cards

        private static string Id(Spot s) => $"spot {s.Kind} {s.Unit} {s.At}";

        /// <summary>A card, to press or drag.</summary>
        private Button Card(VisualElement into, Spot? at, string? id, string classes)
        {
            var x = new Place { At = at, Id = Data.Man(id) == null ? null : id };
            var card = x.Card = into.Press("", () => Pressed(x), "spot " + classes);
            card.name = at is { } s ? Id(s) : "bench " + id;
            _places.Add(x);
            card.RegisterCallback<FocusInEvent>(_ => On(x));
            card.RegisterCallback<PointerEnterEvent>(_ =>
            {
                if (!Device.Pad && !_drags) On(x);
            });
            // (Before the button sees them: it keeps them to itself.)
            card.RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.button == 0 && x.Id != null) (_held, _from, _drags) = (x, e.position, false);
            }, TrickleDown.TrickleDown);
            card.RegisterCallback<PointerMoveEvent>(e =>
            {
                if (_held != x || (e.pressedButtons & 1) == 0) return;
                if (!_drags && ((Vector2)e.position - _from).sqrMagnitude < 144) return;
                if (!_drags)
                {
                    (_drags, _picked) = (true, x);
                    Mark();
                }
                if (Under(e.position) is { } over && over != _on) On(over);
            }, TrickleDown.TrickleDown);
            card.RegisterCallback<PointerUpEvent>(e =>
            {
                if (_held != x) return;
                var (dragged, over) = (_drags, Under(e.position));
                (_held, _drags) = (null, false);
                if (!dragged || over == x) return;
                _picked = null;
                // (Once the button is done with the press.)
                if (over != null && Going(x, over) is { } go) Frame.Root.schedule.Execute(() => Go(go));
                else Mark();
            }, TrickleDown.TrickleDown);
            return card;
        }

        private Place? Under(Vector2 at)
        {
            var e = _about?.panel?.Pick(at);
            while (e != null && !e.ClassListContains("spot")) e = e.parent;
            return e == null ? null : _places.Find(p => p.Card == e);
        }

        private void On(Place x)
        {
            foreach (var p in _places) p.Card.EnableInClassList("drop-here", _picked != null && p == x && p != _picked);
            _on = x;
            About();
        }

        /// <summary>
        /// The move that takes one to the other's place, if it can be made. Either way round: a man and then his spot, or a spot
        /// and then who should have it.
        /// </summary>
        private (Spot? From, Spot To, string Id)? Going(Place one, Place two)
        {
            if (one.Id != null && two.At is { } to && Data.Can(one.At, one.Id, to)) return (one.At, to, one.Id);
            if (two.Id != null && one.At is { } back && Data.Can(two.At, two.Id, back)) return (two.At, back, two.Id);
            return null;
        }

        private void Pressed(Place x)
        {
            if (_picked == x) _picked = null;
            else if (_picked != null && Going(_picked, x) is { } go)
            {
                Go(go);
                return;
            }
            else _picked = x.Id == null ? null : x;
            Mark();
        }

        private void Mark()
        {
            foreach (var p in _places)
            {
                p.Card.EnableInClassList("chosen", p == _picked);
                p.Card.EnableInClassList("can", _picked != null && p != _picked && Going(_picked, p) != null);
                p.Card.RemoveFromClassList("over");
            }
            About();
        }

        public override void Out()
        {
            _picked = null;
            Mark();
        }

        private void Go((Spot? From, Spot To, string Id) go)
        {
            var (next, was, coach) = (LineupPage.Move(Now, go.From, go.To, go.Id), Data.Lines, Data.Coach);
            (_picked, _draft) = (null, next);
            Frame.Root.Q<Button>(Id(go.To))?.Focus();
            _saving = Frame.League.SetLines(next);
            Frame.Do(_saving, () =>
            {
                Data.Lines = next;
                if (_draft == next) _draft = null;
                _before.Add(was);
                if (coach) Frame.Say("You set the lines from now on. Your coach only fills in for the injured.");
            });
            Frame.Redraw();
        }

        private void Undo()
        {
            if (_draft != null)
            {
                _draft = null;
                Frame.Redraw();
                return;
            }
            if (_before.Count == 0) return;
            var to = _before[^1];
            Frame.Do(Frame.League.SetLines(to), () => _before.Remove(to));
        }

        public override void Opt()
        {
            if (_view == 3) Frame.Do(Frame.League.CoachPicksSystems());
            else if (OnLines && Data.Man(_on?.Id) is { } m) Peek(m.Player);
        }

        /// <summary>His name on a card, and the way to his stats and skills with a mouse. (A gamepad has X.)</summary>
        private void Name(VisualElement card, LineupMan m, string? stats)
        {
            var top = card.Box("spot-line");
            var p = m.Player;
            top.Text(stats == null ? p.LastName : $"{p.FirstName.Substring(0, Math.Min(1, p.FirstName.Length))}. {p.LastName}", "spot-name");
            if (stats != null) top.Text(p.Injury != null ? Words.Out(p) : stats, "spot-text" + (p.Injury != null ? " warn" : ""));
            if (Device.Pad) return;
            var more = top.Box("spot-more");
            more.Acts(new[] { new RowAct("i", () => Peek(p)) { Help = "Stats and situational skills" } });
            more.Q<Button>().focusable = false;
        }

        /// <summary>What he is: rating, position, age and potential.</summary>
        private void What(VisualElement card, LineupMan m, double rating, bool off, bool age = true)
        {
            var (p, line) = (m.Player, card.Box("spot-line"));
            line.Tag(rating);
            line.Moved(p.Change);
            line.Text(age ? p.Positions : p.Pos, "spot-bit" + (off ? " warn" : ""));
            if (age) line.Text(Words.N(p.Age), "spot-bit");
            if (p.Grade != "") line.Pot(p.Grade);
            // What kind of player he is: beside the rest where there's room, or else under it.
            if (!card.ClassListContains("short")) line.Text(Words.Style(p), "spot-style");
            if (m.Placed != null || m.PlacedAt != null) line.Text("Placed", "spot-told");
            if (card.ClassListContains("short")) card.Box("spot-line").Text(Words.Style(p), "spot-style");
        }

        /// <summary>A man on a line, in goal or sitting out.</summary>
        private void Man(VisualElement row, Spot? at, string? id)
        {
            var card = Card(row, at, id, at == null ? "bench" : at.Value.Equals(default) ? "wide first" : "wide");
            if (Data.Man(id) is not { } m)
            {
                card.Text("Empty", "soft");
                return;
            }
            var p = m.Player;
            card.EnableInClassList("hurt", p.Injury != null);
            Name(card, m, p.Goalie ? p.GoalieStats is { } g ? $"{Words.N(g.W)} W" : "" : $"{Words.N(p.Skater?.G ?? 0)} G, {Words.N(p.Skater?.A ?? 0)} A");
            What(card, m, at is { } s ? Data.Skill(m, s) : p.Overall, at is { } spot && Off(m, spot) != null);
        }

        private void Scratches(VisualElement sheet)
        {
            var bench = Data.Men.Where(m => LineupPage.Where(Now, m.Player.Id, UnitKind.Line) == null).OrderBy(m => m.Player.Injury != null).ToList();
            var box = Section(sheet, $"Scratches ({bench.Count})", bench.Count == 0 ? "Everyone is dressed." : "Put one on a line to dress him. Injured players sit until they're back.");
            var row = box.Box("bench-row");
            foreach (var m in bench) Man(row, null, m.Player.Id);
        }

        /// <summary>A part of the page, with its name and a few words about it.</summary>
        private static VisualElement Section(VisualElement into, string title, string note, string classes = "")
        {
            var box = into.Box("lines-part " + classes);
            var head = box.Box("lines-head");
            head.Text(title, "lines-title");
            head.Text(note, "lines-note");
            return box;
        }

        private void Main(VisualElement sheet)
        {
            var two = sheet.Box("lines-two");
            var forwards = Section(two, "Forward lines", "A playmaker, a finisher and a net-front or forechecking presence mesh best.", "most");
            Head(forwards, "Left wing", "Center", "Right wing");
            for (var i = 0; i < 4; i++) Row(forwards, UnitKind.Line, i, $"L{i + 1}", 3);
            var rest = Section(two, "Defense & goalies", "The backup starts about 1 game in 8, and most second nights.");
            Head(rest, "Left defense", "Right defense");
            for (var i = 0; i < 3; i++) Row(rest, UnitKind.Pair, i, $"D{i + 1}", 2);
            Head(rest, "Starter", "Backup");
            Row(rest, UnitKind.Goalie, 0, "G", 2);

            two = sheet.Box("lines-two");
            var way = Data.Systems[2].Choices.Find(c => c.On)!;
            var pp = Section(two, $"Power play: {way.Name}", "PP1 takes the first 70 seconds or so.");
            pp.Q(className: "lines-head").Press("Next formation", () =>
            {
                var all = Data.Systems[2].Choices;
                Frame.Do(Frame.League.SetSystem("pp", all[(all.IndexOf(way) + 1) % all.Count].Id));
            }, "solid").name = "formation";
            for (var i = 0; i < 2; i++) Special(pp, UnitKind.PowerPlay, i, $"PP{i + 1}");
            var pk = Section(two, "Penalty kill", "Two forwards, then two defensemen. PK1 takes the first 60 seconds or so.");
            for (var i = 0; i < 2; i++) Special(pk, UnitKind.PenaltyKill, i, $"PK{i + 1}");
        }

        private static void Head(VisualElement part, params string[] names)
        {
            var head = part.Box("unit-head");
            head.Box("unit-name");
            foreach (var n in names) head.Text(n, "unit-spot");
            head.Text(names[0] == "Starter" ? "" : "Chemistry", "unit-chem");
        }

        /// <summary>A line or a pair, and how it goes together.</summary>
        private void Row(VisualElement part, UnitKind kind, int unit, string name, int men)
        {
            var row = part.Box("unit");
            row.Text(name, "unit-name");
            for (var k = 0; k < men; k++)
            {
                var spot = new Spot(kind, unit, k);
                Man(row, spot, LineupPage.At(Now, spot));
            }
            var chem = row.Box("unit-chem");
            if (kind == UnitKind.Goalie) return;
            var (games, together) = (Data.GamesTogether(Now, kind, unit), Data.Together(Now, kind, unit));
            chem.Text(together is { } t ? Words.Gain(t.Total) : "–", "unit-total " + Heat.OfPoints(together?.Total ?? 0));
            chem.Text(Words.Some(games, "game"), "unit-games");
        }

        private void Others(VisualElement sheet)
        {
            VisualElement Two() => sheet.Box("lines-two");
            var two = Two();
            var box = Section(two, "4-on-4", "Coincidental minors. The units take turns.");
            for (var i = 0; i < 2; i++) Special(box, UnitKind.FourOnFour, i, $"U{i + 1}");
            box = Section(two, "3-on-3 overtime", "In the regular season. The units take turns: speed and hands win here.");
            for (var i = 0; i < 3; i++) Special(box, UnitKind.Overtime, i, $"U{i + 1}");
            two = Two();
            Special(Section(two, "4-on-3 power play", "Four skaters against three: a 5-on-3 late, or a penalty in overtime."), UnitKind.PowerPlayFour, 0, "PP");
            Special(Section(two, "3-man penalty kill", "Two men down, 5-on-3 or 4-on-3."), UnitKind.KillingThree, 0, "PK");
            two = Two();
            Special(Section(two, "Extra attacker (goalie pulled)", "Six skaters when you pull the goalie late, the most important first."), UnitKind.ExtraAttacker, 0, "6v5");
            Special(Section(two, "Shootout order", "After five, everyone else by shootout skill."), UnitKind.Shootout, 0, "SO");
        }

        /// <summary>A special unit: what each spot is and what it does for the man in it, and what they all do for the unit.</summary>
        private void Special(VisualElement part, UnitKind kind, int unit, string name)
        {
            var row = part.Box("unit");
            var head = row.Box("unit-name");
            head.Text(name, "unit-short");
            var men = LineupPage.Unit(Now, kind, unit);
            if (men == null)
            {
                row.Text("Your coach picks these on game day.", "soft");
                return;
            }
            if (kind != UnitKind.Shootout)
            {
                var all = Data.Suits(Now, kind, unit);
                head.Text(Words.Gain(all), "unit-all " + Heat.OfPoints(all));
            }
            for (var k = 0; k < men.Count; k++)
            {
                var spot = new Spot(kind, unit, k);
                var card = Card(row, spot, men[k], "short");
                var top = card.Box("spot-line");
                top.Text(Label(spot), "spot-job");
                if (Data.Man(men[k]) is not { } m)
                {
                    card.Text("Empty", "soft");
                    continue;
                }
                if (kind == UnitKind.Shootout) top.Text(Words.N(Data.Skill(m, spot)), "spot-fit " + Heat.Of(Data.Skill(m, spot)));
                else if (Data.Fit(m, spot) is double fit) top.Text(Words.Gain(fit), "spot-fit " + Heat.OfPoints(fit));
                card.EnableInClassList("hurt", m.Player.Injury != null || LineupPage.Where(Now, men[k], UnitKind.Line) == null || men.IndexOf(men[k]) != k);
                Name(card, m, null);
                What(card, m, m.Player.Overall, false, men.Count < 5);
            }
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

        /// <summary>Another spot of the unit's that would suit him clearly better.</summary>
        private string? Better(LineupMan m, Spot spot)
        {
            if (m.Player.Goalie || Data.Fit(m, spot) is not double now) return null;
            var best = Enumerable.Range(0, Data.Slots(spot.Kind)!.Count).Select(k => new Spot(spot.Kind, spot.Unit, k)).OrderByDescending(s => Data.Fit(m, s)).First();
            return Data.Fit(m, best) > now + 0.5 && Label(best) != Label(spot) ? Label(best).ToLowerInvariant() : null;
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

        /// <summary>His stats and what he's good at, over the lines. The twin of PlayerPeek.tsx.</summary>
        private void Peek(PlayerInfo p)
        {
            var panel = Frame.OpenAsk($"{p.Name}, {p.Pos}, {p.Archetype.ToLowerInvariant()}");
            panel.AddToClassList("wide");
            var line = panel.Box("who-now");
            line.Overall(p);
            line.Text($"Age {Words.N(p.Age)}, {Words.Height(p.Height)}, {Words.N(p.Weight)} lb.", "who-text beside");
            if (p.Grade != "")
            {
                line.Pot(p.Grade, "beside");
                line.Text(p.Projection + ".", "who-text beside");
            }
            line.Text($"Coachability: {p.Coachability.ToLowerInvariant()}.", "who-text beside");
            if (p.Salary is double pay) line.Text($"{Words.Money(pay)}, {Words.Some(p.YearsLeft, "year")}.", "who-text beside");
            if (p.Injury != null) panel.Text($"{p.Injury}. {Words.Out(p)}.", "who-hurt");
            var two = panel.Box("man-two spaced");
            var (left, right) = (two.Box("man-column"), two.Box("man-column last"));
            left.Text("Ratings", "section");
            var names = p.Goalie ? Words.GoalieLong : Words.SkaterLong;
            for (var i = 0; i < p.Ratings.Length; i++) left.Skill(names[i], p.Ratings[i]);
            if (!p.Goalie)
            {
                right.Text("Situational skills", "section");
                var best = p.Roles.Select((v, i) => (v, i)).OrderByDescending(x => x.v).Take(3).Select(x => x.i).ToList();
                for (var i = 0; i < p.Roles.Length; i++)
                {
                    right.Skill(Words.Roles[i], p.Roles[i]);
                    if (best.Contains(i)) right[right.childCount - 1].Q<Label>(className: "skill-name").AddToClassList("strong");
                }
                right.Text("His three best are in bold. Put him in those spots on special units.", "who-text soft small");
            }
            var stats = panel.Box("peek-stats");
            void Stat(string what, string how)
            {
                var s = stats.Box("peek-stat");
                s.Text(how, "peek-how");
                s.Text(what, "soft small");
            }
            if (p.GoalieStats is { Gp: > 0 } g)
            {
                foreach (var (what, v) in new[] { ("GP", g.Gp), ("W", g.W), ("L", g.L), ("OTL", g.Otl) }) Stat(what, Words.N(v));
                Stat("SV%", Words.Pct(g.SavePct));
                Stat("GAA", Words.Average(g.Average));
                Stat("SO", Words.N(g.So));
                Stat("SA", Words.N(g.Sa));
            }
            else if (p.Skater is { Gp: > 0 } s)
            {
                foreach (var (what, v) in new[] { ("GP", s.Gp), ("G", s.G), ("A", s.A), ("P", s.P) }) Stat(what, Words.N(v));
                Stat("+/−", Words.Signed(s.Pm));
                foreach (var (what, v) in new[] { ("PPP", s.Ppg + s.Ppa), ("SOG", s.Sog) }) Stat(what, Words.N(v));
                Stat("TOI/GP", Words.Time(s.PerGame));
                foreach (var (what, v) in new[] { ("Hits", s.Hits), ("Blocks", s.Blk), ("PIM", s.Pim) }) Stat(what, Words.N(v));
                Stat("FO%", s.Fow + s.Fol > 0 ? Words.N(s.Fow / (s.Fow + s.Fol) * 100) : "–");
            }
            else stats.Text("No games yet.", "soft");
            var foot = panel.Box("ask-foot");
            foot.Press("Full player page", () =>
            {
                Frame.Shut();
                Frame.OpenPlayer(p.Id);
            }, "solid").name = "page";
            foot.Press("Close", () => Frame.Shut(), "solid first").name = "close";
            Frame.LandOn("close");
        }

        // ------------------------------------------------------------------ what the coach has been told

        private static readonly (string Id, string Name, string Whole)[] ForLines =
            {
                ("L1", "Line 1", "On the first line"), ("L2", "Line 2", "On the second line"), ("L3", "Line 3", "On the third line"), ("L4", "Line 4", "On the fourth line"), ("top6", "Top six", "On the top two lines"),
                ("top9", "Top nine", "On the top three lines"), ("bottom6", "Bottom six", "On the third or fourth line"),
            },
            ForPairs = { ("P1", "Pair 1", "On the top pair"), ("P2", "Pair 2", "On the second pair"), ("P3", "Pair 3", "On the third pair"), ("top4", "Top four", "On the top two pairs") },
            ForGoal = { ("G1", "Starter", "He starts"), ("G2", "Backup", "He's the backup") }, Sitting = { ("scratch", "Scratch", "A healthy scratch") };

        private static string Told(LineupMan m)
        {
            var where = ForLines.Concat(ForPairs).Concat(ForGoal).Concat(Sitting).FirstOrDefault(x => x.Id == m.Placed).Name;
            return where == null ? $"at {m.PlacedAt}" : m.PlacedAt == null ? where : $"{where}, at {m.PlacedAt}";
        }

        private void Tell(LineupMan m, string? where, string? position)
        {
            var told = Frame.League.Place(m.Player.Id, where, position);
            Frame.Do(told, () => Frame.Say(told.Result + (Data.Coach ? "" : " He goes by it when he sets the lines.")));
        }

        private void Placements(VisualElement sheet)
        {
            sheet.Text((Data.Coach ? "Tell your assistant coach where you want someone and he builds the rest of the lines around it, game after game, injuries included."
                : "These are used when the assistant coach manages your lines, which is turned on under Lines & special teams.")
                + " He uses a player's other positions too. Playing someone where he doesn't play costs him a little. Press a place again to clear it.", "dim wrap");
            var placed = Data.Men.Concat(Data.Away).Where(m => m.Placed != null || m.PlacedAt != null).ToList();
            if (placed.Count > 0)
            {
                var row = sheet.Box("lines-bar");
                row.Text($"{Words.Some(placed.Count, "placement")} set.", "strong");
                row.Press("Clear all placements", () => Frame.Do(Frame.League.PlaceNobody()), "solid").name = "forget";
                foreach (var m in placed.Where(m => m.Player.Farm || m.Player.Injury != null))
                    row.Press($"{m.Player.Name} ({(m.Player.Farm ? "farm" : "injured")}): {Told(m)}  ×", () => Tell(m, null, null), "solid away").name = $"clear {m.Player.Id}";
            }
            var spots = new Dictionary<string, string>();
            foreach (var m in Data.Men)
                if (LineupPage.Where(Data.Lines, m.Player.Id, UnitKind.Line) is { } at)
                    spots[m.Player.Id] = at.Kind switch { UnitKind.Line => $"L{at.Unit + 1} {LineupPage.Wings[at.At]}", UnitKind.Pair => $"Pair {at.Unit + 1}", _ => at.At == 0 ? "Starter" : "Backup" };
            string Where(LineupMan m) => spots.TryGetValue(m.Player.Id, out var s) ? s : "Scratched";
            var tables = new List<DataTable<LineupMan>>();
            foreach (var (name, of) in new (string, Func<string, bool>)[] { ("Forwards", pos => pos != "D" && pos != "G"), ("Defense", pos => pos == "D"), ("Goalies", pos => pos == "G") })
            {
                var men = Data.Men.Where(m => m.Player.Injury == null && !m.Player.Farm && of(m.Player.Pos)).ToList();
                var table = new DataTable<LineupMan>("placements", new List<Column<LineupMan>>
                {
                    Cells.Name<LineupMan>(m => m.Player, 210, name), Cells.Pos<LineupMan>(m => m.Player), Cells.Overall<LineupMan>(m => m.Player),
                    Cells.Written<LineupMan>("Now", "Where he is on the lines", Where, 110, style: "small"), Own.Acts<LineupMan>(1040, m => m.Player.Id, Choices),
                }, men, m => m.Player.Id, (m, all) => Frame.OpenPlayer(m.Player.Id, all.Select(x => x.Player.Id).ToList()), style: m => m.Placed != null || m.PlacedAt != null ? "placed" : "");
                tables.Add(table);
                sheet.Add(table, tables.Count > 1 ? "after" : "");
            }
            DataTable<LineupMan>.Joined(tables);
            _table = tables[0];
        }

        /// <summary>Everywhere he could be told to play: one press each, and the one he's told is lit.</summary>
        private IEnumerable<RowAct> Choices(LineupMan m)
        {
            var p = m.Player;
            var plays = p.Positions.Split('/');
            var (forward, back) = (plays.Any(x => x is "C" or "LW" or "RW"), plays.Contains("D"));
            var places = p.Goalie ? ForGoal : (p.Pos == "D" ? forward ? ForPairs.Concat(ForLines) : ForPairs : back ? ForLines.Concat(ForPairs) : ForLines).Concat(Sitting);
            foreach (var (id, name, whole) in places) yield return new RowAct(name, () => Tell(m, m.Placed == id ? null : id, m.PlacedAt)) { On = m.Placed == id, Help = whole };
            if (!p.Goalie && (forward || m.Placed != null && ForLines.Any(x => x.Id == m.Placed)))
                foreach (var at in new[] { "C", "LW", "RW" })
                    yield return new RowAct(at, () => Tell(m, m.Placed, m.PlacedAt == at ? null : at)) { On = m.PlacedAt == at, Help = plays.Contains(at) ? $"At {Words.Position(at)}" : $"At {Words.Position(at)}, where he doesn't play" };
            if (m.Placed != null || m.PlacedAt != null) yield return new RowAct("×", () => Tell(m, null, null)) { Harsh = true, Help = $"Clear {p.Name}'s placement" };
        }

        // ------------------------------------------------------------------ how they play

        private static readonly Dictionary<string, (string Name, string Note)> Groups = new Dictionary<string, (string, string)>
        {
            ["forwards"] = ("Forward ice time", "How even-strength minutes are spread over the lines. Heavy use tires them late in games."), ["defense"] = ("Defense ice time", "How even-strength minutes are spread over the pairs. Heavy use tires them too."),
            ["forecheck"] = ("Forecheck", "How your forwards pressure in the offensive and neutral zones."), ["offense"] = ("Offensive-zone style", "How you generate chances at even strength."),
            ["pp"] = ("Power-play formation", "Sets the spots on your power-play units."), ["pk"] = ("Penalty kill", "How your penalty killers defend."),
        };

        private void Ways(VisualElement sheet)
        {
            sheet.Text("Fit is how well your best players suit a system. What matters is how much better they suit one than the others: the number in rating points is roughly what that's worth to everyone on the ice, "
                + "and playing against the grain can cost several wins a season. Changes apply from the next game." + (Data.Coach ? " Your assistant coach is setting the lines, so special units are rebuilt to suit each change." : ""), "dim wrap");
            // The systems, each with its board beside it: it shows how they play, or the one that's pointed at.
            VisualElement two;
            foreach (var g in Data.Systems)
            {
                two = sheet.Box("lines-two");
                var column = two.Box("lines-part");
                var board = new SystemBoard(g.Id, Data.Systems[0].Choices.Find(c => c.On)?.Id ?? "balanced");
                Group(column, g, board);
                two.Box("lines-part").Add(board);
            }
            two = sheet.Box("lines-two");
            foreach (var g in Data.IceTime) Group(two.Box("lines-part"), g, null);
            Section(sheet, "Role skills", "What the spots and the systems ask for.");
            two = sheet.Box("lines-two");
            foreach (var from in new[] { 0, Words.Roles.Length / 2 })
            {
                var column = two.Box("lines-part");
                for (var i = from; i < from + Words.Roles.Length / 2; i++)
                {
                    var row = column.Box("role");
                    row.Text(Words.Roles[i], "strong role-name");
                    row.Text(Words.RoleHelp[i], "role-help");
                }
            }
        }

        private void Group(VisualElement into, SystemGroup g, SystemBoard? board)
        {
            var head = into.Box("lines-head");
            head.Text(Groups[g.Id].Name, "lines-title");
            head.Text(Groups[g.Id].Note, "lines-note");
            var ways = into.Box();
            foreach (var c in g.Choices)
            {
                var row = Way(ways, g, c);
                if (board == null) continue;
                row.RegisterCallback<PointerEnterEvent>(_ => board.Show(c.Id, c.Name));
                row.RegisterCallback<FocusInEvent>(_ => board.Show(c.Id, c.Name));
            }
            if (board == null) return;
            void Theirs()
            {
                if (g.Choices.Find(c => c.On) is { } now) board.Show(now.Id, now.Name);
            }
            ways.pickingMode = PickingMode.Position;
            ways.RegisterCallback<PointerLeaveEvent>(_ => Theirs());
            Theirs();
        }

        /// <summary>A way to play, to press: ticked if it's how they do.</summary>
        private Button Way(VisualElement into, SystemGroup g, SystemChoice c)
        {
            var row = into.Press("", () =>
            {
                if (!c.On) Frame.Do(Frame.League.SetSystem(g.Id, c.Id));
            }, "way opens tall" + (c.On ? " on" : ""));
            row.name = $"way {g.Id} {c.Id}";
            var top = row.Box("way-top");
            var tick = top.Box("way-mark");
            if (c.On) tick.Add(new Heat.Tick(), "way-tick");
            top.Text(c.Name, "strong");
            top.Box("apart");
            if (c.Minutes.Length > 0) top.Text(string.Join(", ", c.Minutes.Select((m, i) => $"{(g.Id == "forwards" ? "L" : "P")}{i + 1} {Words.N(m)}′")), "way-time");
            else
            {
                if (c.Best) top.Text("Coach's pick", "way-pick");
                top.Text("Fit", "way-what");
                top.Tag(c.Fit);
                top.Text(Words.Gain(c.Worth), "way-worth strong " + Heat.OfPoints(c.Worth));
            }
            row.Text(c.Note, "way-help");
            if (g.Id == "pp") row.Text("Spots: " + string.Join(", ", HockeyGM.Season.Systems.PowerPlaySlots(c.Id).Select(s => s.Label.ToLowerInvariant())) + ".", "way-help");
            return row;
        }
    }

    /// <summary>Buttons in a table's rows that each have a name of their own, so a gamepad is still on the same one once the page is drawn again.</summary>
    internal static class Own
    {
        public static Column<T> Acts<T>(int width, Func<T, string> id, Func<T, IEnumerable<RowAct>> acts) => new Column<T>
        {
            Width = width, Draw = (cell, x) =>
            {
                cell.Acts(acts(x));
                foreach (var b in cell.Query<Button>(className: "row-act").ToList()) b.name = $"{b.name} {id(x)}";
            },
        };
    }
}
