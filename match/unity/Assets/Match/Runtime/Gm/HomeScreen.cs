#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using HockeyGM.Season;
using UnityEngine;
using UnityEngine.UIElements;

namespace HockeyGM.Game.Gm
{
    /// <summary>The first page of a league: your next game, how your season is going, and what's happening around the league.</summary>
    public sealed class HomeScreen : LeaguePage<HomePage>
    {
        public override string Title => "Home";
        public override string Tab => "Home";
        protected override Task<HomePage> Read(ILeague league) => league.Home();

        internal override void Draw(VisualElement into)
        {
            var o = Frame.Overview!;
            var page = into.Box("home");
            var left = page.Box("home-main");
            var top = left.Box("home-row");
            Lead(top.Box("sheet hero"), o);
            if (Data.Mine != null) Season(top.Box("sheet home-season"), o);
            var row = left.Box("home-row");
            Division(row.Box("sheet home-division"));
            var scores = row.Box("sheet home-scores");
            if (Data.Results.Count > 0) Scores(scores, $"RESULTS, {Words.Date(o.Season, Data.ResultsDay!.Value).ToUpperInvariant()}", Data.Results);
            else Scores(scores, "OPENING NIGHT", Data.Today);
            Scorers(row.Box("sheet home-scorers"), o);
            News(page.Box("sheet home-news"), o);
        }

        /// <summary>The next game, or in the summer, who won.</summary>
        private void Lead(VisualElement card, LeagueOverview o)
        {
            if (Data.Next is { } g && Data.Mine is { } mine)
            {
                var home = g.Home.Id == mine.Team.Id;
                card.Text(g.Day == o.Day ? "TODAY" : $"NEXT GAME, {Words.Date(o.Season, g.Day).ToUpperInvariant()}", "section");
                var row = card.Box("hero-game");
                Side(row, mine, "hero-side");
                var mid = row.Box("hero-mid");
                mid.Text(home ? "VS" : "AT", "hero-vs");
                mid.Text(home ? "at home" : "on the road", "dim");
                Side(row, Data.Opponent!, "hero-side");
                (card.style.borderLeftColor, card.style.borderRightColor) = (LeagueView.Paint(mine.Team), LeagueView.Paint(Data.Opponent!.Team));
                return;
            }
            if (Data.Series is { Won: null } series && Data.Mine is { } us && Data.Opponent is { } them)
            {
                card.Text(o.StageLabel.ToUpperInvariant(), "section");
                var row = card.Box("hero-game");
                Side(row, us, "hero-side");
                var mid = row.Box("hero-mid");
                mid.Text($"{Words.N(series.Wins)}-{Words.N(series.Losses)}", "hero-vs");
                mid.Text(series.Wins == series.Losses ? "series tied" : series.Wins > series.Losses ? "you lead" : "they lead", "dim");
                Side(row, them, "hero-side");
                (card.style.borderLeftColor, card.style.borderRightColor) = (LeagueView.Paint(us.Team), LeagueView.Paint(them.Team));
                return;
            }
            var champion = o.Phase == "offseason" ? o.Champion : null;
            card.Text(champion != null ? $"CHAMPIONS {Words.Season(o.Season)}" : o.StageLabel.ToUpperInvariant(), "section");
            var words = card.Box("hero-game");
            if (champion != null)
            {
                words.Logo(champion, "crest-hero");
                var said = words.Box("hero-words");
                said.Text(champion.City, "hero-city");
                said.Text(champion.Name.ToUpperInvariant(), "hero-name");
                said.Text(o.StageLabel, "dim");
                (card.style.borderLeftColor, card.style.borderRightColor) = (LeagueView.Paint(champion), LeagueView.Paint(champion));
            }
            else if (Data.Mine == null)
            {
                var said = words.Box("hero-words");
                said.Text("Nobody's in charge", "hero-name");
                said.Text("The AI runs all 32 teams, and you can watch. Take one over whenever you like.", "dim wrap");
                said.Press("Choose a team", () => Frame.Go(new PickTeamScreen()), "button main first hero-button");
            }
            else if (o.Phase != "playoffs") words.Text("No more games this season.", "hero-city");
            else if (Data.Series is { } last)
                words.Text(last.Won == true ? $"You beat {Data.Opponent!.Team.City} {Words.N(last.Wins)}-{Words.N(last.Losses)}. The next round starts when the others are done." : $"{Data.Opponent!.Team.City} put you out, {Words.N(last.Losses)}-{Words.N(last.Wins)}. The playoffs go on without you.", "hero-city wrap");
            else words.Text("You missed the playoffs. They go on without you.", "hero-city wrap");
        }

