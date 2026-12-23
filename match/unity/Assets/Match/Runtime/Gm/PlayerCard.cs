#nullable enable
using System.Linq;
using HockeyGM.Season;
using UnityEngine;
using UnityEngine.UIElements;

namespace HockeyGM.Game.Gm
{
    /// <summary>A player at a glance, at the side of whatever page he was pressed on.</summary>
    public static class PlayerCard
    {
        public static void Draw(VisualElement panel, PlayerInfo p, LeagueView frame, bool others)
        {
            panel.Clear();
            var head = panel.Box("who");
            head.style.borderTopColor = p.Team == null ? new Color(0.24f, 0.31f, 0.47f) : LeagueView.Paint(p.Team);
            if (p.Team != null) head.Logo(p.Team, "crest-ghost");
            frame.Portrait(head.Box("who-face"), p);
            var words = head.Box("who-words");
            words.Text(p.FirstName, "hero-city");
            words.Text(p.LastName, "who-name");
            words.Text($"{p.Positions}  ·  {Words.N(p.Age)}  ·  {Words.Height(p.Height)}, {Words.N(p.Weight)} lb  ·  {(p.Goalie ? "catches" : "shoots")} {(p.Shoots == "R" ? "right" : "left")}", "dim");
            var rating = head.Box("who-rating");
            rating.Text(p.Scouted ? Words.N(p.Overall) : "?", "who-overall " + (p.Scouted ? Words.Tone(p.Overall) : "dim"));
            rating.Text(p.Change is double c && c != 0 ? $"{Words.Signed(c)} this year" : "Overall", p.Change is > 0 ? "tone-good small" : p.Change is < 0 ? "tone-bad small" : "dim small");

            var list = panel.Add(new ScrollView(ScrollViewMode.Vertical), "drawer-list");
            var body = list.contentContainer;
            if (p.Injury != null) body.Text($"{p.Injury}. {Words.Out(p)}.", "who-hurt");
            var line = body.Box("who-line");
            if (p.Scouted) line.Text(p.Grade, "grade big " + Words.GradeTone(p.Grade));
            var made = line.Box("line-words");
            made.Text(p.Scouted ? p.Projection : "Your scouts haven't watched him yet", "line-name");
            made.Text(!p.Scouted ? p.Archetype : $"{p.Archetype}  ·  {(p.Coachability == "Average" ? "average to coach" : p.Coachability.ToLowerInvariant())}", "dim small");
            if (p.Team != null)
            {
                var go = line.Press("", () => frame.OpenTeam(p.Team.Id), "who-team opens");
                go.name = "his team";
                go.Logo(p.Team, "crest-row");
                go.Text(p.Farm ? $"{p.Team.City}'s farm" : p.Team.City, "line-name");
            }
            else line.Text(p.Prospect ? "Draft prospect" : "Free agent", "soft");

            body.Text("Contract", "section");
            var then = p.ExpiresAs == "UFA" ? "an unrestricted free agent" : "a restricted free agent";
            body.Text(p.Salary is not double s ? "No contract"
                : p.YearsLeft == 1 ? $"{Words.Money(s)}, up after this season, when he's {then}"
                : $"{Words.Money(s)} a year for {Words.N(p.YearsLeft)} seasons with this one, then he's {then}", "who-text");
            if (p.NextSalary is double next) body.Text($"Signed on for {Words.N(p.NextYears)} more at {Words.Money(next)}", "who-text");
            if (p.EntryLevel || p.TwoWay) body.Text(p.EntryLevel ? "Entry-level deal" : "Two-way deal: paid less while he's on the farm", "dim");

            body.Text("This season", "section");
            var facts = body.Box("facts");
            if (p.Skater is { Gp: > 0 } k)
            {
                foreach (var (value, label) in new[]
                         {
                             (Words.N(k.Gp), "GP"), (Words.N(k.G), "G"), (Words.N(k.A), "A"), (Words.N(k.P), "P"), (Words.Signed(k.Pm), "+/−"), (Words.N(k.Hits), "Hits"), (Words.N(k.Blk), "Blocks"), (Words.Time(k.PerGame), "Ice time"),
                         }) Fact(facts, value, label);
            }
            else if (p.GoalieStats is { Gp: > 0 } g)
            {
                foreach (var (value, label) in new[]
                         {
                             (Words.N(g.Gp), "GP"), ($"{Words.N(g.W)}-{Words.N(g.L)}-{Words.N(g.Otl)}", "W-L-OTL"), (Words.Pct(g.SavePct), "SV%"), (Words.Average(g.Average), "GAA"), (Words.N(g.So), "SO"),
                         }) Fact(facts, value, label);
            }
            else facts.Text(p.MinorGames > 0 ? $"{Words.N(p.MinorGames)} games on the farm{(p.Goalie ? "" : $": {Words.N(p.MinorGoals)} goals, {Words.N(p.MinorAssists)} assists")}" : "Hasn't played yet", "dim");

            if (p.Ratings.Length > 0) body.Text("Ratings", "section");
            var grid = body.Box("skills");
            var names = p.Goalie ? Words.GoalieLong : Words.SkaterLong;
            for (var i = 0; i < p.Ratings.Length; i++) Skill(grid, names[i], p.Ratings[i]);
            if (p.Roles.Length > 0)
            {
                body.Text("At his best", "section");
                var roles = body.Box("skills");
                foreach (var (value, i) in p.Roles.Select((v, i) => (v, i)).OrderByDescending(r => r.v).Take(4)) Skill(roles, Systems.RoleLabels[i], value);
            }
            if (p.Traits.Count > 0) body.Text("Traits", "section");
            foreach (var t in p.Traits)
            {
                var row = body.Box("who-trait");
                row.Box($"trait large tier-{t.Tier}");
                var said = row.Box("line-words");
                said.Text($"{t.Label}, {t.TierName.ToLowerInvariant()}", "line-name");
                said.Text(t.Help, "dim small wrap");
            }

            var foot = panel.Box("foot");
            if (others)
            {
                foot.Press("‹", () => frame.Beside(-1), "button slim").name = "player before";
                foot.Press("›", () => frame.Beside(1), "button slim").name = "player after";
            }
            foot.Press("His look", () => frame.OpenLook(p), "button");
            foot.Press("Close", () => frame.Shut(), "button first");
        }

        private static void Fact(VisualElement facts, string value, string label)
        {
            var f = facts.Box("fact");
            f.Text(value, "fact-value");
            f.Text(label, "fact-label");
        }

        private static void Skill(VisualElement grid, string name, double value)
        {
            var s = grid.Box("skill");
            var top = s.Box("skill-top");
            top.Text(name, "skill-name");
            top.Text(Words.N(value), "skill-value " + Words.Tone(value));
            var fill = s.Box("bar").Box("bar-fill " + (value >= 85 ? "fill-top" : value >= 76 ? "fill-good" : value >= 64 ? "fill-fair" : "fill-low"));
            fill.style.width = Length.Percent(Mathf.Clamp01((float)(value - 30) / 69) * 100);
        }
    }
}
