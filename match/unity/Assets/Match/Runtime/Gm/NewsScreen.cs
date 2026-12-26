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
    /// <summary>What the page has been told: only what the view it's turned to needs.</summary>
    public sealed class NewsData
    {
        public NewsPage? News;
        public List<Notice>? Inbox;
        public HistoryPage? History;
        public SummerPage? Summer;
    }

    /// <summary>What has happened: the stories of the league or your team, every move, what has been said to you, the past, and the summer.</summary>
    public sealed class NewsScreen : LeaguePage<NewsData>
    {
        public static readonly string[] Views = { "All", "My team", "Moves", "Inbox", "History", "The summer" };
        private const int Transactions = 2, Said = 3, Before = 4, Off = 5;
        private static int _view;
        private static readonly (string Name, string[] Kinds)[] Kinds =
        {
            ("All stories", Array.Empty<string>()), ("On the ice", new[] { "game", "milestone", "streak", "playoffs" }), ("Moves", new[] { "trade", "signing", "draft", "staff" }), ("Injuries", new[] { "injury" }), ("Honors", new[] { "award", "hof", "retirement", "owner" }),
        };
        private static readonly (string Name, string[] Kinds)[] Moves =
        {
            ("All moves", Array.Empty<string>()), ("Trades and signings", new[] { "trade", "signing", "re-sign", "extension", "offer-sheet", "waiver-claim" }), ("Injuries", new[] { "injury", "return" }),
        };
        private static int _kind, _moves;
        private static bool _ours;
        /// <summary>The season whose trophies are open under it. Null before anything has been pressed: the latest's are.</summary>
        private string? _open;

        public override string Title => "News";
        public override string Tab => "News";
        public override bool Turns => true;
        public override string Press => "Open it";
        public override string? Option => _view < 2 ? "Which stories" : _view == Transactions ? "Which moves" : null;
        public override bool Sorts => _sort != null;
        private Action<int>? _sort;

        protected override async Task<NewsData> Read(ILeague league)
        {
            var view = _view;
            var d = new NewsData();
            if (view == 1 || view == Transactions && _ours)
            {
                var mine = (await league.Overview().ConfigureAwait(false)).MyTeam?.Id;
                d.News = mine == null ? new NewsPage() : await league.News(mine).ConfigureAwait(false);
            }
            else if (view is 0 or Transactions) d.News = await league.News().ConfigureAwait(false);
            else if (view == Said) d.Inbox = await league.Notices(100).ConfigureAwait(false);
            else if (view == Before) d.History = await league.History().ConfigureAwait(false);
            else d.Summer = await league.Summer().ConfigureAwait(false);
            return d;
        }

        public override void Turn(int by) => Show(Mathf.Clamp(_view + by, 0, Views.Length - 1));

        public void Show(int view)
        {
            if (view == _view) return;
            (_view, At, Scroll) = (view, null, Vector2.zero);
            Frame.Again();
        }

        public override void Opt()
        {
            if (_view == Transactions) _moves = (_moves + 1) % Moves.Length;
            else _kind = (_kind + 1) % Kinds.Length;
            Frame.Redraw();
        }

        public override void Sort(int by) => _sort?.Invoke(by);

        public override IEnumerable<(string Strong, string Soft, bool Warn)> Facts
        {
            get
            {
                var o = Frame.Overview!;
                if (_view == Before && Data.History is { } h) yield return (Words.Some(h.Seasons.Count, "season"), "finished", false);
                else if (_view == Off) yield return (o.Phase == "offseason" ? o.StageLabel : "Still to come", "", false);
                else if (o.UnreadNotices > 0) yield return (Words.N(o.UnreadNotices), "new in your inbox", false);
            }
        }

        internal override void Draw(VisualElement into)
        {
            _sort = null;
            if (_view == Off && Data.Summer != null)
            {
                Summer(into, Data.Summer);
                return;
            }
            var page = into.Box("two-sheets");
            var sheet = page.Box("roster");
            sheet.Views(Views, _view, Show);
            if (_view < 2 && Data.News != null) Stories(sheet, Data.News);
            else if (_view == Transactions && Data.News != null) Every(sheet, Data.News);
            else if (_view == Said && Data.Inbox != null) Inbox(sheet, Data.Inbox);
            else if (_view == Before && Data.History != null) Past(sheet, page, Data.History);
        }

        /// <summary>One choice out of a few, done with one press. The gamepad stays on it when the page is drawn again.</summary>
        private void Pick(VisualElement into, string label, IEnumerable<string> options, int now, Action<int> set, bool asks = false)
        {
            var all = options.ToList();
            into.Pick(label, all, now, i =>
            {
                set(i);
                (At, Scroll) = ($"{label} {all[i]}", Vector2.zero);
                if (asks) Frame.Again();
                else Frame.Reframe();
            }).Query<Button>().ForEach(b => b.name = $"{label} {b.text}");
        }

        // ------------------------------------------------------------------ the stories

        /// <summary>A story opens the man it's about, or else the team.</summary>
        private Action? Opens(NewsInfo n) => n.Players.Count > 0 ? () => Frame.OpenPlayer(n.Players[0].Id, n.Players.Select(p => p.Id).ToList()) : n.Teams.Count > 0 ? () => Frame.OpenTeam(n.Teams[0].Id) : (Action?)null;

        private string When(double season, double day) => season == Frame.Overview!.Season ? Words.Date(season, day) : Words.Season(season);

        private void Stories(VisualElement sheet, NewsPage page)
        {
            var o = Frame.Overview!;
            if (_view == 1 && o.MyTeam == null)
            {
                sheet.Text("Take over a team to see its news here.", "dim");
                return;
            }
            Pick(sheet.Box("filters"), "Show", Kinds.Select(k => k.Name), _kind, i => _kind = i);
            var kinds = Kinds[_kind].Kinds;
            var stories = page.Stories.Where(n => kinds.Length == 0 || kinds.Contains(n.Kind)).ToList();
            if (stories.Count == 0) sheet.Text("Nothing yet. Big nights, streaks, trades and signings turn up here.", "dim");
            var list = sheet.Box("stories");
            foreach (var n in stories)
            {
                var opens = Opens(n);
                var row = opens == null ? list.Box("line story") : list.Press("", opens, "line story opens" + (n == stories[0] ? " first" : ""));
                row.name = $"story {page.Stories.IndexOf(n)}";
                row.Text(When(n.Season, n.Day), "story-when");
                row.Text(About(n.Kind), "story-kind");
                var teams = row.Box("story-teams");
                foreach (var t in n.Teams.Take(2))
                {
                    var crest = teams.Link("", () => Frame.OpenTeam(t.Id), "story-team");
                    (crest.name, crest.tooltip) = ($"team {t.Id}", $"{t.City} {t.Name}");
                    crest.Logo(t, "crest-row");
                }
                Told(row.Box("story-words" + (n.Teams.Exists(t => t.Id == o.MyTeam?.Id) ? " ours" : "")), n);
            }
        }

        /// <summary>The headline, with each man it names to be pressed.</summary>
        private void Told(VisualElement into, NewsInfo n)
        {
            var text = n.Headline;
            // (A space at the end of a label isn't drawn, so what comes after stands off by one.)
            void Say(string words, PlayerRef? man, bool apart)
            {
                VisualElement part = man == null ? into.Text(words.Trim(), "story-text") : into.Link(words, () => Frame.OpenPlayer(man.Id), "story-man");
                if (apart) part.style.marginLeft = 5;
            }
            var (at, apart) = (0, false);
            while (at < text.Length)
            {
                var (next, who) = (text.Length, (PlayerRef?)null);
                foreach (var p in n.Players)
                    if (p.Name != "" && text.IndexOf(p.Name, at, StringComparison.Ordinal) is >= 0 and var i && i < next) (next, who) = (i, p);
                if (next > at)
                {
                    var words = text.Substring(at, next - at);
                    if (words.Trim() != "") Say(words, null, apart || words[0] == ' ');
                    apart = words[^1] == ' ';
                }
                if (who == null) break;
                Say(who.Name, who, apart);
                (at, apart) = (next + who.Name.Length, false);
            }
        }

        private static string About(string kind) => kind switch { "hof" => "Hall of Fame", _ => Words.First(kind) };

        // ------------------------------------------------------------------ every move

        private void Every(VisualElement sheet, NewsPage page)
        {
            var o = Frame.Overview!;
            var filters = sheet.Box("filters");
            Pick(filters, "Show", Moves.Select(m => m.Name), _moves, i => _moves = i);
            if (o.MyTeam != null) Pick(filters, "Who", new[] { "Everyone", "My team" }, _ours ? 1 : 0, i => _ours = i == 1, true);
            var kinds = Moves[_moves].Kinds;
            var moves = page.Moves.Where(m => kinds.Length == 0 || kinds.Contains(m.Kind)).ToList();
            if (moves.Count == 0)
            {
                sheet.Text("None lately.", "dim");
                return;
            }
            var table = sheet.Add(new DataTable<MoveInfo>("moves", new List<Column<MoveInfo>>
            {
                new Column<MoveInfo> { Title = "Date", Width = 130, Left = true, By = m => m.Season * 1000 + m.Day, Text = m => When(m.Season, m.Day) },
                Cells.Team<MoveInfo>("Team", m => m.Team, 200),
                new Column<MoveInfo> { Title = "Move", Width = 140, Left = true, ByName = m => Move(m.Kind), Text = m => Move(m.Kind), Class = m => m.Kind is "injury" ? "down" : m.Kind is "return" ? "up" : "strong" },
                new Column<MoveInfo> { Title = "", Width = 1080, Left = true, Draw = (cell, m) => cell.Add(new Label(m.Note) { tooltip = m.Note.Length > 110 ? m.Note : "", enableRichText = false }, "cell-plain") },
            }, moves, m => $"move {page.Moves.IndexOf(m)}", (m, _) =>
            {
                if (m.Player is { Gone: false }) Frame.OpenPlayer(m.Player.Id);
                else if (m.Team != null) Frame.OpenTeam(m.Team.Id);
            }, m => m.Team != null && m.Team.Id == o.MyTeam?.Id, tall: 32), "");
            table.Lead();
            _sort = table.SortNext;
        }

        private static string Move(string kind) => kind switch
        {
            "trade" => "Trade", "signing" => "Signed", "re-sign" => "Re-signed", "extension" => "Extended", "injury" => "Hurt", "return" => "Back", "call-up" => "Called up", "send-down" => "Sent down", "promotion" => "Turned pro",
            "release" => "Released", "buyout" => "Bought out", "waivers" => "On waivers", "waiver-claim" => "Claimed", "retirement" => "Retired", "departure" => "Left", "qualifying-offer" => "Qualified", "offer-sheet" => "Offer sheet",
            "arbitration" => "Arbitration", "draft" => "Drafted", _ => Words.First(kind.Replace('-', ' ')),
        };

        // ------------------------------------------------------------------ what has been said to you

        private void Inbox(VisualElement sheet, List<Notice> all)
        {
            if (all.Count == 0) sheet.Text("Nothing yet. Injuries, offers and results that matter to you turn up here.", "dim");
            foreach (var n in all)
            {
                var row = n.Players.Count > 0 ? sheet.Press("", () => Frame.OpenPlayer(n.Players[0].Id, n.Players.Select(x => x.Id).ToList()), "notice opens") : sheet.Box("notice");
                row.name = $"notice {Words.N(n.Id)}";
                if (!n.Read) row.AddToClassList("unread");
                row.Text(n.Text, "notice-text");
                row.Text(Words.Ago(n.At, DateTimeOffset.UtcNow), "dim");
            }
            if (all.Any(n => !n.Read)) Frame.Do(Frame.League.MarkRead());
        }

        // ------------------------------------------------------------------ the past

        private void Past(VisualElement sheet, VisualElement page, HistoryPage h)
        {
            var side = page.Box("roster side-sheet pad");
            void Open(PlayerRef p)
            {
                if (h.Gone.Contains(p.Id)) Frame.Say($"{p.Name} has retired.");
                else Frame.OpenPlayer(p.Id);
            }
            static string Id(PastSeason s) => $"season {Words.N(s.Season)}";
            static PlayerRef? Best(PastSeason s) => s.Awards.Find(a => a.Trophy.StartsWith("Hart", StringComparison.Ordinal))?.Player;
            if (h.Seasons.Count == 0) sheet.Text("The first season is still being played. Its champion and trophies are kept here once it's over.", "dim");
            else
            {
                DataTable<PastSeason> table = null!;
                void Turned(PastSeason s) => _open = table.Toggle(Id(s));
                Column<PastSeason> Club(string title, Func<PastSeason, TeamInfo?> of) => new Column<PastSeason>
                {
                    Title = title, Width = 280, Left = true, ByName = s => of(s)?.City ?? "~",
                    Draw = (cell, s) =>
                    {
                        if (!(of(s) is { } t)) return;
                        cell.Logo(t, "crest-row");
                        cell.Link($"{t.City} {t.Name}", () => Frame.OpenTeam(t.Id));
                    },
                };
                table = sheet.Add(new DataTable<PastSeason>("champions", new List<Column<PastSeason>>
                {
                    new Column<PastSeason> { Title = "Season", Width = 110, Left = true, By = s => s.Season, Text = s => Words.Season(s.Season) }, Club("Champion", s => s.Champion), Club("Runner-up", s => s.RunnerUp),
                    new Column<PastSeason>
                    {
                        Title = "MVP", Help = "Who won the Hart", Width = 210, Left = true, ByName = s => Best(s)?.LastName ?? "~",
                        Draw = (cell, s) =>
                        {
                            if (Best(s) is { } p) cell.Link(p.Name, () => Open(p), "cell-plain");
                        },
                    },
                    Rows.Acts<PastSeason>(110, s => new[] { new RowAct("Trophies", () => Turned(s)) { Help = "Everybody who won one" } }),
                }, h.Seasons, Id, (s, _) => Turned(s), s => s.Champion != null && s.Champion.Id == Frame.Overview!.MyTeam?.Id, tall: 36), "");
                table.Below = (s, under) =>
                {
                    var won = under.Box("trophies");
                    foreach (var a in s.Awards)
                    {
                        var box = won.Press("", () =>
                        {
                            if (a.Player != null) Open(a.Player);
                            else if (a.Team != null) Frame.OpenTeam(a.Team.Id);
                        }, "trophy opens");
                        box.name = $"trophy {a.Trophy}";
                        var words = box.Box("star-words");
                        words.Text(a.Trophy, "who-text");
                        words.Text(a.Player == null ? a.Team == null ? "–" : $"{a.Team.City} {a.Team.Name}" : a.Team == null ? a.Player.Name : $"{a.Player.Name}, {a.Team.Abbr}", "cell-name");
                        words.Text(a.Note, "dim small");
                    }
                };
                if ((_open ??= Id(h.Seasons[0])) != "") table.Toggle(_open);
                table.Lead();
                _sort = table.SortNext;
            }

            sheet.Text("Hall of Fame", "section in spaced");
            if (h.HallOfFame.Count == 0) sheet.Text("Nobody yet. Great players are considered when they retire.", "dim");
            var hall = sheet.Box("hall");
            foreach (var (p, inducted, summary, team) in h.HallOfFame)
            {
                var row = hall.Box("fame");
                if (team != null) row.Logo(team, "crest-pick");
                var words = row.Box("star-words");
                words.Link($"{p.Name}, {p.Pos}", () => Open(p));
                words.Text($"Class of {Words.N(inducted)}. {summary}", "who-text");
            }

            if (h.Titles.Count > 0)
            {
                side.Text("Titles", "section");
                foreach (var (t, won) in h.Titles)
                {
                    var row = side.Press("", () => Frame.OpenTeam(t.Id), "line opens");
                    row.name = $"titles {t.Id}";
                    row.Logo(t, "crest-row");
                    row.Text($"{t.City} {t.Name}", "line-name");
                    row.Text(Words.N(won), "line-end");
                }
            }
            foreach (var (what, all) in new[] { ("points", h.Points), ("goals", h.Goals), ("goalie wins", h.Wins) })
            {
                side.Text($"All-time {what}", "section" + (side.childCount > 0 ? " spaced" : ""));
                if (all.Count == 0) side.Text("No games yet.", "who-text");
                else
                    side.Add(new DataTable<LeaderInfo>("ever " + what, new List<Column<LeaderInfo>>
                    {
                        new Column<LeaderInfo> { Width = 34, Place = true, Class = _ => "soft" },
                        new Column<LeaderInfo>
                        {
                            Width = 300, Left = true,
                            Draw = (cell, l) =>
                            {
                                cell.Text(l.Player.Name, "cell-plain");
                                if (h.Gone.Contains(l.Player.Id)) cell.Text("retired", "cell-small soft");
                            },
                        },
                        new Column<LeaderInfo> { Width = 90, Text = l => $"{Words.N(l.Gp)} GP", Class = _ => "soft" }, new Column<LeaderInfo> { Width = 70, Text = l => Words.N(l.Value), Class = _ => "strong" },
                    }, all, l => $"{what} {l.Player.Id}", (l, _) => Open(l.Player), tall: 29), "plain");
            }
            side.Text("Games played in this league, by everybody who ever has.", "dim");
        }

        // ------------------------------------------------------------------ the summer

        private void Summer(VisualElement into, SummerPage s)
        {
            var top = into.Box("roster summer-top");
            top.Views(Views, _view, Show);
            var steps = top.Box("steps");
            foreach (var step in s.Steps)
            {
                var box = steps.Box("step" + (step.Now ? " now" : step.Done ? " done" : ""));
                box.Box("step-line");
                box.Text(step.Name, "step-name");
                box.Text(step.Note, "who-text");
            }
            if (s.Next is { } next)
            {
                var now = top.Box("summer-next");
                now.Text(next.Say, next.First ? "who-hurt in" : "home-words");
                if (Frame.Doing(next) is { } to) now.Press(to.Words, to.Act, "row-act" + (next.First ? " main" : "")).name = "summer next";
            }
            var row = into.Box("two-sheets summer");
            if (!s.On)
            {
                row.Box("roster").Text("When the season is over, this shows who got better and worse, who retired, and how the lottery went.", "dim");
                return;
            }
            var left = row.Box("roster");
            foreach (var (title, all) in new[] { ("Biggest gains", s.Up), ("Biggest drops", s.Down) })
            {
                if (all.Count == 0) continue;
                left.Add(new DataTable<(PlayerInfo Player, double Was, double Is, string? Season)>("summer " + title, new List<Column<(PlayerInfo Player, double Was, double Is, string? Season)>>
                {
                    new Column<(PlayerInfo Player, double Was, double Is, string? Season)> { Title = title, Heading = title, Width = 220, Left = true, Text = r => r.Player.Name, Class = _ => "strong" },
                    new Column<(PlayerInfo Player, double Was, double Is, string? Season)> { Title = "Age", Width = 46, Text = r => Words.N(r.Player.Age) }, Cells.Team<(PlayerInfo Player, double Was, double Is, string? Season)>("Team", r => r.Player.Team, 160),
                    new Column<(PlayerInfo Player, double Was, double Is, string? Season)>
                    {
                        Title = "Overall", Width = 170, Tags = true,
                        Draw = (cell, r) =>
                        {
                            if (!r.Player.Scouted) return;
                            cell.Tag(r.Was);
                            cell.Text("to", "to");
                            cell.Tag(r.Is);
                            cell.Moved(r.Is - r.Was);
                        },
                    },
                    new Column<(PlayerInfo Player, double Was, double Is, string? Season)> { Title = "His season", Width = 130, Left = true, Spare = 1, Text = r => r.Season ?? "" },
                }, all, r => $"changed {r.Player.Id}", (r, shown) => Frame.OpenPlayer(r.Player.Id, shown.Select(x => x.Player.Id).ToList()), r => r.Player.Team?.Id == Frame.Overview!.MyTeam?.Id, tall: 32), left.childCount > 0 ? "after" : "");
            }
            if (s.Retired.Count > 0)
                row.Box("roster summer-middle").Add(new DataTable<(PlayerRef Player, TeamInfo? Team, double Best, double Seasons, double Points)>("retired", new List<Column<(PlayerRef Player, TeamInfo? Team, double Best, double Seasons, double Points)>>
                {
                    new Column<(PlayerRef Player, TeamInfo? Team, double Best, double Seasons, double Points)> { Title = "Retired", Heading = "Retired", Width = 190, Left = true, Text = r => r.Player.Name, Class = _ => "strong" },
                    new Column<(PlayerRef Player, TeamInfo? Team, double Best, double Seasons, double Points)> { Title = "Pos", Width = 46, Left = true, Text = r => r.Player.Pos },
                    Cells.Team<(PlayerRef Player, TeamInfo? Team, double Best, double Seasons, double Points)>("Team", r => r.Team, 150),
                    new Column<(PlayerRef Player, TeamInfo? Team, double Best, double Seasons, double Points)> { Title = "Best", Help = "His highest overall", Width = 54, Tags = true, Draw = (cell, r) => cell.Tag(r.Best) },
                    new Column<(PlayerRef Player, TeamInfo? Team, double Best, double Seasons, double Points)> { Title = "Yrs", Help = "Seasons he played", Width = 46, Text = r => Words.N(r.Seasons) },
                    new Column<(PlayerRef Player, TeamInfo? Team, double Best, double Seasons, double Points)> { Title = "P", Help = "Points in the league", Width = 50, Text = r => Words.N(r.Points) },
                }, s.Retired, r => $"retired {r.Player.Id}", (r, shown) => Frame.OpenPlayer(r.Player.Id, shown.Select(x => x.Player.Id).ToList()), tall: 32));
            if (s.Lottery.Count > 0)
            {
                var side = row.Box("roster summer-side");
                side.Add(new DataTable<(TeamInfo Team, double Odds, int? Pick, TeamInfo? Owner)>("lottery", new List<Column<(TeamInfo Team, double Odds, int? Pick, TeamInfo? Owner)>>
                {
                    new Column<(TeamInfo Team, double Odds, int? Pick, TeamInfo? Owner)> { Width = 34, Place = true, Class = _ => "soft" },
                    Cells.Team<(TeamInfo Team, double Odds, int? Pick, TeamInfo? Owner)>("The lottery", r => r.Team, 190),
                    new Column<(TeamInfo Team, double Odds, int? Pick, TeamInfo? Owner)> { Title = "Odds", Width = 66, Text = r => $"{r.Odds.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture)}%" },
                    new Column<(TeamInfo Team, double Odds, int? Pick, TeamInfo? Owner)> { Title = "Picks", Width = 60, Text = r => r.Pick is int p ? Words.Place(p) : "", Class = r => r.Pick < s.Lottery.IndexOf(r) + 1 ? "strong up" : "strong" },
                }, s.Lottery, r => $"lottery {r.Team.Id}", (r, _) => Frame.OpenTeam(r.Team.Id), r => r.Team.Id == Frame.Overview!.MyTeam?.Id, tall: 32));
                foreach (var (team, _, pick, owner) in s.Lottery)
                    if (owner != null) side.Text($"{team.City}'s pick belongs to {owner.City}.", "who-text in");
                if (!s.Drawn) side.Text("The draw is held when the league moves on.", "dim");
            }
        }
    }
}