        private void Side(VisualElement row, RecordInfo r, string classes)
        {
            var b = row.Press("", () => Frame.OpenTeam(r.Team.Id), classes);
            b.name = $"team {r.Team.Id}";
            b.Logo(r.Team, "crest-hero");
            b.Text(r.Team.City, "hero-city");
            b.Text(r.Team.Name.ToUpperInvariant(), "hero-name");
            b.Text($"{Words.Record(r)}  ·  {Words.Place(r.DivisionRank)} in {r.Team.Division}", "dim");
        }

        private void Season(VisualElement card, LeagueOverview o)
        {
            var r = Data.Mine!;
            card.Text("YOUR SEASON", "section");
            var facts = card.Box("facts");
            Fact(facts, Words.Record(r), "Record");
            Fact(facts, Words.N(r.Pts), "Points");
            Fact(facts, Words.Place(r.Rank), "Overall");
            Fact(facts, Words.Money(Data.CapRoom), "Cap room", Data.CapRoom < 0 ? "tone-bad" : "");
            if (Data.Recent.Count > 0)
            {
                var form = card.Box("form");
                form.Text("Last games", "form-label");
                foreach (var g in Data.Recent) form.Add(Chip(g, r.Team.Id));
                if (o.Phase == "regular-season") form.Text(r.Streak, "form-streak");
            }
            if (Data.Injured.Count == 0) card.Text("Everyone's healthy.", "dim fact-note");
            var all = Data.Injured.Select(p => p.Id).ToList();
            foreach (var p in Data.Injured.Take(3))
            {
                var row = card.Press("", () => Frame.OpenPlayer(p.Id, all), "line opens");
                row.name = $"hurt {p.Id}";
                row.Text(p.Name, "line-name");
                row.Text(p.Pos, "dim line-pos");
                row.Text(Words.Out(p), "tone-bad line-end");
            }
            if (Data.Injured.Count > 3) card.Text($"and {Data.Injured.Count - 3} more hurt", "dim fact-note");
        }

        internal static void Fact(VisualElement facts, string value, string label, string classes = "")
        {
            var f = facts.Box("fact");
            f.Text(value, "fact-value " + classes);
            f.Text(label, "fact-label");
        }

        /// <summary>A win or a loss, and what it was if you point at it.</summary>
        internal static VisualElement Chip(GameInfo g, string teamId)
        {
            var home = g.Home.Id == teamId;
            var (us, them) = home ? (g.HomeScore, g.AwayScore) : (g.AwayScore, g.HomeScore);
            var word = us > them ? "W" : g.Overtime || g.Shootout ? "OT" : "L";
            var e = new Label(word) { enableRichText = false, tooltip = $"{Words.N(us)}-{Words.N(them)} {(home ? "against" : "at")} {(home ? g.Away : g.Home).City}{Ending(g)}" };
            e.AddToClassList("chip");
            e.AddToClassList(word == "W" ? "won" : word == "OT" ? "close" : "lost");
            return e;
        }

        private static string Ending(GameInfo g) => g.Shootout ? " in a shootout" : g.Overtime ? " in overtime" : "";

