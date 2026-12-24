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
    public sealed class DraftData
    {
        public DraftPage Draft = null!;
        public ScoutsPage? Scouts;
    }

    /// <summary>The coming draft: its class all season, the player's list and their picks while it's held, and the scouts who watch it.</summary>
    public sealed partial class DraftScreen : ManPage<DraftData>
    {
        public static readonly string[] Views = { "The board", "My list", "Watching", "Taken", "Scouts" };
        private const int Board = 0, Mine = 1, Watching = 2, Taken = 3, Scouts = 4;
        private static int _view;

        private static readonly string[] Positions = { "All", "Forwards", "C", "Wing", "D", "G" };
        private static int _pos, _only;
        private static string _region = "", _league = "";
        private static bool _mineOnly;

        public override string Title => "Draft";
        public override string Tab => "Draft";
        public override bool Turns => true;
        public override void Turn(int by) => Show(Mathf.Clamp(_view + by, 0, Views.Length - 1));
        public override bool Sorts => _view != Mine && base.Sorts;
        public override string Press => Aside ? "Select" : _view switch { Mine => "Move him", Taken => "His page", Scouts => "Send him", _ => "Look at him" };
        public override string? Option => _view switch
        {
            Board => "Filter", Mine when Listed => "Take him off", Watching when Data?.Draft.Watching > 0 => "Stop watching", Taken when Data?.Draft.Current > 0 => _mineOnly ? "Everybody's" : "Only yours", _ => null,
        };
        public override (string Words, Action Act)? Moves => Data == null ? null : DraftMoves.Next(Frame, Data.Draft);

        private bool Listed => Data?.Draft.MyList.Contains(Him) == true;

        protected override async Task<DraftData> Read(ILeague league) => new DraftData
        {
            Draft = await league.Draft().ConfigureAwait(false), Scouts = _view == Scouts ? await league.Scouts().ConfigureAwait(false) : null,
        };

        public void Show(int view)
        {
            if (view == _view) return;
            (_view, At, Scroll) = (view, null, Vector2.zero);
            if (view == Scouts && Data?.Scouts == null) Frame.Again();
            else Frame.Reframe();
        }

        public override IEnumerable<(string Strong, string Soft, bool Warn)> Facts => DraftMoves.Facts(Data.Draft);

        internal override void Draw(VisualElement into)
        {
            var (sheet, _) = Sheets(into, _view is Mine or Scouts ? "" : "slim");
            var d = Data.Draft;
            var bar = sheet.Views(Views, _view, Show);
            if (_view == Board) bar.Text(d.Class.Count(Fits) is var n && n < d.Class.Count ? $"{n} of {d.Class.Count} prospects" : $"{n} prospects", "bar-words soft");
            if (Option != null) bar.Option(Option, Opt);
            var list = Listing(sheet);
            switch (_view)
            {
                case Board:
                    if (d.Class.Count == 0) list.Text(d.Over ? "This draft is over. The next class is known when the season begins." : "Nobody is known yet.", "dim");
                    else if (!d.Class.Any(Fits)) list.Text("Nobody like that.", "dim");
                    else Prospects(list, "prospects", d.Class.Where(Fits).ToList());
                    break;
                case Mine: MyList(list); break;
                case Watching:
                    if (d.Watching == 0) list.Text("You're watching nobody yet. Open a prospect and press Watch him, and he's kept here all season.", "dim wrap");
                    else Prospects(list, "prospects", d.Class.Where(r => r.Watched).ToList());
                    break;
                case Taken: AllTaken(list); break;
                default:
                    if (Data.Scouts != null) Staff(list);
                    break;
            }
            Keep();
        }

        public override void Opt()
        {
            if (Option == null) return;
            var row = Data.Draft.Class.Find(r => r.Player.Id == Him);
            switch (_view)
            {
                case Board: Filter(); break;
                case Mine: Relist(Data.Draft.MyList.Where(id => id != Him).ToList()); break;
                case Watching when row != null: Frame.Do(Frame.League.WatchProspect(Him, false), () => Frame.Say($"{row.Player.Name} is off your list.")); break;
                case Taken:
                    _mineOnly = !_mineOnly;
                    (At, Scroll) = (null, Vector2.zero);
                    Frame.Reframe();
                    break;
            }
        }

        private void Relist(IReadOnlyList<string> ids) => Frame.Do(Frame.League.SetDraftList(ids));

        protected override bool About => _view is Mine or Scouts;

        protected override void Pressed(string id)
        {
            if (_view is Board or Watching) Frame.Go(new ProspectScreen(id, Everybody));
            else if (_view == Taken) Frame.OpenPlayer(id, Everybody);
            else base.Pressed(id);
        }

        // ------------------------------------------------------------------ the class

        private bool Fits(ClassRow r)
        {
            var p = r.Player.Pos;
            return (_pos switch { 0 => true, 1 => p is not ("D" or "G"), 2 => p == "C", 3 => p is "LW" or "RW", 4 => p == "D", _ => p == "G" })
                && (_region == "" || r.RegionId == _region) && (_league == "" || r.LeagueName == _league) && _only switch { 1 => r.Player.Scouted, 2 => !r.Player.Scouted, 3 => r.Climbed >= 3, _ => true };
        }

        internal static Column<T> Named<T>(Func<T, PlayerInfo> of, Func<T, bool> watched, int width = 176) => new Column<T>
        {
            Title = "Name", Width = width, Left = true, ByName = r => $"{of(r).LastName} {of(r).FirstName}",
            Draw = (cell, r) =>
            {
                cell.Text(of(r).Name, "cell-name");
                if (watched(r)) cell.Add(new Label("★") { tooltip = "You're watching him" }, "cell-star");
            },
        };

        internal static Column<ClassRow> Points(int width = 48) => new Column<ClassRow>
        {
            Title = "P", Help = "Points, or a goalie's save percentage", Width = width, By = r => r.Player.Goalie ? (r.SavePct ?? 0) - 1 : r.P, Text = r => r.Gp == 0 ? "–" : r.Player.Goalie ? Words.Pct(r.SavePct) : Words.N(r.P), Class = _ => "strong",
        };

        private static List<Column<ClassRow>> Columns()
        {
            string Skater(ClassRow r, double v) => r.Player.Goalie ? "" : r.Gp == 0 ? "–" : Words.N(v);
            return new List<Column<ClassRow>>
            {
                Named<ClassRow>(r => r.Player, r => r.Watched),
                Cells.Pos<ClassRow>(r => r.Player),
                Cells.Number<ClassRow>("Size", "Height, and weight in pounds", r => r.Player.Height * 1000 + r.Player.Weight, r => $"{Words.Height(r.Player.Height)}  {Words.N(r.Player.Weight)}", 88, 3),
                Cells.Written<ClassRow>("Plays for", "His club and its league", r => $"{r.Club}, {r.LeagueName}", 206),
                Cells.Number<ClassRow>("GP", "Games this season", r => r.Gp, r => r.Gp == 0 ? "–" : Words.N(r.Gp), 40),
                Cells.Number<ClassRow>("G", "Goals", r => r.Player.Goalie ? -1 : r.G, r => Skater(r, r.G), 34),
                Cells.Number<ClassRow>("A", "Assists", r => r.Player.Goalie ? -1 : r.A, r => Skater(r, r.A), 34),
                Points(),
                new Column<ClassRow> { Title = "OVR", Help = "How good he is now, once your scouts have seen him", Width = 48, By = r => r.Player.Scouted ? r.Player.Overall : -1, Text = r => r.Player.Scouted ? Words.N(r.Player.Overall) : "–", Class = r => r.Player.Scouted ? "strong " + Heat.Of(r.Player.Overall) : "soft" },
                new Column<ClassRow> { Title = "Grade", Help = "How good your scouts think he could get", Width = 58, Tags = true, By = r => r.Worth, Draw = (cell, r) => { if (r.Player.Scouted) cell.Pot(r.Player.Grade); else cell.Text("–", "soft"); } },
                Cells.Written<ClassRow>("Your scouts see", "", r => r.Player.Scouted ? Words.First(r.Player.Projection) : "Not watched yet", 188),
                new Column<ClassRow> { Title = "Sure", Help = "How sure your scouts are of him", Width = 50, By = r => r.Sure, Text = r => $"{Words.N(r.Sure * 100)}%", Class = r => OfSure(r.Sure) },
                Cells.Number<ClassRow>("CSS", "Central Scouting's ranking of the whole class", r => r.Rank is double k ? -k : -9999, r => r.Rank is double k ? Words.N(k) : "–", 46, style: "strong"),
                new Column<ClassRow> { Title = "+/−", Help = "Places up or down since Central Scouting's last list", Width = 44, By = r => r.Climbed, Text = r => r.Climbed == 0 ? "" : Words.Signed(r.Climbed), Class = r => Heat.OfGain(r.Climbed) },
                Cells.Written<ClassRow>("Style", "The kind of player he is", r => Words.Style(r.Player), 124, 2),
            };
        }

        internal static string OfSure(double sure) => sure >= 0.7 ? "hot-5" : sure >= 0.5 ? "hot-4" : sure >= 0.3 ? "hot-3" : sure >= 0.15 ? "hot-2" : "hot-1";

        private void Prospects(VisualElement list, string kind, IReadOnlyList<ClassRow> rows) =>
            Rows(list, new DataTable<ClassRow>(kind, Columns(), rows, r => r.Player.Id, (r, _) => Pressed(r.Player.Id), r => Data.Draft.MyList.Contains(r.Player.Id), "Grade"), r => r.Player.Id);

        private void Filter()
        {
            var panel = Frame.OpenAsk("Who to show");
            panel.AddToClassList("wide");
            void Pick<TV>(string label, (string Words, TV To)[] options, TV now, Action<TV> set) => panel.Pick(label, options.Select(o => o.Words).ToArray(), Math.Max(0, Array.FindIndex(options, o => Equals(o.To, now))), i =>
            {
                set(options[i].To);
                (At, Scroll) = (null, Vector2.zero);
                Frame.Reframe();
            });
            Pick("Position", Positions.Select((p, i) => (p, i)).ToArray(), _pos, v => _pos = v);
            Pick("Region", new[] { ("All", ""), ("W. Canada", "west"), ("Ontario", "ontario"), ("Quebec", "quebec"), ("USA", "usa"), ("Sweden", "sweden"), ("Finland", "finland"), ("Russia", "russia"), ("Central", "central") }, _region, v =>
            {
                (_region, _league) = (v, "");
                panel.schedule.Execute(Filter); // (its leagues are other ones)
            });
            if (_region != "")
            {
                var leagues = Data.Draft.Class.Where(r => r.RegionId == _region).Select(r => r.LeagueName).Distinct().OrderBy(x => x).ToList();
                if (leagues.Count > 1) Pick("League", leagues.Select(x => (x, x)).Prepend(("All", "")).ToArray(), _league, v => _league = v);
            }
            Pick("Only", new[] { ("Everybody", 0), ("Seen by your scouts", 1), ("Not seen yet", 2), ("Climbing", 3) }, _only, v => _only = v);
            var foot = panel.Box("ask-foot");
            foot.Press("Everybody", () =>
            {
                (_pos, _only, _region, _league, At) = (0, 0, "", "", null);
                Frame.Shut();
                Frame.Reframe();
            }, "solid");
            foot.Press("Done", () => Frame.Shut(), "solid first");
            Frame.LandOn("");
        }

        // ------------------------------------------------------------------ the player's list

        private void MyList(VisualElement list)
        {
            var d = Data.Draft;
            if (!d.On) list.Text("Your list is made at the draft: who you'd take, in order. If you aren't there to pick, the first one left on it is yours. Until then, keep an eye on prospects under Watching.", "dim wrap");
            else if (d.MyList.Count == 0) list.Text("Your list is empty. Open a prospect and press Put on my list. If time runs out on a pick, the first one left on it is yours; without one, your scouts choose.", "dim wrap");
            else
            {
                var rows = d.MyList.Select(id => d.Class.Find(r => r.Player.Id == id)).Where(r => r != null).Select(r => r!).ToList();
                var columns = Columns();
                // (It's in the player's own order, and stays in it.)
                foreach (var c in columns) (c.By, c.ByName) = (null, null);
                columns.Insert(0, new Column<ClassRow> { Title = "#", Width = 36, Place = true });
                foreach (var c in columns.Where(c => c.Title is "Style" or "+/−" or "Size" or "G" or "A")) c.Spare = 5;
                Rows(list, new DataTable<ClassRow>("my list", columns, rows, r => r.Player.Id, (r, _) => Pressed(r.Player.Id)), r => r.Player.Id);
            }
        }

        private void ListSheet(VisualElement side)
        {
            var d = Data.Draft;
            var at = d.MyList.IndexOf(Him);
            if (at < 0 || d.Class.Find(r => r.Player.Id == Him) is not { } r)
            {
                DraftMoves.Sheet(side, Frame, d, ref _shown);
                return;
            }
            side.Who(r.Player, $"{r.Club}, {r.LeagueName}. {(r.Player.Scouted ? $"Your scouts are {Words.N(r.Sure * 100)}% sure of him. " : "")}{(r.Rank is double k ? $"Central Scouting has him {Words.Place((int)k)}." : "")}");
            side.Text($"{Words.Place(at + 1)} on your list", "section spaced");
            void To(int place)
            {
                var ids = d.MyList.Where(id => id != Him).ToList();
                ids.Insert(place, Him);
                Relist(ids);
            }
            if (d.MyTurn) side.Press("Draft him", () => DraftMoves.Pick(Frame, r.Player), "solid first offer-make").name = "draft him";
            var foot = side.Box("side-foot");
            if (at > 0) foot.Press("Move up", () => To(at - 1), d.MyTurn ? "solid" : "solid first").name = "up";
            if (at < d.MyList.Count - 1) foot.Press("Move down", () => To(at + 1), "solid").name = "down";
            if (at > 1) foot.Press("To the top", () => To(0), "solid").name = "top";
            foot = side.Box("side-foot");
            foot.Press("Take him off", Opt, "solid").name = "off";
            foot.Press("Look at him", () => Frame.Go(new ProspectScreen(Him, Everybody)), "solid").name = "look";
        }

        // ------------------------------------------------------------------ who's gone

        private void AllTaken(VisualElement list)
        {
            var made = Data.Draft.Picks.Where(p => p.Player != null && (p.Mine || !_mineOnly)).ToList();
            if (made.Count == 0)
            {
                list.Text(_mineOnly && Data.Draft.Current > 0 ? "You haven't picked anybody yet." : "Nobody has been taken yet.", "dim");
                return;
            }
            PlayerInfo Of(PickRow p) => p.Player!;
            Rows(list, new DataTable<PickRow>("taken", new List<Column<PickRow>>
            {
                Cells.Number<PickRow>("Pick", "Overall", p => -p.Overall, p => Words.N(p.Overall), 50, style: "strong"),
                Cells.Number<PickRow>("Rd", "Round", p => -p.Round, p => Words.N(p.Round), 38),
                Cells.Team<PickRow>("Team", p => p.Team, 170),
                Cells.Written<PickRow>("From", "Whose pick it was", p => p.From == null ? "" : p.From.City, 130, 2, "soft"),
                Named<PickRow>(Of, _ => false, 184),
                Cells.Pos<PickRow>(Of),
                Cells.Number<PickRow>("Age", "", p => p.Age ?? 0, width: 44),
                Cells.Written<PickRow>("Played for", "His club and its league", p => $"{p.Club}, {p.LeagueName}", 200),
                new Column<PickRow> { Title = "OVR", Help = "How good he is now", Width = 54, By = p => Of(p).Scouted ? Of(p).Overall : -1, Text = p => Of(p).Scouted ? Words.N(Of(p).Overall) : "–", Class = p => Of(p).Scouted ? "strong " + Heat.Of(Of(p).Overall) : "soft" },
                Cells.Potential<PickRow>(Of),
                Cells.Written<PickRow>("Your scouts see", "", p => Of(p).Scouted ? Words.First(Of(p).Projection) : "Not watched", 184),
            }, made, p => Of(p).Id, (p, _) => Pressed(Of(p).Id), p => p.Mine, "Pick"), p => Of(p).Id);
        }

        // ------------------------------------------------------------------ beside it

        private int _shown = -1;
        private int _second;

        protected override void Sheet(VisualElement side)
        {
            if (_view == Mine) ListSheet(side);
            else if (_view == Scouts) ScoutSheet(side);
            else DraftMoves.Sheet(side, Frame, Data.Draft, ref _shown);
        }

        internal override void Tick(float dt)
        {
            if (DraftMoves.Ticked(Data.Draft, ref _second, _shown))
            {
                Frame.Tell();
                if (_view is Board or Watching or Taken) Beside();
            }
        }
    }

    /// <summary>What's said and done about the draft on each of its pages: where it stands, and the next move.</summary>
    internal static class DraftMoves
    {
        /// <summary>When the lottery's draw began to be shown, by the game's own clock. The last pick comes first, and the first two take longer.</summary>
        private static float _draw = -1;
        private static double Now => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        private static double? Left(DraftPage d) => d.Paused ?? (d.Deadline is double at ? Math.Max(0, at - Now) : (double?)null);
        private static string Time(double ms) => $"{(int)(ms / 60000)}:{(int)(ms / 1000) % 60:00}";

        private static int Drawn(DraftPage d)
        {
            if (_draw < 0) return d.Lottery.Count;
            var (at, n) = (UnityEngine.Time.realtimeSinceStartup - _draw - 1, d.Lottery.Count);
            var shown = 0;
            for (var i = n; i > 0 && at > 0; i--, shown++) at -= i <= 3 ? 2.5f : 0.9f;
            if (shown >= n) _draw = -1;
            return shown;
        }

        /// <summary>A second has gone by on the clock, or another ball is out.</summary>
        public static bool Ticked(DraftPage d, ref int second, int shown)
        {
            if (_draw >= 0) return Drawn(d) != shown;
            if (d.Deadline == null || d.Paused != null) return false;
            var now = (int)(Left(d)!.Value / 1000);
            if (now == second) return false;
            second = now;
            return true;
        }

        public static IEnumerable<(string Strong, string Soft, bool Warn)> Facts(DraftPage d)
        {
            if (d.On && !d.LotteryHeld) yield return ("", "The lottery comes first", false);
            else if (d.On && _draw >= 0) yield return ("", "The lottery is on", false);
            else if (d.On && d.Now is { } now)
            {
                yield return (Words.Place((int)now.Overall), now.Mine ? "overall pick, yours" : $"overall pick, {now.Team.City}", now.Mine);
                if (Left(d) is double left) yield return (Time(left), d.Paused != null ? "left, clock stopped" : "on the clock", now.Mine && left < 30000);
                if (!now.Mine && d.MyNext is { } next) yield return (Words.Place((int)next.Overall), "is your next", false);
            }
            var mine = d.Picks.Count > 0 ? d.Picks.Skip(d.Current).Count(p => p.Mine) : d.MyPicks.Count;
            if (!d.Over) yield return (Words.N(mine), d.Current > 0 ? "picks left" : mine == 1 ? "pick this year" : "picks this year", false);
            if (d.Watching > 0) yield return (Words.N(d.Watching), "watched", false);
            if (!d.On && !d.Over) yield return (d.Rankings, "central ranking", false);
        }

        /// <summary>What the league does next while it's on.</summary>
        public static (string Words, Action Act)? Next(LeagueView frame, DraftPage d) => !d.On || d.Over ? null
            : !d.LotteryHeld ? ("Hold the lottery", () => Lottery(frame, true))
            : d.MyTurn || d.MyNext == null ? ("Let your scouts finish it", () => Finish(frame, d))
            : ("To your next pick", () => frame.Do(frame.League.RunDraft(DraftMove.ToMe)));

        private static void Lottery(LeagueView frame, bool shown) => frame.Do(frame.League.RunDraft(DraftMove.Lottery), () => _draw = shown ? UnityEngine.Time.realtimeSinceStartup : -1);

        private static void Finish(LeagueView frame, DraftPage d)
        {
            var mine = d.Picks.Skip(d.Current).Count(p => p.Mine);
            void Do() => frame.Do(frame.League.RunDraft(DraftMove.Finish), () => frame.Say("The draft is over. The week to keep your own men begins."));
            if (mine == 0) Do();
            else frame.Sure("Let your scouts finish it?", $"You have {Words.Some(mine, "pick")} left. They take whoever is first on your list, and then whoever they like best.", "Finish the draft", Do);
        }

        public static void Pick(LeagueView frame, PlayerInfo p) => frame.Do(frame.League.MakePick(p.Id), () =>
        {
            frame.Say($"{p.Name} is yours.");
            frame.Tab("Draft");
        });

        /// <summary>The order, who has taken whom, and what can be done about it; or the lottery, before that's known.</summary>
        public static void Sheet(VisualElement side, LeagueView frame, DraftPage d, ref int shown)
        {
            shown = Drawn(d);
            if (d.On && (!d.LotteryHeld || _draw >= 0))
            {
                Balls(side, frame, d, shown);
                return;
            }
            if (d.Picks.Count == 0)
            {
                Before(side, d);
                return;
            }
            var now = d.Now;
            side.Text(d.Over ? "Your picks" : "Picking now", "side-title");
            if (d.Over || now == null)
            {
                foreach (var p in d.Picks.Where(p => p.Mine)) Row(side, p, false);
                if (!d.Picks.Any(p => p.Mine)) side.Text("You had none.", "who-text soft");
                return;
            }
            var time = Left(d) is double left ? $", {Time(left)} left" : "";
            side.Text($"Round {Words.N(now.Round)}. {(now.Mine ? "You're" : now.Team.City + " is")} on the clock{time}.{(d.Paused != null ? " It's stopped." : "")}", "who-text");
            if (now.Mine) side.Text("Open a prospect to draft him.", "who-text soft");
            var next = Next(frame, d);
            if (!now.Mine && next != null) side.Press(next.Value.Words, next.Value.Act, "solid offer-make").name = "next pick";
            var foot = side.Box("side-foot");
            if (!d.Started) foot.Press("Start the clock", () => frame.Do(frame.League.RunDraft(DraftMove.Start)), "solid").name = "clock";
            else if (d.Deadline != null) foot.Press(d.Paused != null ? "Start the clock" : "Stop the clock", () => frame.Do(frame.League.RunDraft(d.Paused != null ? DraftMove.Resume : DraftMove.Pause)), "solid").name = "clock";
            if (d.MyNext != null) foot.Press("Finish it", () => Finish(frame, d), "solid").name = "finish";
            if (!now.Mine && frame.Overview?.MyTeam != null) foot.Press("Trade for it", () => frame.Go(TradesScreen.With(frame.League, now.Team.Id)), "solid").name = "trade";
            var from = Math.Max(0, d.Current - 3);
            var round = -1.0;
            foreach (var p in d.Picks.Skip(from).Take(22))
            {
                if (p.Round != round && round > 0) side.Text($"Round {Words.N(p.Round)}", "section spaced");
                round = p.Round;
                Row(side, p, p == now);
            }
        }

        private static void Row(VisualElement side, PickRow p, bool now)
        {
            var row = side.Box("pick-row" + (now ? " now" : "") + (p.Mine ? " mine" : ""));
            row.Text(Words.N(p.Overall), "pick-no");
            row.Text(p.Team.City, "pick-team").tooltip = p.From == null ? "" : $"Was {p.From.City}'s";
            row.Text(p.Player != null ? $"{p.Player.LastName}, {p.Player.Pos}" : p.Mine ? "Yours" : p.From != null ? $"from {p.From.Abbr}" : "", "pick-took");
        }

        private static void Before(VisualElement side, DraftPage d)
        {
            side.Text($"The {Words.N(d.Season)} draft", "side-title");
            side.Text(d.Over ? "It's over." : $"It's held after the Final. Central Scouting ranks the class every two weeks: this is its {(d.Rankings == "Preliminary" ? "first list" : d.Rankings == "Final" ? "last list" : d.Rankings.ToLowerInvariant())}.", "who-text");
            side.Text("Your picks", "section spaced");
            if (d.MyPicks.Count == 0) side.Text("You've traded them all.", "who-text soft");
            foreach (var (round, from) in d.MyPicks) side.Said($"{Words.Place((int)round)} round", from == null ? "" : $"{from.City}'s");
            var best = d.Class.Where(r => r.Rank != null).OrderBy(r => r.Rank).Take(10).ToList();
            if (best.Count > 0) side.Text("Central Scouting's ten", "section spaced");
            foreach (var r in best)
            {
                var row = side.Box("pick-row");
                row.Text(Words.N(r.Rank!.Value), "pick-no");
                row.Text(r.Player.Name, "pick-team");
                row.Text(r.Climbed == 0 ? r.Player.Pos : $"{r.Player.Pos}  {Words.Signed(r.Climbed)}", "pick-took " + Heat.OfGain(r.Climbed));
            }
            var up = d.Class.Where(r => r.Climbed > 0).OrderByDescending(r => r.Climbed).Take(5).ToList();
            if (up.Count > 0) side.Text("Climbing", "section spaced");
            foreach (var r in up) side.Said(r.Player.Name, $"{Words.N(r.Before!.Value)} to {Words.N(r.Rank!.Value)}", "gain");
        }

        /// <summary>The lottery: the odds, and then where each team picks, the last first.</summary>
        private static void Balls(VisualElement side, LeagueView frame, DraftPage d, int shown)
        {
            side.Text("The lottery", "side-title");
            side.Text(d.LotteryHeld ? "The draw is on, from the last pick to the first." : "The teams that missed the playoffs draw for the first picks. The worse the season, the better the odds.", "who-text");
            if (d.LotteryHeld) side.Press("Show it all", () =>
            {
                _draw = -1;
                frame.Reframe();
            }, "solid offer-make").name = "show all";
            else
            {
                side.Press("Watch the draw", () => Lottery(frame, true), "solid offer-make").name = "draw";
                side.Press("Only the result", () => Lottery(frame, false), "solid offer-make").name = "result";
            }
            var head = side.Box("pick-row head");
            head.Text("", "pick-no");
            head.Text("Team", "pick-team");
            head.Text("Odds", "pick-took");
            if (!d.LotteryHeld)
            {
                foreach (var ((team, odds, _, owner), i) in d.Lottery.Select((x, i) => (x, i)))
                {
                    var row = side.Box("pick-row" + ((owner ?? team).Id == frame.Overview?.MyTeam?.Id ? " mine" : ""));
                    row.Text($"{i + 1}", "pick-no");
                    row.Text(owner == null ? team.City : $"{team.City}, to {owner.Abbr}", "pick-team");
                    row.Text($"{odds:0.0}%", "pick-took");
                }
                return;
            }
            var n = d.Lottery.Count;
            foreach (var x in d.Lottery.OrderBy(x => x.Pick))
            {
                var known = x.Pick > n - shown;
                var row = side.Box("pick-row" + (known && (x.Owner ?? x.Team).Id == frame.Overview?.MyTeam?.Id ? " mine" : ""));
                row.Text($"{x.Pick}", "pick-no");
                row.Text(!known ? "" : x.Owner == null ? x.Team.City : $"{x.Team.City}, to {x.Owner.Abbr}", "pick-team");
                row.Text(known ? $"{x.Odds:0.0}%" : "", "pick-took");
            }
        }
    }
}
