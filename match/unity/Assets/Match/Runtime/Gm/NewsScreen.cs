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

    /// <summary>What has happened: the stories and moves of the league or your team, what has been said to you, the past, and the summer.</summary>
    public sealed class NewsScreen : LeaguePage<NewsData>
    {
        public static readonly string[] Views = { "All", "My team", "Inbox", "History", "The summer" };
        private static int _view;
        /// <summary>Which moves are shown.</summary>
        private static readonly (string Name, string[] Kinds)[] Moves =
        {
            ("All moves", Array.Empty<string>()), ("Trades and signings", new[] { "trade", "signing", "re-sign", "extension", "offer-sheet", "waiver-claim" }), ("Injuries", new[] { "injury", "return" }),
        };
        private static int _moves;
        /// <summary>Which season of the past, counted from the latest.</summary>
        private int _past;

        public override string Title => "News";
        public override string Tab => "News";
        public override bool Turns => true;
        public override string Press => "Open it";
        public override string? Option => _view < 2 ? "Which moves" : null;
        public override bool Sorts => _view == 3 && Data is { History: { Seasons: { Count: > 1 } } };
        public override string SortWords => "Season";

        protected override async Task<NewsData> Read(ILeague league)
        {
            var view = _view;
            var d = new NewsData();
            if (view == 1)
            {
                var mine = (await league.Overview().ConfigureAwait(false)).MyTeam?.Id;
                d.News = mine == null ? new NewsPage() : await league.News(mine).ConfigureAwait(false);
            }
            else if (view == 0) d.News = await league.News().ConfigureAwait(false);
            else if (view == 2) d.Inbox = await league.Notices(100).ConfigureAwait(false);
            else if (view == 3) d.History = await league.History().ConfigureAwait(false);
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
            _moves = (_moves + 1) % Moves.Length;
            Frame.Redraw();
        }

        public override void Sort(int by)
        {
            if (Data.History == null || by == 0) return;
            _past = Mathf.Clamp(_past - by, 0, Data.History.Seasons.Count - 1); // (to the right is later)
            Frame.Redraw();
        }

        public override IEnumerable<(string Strong, string Soft, bool Warn)> Facts
        {
            get
            {
                var o = Frame.Overview!;
                if (_view == 3 && Data.History is { } h) yield return (Words.Some(h.Seasons.Count, "season"), "finished", false);
                else if (_view == 4) yield return (o.Phase == "offseason" ? o.StageLabel : "Still to come", "", false);
                else if (o.UnreadNotices > 0) yield return (Words.N(o.UnreadNotices), "new in your inbox", false);
            }
        }

        internal override void Draw(VisualElement into)
        {
            if (_view == 4 && Data.Summer != null)
            {
                Summer(into, Data.Summer);
                return;
            }
            var page = into.Box("two-sheets");
            var sheet = page.Box("roster");
            var bar = sheet.Views(Views, _view, Show);
            if (_view < 2 && Data.News != null) Stories(sheet, page.Box("roster side-sheet moves"), Data.News);
            else if (_view == 2 && Data.Inbox != null) Inbox(sheet, Data.Inbox);
            else if (_view == 3 && Data.History != null) Past(sheet, bar, page, Data.History);
        }

        // ------------------------------------------------------------------ the stories

        /// <summary>A story opens the man it's about, or else the team.</summary>
        private Action? Opens(NewsInfo n) => n.Players.Count > 0 ? () => Frame.OpenPlayer(n.Players[0].Id, n.Players.Select(p => p.Id).ToList()) : n.Teams.Count > 0 ? () => Frame.OpenTeam(n.Teams[0].Id) : (Action?)null;

        private string When(double season, double day) => season == Frame.Overview!.Season ? Words.Date(season, day) : Words.Season(season);

        private void Stories(VisualElement sheet, VisualElement side, NewsPage page)
        {
            var o = Frame.Overview!;
            if (page.Stories.Count == 0) sheet.Text(o.MyTeam == null && _view == 1 ? "Take over a team to see its news here." : "Nothing yet. Big nights, streaks, trades and signings turn up here.", "dim");
            else
            {
                var lead = page.Stories[0];
                var top = sheet.Press("", () => Opens(lead)?.Invoke(), "lead opens first");
                top.name = "story 0";
                if (page.Lead != null) Frame.Portrait(top.Box("lead-face"), page.Lead);
                else if (lead.Teams.Count > 0) top.Logo(lead.Teams[0], "crest-lead");
                var words = top.Box("lead-words");
                words.Text(lead.Headline, "lead-said").style.fontSize = Mathf.Clamp(2700f / lead.Headline.Length, 38, 60);
                words.Text(When(lead.Season, lead.Day), "who-text");
                if (page.Lead is { } p && (p.Skater != null || p.GoalieStats != null))
                    words.Text(p.Skater is { Gp: > 0 } s ? $"{Words.Some(s.G, "goal")} and {Words.Some(s.A, "assist")} in {Words.Some(s.Gp, "game")} this season." : p.GoalieStats is { Gp: > 0 } g ? $"{Words.Some(g.W, "win")} in {Words.Some(g.Gp, "game")} this season, saving {Words.Pct(g.SavePct)}." : "", "who-text");
                var list = sheet.Box("stories");
                for (var i = 1; i < Math.Min(60, page.Stories.Count); i++)
                {
                    var n = page.Stories[i];
                    var opens = Opens(n);
                    var row = opens == null ? list.Box("line story") : list.Press("", opens, "line story opens");
                    row.name = $"story {i}";
                    row.Text(When(n.Season, n.Day), "story-when");
                    if (n.Teams.Count > 0) row.Logo(n.Teams[0], "crest-row");
                    row.Text(n.Headline, "line-name" + (n.Teams.Any(t => t.Id == o.MyTeam?.Id) ? " strong" : ""));
                }
            }

            var kinds = Moves[_moves].Kinds;
            var bar = side.Box("roster-bar");
            bar.Text(Moves[_moves].Name, "section flat");
            bar.Box("apart");
            bar.Option("Which moves", Opt);
            var moves = page.Moves.Where(m => kinds.Length == 0 || kinds.Contains(m.Kind)).ToList();
            if (moves.Count == 0)
            {
                side.Text("None lately.", "dim");
                return;
            }
            side.Add(new DataTable<MoveInfo>("moves", new List<Column<MoveInfo>>
            {
                new Column<MoveInfo> { Title = "Date", Width = 84, Left = true, Text = m => m.Season == o.Season ? Calendar.DateOf(m.Season, m.Day).ToString("MMM d", System.Globalization.CultureInfo.InvariantCulture) : Words.Season(m.Season) },
                Cells.Team<MoveInfo>("Team", m => m.Team, 178),
                new Column<MoveInfo> { Title = "Move", Width = 110, Left = true, Text = m => Move(m.Kind), Class = m => m.Kind is "injury" ? "down" : m.Kind is "return" ? "up" : "strong" },
                new Column<MoveInfo> { Title = "", Width = 440, Left = true, Text = m => m.Note, Draw = (cell, m) => cell.Add(new Label(m.Note) { tooltip = m.Note.Length > 40 ? m.Note : "", enableRichText = false }, "cell-plain") },
            }, moves, m => $"move {page.Moves.IndexOf(m)}", (m, _) =>
            {
                if (m.Player is { Gone: false }) Frame.OpenPlayer(m.Player.Id);
                else if (m.Team != null) Frame.OpenTeam(m.Team.Id);
            }, tall: 30), "");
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

        private void Past(VisualElement sheet, VisualElement bar, VisualElement page, HistoryPage h)
        {
            var side = page.Box("roster side-sheet pad");
            void Open(PlayerRef p)
            {
                if (h.Gone.Contains(p.Id)) Frame.Say($"{p.Name} has retired.");
                else Frame.OpenPlayer(p.Id);
            }
            if (h.Seasons.Count == 0) sheet.Text("The first season is still being played. Its champion and trophies are kept here once it's over.", "dim");
            else
            {
                _past = Mathf.Clamp(_past, 0, h.Seasons.Count - 1);
                var s = h.Seasons[_past];
                if (h.Seasons.Count > 1) bar.Through(Words.Season(s.Season), by => Sort(by));
                if (s.Champion is { } c)
                {
                    var top = sheet.Press("", () => Frame.OpenTeam(c.Id), "lead opens first");
                    top.name = $"team {c.Id}";
                    top.Logo(c, "crest-lead");
                    var words = top.Box("lead-words");
                    words.Text(c.City, "lead-champion");
                    var best = s.Awards.Find(a => a.Trophy.StartsWith("Conn", StringComparison.Ordinal));
                    words.Text($"Champions of {Words.Season(s.Season)}.{(s.RunnerUp == null ? "" : $" They beat {s.RunnerUp.City} in the Final.")}{(best?.Player == null ? "" : $" Best of the playoffs: {best.Player.Name}.")}", "who-text");
                }
                sheet.Add(new DataTable<AwardInfo>("trophies", new List<Column<AwardInfo>>
                {
                    new Column<AwardInfo> { Title = "Trophy", Width = 230, Left = true, Text = a => a.Trophy }, new Column<AwardInfo> { Title = "Winner", Width = 260, Left = true, Text = a => a.Player?.Name ?? (a.Team == null ? "–" : $"{a.Team.City} {a.Team.Name}"), Class = _ => "strong" },
                    Cells.Team<AwardInfo>("Team", a => a.Team, 190), new Column<AwardInfo> { Title = "", Width = 320, Left = true, Text = a => a.Note },
                }, s.Awards, a => $"trophy {a.Trophy}", (a, _) =>
                {
                    if (a.Player != null) Open(a.Player);
                    else if (a.Team != null) Frame.OpenTeam(a.Team.Id);
                }, tall: 36), "after");
            }

            side.Text("All-time leaders", "section");
            foreach (var (what, all) in new[] { ("Points", h.Points), ("Goals", h.Goals), ("Wins", h.Wins) })
            {
                if (all.Count == 0) continue;
                side.Add(new DataTable<LeaderInfo>("ever " + what, new List<Column<LeaderInfo>>
                {
                    new Column<LeaderInfo> { Width = 34, Place = true, Class = _ => "soft" }, new Column<LeaderInfo> { Title = "", Width = 300, Left = true, Text = l => l.Player.Name, Class = _ => "strong" },
                    new Column<LeaderInfo> { Title = "GP", Width = 60, Text = l => Words.N(l.Gp) }, new Column<LeaderInfo> { Title = what, Width = 70, Text = l => Words.N(l.Value), Class = _ => "strong" },
                }, all.Take(h.Titles.Count + h.HallOfFame.Count > 4 ? 5 : 7).ToList(), l => $"{what} {l.Player.Id}", (l, _) => Open(l.Player), tall: 29), what == "Points" ? "" : "after");
            }
            side.Text("Titles", "section spaced");
            if (h.Titles.Count == 0) side.Text("Nobody has won it yet.", "who-text");
            foreach (var (t, won) in h.Titles.Take(8)) side.Said($"{t.City} {t.Name}", Words.N(won));
            side.Text("Hall of Fame", "section spaced");
            if (h.HallOfFame.Count == 0) side.Text("Nobody yet. The best go in after they retire.", "who-text");
            foreach (var (p, inducted, summary, team) in h.HallOfFame.Take(20))
            {
                var row = side.Box("fame");
                row.Text($"{p.Name}, {p.Pos}", "strong");
                row.Text($"{Words.N(inducted)}{(team == null ? "" : $", {team.City}")}. {summary}", "who-text");
            }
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
            if (s.Undecided > 0) top.Text($"{Words.Some(s.Undecided, "of your own men has a deal", "of your own men have deals")} running out that you haven't decided about.", "who-hurt in");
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
                    new Column<(PlayerRef Player, TeamInfo? Team, double Best, double Seasons, double Points)> { Title = "P", Help = "Points in the league", Width = 50, Text = r => Words.N(r.Points) },
                }, s.Retired, r => $"retired {r.Player.Id}", tall: 32));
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
