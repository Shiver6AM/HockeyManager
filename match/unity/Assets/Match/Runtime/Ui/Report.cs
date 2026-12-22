#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using HockeyGM.Match;
using HockeyGM.Match.Contract;
using HockeyGM.Match.Sim;
using HockeyGM.Match.View;
using UnityEngine;
using UnityEngine.UIElements;
using CoreMatch = HockeyGM.Match.Sim.Match;

namespace HockeyGM.Game
{
    /// <summary>The box score: between periods, when paused, and at the end.</summary>
    public static class Report
    {
        public static VisualElement Build(VisualElement parent, CoreMatch m)
        {
            var root = parent.Box("report");
            Header(root, m);
            var tabs = root.Box("segments tabs");
            var pages = root.Box("pages");
            var names = new[] { "Summary", m.Setup.Away.City, m.Setup.Home.City };
            var buttons = new List<Button>();
            void Open(int k)
            {
                for (var j = 0; j < buttons.Count; j++) buttons[j].EnableInClassList("on", j == k);
                pages.Clear();
                var scroll = pages.Add(new ScrollView(ScrollViewMode.Vertical), "scroll");
                if (k == 0) Summary(scroll.contentContainer, m);
                else Players(scroll.contentContainer, m, k == 1 ? Side.Away : Side.Home);
            }
            for (var i = 0; i < names.Length; i++)
            {
                var k = i;
                buttons.Add(tabs.Press(names[i], () => Open(k), "segment"));
            }
            Open(0);
            return root;
        }

        private static void Header(VisualElement root, CoreMatch m)
        {
            var head = root.Box("report-head");
            void Team(TeamSetup t, int score, bool right)
            {
                var e = head.Box(right ? "report-team right" : "report-team");
                e.Badge(t, "badge small");
                var words = e.Box("report-words");
                words.Text(t.City, "report-city");
                words.Text(t.Name.ToUpperInvariant(), "report-name");
                e.Text(score.ToString(), "report-score");
            }
            Team(m.Setup.Away, m.Away.Score, false);
            Team(m.Setup.Home, m.Home.Score, true);
        }

        private static void Summary(VisualElement page, CoreMatch m)
        {
            // Goals by period.
            var line = page.Box("table");
            var periods = Math.Max(m.Setup.Rules.Periods, m.Period);
            var head = line.Box("row head");
            head.Text("", "cell wide");
            for (var p = 1; p <= periods; p++) head.Text(Hud.Period(p, false), "cell");
            if (m.ShootoutWinner.HasValue) head.Text("SO", "cell");
            head.Text("T", "cell total");
            foreach (var t in new[] { m.Away, m.Home })
            {
                var row = line.Box("row");
                row.Text(t.Setup.Name, "cell wide");
                for (var p = 1; p <= periods; p++) row.Text(p > m.Period ? "" : m.GoalEvents.Count(g => g.TeamId == t.Setup.Id && g.Period == p).ToString(), "cell");
                if (m.ShootoutWinner.HasValue) row.Text(m.ShootoutWinner == t.Side ? "1" : "0", "cell");
                row.Text(t.Score.ToString(), "cell total");
            }

            // The two teams against each other.
            var stats = page.Box("compare");
            int Sum(Side s, Func<PlayerState, int> of) => m.Players.Where(p => p.Side == s).Sum(of);
            void Compare(string label, int away, int home, string? awayText = null, string? homeText = null)
            {
                var row = stats.Box("compare-row");
                row.Text(awayText ?? away.ToString(), "compare-number");
                var mid = row.Box("compare-mid");
                mid.Text(label, "compare-label");
                var bar = mid.Box("compare-bar");
                var total = Math.Max(1, away + home);
                foreach (var (n, team) in new[] { (away, m.Setup.Away), (home, m.Setup.Home) })
                {
                    var fill = bar.Box("compare-fill");
                    fill.style.width = Length.Percent(100f * n / total);
                    fill.style.backgroundColor = Ui.OnDark(Ui.Colour(team, 0, Color.gray));
                }
                row.Text(homeText ?? home.ToString(), "compare-number right");
            }
            Compare("Shots", m.Away.Shots, m.Home.Shots);
            Compare("Shot attempts", m.Away.ShotAttempts, m.Home.ShotAttempts);
            Compare("Hits", Sum(Side.Away, p => p.Hits), Sum(Side.Home, p => p.Hits));
            Compare("Blocked shots", Sum(Side.Away, p => p.Blocks), Sum(Side.Home, p => p.Blocks));
            Compare("Faceoffs won", m.Away.FaceoffWins, m.Home.FaceoffWins);
            Compare("Power play", m.Away.PpGoals, m.Home.PpGoals, $"{m.Away.PpGoals}/{m.Away.PpOpps}", $"{m.Home.PpGoals}/{m.Home.PpOpps}");
            Compare("Penalty minutes", m.Away.Pim, m.Home.Pim);

            if (m.IsOver) Stars(page, m);

            page.Text("SCORING", "section");
            if (m.GoalEvents.Count == 0) page.Text("No goals yet", "dim");
            foreach (var g in m.GoalEvents)
            {
                var assists = g.Assists.Count == 0 ? "unassisted" : string.Join(", ", g.Assists.Select(a => HudView.Name(m, a)));
                Play(page, m, g.TeamId, g.Period, g.Time, HudView.Name(m, g.Scorer) + (g.Strength == "EV" ? "" : $" ({g.Strength})"), assists);
            }
            page.Text("PENALTIES", "section");
            if (m.PenaltyEvents.Count == 0) page.Text("None", "dim");
            foreach (var p in m.PenaltyEvents) Play(page, m, p.TeamId, p.Period, p.Time, HudView.Name(m, p.PlayerId), $"{p.Minutes} min, {p.Infraction.ToLowerInvariant()}");
        }