        private void Division(VisualElement card)
        {
            card.Text($"{Data.Division[0].Team.Division.ToUpperInvariant()} DIVISION", "section");
            card.Add(new DataTable<RecordInfo>("division", new[]
            {
                new Column<RecordInfo> { Title = "", Width = 34, Text = r => $"{r.DivisionRank}", Class = _ => "dim" },
                new Column<RecordInfo> { Title = "Team", Width = 130, Wide = true, Draw = (cell, r) =>
                {
                    cell.Logo(r.Team, "crest-row");
                    cell.Text(r.Team.City, "cell-name");
                } },
                new Column<RecordInfo> { Title = "GP", Width = 46, Text = r => Words.N(r.Gp) },
                new Column<RecordInfo> { Title = "W", Width = 44, Text = r => Words.N(r.W) },
                new Column<RecordInfo> { Title = "L", Width = 44, Text = r => Words.N(r.L) },
                new Column<RecordInfo> { Title = "OTL", Width = 54, Text = r => Words.N(r.Otl), Spare = 1 },
                new Column<RecordInfo> { Title = "PTS", Width = 60, Text = r => Words.N(r.Pts), Class = _ => "strong" },
            }, Data.Division, r => $"team {r.Team.Id}", (r, _) => Frame.OpenTeam(r.Team.Id), r => r.Team.Id == Data.Mine?.Team.Id));
        }

        private void Scores(VisualElement card, string title, List<GameInfo> games)
        {
            card.Text(title, "section");
            if (games.Count == 0) card.Text("No games.", "dim");
            foreach (var g in games.Take(8))
            {
                var row = card.Box("score" + (g.Has(Data.Mine?.Team.Id) ? " marked" : ""));
                void Team(TeamInfo t, double goals, bool won)
                {
                    row.Logo(t, "crest-row");
                    row.Text(t.Abbr, "score-team" + (!g.Played || won ? " strong" : " dim"));
                    if (g.Played) row.Text(Words.N(goals), "score-goals" + (won ? " strong" : " dim"));
                }
                Team(g.Away, g.AwayScore, g.AwayScore > g.HomeScore);
                row.Text(g.Played ? g.Shootout ? "SO" : g.Overtime ? "OT" : "" : "at", "score-mid");
                Team(g.Home, g.HomeScore, g.HomeScore > g.AwayScore);
            }
            if (games.Count > 8) card.Text($"and {games.Count - 8} more", "dim fact-note");
        }

        private void Scorers(VisualElement card, LeagueOverview o)
        {
            card.Text(o.Phase == "playoffs" ? "PLAYOFF SCORING" : "SCORING LEADERS", "section");
            if (Data.Scorers.Count == 0) card.Text("Nobody has played yet.", "dim");
            var teams = o.Teams.ToDictionary(t => t.Id);
            var all = Data.Scorers.Select(s => s.Player.Id).ToList();
            var place = 0;
            foreach (var s in Data.Scorers)
            {
                var row = card.Press("", () => Frame.OpenPlayer(s.Player.Id, all), "line opens tall");
                row.name = $"scorer {s.Player.Id}";
                row.Text($"{++place}", "dim line-place");
                if (s.Player.TeamId != null && teams.TryGetValue(s.Player.TeamId, out var t)) row.Logo(t, "crest-row");
                var words = row.Box("line-words");
                words.Text(s.Player.Name, "line-name");
                words.Text($"{s.Player.Pos}, {Words.N(s.Gp)} games", "dim small");
                row.Text(Words.N(s.Value), "line-big");
            }
        }

        private void News(VisualElement card, LeagueOverview o)
        {
            card.Text("AROUND THE LEAGUE", "section");
            if (Data.News.Count == 0) card.Text("Quiet so far.", "dim");
            var n = 0;
            foreach (var item in Data.News.Take(8))
            {
                var row = item.Players.Count > 0
                    ? card.Press("", () => Frame.OpenPlayer(item.Players[0].Id, item.Players.Select(p => p.Id).ToList()), "story opens")
                    : card.Box("story");
                row.name = $"story {n++}";
                if (item.Teams.Count > 0) row.Logo(item.Teams[0], "crest-row");
                else row.Box("crest crest-row");
                var words = row.Box("line-words");
                words.Text(item.Headline, "story-text");
                words.Text(item.Season == o.Season && o.Phase != "offseason" ? Words.Date(item.Season, item.Day) : Words.Season(item.Season), "dim small");
            }
        }
    }
}
