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
    /// The front office (who works for a team, the owner and his money) and the coaching, as on the website's two tabs. Yours to
    /// change with the buttons in the rows, or another team's to look at.
    /// </summary>
    public sealed class StaffScreen : LeaguePage<StaffPage>
    {
        public static readonly string[] Views = { "Front office", "Coaching" };
        private static readonly string[] Fields = { "All specialties", "Offense", "Defense", "Skating", "Goalie coaches" };
        private static int _view, _field;

        private readonly string? _team;
        public StaffScreen(string? team = null) => _team = team;

        /// <summary>Whose row is open ("kind id"), to see what he does and who could have his job.</summary>
        private string _open = "";
        private Action<int>? _sort;

        public override string Title => Data == null || Data.Mine ? "Staff" : $"{Data.Team.City} staff";
        public override string Tab => _team == null || Data is { Mine: true } ? "Staff" : "";
        public override bool Turns => true;
        public override void Turn(int by) => Show(Mathf.Clamp(_view + by, 0, Views.Length - 1));
        public override bool Sorts => _sort != null;
        public override void Sort(int by) => _sort?.Invoke(by);

        protected override Task<StaffPage> Read(ILeague league) => league.TeamStaff(_team);

        public void Show(int view)
        {
            if (view == _view) return;
            (_view, At, Scroll) = (view, null, Vector2.zero);
            Frame.Reframe();
        }

        public override IEnumerable<(string Strong, string Soft, bool Warn)> Facts
        {
            get
            {
                if (_view == 0)
                {
                    yield return (Words.N(Data.Bench.Concat(Data.Teachers).Concat(Data.Scouts).Count(s => s.Id != "")), "on staff", false);
                    yield return (Words.Money(Data.Payroll), "a year, outside the cap", false);
                    if (Data.Goal != "") yield return (Words.N(Data.Confidence), "owner's confidence", Data.Confidence < 35);
                    if (Data.Books != null) yield return (Words.Money(Data.Books.Made), "so far this season", Data.Books.Made < 0);
                }
                else
                {
                    yield return ($"{Data.Coaches.Count(c => c.Him.Kind == "skills")} of {Skills.MaxCoaches}", "skills coaches", false);
                    yield return (Words.Money(Data.Coaches.Sum(c => c.Him.Salary)), "a year, outside the cap", false);
                }
            }
        }

        internal override void Draw(VisualElement into)
        {
            _sort = null;
            var page = into.Box("two-sheets");
            var sheet = page.Box("roster" + (_view == 0 ? " staff-list" : ""));
            sheet.Views(Views, _view, Show);
            if (_view == 1) Coaching(sheet);
            else
            {
                Everybody(sheet);
                Money(page.Box("roster pad staff-money"));
            }
        }

        // ------------------------------------------------------------------ who works here

        private static string Key(StaffRow s) => $"{s.Kind} {s.Id}";

        /// <summary>Somebody new takes the job of whoever has it, rather than working beside him.</summary>
        private static bool Takes(StaffRow s) => s.Kind is not ("skills" or "scout");

        private void Everybody(VisualElement sheet)
        {
            var tables = new List<DataTable<StaffRow>>();
            foreach (var (name, rows) in new[] { ("Staff", Data.Bench), ("Skills coaches", Data.Teachers), ("Scouts", Data.Scouts) })
            {
                if (rows.Count == 0) continue;
                DataTable<StaffRow> table = null!;
                void Open(StaffRow s)
                {
                    foreach (var t in tables)
                        if (t != table && t.Opened != "") t.Toggle(t.Opened);
                    _open = table.Toggle(Key(s));
                }
                IEnumerable<RowAct> Does(StaffRow s)
                {
                    if (!Data.Mine) yield break;
                    if (s.Id == "") yield return new RowAct("Hire", () => Open(s)) { Main = true, Help = "Who's out there" };
                    else if (Takes(s)) yield return new RowAct("Replace", () => Open(s)) { Help = "Who could have his job" };
                    // (Something harmless first: it's what X does.)
                    if (s.Id != "" && s.Kind == "skills") yield return new RowAct("Coaching", () => Show(1)) { Help = "Who he works with, and on what" };
                    if (s.Id != "" && s.Kind == "scout") yield return new RowAct("Scouting", () => Frame.Tab("Draft")) { Help = "Where he goes, and who he follows" };
                    if (s.Id != "" && (s.Kind is "skills" or "goalie" or "scout")) yield return Go(s);
                }
                table = new DataTable<StaffRow>("staff " + name, new List<Column<StaffRow>>
                {
                    new Column<StaffRow>
                    {
                        Title = "Name", Heading = name, Width = 200, Left = true, Draw = (cell, s) =>
                        {
                            var two = cell.Box("staff-who");
                            two.Text(s.Job, "staff-job");
                            two.Text(s.Id == "" ? "Vacant" : s.Name, s.Id == "" ? "staff-name soft" : "staff-name strong");
                        },
                    },
                    Rating(62), new Column<StaffRow> { Title = "What it gets you", Width = 330, Left = true, Text = s => s.Note, Class = _ => "small" },
                    new Column<StaffRow> { Title = "Salary", Help = "Salary a year", Width = 84, Text = s => s.Id == "" ? "" : Words.Money(s.Salary) }, new Column<StaffRow> { Title = "Years", Help = "Seasons left on his contract, with this one", Width = 54, Text = s => s.Id == "" ? "" : Words.N(s.Years) },
                    Own.Acts<StaffRow>(Data.Mine ? 224 : 10, Key, Does),
                }, rows, Key, (s, _) => Open(s)) { Below = Under };
                tables.Add(table);
                sheet.Add(table, tables.Count > 1 ? "after" : "");
                if (_open != "" && rows.Any(s => Key(s) == _open)) table.Toggle(_open);
            }
        }

        private static Column<StaffRow> Rating(int width) => new Column<StaffRow>
        {
            Title = "Rating", Width = width, Tags = true, Draw = (cell, s) =>
            {
                if (s.Id != "") cell.Tag(s.Rating, Heat.OfStaff(s.Rating));
            },
        };

        /// <summary>Letting somebody go: one press, with what it costs on the button.</summary>
        private RowAct Go(StaffRow s) => new RowAct(s.Settlement > 0 ? $"Let go ({Words.Money(s.Settlement)})" : "Let go", () =>
        {
            var asked = Frame.League.ReleaseStaff(s.Id);
            Frame.Do(asked, () => Frame.Say($"{s.Name} doesn't work for you any more{(asked.Result > 0 ? $". The settlement was {Words.Money(asked.Result)}" : "")}."));
        }) { Harsh = true, Help = s.Settlement > 0 ? $"He's owed {Words.Money(s.Settlement)}, half of what's left on his contract, out of this season's budget" : "No settlement owed" };

        private void Hire(StaffRow s) => Frame.Do(Frame.League.HireStaff(s.Id), () =>
        {
            _open = "";
            Frame.Say($"{s.Name} works for you now.");
        });

        /// <summary>Under his row: what more there is to say about him, and who could have the job.</summary>
        private void Under(StaffRow him, VisualElement box)
        {
            if (him.Kind == "coach") box.Text("How his team plays: " + string.Join("; ", Data.Plays.Select(x => $"{x.What.ToLowerInvariant()}, {x.How.ToLowerInvariant()}")) + ".", "who-text");
            else if (Data.Coaches.Find(c => c.Him.Id == him.Id) is { } coach && him.Id != "")
                box.Text((him.Kind == "goalie" ? $"Goaltending {Words.N(coach.Ratings[3])}" : string.Join(", ", Enumerable.Range(0, 3).Select(i => $"{CoachRow.Groups[i]} {Words.N(coach.Ratings[i])}"))) + ". Who he works with, and on what, is under Coaching.", "who-text");
            else if (him.Kind == "scout") box.Text(him.Id == "" ? $"You can have {Scouting.MaxScouts} scouts, and a head scout." : "Where he goes, and who he follows, is under Draft.", "who-text");
            else if (him.Kind == "head-scout") box.Text("He judges how good the players on every roster can become, yours too.", "who-text");
            if (!Data.Mine || him.Id != "" && !Takes(him)) return;
            box.Text((him.Id == "" ? "" : him.Settlement > 0 ? $"Replacing him costs a {Words.Money(him.Settlement)} settlement this season. " : "No settlement is owed to him. ") + "Staff salaries come out of the budget, not the cap.", "who-text soft");
            var others = Data.Pool.Where(s => s.Kind == him.Kind).Take(12).ToList();
            if (others.Count == 0)
            {
                box.Text("No one available.", "who-text");
                return;
            }
            box.Add(new DataTable<StaffRow>("staff pool", new List<Column<StaffRow>>
            {
                new Column<StaffRow> { Title = "Name", Width = 200, Left = true, Text = s => s.Name, Class = _ => "strong" }, Rating(66), new Column<StaffRow> { Title = "What it gets you", Width = 330, Left = true, Text = s => s.Note, Class = _ => "small" },
                new Column<StaffRow> { Title = "Salary", Width = 84, Text = s => Words.Money(s.Salary) }, new Column<StaffRow> { Title = "Years", Width = 54, Text = s => Words.N(Math.Max(2, s.Years)) },
                Own.Acts<StaffRow>(90, s => s.Id, s => new[] { new RowAct("Hire", () => Hire(s)) { Main = true } }),
            }, others, s => s.Id, ToButton), "staff-pool");
        }

        /// <summary>A row with only a button to press: pressing the row goes to it, so nobody is hired by mistake.</summary>
        private void ToButton(StaffRow s, IReadOnlyList<StaffRow> _) => Frame.Root.Q<Button>($"Hire {s.Id}")?.Focus();

        // ------------------------------------------------------------------ coaching

        private static readonly string[] GroupNames = { "Offense", "Defense", "Skating", "Goaltending" };
        private static string Special(CoachRow c) => c.Him.Kind == "goalie" ? "Goaltending" : string.Join(", ", GroupNames.Where((_, i) => c.Special[i]));

        private void Coaching(VisualElement sheet)
        {
            sheet.Text($"Skills coaches work with up to {Skills.MaxPlayers} players each, on one skill apiece. Players improve a little every day of the season: faster with a coach who's strong in that skill's group, when they're young and coachable, "
                + "and in skills with room to grow. On auto, a coach picks the players who'd gain most and works on their weakest important skill.", "dim wrap");
            if (Data.Coaches.Count == 0) sheet.Text("No skills coaches yet.", "dim");
            var cards = sheet.Box("coaches");
            foreach (var c in Data.Coaches) Coach(cards.Box("coach"), c);
            if (!Data.Mine) return;

            var head = sheet.Box("lines-head pool-head");
            head.Text("Available skills coaches", "lines-title");
            var full = Data.Coaches.Count(c => c.Him.Kind == "skills") >= Skills.MaxCoaches;
            head.Text(full ? $"You have the most you can, {Skills.MaxCoaches}. Let one go to hire someone new." : "Coaches with more specialties cost more.", "lines-note");
            head.Pick("", Fields, _field, i =>
            {
                _field = i;
                Frame.Root.schedule.Execute(() => Frame.Redraw());
            });
            Column<CoachRow> G(string title, int i) => new Column<CoachRow>
            {
                Title = title, Help = $"How well he teaches {CoachRow.Groups[i]}", Width = 70, Tags = true, By = c => c.Ratings[i], Draw = (cell, c) => cell.Tag(c.Ratings[i], c.Special[i] ? Heat.OfStaff(c.Ratings[i]) : "plain"),
            };
            var rows = Data.CoachPool.Where(c => _field == 0 || (_field == 4 ? c.Him.Kind == "goalie" : c.Him.Kind != "goalie" && c.Special[_field - 1])).ToList();
            var pool = new DataTable<CoachRow>("coach pool", new List<Column<CoachRow>>
            {
                new Column<CoachRow> { Title = "Coach", Width = 220, Left = true, ByName = c => c.Him.Name.Split(' ')[^1], Text = c => c.Him.Name, Class = _ => "strong" },
                new Column<CoachRow> { Title = "Specialties", Help = "Sorted by how many he has", Width = 300, Left = true, By = c => c.Special.Count(x => x), Text = Special }, G("OFF", 0), G("DEF", 1), G("SKT", 2), G("GLT", 3),
                Cells.Number<CoachRow>("Salary", "Salary a year", c => c.Him.Salary, c => Words.Money(c.Him.Salary), 100), Cells.Number<CoachRow>("Yrs", "Seasons on his contract", c => c.Him.Years, width: 60),
                Own.Acts<CoachRow>(130, c => c.Him.Id, c => new[]
                {
                    new RowAct("Hire", () => Hire(c.Him)) { Main = true, Why = full && c.Him.Kind != "goalie" ? "You have three. Let one go first." : null, Help = c.Him.Kind == "goalie" ? "Replaces your goalie coach, if you have one" : "" },
                }),
            }, rows, c => $"pool {c.Him.Id}", (c, _) => ToButton(c.Him, Array.Empty<StaffRow>()), by: "Salary");
            _sort = pool.SortNext;
            sheet.Add(pool);
        }

        /// <summary>A coach: what he's good at, and who he works with. What each is working on is a button in the player's row.</summary>
        private void Coach(VisualElement card, CoachRow c)
        {
            var head = card.Box("coach-line");
            head.Text(c.Him.Name, "lines-title");
            head.Box("apart");
            head.Text($"{Words.Money(c.Him.Salary)}, {Words.N(c.Him.Years)} yr", "coach-pay");
            var line = card.Box("coach-line");
            line.Text(c.Him.Kind == "goalie" ? "Goalie coach" : Special(c), "coach-special");
            if (Data.Mine)
            {
                var pick = line.Pick("", new[] { "Auto", "Manual" }, c.Auto ? 0 : 1, i =>
                {
                    if (i == 0 != c.Auto) Set(c, i == 0, Plan(c));
                });
                foreach (var way in pick.Query<Button>().ToList()) way.name = $"{way.name} {c.Him.Id}";
            }
            for (var i = 0; i < 4; i++)
                if (i == 3 == (c.Him.Kind == "goalie")) card.Skill(GroupNames[i], c.Ratings[i], c.Special[i] ? Heat.OfStaff(c.Ratings[i]) : "plain");
            card.Text($"Working with ({c.Working.Count} of {c.Most})", "coach-with");
            var list = card.Box();
            foreach (var t in c.Working)
            {
                var row = list.Press("", () => Frame.OpenPlayer(t.Player.Id, c.Working.Select(x => x.Player.Id).ToList()), "data-row opens pupil");
                row.name = $"{c.Him.Id} {t.Player.Id}";
                var top = row.Box("coach-line");
                top.Text(t.Player.Name, "spot-name");
                if (!Data.Mine) top.Text($"{t.Label} {Words.N(t.Value)}", "coach-pay");
                else
                {
                    var acts = top.Box();
                    acts.Acts(new[]
                    {
                        new RowAct($"{t.Label} {Words.N(t.Value)}", () => Choose(c, t.Player.Id)) { Help = "What he's working on: press to choose something else" },
                        new RowAct("×", () => Set(c, false, Plan(c).Where(x => x.Id != t.Player.Id))) { Harsh = true, Help = $"Stop working with {t.Player.Name}" },
                    });
                    var both = acts.Query<Button>().ToList();
                    (both[0].name, both[1].name) = ($"skill {row.name}", $"drop {row.name}");
                }
                var under = row.Box("coach-line");
                (under.pickingMode, under.tooltip) = (PickingMode.Position, "How far along he is to the next point, and what a whole season would add at this pace");
                under.Box("bar to-next").Box("bar-fill hot-5").style.width = Length.Percent((float)t.Progress * 100);
                under.Text($"{Words.Gain(t.Pace)} a season", "coach-pace");
            }
            if (c.Working.Count == 0) card.Text(c.Auto ? "Nobody to work with yet." : "No players assigned.", "who-text soft");
            if (!Data.Mine) return;
            card.Box("apart");
            var foot = card.Box("lines-bar coach-foot");
            if (Plan(c).Count < c.Most) foot.Press("Add a player", () => Choose(c, null), "solid").name = $"add {c.Him.Id}";
            var go = Go(c.Him);
            var b = foot.Press(go.Words, go.Act, "solid harsh");
            (b.name, b.tooltip) = ($"let go {c.Him.Id}", go.Help);
        }

        /// <summary>Who he works with and on what: what he's been told, or what he has chosen himself.</summary>
        private static List<(string Id, string Skill)> Plan(CoachRow c) => c.Auto ? c.Working.Select(w => (w.Player.Id, w.Skill)).ToList()
            : c.Told.Where(t => c.Working.Any(w => w.Player.Id == t.PlayerId)).Select(t => (t.PlayerId, t.Skill)).ToList(); // (not somebody who has left since)

        private void Set(CoachRow c, bool auto, IEnumerable<(string Id, string Skill)> plan) =>
            Frame.Do(Frame.League.SetCoachPlan(c.Him.Id, auto, auto ? Array.Empty<(string, string)>() : plan.Select(x => (x.Id, x.Skill)).ToArray()), () =>
            {
                if (c.Auto && !auto) Frame.Say($"{c.Him.Name} works with who you tell him to now.");
            });

        /// <summary>What a player should work on; or with nobody named, who else to work with. A press on the list and it's done.</summary>
        private void Choose(CoachRow c, string? id)
        {
            var asked = Frame.League.Pupils(c.Him.Id);
            Frame.Do(asked, () =>
            {
                if (id == null) Who(c, asked.Result);
                else if (asked.Result.Find(p => p.Player.Id == id) is { } him) What(c, him);
            });
        }

        private (VisualElement Panel, VisualElement List) Ask(string title, string words)
        {
            var panel = Frame.OpenAsk(title);
            panel.AddToClassList("wide");
            panel.Text(words, "ask-words");
            return (panel, panel.Add(new ScrollView(ScrollViewMode.Vertical) { horizontalScrollerVisibility = ScrollerVisibility.Hidden }, "plan-list").contentContainer);
        }

        private void Who(CoachRow c, List<Pupil> all)
        {
            var plan = Plan(c);
            // (Whoever would gain the most from him first.)
            double Best(Pupil p) => p.Skills.Max(s => s.Pace);
            var can = all.Where(p => p.With == null && p.Skills.Count > 0 && plan.All(x => x.Id != p.Player.Id)).OrderByDescending(Best).ToList();
            var (panel, list) = Ask($"Who else should {c.Him.Name} work with?", "Those who'd gain the most from him come first. He starts on the player's weakest skill, which you can change after.");
            list.Add(new DataTable<Pupil>("pupils", new List<Column<Pupil>>
            {
                Cells.Name<Pupil>(p => p.Player, 230), Cells.Pos<Pupil>(p => p.Player), Cells.Age<Pupil>(p => p.Player), Cells.Overall<Pupil>(p => p.Player), Cells.Potential<Pupil>(p => p.Player),
                Cells.Written<Pupil>("Takes to it", "", p => p.Player.Coachability, 130), Cells.Number<Pupil>("A season", "Points a season would add to the skill he'd gain most in", Best, p => Words.Gain(Best(p)), 90, style: "strong"),
                Cells.Number<Pupil>("Gained", "What coaching has added this season, over all his skills", p => p.Gained, p => p.Gained > 0 ? Words.Gain(p.Gained) : "–", 76),
            }, can, p => p.Player.Id, (p, _) =>
            {
                Frame.Shut();
                Set(c, false, plan.Append((p.Player.Id, "auto")));
            }));
            if (can.Count == 0) list.Text("Everybody he could help is working with somebody.", "who-text");
            panel.Box("ask-foot").Press("Cancel", () => Frame.Shut(), "solid").name = "cancel";
            Frame.LandOn(can.Count > 0 ? can[0].Player.Id : "cancel");
        }

        private void What(CoachRow c, Pupil p)
        {
            var now = Plan(c).Find(x => x.Id == p.Player.Id).Skill;
            var (panel, list) = Ask($"What should {p.Player.Name} work on?", $"{c.Him.Name} teaches best what he's good at. The number beside a skill is what a whole season would add.");
            void Take(string skill)
            {
                Frame.Shut();
                Set(c, false, Plan(c).Select(x => x.Id == p.Player.Id ? (x.Id, skill) : x));
            }
            var auto = list.Press("", () => Take("auto"), "way opens");
            auto.name = "skill auto";
            auto.Text("His weakest, as the coach sees it", "strong");
            foreach (var group in p.Skills.GroupBy(s => s.Group))
            {
                var at = c.Ratings[CoachRow.Groups.ToList().IndexOf(group.Key)];
                var head = list.Box("way way-head");
                head.Text($"{Words.First(group.Key)}: he's {Words.N(at)} at teaching it", "way-name wide");
                head.Text("Now", "way-fit");
                head.Text("A season", "way-worth wide");
                foreach (var s in group)
                {
                    var row = list.Press("", () => Take(s.Id), "way opens");
                    row.name = $"skill {s.Id}";
                    row.Text(s.Label, "way-name wide strong");
                    row.Box("way-fit").Tag(s.Value);
                    row.Text(Words.Gain(s.Pace), "way-worth wide strong " + (s.Pace >= 4 ? "hot-5" : s.Pace >= 2 ? "hot-4" : ""));
                }
            }
            panel.Box("ask-foot").Press("Cancel", () => Frame.Shut(), "solid").name = "cancel";
            Frame.LandOn($"skill {now}");
        }

        // ------------------------------------------------------------------ the owner and his money

        private void Money(VisualElement side)
        {
            if (Data.Goal != "")
            {
                side.Text("Owner", "side-title");
                side.Said("This season's goal", Data.Goal);
                side.Said("Confidence", $"{Words.N(Data.Confidence)} of 100. {(Data.Confidence >= 70 ? "He's happy" : Data.Confidence >= 40 ? "He's waiting to see" : "He's losing patience")}");
                side.Box("bar owner-bar").Box("bar-fill " + (Data.Confidence >= 60 ? "hot-5" : Data.Confidence >= 35 ? "hot-3" : "hot-1")).style.width = Length.Percent((float)Data.Confidence);
                side.Text(Data.Review != "" ? $"Last review: {Data.Review}" : "No review yet. He gives his first one when the season's over.", "who-text");
            }
            var b = Data.Books;
            side.Text("Finances" + (b == null ? "" : $" {Words.Season(b.Season)}"), "side-title" + (Data.Goal != "" ? " spaced" : ""));
            var off = Math.Round((Data.Market - 1) * 100);
            side.Said("In the bank", Words.Money(Data.Cash), Data.Cash < 0 ? "warn" : "");
            side.Said("Market", off == 0 ? "Average" : $"{(off > 0 ? "Large" : "Small")}: {Math.Abs(off):0}% {(off > 0 ? "over" : "under")} average");
            if (b == null) side.Text("No books yet.", "who-text soft");
            else
            {
                side.Said("Crowd", b.HomeGames == 0 ? "No home games yet" : $"{b.Crowd:#,0} of {StaffPage.Capacity:#,0}, over {Words.Some(b.HomeGames, "home game")}");
                var two = side.Box("books");
                var (into, from) = (two.Box("books-half"), two.Box("books-half last"));
                into.Said("Gate", Words.Money(b.Gate));
                if (b.PlayoffGate > 0) into.Said("Playoff gate", Words.Money(b.PlayoffGate));
                into.Said("Media", Words.Money(b.Media));
                into.Said("Sponsorship", Words.Money(b.Sponsorship));
                into.Said("Revenue", Words.Money(b.In)).AddToClassList("total");
                from.Said("Player salaries", Words.Money(b.Salaries));
                from.Said("Staff", Words.Money(b.Staff));
                from.Said("Operations", Words.Money(b.Operations));
                from.Said("Expenses", Words.Money(b.Out)).AddToClassList("total");
                side.Said($"{(b.Made >= 0 ? "Profit" : "Loss")}{(Data.Before.Any(x => x.Season == b.Season) ? "" : " so far")}", Words.Money(Math.Abs(b.Made)), b.Made < 0 ? "warn" : "up").AddToClassList("made");
            }
            if (Data.Before.Count == 0) return;
            side.Text("Past seasons", "side-title spaced");
            side.Add(new DataTable<BooksRow>("books", new List<Column<BooksRow>>
            {
                new Column<BooksRow> { Title = "Season", Width = 90, Left = true, By = x => x.Season, Text = x => Words.Season(x.Season), Class = _ => "strong" }, Cells.Number<BooksRow>("Revenue", "", x => x.In, x => Words.Money(x.In), 100),
                Cells.Number<BooksRow>("Expenses", "", x => x.Out, x => Words.Money(x.Out), 100), new Column<BooksRow> { Title = "Profit", Width = 100, By = x => x.Made, Text = x => Words.Money(x.Made), Class = x => "strong " + Heat.OfGain(x.Made) },
                Cells.Number<BooksRow>("Attendance", "An average home game", x => x.Crowd, x => x.Crowd.ToString("#,0"), 110),
            }, Data.Before, x => $"books {Words.N(x.Season)}"), "staff-books");
        }
    }
}