        private static void Stars(VisualElement page, CoreMatch m)
        {
            page.Text("THREE STARS", "section");
            var stars = page.Box("stars");
            var n = 0;
            foreach (var id in ResultBuilder.Build(m).Box.Stars.Take(3))
            {
                var p = m.Players[m.IndexOf(id)];
                var star = stars.Box("star");
                star.Text($"{++n}", "star-number");
                var words = star.Box("star-words");
                words.Text(HudView.Name(m, id), "star-name");
                var team = m.Team(p.Side).Setup.Abbr;
                words.Text(p.IsGoalie ? $"{team}, {p.ShotsAgainst - p.GoalsAgainst} saves on {p.ShotsAgainst}" : $"{team}, {p.Goals} G, {p.Assists} A", "dim");
            }
        }

        private static void Play(VisualElement page, CoreMatch m, string teamId, int period, double time, string who, string what)
        {
            var t = teamId == m.Setup.Home.Id ? m.Setup.Home : m.Setup.Away;
            var row = page.Box("play");
            row.Text($"{Hud.Period(period, false)} {Hud.Clock((int)time)}", "play-time");
            row.Text(t.Abbr, "play-team").style.color = Ui.OnDark(Ui.Colour(t, 0, Color.white));
            row.Text(who, "play-who");
            row.Text(what, "dim");
        }

        private static readonly string[] SkaterHead = { "G", "A", "+/-", "SOG", "HIT", "BLK", "PIM", "FO", "TOI" };
        private static readonly string[] GoalieHead = { "SA", "SV", "GA", "SV%", "TOI" };

        private static void Players(VisualElement page, CoreMatch m, Side side)
        {
            static string Time(int ticks) => Hud.Clock(ticks / CoreInfo.TickRate);
            static VisualElement Table(VisualElement page, string who, string[] columns)
            {
                var table = page.Box("table");
                var head = table.Box("row head");
                head.Text(who, "cell wide");
                foreach (var h in columns) head.Text(h, "cell");
                return table;
            }
            static void Row(VisualElement table, string who, params string[] cells)
            {
                var row = table.Box("row");
                row.Text(who, "cell wide");
                foreach (var c in cells) row.Text(c, "cell");
            }

            var skaters = Table(page, "Skater", SkaterHead);
            foreach (var p in m.Players.Where(p => p.Side == side && !p.IsGoalie).OrderByDescending(p => p.Goals * 2 + p.Assists).ThenByDescending(p => p.IceTicks))
                Row(skaters, $"{p.Setup.FirstName} {p.Setup.LastName}, {p.Setup.Pos}", p.Goals.ToString(), p.Assists.ToString(),
                    p.PlusMinus > 0 ? $"+{p.PlusMinus}" : p.PlusMinus.ToString(), p.ShotsOnGoal.ToString(), p.Hits.ToString(), p.Blocks.ToString(),
                    p.Pim.ToString(), p.FaceoffsWon + p.FaceoffsLost > 0 ? $"{p.FaceoffsWon}-{p.FaceoffsLost}" : "", Time(p.IceTicks));
            var goalies = Table(page, "Goalie", GoalieHead);
            foreach (var p in m.Players.Where(p => p.Side == side && p.IsGoalie && p.IceTicks > 0))
            {
                var saves = p.ShotsAgainst - p.GoalsAgainst;
                Row(goalies, $"{p.Setup.FirstName} {p.Setup.LastName}", p.ShotsAgainst.ToString(), saves.ToString(), p.GoalsAgainst.ToString(),
                    p.ShotsAgainst == 0 ? "" : (saves / (double)p.ShotsAgainst).ToString(".000", CultureInfo.InvariantCulture), Time(p.IceTicks));
            }
        }
    }
}
