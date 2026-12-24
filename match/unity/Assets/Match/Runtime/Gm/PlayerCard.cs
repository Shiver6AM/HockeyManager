#nullable enable
using System.Collections.Generic;
using System.Linq;
using HockeyGM.Season;
using UnityEngine.UIElements;

namespace HockeyGM.Game.Gm
{
    /// <summary>A player at a glance, on the sheet beside the table he's in. The rest is on his page (<see cref="PlayerScreen"/>).</summary>
    internal static class PlayerCard
    {
        public static void Draw(VisualElement sheet, PlayerPage page, LeagueView frame, IReadOnlyList<string> beside)
        {
            sheet.Clear();
            var p = page.Player;
            var head = sheet.Box("who");
            frame.Portrait(head.Box("who-face"), p);
            var words = head.Box("who-words");
            var name = words.Text(p.Name, "who-name");
            name.style.fontSize = UnityEngine.Mathf.Clamp(700f / p.Name.Length, 28, 44);
            words.Text(Words.About(p), "who-text");
            var now = words.Box("who-now");
            if (p.Scouted)
            {
                now.Overall(p);
                now.Text("could reach", "who-text");
                now.Pot(p.Grade, "beside");
            }
            else now.Text("Your scouts haven't watched him yet", "who-text");
            words.Text($"{Words.Height(p.Height)}, {Words.N(p.Weight)} lb, {(p.Goalie ? "catches" : "shoots")} {(p.Shoots == "R" ? "right" : "left")}", "who-text");

            var body = sheet.Add(new ScrollView(ScrollViewMode.Vertical) { horizontalScrollerVisibility = ScrollerVisibility.Hidden }, "side-list").contentContainer;
            if (p.Injury != null) body.Text($"{p.Injury}. {Words.Out(p)}.", "who-hurt");
            var names = p.Goalie ? Words.GoalieLong : Words.SkaterLong;
            for (var i = 0; i < p.Ratings.Length && i < 8; i++) body.Skill(names[i], p.Ratings[i]);

            body.Text("Contract", "section spaced");
            Contract(body, p, frame.Overview!);

            if (page.Games.Count > 0 && p.Team != null) LastGames(body, page, 5, false);
            var foot = sheet.Box("side-foot");
            var go = foot.Press("His page", () => frame.OpenPlayer(p.Id, beside), "solid");
            (go.name, go.focusable) = ("his page", !Device.Pad); // (A on his row does it)
        }

        /// <summary>His pay, how long for, and what then.</summary>
        internal static void Contract(VisualElement body, PlayerInfo p, LeagueOverview o)
        {
            if (p.Salary is not double s)
            {
                body.Said("Salary", p.Prospect ? "Not drafted yet" : p.Team == null ? "Free agent" : "Not signed");
                return;
            }
            var first = o.Season + (o.Phase == "offseason" ? 1 : 0);
            body.Said("Salary", $"{Words.Money(s)} a year, {Words.Deal(p).ToLowerInvariant()}");
            body.Said("Left", p.YearsLeft <= 1 ? "This season only" : $"{Words.N(p.YearsLeft)} seasons, to {Words.N(first + p.YearsLeft)}");
            body.Said("After that", p.NextSalary is double next ? $"{Words.Money(next)} for {Words.Some(p.NextYears, "season")}, agreed" : Words.Then(p.ExpiresAs));
        }

        /// <summary>His team's last games and what he did in them.</summary>
        internal static void LastGames(VisualElement body, PlayerPage page, int most, bool wide)
        {
            var (p, team) = (page.Player, page.Player.Team!.Id);
            string If(PlayerGame g, string s) => g.Played ? s : "–";
            var columns = new List<Column<PlayerGame>>
            {
                new Column<PlayerGame> { Title = "Last games", Width = wide ? 240 : 170, Left = true, Text = g => Words.Against(g.Game, team), Class = _ => "strong" },
                new Column<PlayerGame> { Title = "", Width = wide ? 190 : 130, Left = true, Text = g => Words.Result(g.Game, team) },
            };
            Column<PlayerGame> C(string title, System.Func<PlayerGame, string> text, int width, string style = "") => new Column<PlayerGame> { Title = title, Width = width, Text = g => If(g, text(g)), Class = _ => style };
            if (p.Goalie)
            {
                columns.Add(C("Shots", g => Words.N(g.Sa), 70));
                columns.Add(C("GA", g => Words.N(g.Ga), 50, "strong"));
                if (wide) columns.Add(C("SV%", g => Words.Pct(g.Sa > 0 ? 1 - g.Ga / g.Sa : (double?)null), 80));
            }
            else
            {
                columns.Add(C("G", g => Words.N(g.G), 44, "strong"));
                columns.Add(C("A", g => Words.N(g.A), 44, "strong"));
                if (wide) columns.Add(C("+/−", g => Words.Signed(g.Pm), 60));
                columns.Add(C("Shots", g => Words.N(g.Shots), 70));
                if (wide) columns.Add(C("Hits", g => Words.N(g.Hits), 60));
            }
            if (wide) columns.Add(C("Ice time", g => Words.Time(g.Toi), 90));
            body.Add(new DataTable<PlayerGame>("last games " + wide, columns, page.Games.Take(most).ToList(), g => $"game {Words.N(g.Game.Id)}"), "spaced");
        }
    }
}
