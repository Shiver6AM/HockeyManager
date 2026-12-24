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
    /// <summary>Who works for a team, what the skills coaches are doing, and the owner and his money. Yours to change, or another's to look at.</summary>
    public sealed class StaffScreen : LeaguePage<StaffPage>
    {
        public static readonly string[] Views = { "Who works here", "Skills coaching", "Owner and money" };
        private static int _view;

        private readonly string? _team;
        public StaffScreen(string? team = null) => _team = team;

        /// <summary>Whose sheet is beside the list ("kind id"), and whether a gamepad is on those who could have his job.</summary>
        private string _chosen = "";
        private bool _choosing;
        /// <summary>The coach whose player was stepped onto last.</summary>
        private string? _coach;
        private Action<int>? _sort;
        private VisualElement? _side;

        public override string Title => Data == null || Data.Mine ? "Staff" : $"{Data.Team.City} staff";
        public override string Tab => _team == null || Data is { Mine: true } ? "Staff" : "";
        public override bool Turns => true;
        public override void Turn(int by) => Show(Mathf.Clamp(_view + by, 0, Views.Length - 1));
        public override string Press => _view switch { 0 when Data is { Mine: true } => _choosing ? "Hire him" : "Who else there is", 1 when Data is { Mine: true } => "Change or hire", _ => "Select" };
        public override string? Within => _view == 0 && _choosing ? "Back to your staff" : null;
        public override bool Sorts => _sort != null;
        public override void Sort(int by) => _sort?.Invoke(by);
        public override string? Option => _view == 1 && Data is { Mine: true } && Coach is { } c ? c.Auto ? "Tell him who" : "Let him choose" : null;
        private CoachRow? Coach => Data.Coaches.Find(c => c.Him.Id == _coach) ?? Data.Coaches.FirstOrDefault();

        protected override Task<StaffPage> Read(ILeague league) => league.TeamStaff(_team);

        public void Show(int view)
        {
            if (view == _view) return;
            (_view, At, Scroll, _choosing) = (view, null, Vector2.zero, false);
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
                }
                else if (_view == 1)
                {
                    yield return ($"{Data.Coaches.Count(c => c.Him.Kind == "skills")} of {Skills.MaxCoaches}", "skills coaches", false);
                    yield return (Words.Money(Data.Coaches.Sum(c => c.Him.Salary)), "a year, outside the cap", false);
                }
                else
                {
                    yield return (Words.N(Data.Confidence), "owner's confidence", Data.Confidence < 35);
                    if (Data.Books != null) yield return (Words.Money(Data.Books.Made), "so far this season", Data.Books.Made < 0);
                }
            }
        }

        internal override void Draw(VisualElement into)
        {
            var page = into.Box("two-sheets");
            var sheet = page.Box("roster");
            var bar = sheet.Views(Views, _view, Show);
            if (Option != null) bar.Option(Option, Opt);
            _sort = null;
            _side = page.Box("roster side-sheet pad");
            if (_view == 0) Everybody(sheet);
            else if (_view == 1) Coaching(sheet, _side);
            else Money(sheet, _side);
        }

        // ------------------------------------------------------------------ who works here

        private static string Key(StaffRow s) => $"{s.Kind} {s.Id}";

        private void Everybody(VisualElement sheet)
        {
            var all = Data.Bench.Concat(Data.Teachers).Concat(Data.Scouts).ToList();
            if (!all.Any(s => Key(s) == _chosen)) _chosen = Key(all[0]);
            foreach (var (name, rows) in new[] { ("Bench", Data.Bench), ("Skills", Data.Teachers), ("Scouts", Data.Scouts) })
            {
                var columns = new List<Column<StaffRow>>
                {
                    new Column<StaffRow> { Title = "Name", Heading = name, Width = 200, Left = true, Text = s => s.Id == "" ? "Nobody yet" : s.Name, Class = s => s.Id == "" ? "soft" : "strong" },
                    Cells.Written<StaffRow>("Job", "", s => s.Job, 124), Rating(66), Cells.Written<StaffRow>("What it gets you", "", s => s.Note, 420),
                    Cells.Number<StaffRow>("Salary", "Salary a year", s => s.Salary, s => s.Id == "" ? "" : Words.Money(s.Salary), 80), Cells.Number<StaffRow>("Years", "Seasons left on his contract, with this one", s => s.Years, s => s.Id == "" ? "" : Words.N(s.Years), 56),
                };
                // (Few enough to stay in this order.)
                foreach (var c in columns) (c.By, c.ByName) = (null, null);
                var table = new DataTable<StaffRow>("staff " + name, columns, rows, Key, (s, _) => Pressed(s), tall: 40) { Chosen = () => _chosen };
                table.Stepped = s =>
                {
                    if (!Device.Pad) return;
                    _choosing = false;
                    Choose(s);
                };
                sheet.Add(table, name == "Bench" ? "" : "after");
            }
            Beside();
        }

        private static Column<StaffRow> Rating(int width) => new Column<StaffRow>
        {
            Title = "Rating", Width = width, Tags = true, By = s => s.Rating, Draw = (cell, s) =>
            {
                if (s.Id != "") cell.Tag(s.Rating, Heat.OfStaff(s.Rating));
            },
        };

        private void Choose(StaffRow s)
        {
            if (Key(s) == _chosen) return;
            _chosen = Key(s);
            Frame.Root.Query(className: "data-row").ForEach(r => r.EnableInClassList("chosen", r.name == _chosen));
            Beside();
        }

        private void Pressed(StaffRow s)
        {
            Choose(s);
            if (Device.Pad) (_side!.Q<Button>(className: "data-row") ?? _side!.Q<Button>())?.Focus();
        }

        public override void Out()
        {
            _choosing = false;
            Frame.Root.Q<Button>(_chosen)?.Focus();
        }

        private void Beside()
        {
            var side = _side!;
            side.Clear();
            var him = Data.Bench.Concat(Data.Teachers).Concat(Data.Scouts).First(s => Key(s) == _chosen);
            side.Text(him.Id == "" ? $"No {him.Job.ToLowerInvariant()}" : him.Name, "who-name");
            side.Text(him.Id == "" ? him.Kind == "scout" ? $"You can have {Scouting.MaxScouts} scouts, and a head scout." : him.Kind == "skills" ? $"You can have {Skills.MaxCoaches} skills coaches, and a goalie coach." : "Nobody does this for you."
                : $"{him.Job}, {Words.N(him.Rating)}. {Words.Money(him.Salary)} a year, for {Words.Some(him.Years, "season")} with this one.", "who-text");
            if (him.Id != "") side.Text(him.Note + ".", "who-text");
            if (him.Kind == "coach")
            {
                side.Text("How his team plays", "section spaced");
                foreach (var (what, how) in Data.Plays) side.Said(what, how);
            }
            else if (Data.Coaches.Find(c => c.Him.Id == him.Id) is { } coach && him.Id != "")
            {
                side.Text("What he teaches", "section spaced");
                for (var i = 0; i < 4; i++)
                    if (i == 3 == (him.Kind == "goalie")) side.Skill(GroupNames[i], coach.Ratings[i], coach.Special[i] ? Heat.OfStaff(coach.Ratings[i]) : "plain");
            }
            else if (him.Kind is "scout" or "head-scout") side.Text(him.Kind == "scout" ? "Where he goes, and who he follows, is under Draft." : "He judges how good the players on every roster can become, yours too.", "who-text soft");
            if (!Data.Mine) return;
            var others = Data.Pool.Where(s => s.Kind == him.Kind).ToList();
            var takes = him.Id != "" && him.Kind is not ("skills" or "scout");
            var full = him.Kind == "skills" && Data.Coaches.Count(c => c.Him.Kind == "skills") >= Skills.MaxCoaches || him.Kind == "scout" && Data.Scouts.Count(s => s.Kind == "scout" && s.Id != "") >= Scouting.MaxScouts;
            side.Text("Who else is out there", "section spaced");
            var pool = new DataTable<StaffRow>("staff pool", new List<Column<StaffRow>>
            {
                new Column<StaffRow> { Title = "Name", Width = 180, Left = true, ByName = s => s.Name.Split(' ')[^1], Text = s => s.Name, Class = _ => "strong" }, Rating(66),
                new Column<StaffRow> { Title = him.Kind switch { "coach" => "Develops", "trainer" => "Injuries", "head-scout" => "Reads to", "skills" => "Good at", "scout" => "Knows", _ => "" }, Width = 150, Left = true, Text = Short, Class = _ => "small" },
                Cells.Number<StaffRow>("Asks", "Salary a year", s => s.Salary, s => Words.Money(s.Salary), 76), Cells.Number<StaffRow>("Years", "", s => Math.Max(2, s.Years), width: 56),
            }, others.Take(12).ToList(), s => s.Id, (s, _) => Hire(s, him), by: "Rating");
            pool.Stepped = _ => _choosing = Device.Pad;
            _sort = pool.SortNext;
            side.Add(pool, "who-plays");
            if (others.Count == 0) side.Text("Nobody just now.", "who-text");
            var cost = him.Settlement > 0 ? $"would cost {Words.Money(him.Settlement)}, half of what's left on his contract" : "costs nothing";
            if (takes) side.Text($"Whoever you hire takes {him.Name}'s place. Letting him go {cost}.", "who-text spaced");
            else if (full) side.Text($"You have as many as you can. Let one go first. Letting {him.Name} go {cost}.", "who-text spaced");
            else if (him.Id != "") side.Text($"Letting {him.Name} go {cost}.", "who-text spaced");
            if (him.Id == "" || him.Kind is not ("skills" or "goalie" or "scout")) return;
            side.Box("apart");
            var go = side.Box("side-foot").Press("Let him go", () => LetGo(him), "solid");
            go.name = "let go";
            go.RegisterCallback<FocusInEvent>(_ => _choosing = Device.Pad);
        }

        private static readonly string[] GroupNames = { "Offense", "Defense", "Skating", "Goaltending" };

        /// <summary>The one thing that sets him apart, for a narrow column.</summary>
        private static string Short(StaffRow s) => s.Kind switch
        {
            "coach" => s.Note.Replace("Young players develop ", "").Replace(" than average", ""), "trainer" => s.Note.Replace("Injuries are ", ""), "head-scout" => s.Note.Replace("Reads potential to within ", ""),
            "skills" => Words.First(s.Note.Replace("Good at ", "")), "scout" => s.Note.Replace("Knows ", ""), _ => "",
        };

        private void Hire(StaffRow s, StaffRow? old)
        {
            var place = old != null && old.Id != "" && old.Kind is not ("skills" or "scout") ? $" He takes {old.Name}'s place{(old.Settlement > 0 ? $", who is owed {Words.Money(old.Settlement)}" : "")}." : "";
            Frame.Sure($"Hire {s.Name}?", $"{s.Job}, {Words.N(s.Rating)}. {s.Note}. {Words.Money(s.Salary)} a year for {Words.N(Math.Max(2, s.Years))} seasons, from the owner's budget and not the cap.{place}", "Hire him", () =>
            {
                _choosing = false;
                Frame.Do(Frame.League.HireStaff(s.Id), () =>
                {
                    _chosen = Key(s);
                    At = _view == 0 ? _chosen : null;
                    Frame.Say($"{s.Name} works for you now.");
                });
            });
        }

        private void LetGo(StaffRow s) => Frame.Sure($"Let {s.Name} go?", s.Settlement > 0 ? $"He's owed {Words.Money(s.Settlement)}, half of what's left on his contract. It comes out of this season's budget." : "Nothing is left on his contract, so it costs nothing.", "Let him go", () =>
        {
            _choosing = false;
            At = null;
            Frame.Do(Frame.League.ReleaseStaff(s.Id));
        });

        // ------------------------------------------------------------------ skills coaching

        private void Coaching(VisualElement sheet, VisualElement side)
        {
            foreach (var c in Data.Coaches)
            {
                var head = Data.Mine ? sheet.Press("", () => Plan(c), "coach-head opens") : sheet.Box("coach-head");
                head.name = $"coach {c.Him.Id}";
                head.RegisterCallback<FocusInEvent>(_ => _coach = c.Him.Id);
                head.Text(c.Him.Name, "strong");
                head.Tag(c.Him.Rating, Heat.OfStaff(c.Him.Rating), "beside");
                head.Text(c.Auto ? "Choosing who to work with" : c.Told.Count == 0 ? "Nobody to work with" : "Working with who you told him", "coach-doing");
                var table = new DataTable<Trainee>("trainees", new List<Column<Trainee>>
                {
                    new Column<Trainee> { Title = "Name", Heading = "Player", Width = 200, Left = true, Text = t => t.Player.Name, Class = _ => "strong" },
                    new Column<Trainee> { Title = "Pos", Width = 46, Left = true, Text = t => t.Player.Pos }, new Column<Trainee> { Title = "Age", Width = 46, Text = t => Words.N(t.Player.Age) },
                    new Column<Trainee> { Title = "Takes to it", Width = 130, Left = true, Text = t => t.Player.Coachability }, new Column<Trainee> { Title = "Working on", Width = 150, Left = true, Text = t => t.Label, Class = _ => "strong" },
                    new Column<Trainee> { Title = "Now", Width = 54, Tags = true, Draw = (cell, t) => cell.Tag(t.Value) },
                    new Column<Trainee> { Title = "To the next", Help = "How far along he is to the next point", Width = 124, Left = true, Draw = (cell, t) => cell.Box("bar to-next").Box("unit-fill").style.width = Length.Percent((float)t.Progress * 100) },
                    new Column<Trainee> { Title = "A season", Help = "Points a whole season would add at this pace", Width = 80, Text = t => Words.Gain(t.Pace), Class = t => "strong " + (t.Pace >= 4 ? "hot-5" : t.Pace >= 2 ? "hot-4" : "") },
                }, c.Working, t => $"{c.Him.Id} {t.Player.Id}", (t, _) =>
                {
                    if (Data.Mine) Plan(c);
                    else Frame.OpenPlayer(t.Player.Id, c.Working.Select(x => x.Player.Id).ToList());
                });
                table.Stepped = _ => _coach = c.Him.Id;
                sheet.Add(table);
            }
            if (Data.Coaches.Count == 0) sheet.Text("No skills coaches yet.", "dim");
            sheet.Text($"Up to {Skills.MaxPlayers} players each, {Skills.MaxGoalies} for a goalie coach. Young and coachable players learn quickly, stubborn ones slowly, and a coach teaches best what he's good at.", "dim wrap");

            side.Text(Data.Mine ? "Yours" : "Theirs", "side-title");
            var mine = Coaches("coaches", Data.Coaches, c => LetGo(c.Him));
            side.Add(mine, "who-plays");
            if (!Data.Mine) return;
            side.Text("Could be hired", "side-title spaced");
            var pool = Coaches("coach pool", Data.CoachPool, c => Hire(c.Him, c.Him.Kind == "goalie" ? Data.Teachers.Find(s => s.Kind == "goalie") : null));
            _sort = pool.SortNext;
            side.Add(pool, "who-plays");
        }

        private DataTable<CoachRow> Coaches(string kind, List<CoachRow> rows, Action<CoachRow> press)
        {
            Column<CoachRow> G(string title, int i) => new Column<CoachRow>
            {
                Title = title, Help = $"How well he teaches {CoachRow.Groups[i]}", Width = 54, Tags = true, By = c => c.Ratings[i],
                Draw = (cell, c) => cell.Tag(c.Ratings[i], c.Special[i] ? Heat.OfStaff(c.Ratings[i]) : "plain"),
            };
            return new DataTable<CoachRow>(kind, new List<Column<CoachRow>>
            {
                new Column<CoachRow> { Title = "Name", Width = 172, Left = true, ByName = c => c.Him.Name.Split(' ')[^1], Text = c => c.Him.Name, Class = _ => "strong" }, G("Off", 0), G("Def", 1), G("Skate", 2), G("Goal", 3),
                Cells.Number<CoachRow>("Salary", "Salary a year", c => c.Him.Salary, c => Words.Money(c.Him.Salary), 78), Cells.Number<CoachRow>("Yrs", "Seasons on his contract", c => c.Him.Years, width: 40),
            }, rows, c => $"hire {c.Him.Id}", Data.Mine ? (c, _) => press(c) : (Action<CoachRow, IReadOnlyList<CoachRow>>?)null);
        }

        public override void Opt()
        {
            if (Option == null) return;
            var c = Coach!;
            if (c.Auto) Plan(c);
            else Frame.Do(Frame.League.SetCoachPlan(c.Him.Id, true, Array.Empty<(string, string)>()));
        }

        /// <summary>Who he works with and on what, to change: a line for each, and a list to choose from.</summary>
        private void Plan(CoachRow c)
        {
            var asked = Frame.League.Pupils(c.Him.Id);
            Frame.Do(asked, () => Plan(c, asked.Result));
        }

        private void Plan(CoachRow c, List<Pupil> all)
        {
            var rows = c.Auto ? c.Working.Select(w => (Id: w.Player.Id, Skill: "auto")).ToList() : c.Told.Select(t => (Id: t.PlayerId, t.Skill)).ToList();
            var panel = Frame.OpenAsk($"Who {c.Him.Name} works with");
            panel.AddToClassList("wide");
            var body = panel.Box("plan");
            Lines("save");

            string On(Pupil p, string skill) => skill == "auto" ? "His weakest, as the coach sees it" : p.Skills.Find(s => s.Id == skill) is { } s ? $"{s.Label}, {Words.N(s.Value)}. {Words.Gain(s.Pace)} a season" : skill;
            Pupil Of(string id) => all.Find(p => p.Player.Id == id)!;

            void Lines(string land)
            {
                body.Clear();
                rows.RemoveAll(r => Of(r.Id) == null);
                for (var i = 0; i < rows.Count; i++)
                {
                    var (k, p) = (i, Of(rows[i].Id));
                    var row = body.Box("plan-row");
                    row.Press($"{p.Player.Name}, {p.Player.Pos}, {Words.N(p.Player.Age)}", () => Who(k), "solid plan-who").name = $"who {k}";
                    row.Press(On(p, rows[i].Skill), () => What(k), "solid plan-what").name = $"what {k}";
                    row.Press("Drop", () =>
                    {
                        rows.RemoveAt(k);
                        Lines("add");
                    }, "solid").name = $"drop {k}";
                }
                if (rows.Count < c.Most) body.Press("Add a player", () => Who(rows.Count), "solid plan-add").name = "add";
                var foot = body.Box("ask-foot");
                foot.Press("Let him choose", () =>
                {
                    Frame.Shut();
                    Frame.Do(Frame.League.SetCoachPlan(c.Him.Id, true, Array.Empty<(string, string)>()));
                }, "solid").name = "auto";
                foot.Press("Cancel", () => Frame.Shut(), "solid").name = "cancel";
                foot.Press("That's the plan", () =>
                {
                    Frame.Shut();
                    Frame.Do(Frame.League.SetCoachPlan(c.Him.Id, false, rows.Select(r => (r.Id, r.Skill)).ToList()));
                }, "solid first").name = "save";
                Frame.LandOn(land);
            }

            VisualElement List(string title)
            {
                body.Clear();
                body.Text(title, "ask-words");
                return body.Add(new ScrollView(ScrollViewMode.Vertical) { horizontalScrollerVisibility = ScrollerVisibility.Hidden }, "plan-list").contentContainer;
            }

            void Who(int k)
            {
                // (Whoever would gain the most from him first.)
                double Best(Pupil p) => p.Skills.Max(s => s.Pace);
                var can = all.Where(p => p.With == null && !rows.Where((_, i) => i != k).Any(r => r.Id == p.Player.Id)).OrderByDescending(Best).ToList();
                var list = List("Those who'd gain the most from him come first.");
                list.Add(new DataTable<Pupil>("pupils", new List<Column<Pupil>>
                {
                    Cells.Name<Pupil>(p => p.Player, 230), Cells.Pos<Pupil>(p => p.Player), Cells.Age<Pupil>(p => p.Player), Cells.Overall<Pupil>(p => p.Player), Cells.Potential<Pupil>(p => p.Player),
                    Cells.Written<Pupil>("Takes to it", "", p => p.Player.Coachability, 130), Cells.Number<Pupil>("A season", "Points a season would add to the skill he'd gain most in", Best, p => Words.Gain(Best(p)), 90, style: "strong"),
                    Cells.Number<Pupil>("Gained", "What coaching has added this season, over all his skills", p => p.Gained, p => p.Gained > 0 ? Words.Gain(p.Gained) : "–", 76),
                }, can, p => p.Player.Id, (p, _) =>
                {
                    if (k < rows.Count) rows[k] = (p.Player.Id, "auto");
                    else rows.Add((p.Player.Id, "auto"));
                    What(k);
                }));
                Back(k < rows.Count ? $"who {k}" : "add");
                Frame.LandOn(can.Count > 0 ? can[0].Player.Id : "back");
            }

            void What(int k)
            {
                var p = Of(rows[k].Id);
                var list = List($"What should {p.Player.Name} work on?");
                void Take(string skill)
                {
                    rows[k] = (rows[k].Id, skill);
                    Lines(rows.Count < c.Most ? "add" : "save");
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
                Back($"what {k}");
                Frame.LandOn($"skill {rows[k].Skill}");
            }

            void Back(string to) => body.Box("ask-foot").Press("Back", () => Lines(to), "solid").name = "back";
        }

        // ------------------------------------------------------------------ the owner and his money

        private void Money(VisualElement sheet, VisualElement side)
        {
            var left = sheet.Box("owner");
            if (Data.Goal != "")
            {
                left.Text("What the owner wants", "section");
                left.Text(Data.Goal, "who-name");
                left.Text($"How sure he is of {(Data.Mine ? "you" : "his manager")}: {Words.N(Data.Confidence)} out of 100. {(Data.Confidence >= 70 ? "He's happy." : Data.Confidence >= 40 ? "Between 40 and 70, he's waiting to see." : "Under 40, he's losing patience.")}", "who-text");
                left.Box("bar owner-bar").Box("bar-fill " + (Data.Confidence >= 60 ? "hot-5" : Data.Confidence >= 35 ? "hot-3" : "hot-1")).style.width = Length.Percent((float)Data.Confidence);
                left.Text("Last review", "section spaced");
                left.Text(Data.Review != "" ? Data.Review : "None yet. He gives his first one when the season's over.", "who-text");
            }
            left.Text("The building", "section spaced");
            var b = Data.Books;
            if (b != null)
            {
                left.Said("Crowd", b.HomeGames == 0 ? "No home games yet" : $"{b.Crowd:#,0} of {StaffPage.Capacity:#,0}");
                left.Said("Home games so far", Words.N(b.HomeGames));
            }
            var off = Math.Round((Data.Market - 1) * 100);
            left.Said("Market", off == 0 ? "Average" : $"{(off > 0 ? "Large" : "Small")}: {Math.Abs(off):0}% {(off > 0 ? "over" : "under")} average");
            left.Said("In the bank", Words.Money(Data.Cash), Data.Cash < 0 ? "warn" : "");
            if (b == null)
            {
                side.Text("No books yet", "side-title");
                return;
            }
            side.Text($"The books, {Words.Season(b.Season)}", "side-title");
            side.Text("Coming in", "books-head");
            side.Said("Tickets", Words.Money(b.Gate));
            side.Said("TV and radio", Words.Money(b.Media));
            side.Said("Sponsors", Words.Money(b.Sponsorship));
            side.Said("Playoff tickets", b.PlayoffGate > 0 ? Words.Money(b.PlayoffGate) : "–");
            side.Said("Total", Words.Money(b.In)).AddToClassList("total");
            side.Text("Going out", "books-head");
            side.Said("Players", Words.Money(b.Salaries));
            side.Said("Staff", Words.Money(b.Staff));
            side.Said("Running the club", Words.Money(b.Operations));
            side.Said("Total", Words.Money(b.Out)).AddToClassList("total");
            side.Said(Data.Before.Any(x => x.Season == b.Season) ? "Made" : "So far", Words.Money(b.Made), b.Made < 0 ? "warn" : "up").AddToClassList("made");
            side.Text("Seasons before", "section spaced");
            if (Data.Before.Count == 0) side.Text("None yet.", "who-text");
            else
                side.Add(new DataTable<BooksRow>("books", new List<Column<BooksRow>>
                {
                    new Column<BooksRow> { Title = "Season", Width = 90, Left = true, By = x => x.Season, Text = x => Words.Season(x.Season), Class = _ => "strong" }, Cells.Number<BooksRow>("In", "", x => x.In, x => Words.Money(x.In), 90),
                    Cells.Number<BooksRow>("Out", "", x => x.Out, x => Words.Money(x.Out), 90), new Column<BooksRow> { Title = "Made", Width = 90, By = x => x.Made, Text = x => Words.Money(x.Made), Class = x => "strong " + Heat.OfGain(x.Made) },
                    Cells.Number<BooksRow>("Crowd", "An average home game", x => x.Crowd, x => x.Crowd.ToString("#,0"), 80),
                }, Data.Before, x => $"books {Words.N(x.Season)}"), "who-plays");
        }
    }
}
