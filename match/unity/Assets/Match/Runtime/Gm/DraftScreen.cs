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

    /// <summary>
    /// The coming draft: its class all season, the player's list and the order while it's held, Central Scouting's rankings, and the scouts who
    /// watch it. The website's draft room and scouting page. While the draft is on, whose pick it is stands over every view.
    /// </summary>
    public sealed partial class DraftScreen : DraftRoom<DraftData>
    {
        public static readonly string[] Views = { "The board", "My list", "Watching", "Draft order", "Central Scouting", "Scouts" };
        private const int Board = 0, Mine = 1, Watching = 2, Order = 3, Central = 4, Scouts = 5;
        private static int _view;

        private static int _pos, _only;
        private static string _region = "", _league = "";

        public override string Title => "Draft";
        public override string Tab => "Draft";
        public override void Turn(int by) => Show(Mathf.Clamp(_view + by, 0, Views.Length - 1));
        public override string Press => _what != "" ? "Select" : _view switch { Scouts => "Send him", Order => "Open", _ => "His page" };
        public override (string Words, Action Act)? Moves => Data == null ? null : DraftMoves.Next(Frame, Data.Draft);

        protected override async Task<DraftData> Read(ILeague league) => new DraftData
        {
            Draft = await league.Draft().ConfigureAwait(false), Scouts = _view == Scouts ? await league.Scouts().ConfigureAwait(false) : null,
        };

        public void Show(int view)
        {
            if (view == _view) return;
            (_view, At, Scroll) = (view, null, Vector2.zero);
            Close(false);
            if (view == Scouts && Data?.Scouts == null) Frame.Again();
            else Frame.Reframe();
        }

        public override IEnumerable<(string Strong, string Soft, bool Warn)> Facts => DraftMoves.Facts(Data.Draft, true);

        internal override void Draw(VisualElement into)
        {
            Begin();
            var d = Data.Draft;
            _strip = null;
            if (d.On && !d.Over) DrawStrip(_strip = into.Box("roster draft-now"));
            var sheet = into.Box("roster");
            sheet.Views(Views, _view, Show);
            switch (_view)
            {
                case Board: TheBoard(sheet); break;
                case Mine: MyList(sheet); break;
                case Watching:
                    if (d.Watching == 0) sheet.Text("You're watching nobody yet. Press Watch beside a prospect on the board, and he's kept here all season.", "dim wrap");
                    else Prospects(sheet, "prospects", d.Class.Where(r => r.Watched).ToList());
                    break;
                case Order: TheOrder(sheet); break;
                case Central: Rankings(sheet); break;
                default:
                    if (Data.Scouts != null) Staff(sheet);
                    break;
            }
        }

        // ------------------------------------------------------------------ the clock, or the lottery

        private VisualElement? _strip;
        private Label? _time;
        private int _shown = -1, _second;

        private void DrawStrip(VisualElement strip) => _time = DraftMoves.Strip(strip, Frame, Data.Draft, out _shown);

        internal override void Tick(float dt)
        {
            if (_strip == null || !DraftMoves.Ticked(Data.Draft, ref _second, _shown)) return;
            if (_time != null)
            {
                DraftMoves.Tell(_time, Data.Draft);
                return;
            }
            // (Another ball is out.)
            var at = _strip.focusController?.focusedElement is Button b && _strip.Contains(b) ? b.name : null;
            if (!DraftMoves.Drawing)
            {
                Frame.Redraw();
                return;
            }
            _strip.Clear();
            DrawStrip(_strip);
            if (at != null) (_strip.Query<Button>().ToList().Find(x => x.name == at) ?? _strip.Q<Button>())?.Focus();
        }

        // ------------------------------------------------------------------ the class

        private bool Fits(ClassRow r) =>
            Plays(r.Player, _pos) && (_region == "" || r.RegionId == _region) && (_league == "" || r.LeagueName == _league) && _only switch { 1 => r.Player.Scouted, 2 => !r.Player.Scouted, 3 => r.Climbed >= 3, 4 => r.FollowedBy.Count > 0, _ => true };

        internal static Column<T> Named<T>(Func<T, PlayerInfo> of, Func<T, bool> watched, int width = 176, Func<T, IReadOnlyList<string>>? followed = null) => new Column<T>
        {
            Title = "Name", Help = followed == null ? "" : "★ you're watching him, F a scout of yours is following him", Width = width, Left = true, ByName = r => $"{of(r).LastName} {of(r).FirstName}",
            Draw = (cell, r) =>
            {
                cell.Text(of(r).Name, "cell-name");
                if (watched(r)) cell.Add(new Label("★") { tooltip = "You're watching him" }, "cell-star");
                if (followed?.Invoke(r) is { Count: > 0 } by) cell.Add(new Label("F") { tooltip = $"{string.Join(" and ", by)} {(by.Count == 1 ? "is" : "are")} following him" }, "cell-star");
            },
        };

        /// <summary>Where Central Scouting has him, and how far that is from its last list.</summary>
        private static Column<ClassRow> Ranked() => new Column<ClassRow>
        {
            Title = "CSS", Help = "Central Scouting's ranking of the whole class, and the change since its last list", Width = 84, Left = true, By = r => r.Rank is double k ? -k : -9999,
            Draw = (cell, r) =>
            {
                if (r.Rank is not double k)
                {
                    cell.Text("–", "soft");
                    return;
                }
                (cell.pickingMode, cell.tooltip) = (PickingMode.Position, $"{Words.Place((int)k)} overall, {Words.Place((int)(r.InList ?? 0))} of the {ListName(r.List)}");
                cell.Text(Words.N(k), "cell-plain strong");
                Climbed(cell, r);
            },
        };

        private static void Climbed(VisualElement cell, ClassRow r)
        {
            var box = cell.Box("moved");
            if (r.Climbed == 0) return;
            box.Add(new Heat.Arrow(r.Climbed > 0), "moved-by " + Heat.OfGain(r.Climbed));
            box.Text(Words.N(Math.Abs(r.Climbed)), "moved-text " + Heat.OfGain(r.Climbed));
        }

        internal static string ListName(string list) => list switch { "NA skaters" => "North American skaters", "Intl skaters" => "international skaters", "NA goalies" => "North American goalies", "Intl goalies" => "international goalies", _ => list };

        private static Column<ClassRow> Overall() => new Column<ClassRow>
        {
            Title = "OVR", Help = "How good he is now, once your scouts have seen him", Width = 48, By = r => r.Player.Scouted ? r.Player.Overall : -1, Text = r => r.Player.Scouted ? Words.N(r.Player.Overall) : "?", Class = r => r.Player.Scouted ? "strong" : "soft",
        };

        private static Column<ClassRow> Grade() => new Column<ClassRow>
        {
            Title = "Grade", Help = "How good your scouts think he could get", Width = 56, Tags = true, By = r => r.Worth, Draw = (cell, r) => { if (r.Player.Scouted) cell.Pot(r.Player.Grade); else cell.Text("?", "soft"); },
        };

        private static Column<ClassRow> Projection() => Cells.Written<ClassRow>("Projection", "What your scouts see in him", r => r.Player.Scouted ? Words.First(r.Player.Projection) : "Not scouted", 188);
        private static Column<ClassRow> Sure() => new Column<ClassRow> { Title = "Sure", Help = "How sure your scouts are of him", Width = 50, By = r => r.Sure, Text = r => $"{Words.N(r.Sure * 100)}%", Class = r => OfSure(r.Sure) };
        private static Column<ClassRow> Position() => new Column<ClassRow> { Title = "Pos", Help = "Every position he plays, his best first", Width = 74, Left = true, ByName = r => r.Player.Positions, Text = r => r.Player.Positions };

        private static List<Column<ClassRow>> Columns()
        {
            static string Per(ClassRow r) => r.Player.Goalie || r.Gp == 0 ? "–" : (r.P / r.Gp).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
            return new List<Column<ClassRow>>
            {
                Named<ClassRow>(r => r.Player, r => r.Watched, 170, r => r.FollowedBy),
                Position(),
                Cells.Number<ClassRow>("Age", "On draft day", r => r.Age, width: 40),
                Cells.Number<ClassRow>("Ht", "Height", r => r.Player.Height, r => Words.Height(r.Player.Height), 48, 3),
                Cells.Number<ClassRow>("Wt", "Weight in pounds", r => r.Player.Weight, width: 42, spare: 3),
                Cells.Written<ClassRow>("Nat", "Nationality", r => r.Player.Nationality, 46, 5),
                Cells.Written<ClassRow>("League", "", r => r.LeagueName, 112),
                Cells.Written<ClassRow>("Club", "", r => r.Club, 142),
                Cells.Number<ClassRow>("GP", "Games this season", r => r.Gp, width: 38),
                Cells.Number<ClassRow>("G", "Goals. For a goalie, wins", r => r.Player.Goalie ? r.W : r.G, width: 34),
                Cells.Number<ClassRow>("A", "Assists. For a goalie, his save percentage", r => r.Player.Goalie ? r.SavePct ?? -1 : r.A, r => r.Player.Goalie ? Words.Pct(r.SavePct) : Words.N(r.A), 48),
                Cells.Number<ClassRow>("P", "Points", r => r.Player.Goalie ? -1 : r.P, r => r.Player.Goalie ? "–" : Words.N(r.P), 38, style: "strong"),
                Cells.Number<ClassRow>("P/GP", "Points a game", r => r.Player.Goalie || r.Gp == 0 ? -1 : r.P / r.Gp, Per, 54, 2),
                Overall(), Grade(), Ranked(), Projection(), Sure(),
                Cells.Written<ClassRow>("Style", "The kind of player he is", r => Words.Style(r.Player), 112, 4),
            };
        }

        internal static string OfSure(double sure) => sure >= 0.7 ? "hot-5" : sure >= 0.5 ? "hot-4" : sure >= 0.3 ? "hot-3" : sure >= 0.15 ? "hot-2" : "hot-1";

        /// <summary>What can be done about a prospect: take him if it's our turn, put him on the list while the draft is on, and watch him all year.</summary>
        private IEnumerable<RowAct> Does(ClassRow r)
        {
            var d = Data.Draft;
            var p = r.Player;
            if (Frame.Overview?.MyTeam == null) yield break;
            if (d.MyTurn) yield return new RowAct("Draft", () => DraftMoves.Pick(Frame, p)) { Main = true, Help = $"Take {p.Name} with this pick" };
            else if (d.On && !d.Over) yield return Listing(d.MyList, p.Id, Relist);
            yield return r.Watched ? new RowAct("Watched", () => Frame.Do(Frame.League.WatchProspect(p.Id, false))) { On = true, Help = "Press to stop watching him" }
                : new RowAct("Watch", () => Frame.Do(Frame.League.WatchProspect(p.Id, true))) { Help = "Keep him under Watching" };
        }

        private void Relist(IReadOnlyList<string> ids) => Frame.Do(Frame.League.SetDraftList(ids));

        private static void Look(LeagueView frame, string id, IReadOnlyList<ClassRow> shown) => frame.Go(new ProspectScreen(id, shown.Select(r => r.Player.Id).ToList()));

        private void Prospects(VisualElement sheet, string kind, IReadOnlyList<ClassRow> rows)
        {
            var columns = Columns();
            columns.Add(Acts<ClassRow>(Data.Draft.On && !Data.Draft.Over ? 182 : 104, r => r.Player.Id, Does));
            Put(sheet, new DataTable<ClassRow>(kind, columns, rows, r => r.Player.Id, (r, shown) => Look(Frame, r.Player.Id, shown), r => Data.Draft.MyList.Contains(r.Player.Id), "Grade"));
        }

        private static readonly (string Words, string Id)[] Regions =
        {
            ("All regions", ""), ("Western Canada", "west"), ("Ontario", "ontario"), ("Quebec & Maritimes", "quebec"), ("United States", "usa"), ("Sweden", "sweden"), ("Finland", "finland"), ("Russia", "russia"), ("Central Europe", "central"),
        };

        private void TheBoard(VisualElement sheet)
        {
            var d = Data.Draft;
            if (d.Class.Count == 0)
            {
                sheet.Text(d.Over ? "This draft is over. The next class is known when the season begins." : "Nobody is known yet.", "dim");
                return;
            }
            var chips = Chips(sheet);
            PositionChips(chips, _pos, v => _pos = v);
            chips.Box("draft-gap");
            Chip(chips, Regions.First(r => r.Id == _region).Words, _region != "", () => OneOf("Which region?", Regions, _region, v =>
            {
                (_region, _league) = (v, "");
                Afresh();
            }), "Only prospects who play in one region");
            var leagues = d.Class.Where(r => r.RegionId == _region).Select(r => r.LeagueName).Distinct().OrderBy(x => x).ToList();
            if (leagues.Count > 1) Chip(chips, _league == "" ? "All leagues" : _league, _league != "", () => OneOf("Which league?", leagues.Select(x => (x, x)).Prepend(("All leagues", "")).ToList(), _league, v =>
            {
                _league = v;
                Afresh();
            }));
            chips.Box("draft-gap");
            void Only(string words, int which) => Chip(chips, words, _only == which, () =>
            {
                _only = _only == which ? 0 : which;
                Afresh();
            });
            Only("Scouted only", 1);
            Only("Not scouted", 2);
            Only("Climbing", 3);
            if (d.Class.Any(r => r.FollowedBy.Count > 0) || _only == 4) Only("Followed", 4);
            chips.Box("apart");
            var rows = d.Class.Where(Fits).ToList();
            chips.Text($"{Words.Some(rows.Count, "prospect")}, {rows.Count(r => r.Player.Scouted)} scouted", "bar-words soft");
            sheet.Text("Prospects where your scouts have been show a grade and how sure they are of it. The rest are only names and numbers, and other teams saw things differently.", "draft-note");
            if (rows.Count == 0) sheet.Text("Nobody like that.", "dim");
            else Prospects(sheet, "prospects", rows);
        }

        // ------------------------------------------------------------------ the player's list

        private void MyList(VisualElement sheet)
        {
            var d = Data.Draft;
            if (!d.On) sheet.Text("Your list is made at the draft: who you'd take, in order. If you aren't there to pick, the first one left on it is yours. Until then, keep an eye on prospects under Watching.", "dim wrap");
            else if (d.MyList.Count == 0) sheet.Text("Your list is empty. Press + List beside a prospect on the board. If time runs out on a pick, the first one left on it is yours; without one, your scouts choose.", "dim wrap");
            else
            {
                sheet.Text("If time runs out on your pick, you get the first one left on this list.", "draft-note");
                var columns = Columns();
                // (It's in the player's own order, and stays in it.)
                foreach (var c in columns) (c.By, c.ByName) = (null, null);
                foreach (var c in columns.Where(c => c.Title is "P/GP" or "G" or "A")) c.Spare = 1;
                columns.Insert(0, new Column<ClassRow> { Title = "#", Width = 34, Place = true });
                IEnumerable<RowAct> Can(ClassRow r) => (d.MyTurn ? Does(r).Take(1) : Array.Empty<RowAct>()).Concat(Moving(d.MyList, r.Player.Id, Relist));
                columns.Add(Acts<ClassRow>(d.MyTurn ? 332 : 260, r => r.Player.Id, Can));
                var rows = d.MyList.Select(id => d.Class.Find(r => r.Player.Id == id)).Where(r => r != null).Select(r => r!).ToList();
                Put(sheet, new DataTable<ClassRow>("my list", columns, rows, r => r.Player.Id, (r, shown) => Look(Frame, r.Player.Id, shown)));
            }
        }

        // ------------------------------------------------------------------ the order, and who's gone

        private const int Taken = 8, Yours = 9, Lottery = 10;
        /// <summary>A round, 0 for the one that's on, or one of those.</summary>
        private static int _which;

        private void TheOrder(VisualElement sheet)
        {
            var d = Data.Draft;
            if (d.Picks.Count == 0)
            {
                sheet.Text($"The {Words.N(d.Season)} draft is held after the Final. The teams that miss the playoffs draw for the first picks, and the order is known then.", "dim wrap");
                sheet.Text("Your picks", "section draft-title");
                if (d.MyPicks.Count == 0) sheet.Text("You've traded them all.", "dim");
                var mine = sheet.Box("draft-picks");
                foreach (var (round, from) in d.MyPicks) mine.Said($"{Words.Place((int)round)} round", from == null ? "Your own" : $"{from.City}'s");
                return;
            }
            if (DraftMoves.Drawing)
            {
                sheet.Text("The lottery is on. The order is here once it's drawn.", "dim");
                return;
            }
            var now = d.Over ? null : d.Now;
            var rounds = (int)d.Picks.Max(p => p.Round);
            var which = _which == 0 || _which == Lottery && d.Lottery.Count == 0 ? (int)(now?.Round ?? 1) : _which;
            var chips = Chips(sheet);
            void One(string words, int k) => Chip(chips, words, which == k, () =>
            {
                _which = k;
                Afresh();
            });
            for (var i = 1; i <= rounds; i++) One($"Round {i}", i);
            chips.Box("draft-gap");
            One("Taken", Taken);
            One("Yours", Yours);
            if (d.Lottery.Count > 0) One("The lottery", Lottery);
            if (which == Lottery)
            {
                DraftMoves.Balls(sheet, Frame, d, DraftMoves.Shown(d));
                return;
            }
            var rows = d.Picks.Where(p => which switch { Taken => p.Player != null, Yours => p.Mine, _ => p.Round == which }).ToList();
            if (rows.Count == 0)
            {
                sheet.Text(which == Yours ? "You have no picks in this draft." : "Nobody has been taken yet.", "dim");
                return;
            }
            PlayerInfo? Of(PickRow p) => p.Player;
            void Trade(PickRow p) => Frame.Go(TradesScreen.For(Frame.League, p.Team.Id, p.Key));
            bool Theirs(PickRow p) => !d.Over && p.Player == null && !p.Mine && Frame.Overview?.MyTeam != null;
            var columns = new List<Column<PickRow>>
            {
                Cells.Number<PickRow>("Pick", "Overall", p => -p.Overall, p => Words.N(p.Overall), 54, style: "strong"),
                Cells.Number<PickRow>("Rd", "Round", p => -p.Round, p => Words.N(p.Round), 40),
                Cells.Team<PickRow>("Team", p => p.Team, 190),
                Cells.Written<PickRow>("From", "Whose pick it was", p => p.From == null ? "" : p.From.City, 140, 2, "soft"),
                new Column<PickRow> { Title = "Name", Width = 210, Left = true, ByName = p => p.Player == null ? "~" : $"{p.Player.LastName} {p.Player.FirstName}", Text = p => p.Player?.Name ?? (p == now ? "On the clock" : "–"), Class = p => p.Player != null || p == now ? "strong" : "soft" },
                Cells.Over<PickRow, PlayerInfo>(Cells.Pos<PlayerInfo>(x => x), Of),
                Cells.Number<PickRow>("Age", "", p => p.Age ?? 0, p => p.Age is double a ? Words.N(a) : "", 46),
                Cells.Written<PickRow>("Played for", "His club and its league", p => p.Player == null ? "" : $"{p.Club}, {p.LeagueName}", 230, 1),
                Cells.Over<PickRow, PlayerInfo>(new Column<PlayerInfo> { Title = "OVR", Help = "How good he is now", Width = 54, By = x => x.Scouted ? x.Overall : -1, Text = x => x.Scouted ? Words.N(x.Overall) : "?", Class = x => x.Scouted ? "strong" : "soft" }, Of),
                Cells.Over<PickRow, PlayerInfo>(Cells.Potential<PlayerInfo>(x => x), Of),
                Cells.Over<PickRow, PlayerInfo>(Cells.Written<PlayerInfo>("Projection", "What your scouts see in him", x => x.Scouted ? Words.First(x.Projection) : "Not scouted", 188), Of),
                Acts<PickRow>(104, p => $"pick {p.Overall}", p => Theirs(p) ? new[] { new RowAct("Trade for", () => Trade(p)) { Help = $"Open a trade with {p.Team.City} with this pick in it" } } : Array.Empty<RowAct>()),
            };
            Put(sheet, new DataTable<PickRow>("draft order", columns, rows, p => $"pick {p.Overall}", (p, shown) =>
            {
                if (p.Player != null) Frame.OpenPlayer(p.Player.Id, shown.Where(x => x.Player != null).Select(x => x.Player!.Id).ToList());
                else if (Theirs(p)) Trade(p);
            }, p => p.Mine, style: p => p == now ? "cut" : ""));
        }

        // ------------------------------------------------------------------ Central Scouting

        private static bool _byList;

        /// <summary>The whole ranking, or its four lists, side by side.</summary>
        private void Rankings(VisualElement sheet)
        {
            var d = Data.Draft;
            var ranked = d.Class.Where(r => r.Rank != null).OrderBy(r => r.Rank).ToList();
            var chips = Chips(sheet);
            foreach (var (words, by) in new[] { ("Overall ranking", false), ("By list", true) })
                Chip(chips, words, _byList == by, () =>
                {
                    _byList = by;
                    Afresh();
                });
            chips.Text(d.Rankings == "Final" ? "The final rankings" : $"{(d.Rankings == "Preliminary" ? "The preliminary list" : d.Rankings)}{(d.RankedOn is double on ? $", published {Words.Date(Frame.Overview!.Season, on)}" : "")}", "bar-words soft");
            sheet.Text("The league's own scouts rank everybody, the same list for all 32 teams, every two weeks through the season. They see every league but aren't perfect: yours can know better where they've spent time.", "draft-note");
            if (ranked.Count == 0)
            {
                sheet.Text("Nobody is ranked yet.", "dim");
                return;
            }
            const int Long = 32;
            var lists = _byList
                ? new[] { "NA skaters", "Intl skaters", "NA goalies", "Intl goalies" }.Select(l => (Words.First(ListName(l)), ranked.Where(r => r.List == l).OrderBy(r => r.InList).Take(Long * 2).ToList())).ToList()
                : Enumerable.Range(0, 4).Select(i => ($"{i * Long + 1} to {(i + 1) * Long}", ranked.Skip(i * Long).Take(Long).ToList())).ToList();
            var row = sheet.Box("draft-lists");
            foreach (var (heading, men) in lists)
            {
                var one = row.Box("draft-list");
                if (men.Count == 0) continue;
                var table = new DataTable<ClassRow>("central", new List<Column<ClassRow>>
                {
                    new Column<ClassRow> { Title = "#", Width = 38, Text = r => Words.N((_byList ? r.InList : r.Rank) ?? 0), Class = _ => "strong" },
                    new Column<ClassRow> { Title = "+/−", Help = "Places up or down since the last list", Width = 48, Draw = Climbed },
                    new Column<ClassRow> { Title = "Name", Heading = heading, Width = 182, Left = true, Text = r => r.Player.Name },
                    new Column<ClassRow> { Title = "Pos", Width = 40, Left = true, Text = r => r.Player.Pos, Class = _ => "soft" },
                    new Column<ClassRow> { Title = "League", Width = 74, Left = true, Spare = 1, Text = r => r.LeagueName.Split(' ')[0], Class = _ => "soft" },
                }, men, r => r.Player.Id, (r, _) => Look(Frame, r.Player.Id, ranked), r => r.Watched);
                one.Add(table, "");
                if (At != null) table.Reach(At);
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

        /// <param name="told">Whose pick it is stands on the page already.</param>
        public static IEnumerable<(string Strong, string Soft, bool Warn)> Facts(DraftPage d, bool told = false)
        {
            if (told && d.On)
            {
                if (d.LotteryHeld && d.Now is { Mine: false } && d.MyNext is { } mineNext) yield return (Words.Place((int)mineNext.Overall), "is your next pick", false);
            }
            else if (d.On && !d.LotteryHeld) yield return ("", "The lottery comes first", false);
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
            : d.MyTurn || d.MyNext == null ? ("Sim the rest of the draft", () => Finish(frame, d))
            : ("Skip to your next pick", () => frame.Do(frame.League.RunDraft(DraftMove.ToMe)));

        private static void Lottery(LeagueView frame, bool shown) => frame.Do(frame.League.RunDraft(DraftMove.Lottery), () => _draw = shown ? UnityEngine.Time.realtimeSinceStartup : -1);

        private static void Finish(LeagueView frame, DraftPage d)
        {
            var mine = d.Picks.Skip(d.Current).Count(p => p.Mine);
            void Do() => frame.Do(frame.League.RunDraft(DraftMove.Finish), () => frame.Say("The draft is over. The week to keep your own men begins."));
            if (mine == 0) Do();
            else frame.Sure("Sim the rest of the draft?", $"You have {Words.Some(mine, "pick")} left. They take whoever is first on your list, and then whoever they like best.", "Finish the draft", Do);
        }

        public static void Pick(LeagueView frame, PlayerInfo p) => frame.Do(frame.League.MakePick(p.Id), () =>
        {
            frame.Say($"{p.Name} is yours.");
            frame.Tab("Draft");
        });

        internal static int Shown(DraftPage d) => Drawn(d);
        internal static bool Drawing => _draw >= 0;

        /// <summary>The time left, said again every second.</summary>
        public static void Tell(Label time, DraftPage d)
        {
            var left = Left(d);
            time.text = left is double ms ? Time(ms) : "";
            time.EnableInClassList("warn", left < 30000 && d.Paused == null);
        }

        /// <summary>Whose pick it is and the time they have, with what moves the draft on; or the lottery, before that. Returns where the time is, if it runs.</summary>
        public static Label? Strip(VisualElement strip, LeagueView frame, DraftPage d, out int shown)
        {
            shown = Drawn(d);
            if (!d.LotteryHeld || _draw >= 0)
            {
                Balls(strip, frame, d, shown);
                return null;
            }
            if (d.Now is not { } now) return null;
            var row = DraftRoom<DraftData>.OnTheClock(strip, now, "");
            Label? time = null;
            if (d.Deadline != null)
            {
                var clock = row.Box("draft-time");
                time = clock.Text("", "draft-left");
                clock.Text(d.Paused != null ? "Paused" : "left", "who-text soft");
                Tell(time, d);
            }
            else row.Text(d.Started ? "The clock is stopped." : "Each pick gets 3 minutes once the clock starts.", "who-text soft");
            row.Box("apart");
            var next = Next(frame, d);
            var mayMove = frame.Overview?.CanAdvance == true;
            if (mayMove)
            {
                if (!d.Started) row.Press("Start the draft", () => frame.Do(frame.League.RunDraft(DraftMove.Start)), "solid").name = "clock";
                else if (d.Deadline != null) row.Press(d.Paused != null ? "Resume" : "Pause", () => frame.Do(frame.League.RunDraft(d.Paused != null ? DraftMove.Resume : DraftMove.Pause)), "solid").name = "clock";
                if (!now.Mine && d.MyNext != null && next != null) row.Press(next.Value.Words, next.Value.Act, "solid first").name = "next pick";
                row.Press("Sim the rest", () => Finish(frame, d), "solid").name = "finish";
            }
            if (!now.Mine && frame.Overview?.MyTeam != null) row.Press("Trade for this pick", () => frame.Go(TradesScreen.For(frame.League, now.Team.Id, now.Key)), "solid").name = "trade";
            strip.Text((d.Current == 0 && d.Lottery.Count > 0 ? $"The lottery is drawn. {Winners(d)} " : "") + (now.Mine ? "Press Draft beside a prospect. If you run out of time, you get the first one left on your list, or your scouts' pick." : "Trades stay open all draft long, picks included."), "draft-note");
            return time;
        }

        /// <summary>The lottery: the odds, and then where each team picks, the last first.</summary>
        public static void Balls(VisualElement into, LeagueView frame, DraftPage d, int shown)
        {
            var n = d.Lottery.Count;
            var live = _draw >= 0;
            var head = into.Box("draft-clock");
            var words = head.Box("draft-who wide");
            words.Text("Draft lottery", "draft-team");
            words.Text(!d.LotteryHeld ? $"The {n} teams that missed the playoffs are in the draw. Two picks are drawn; a winner can move up at most 10 spots, and everyone else keeps their order."
                : live ? shown == 0 ? "The draw is under way…" : n - shown == 1 ? "And the first overall pick goes to…" : n - shown == 2 ? "The second pick goes to…" : $"Pick {n - shown}…"
                : Winners(d), "who-text");
            if (live) head.Press("Show it all", () =>
            {
                _draw = -1;
                frame.Reframe();
            }, "solid first").name = "show all";
            else if (!d.LotteryHeld && frame.Overview?.CanAdvance == true)
            {
                head.Press("Watch the draw", () => Lottery(frame, true), "solid first").name = "draw";
                head.Press("Sim the lottery", () => Lottery(frame, false), "solid").name = "result";
            }
            // (Down one column and then the other.)
            var two = into.Box("draft-balls");
            var halves = new[] { two.Box("draft-half"), two.Box("draft-half") };
            var teams = d.Lottery.Select((x, i) => (x, Seed: i + 1)).ToList();
            if (d.LotteryHeld) teams = teams.OrderBy(t => t.x.Pick).ToList();
            for (var i = 0; i < teams.Count; i++)
            {
                var ((team, odds, pick, owner), seed) = teams[i];
                var known = !d.LotteryHeld || pick > n - shown;
                var mine = known && (owner ?? team).Id == frame.Overview?.MyTeam?.Id;
                var row = halves[i < (teams.Count + 1) / 2 ? 0 : 1].Box("pick-row" + (mine ? " mine" : "") + (d.LotteryHeld && known && pick < seed ? " now" : ""));
                row.Text($"{(d.LotteryHeld ? pick : seed)}", "pick-no");
                if (known) row.Logo(team, "crest-row");
                row.Text(!known ? "–" : owner == null ? $"{team.City} {team.Name}" : $"{team.City} {team.Name}, to {owner.City}", "pick-team");
                if (d.LotteryHeld && known && pick != seed)
                {
                    row.Add(new Heat.Arrow(pick < seed), "moved-by " + (pick < seed ? "up" : "down"));
                    row.Text($"from {seed}", "pick-took " + (pick < seed ? "up" : "down"));
                }
                if (!d.LotteryHeld) row.Box("bar draft-odds").Box("bar-fill draft-chance").style.width = Length.Percent(Mathf.Min(100, (float)(odds / 18.5 * 100)));
                row.Text(known ? $"{odds.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)}%" : "", "pick-took draft-percent");
            }
        }

        private static string Winners(DraftPage d)
        {
            var up = d.Lottery.Select((x, i) => (x.Team, x.Pick, Seed: i + 1)).Where(x => x.Pick < x.Seed).Select(x => $"{x.Team.City} to {Words.Place(x.Pick!.Value)}").ToList();
            return up.Count == 0 ? "No team moved up." : $"Moved up: {string.Join(", ", up)}.";
        }
    }
}
