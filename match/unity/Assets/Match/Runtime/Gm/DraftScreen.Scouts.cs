#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using HockeyGM.Season;
using UnityEngine;
using UnityEngine.UIElements;

namespace HockeyGM.Game.Gm
{
    // The scouts: who they are, what they know, and where they go.
    public sealed partial class DraftScreen
    {
        private static readonly string[] Short = { "West", "Ont", "Que", "USA", "Swe", "Fin", "Rus", "Cen" };

        private ScoutRow? Scout => Data.Scouts!.Scouts.Concat(Data.Scouts.Pool).FirstOrDefault(s => s.Id == Him);

        internal static string Region(ScoutsPage s, string? id) => s.Regions.Find(r => r.Id == id)?.Name ?? "";

        /// <summary>What he's doing now: "Sweden, by his own choice".</summary>
        internal static string Doing(ScoutsPage s, ScoutRow x) => x.Assignment switch
        {
            "players" => $"Following {Words.Some(x.Following.Count, "prospect")}", "auto" => x.RegionId == null ? "Between trips" : $"{Region(s, x.RegionId)}, his choice", _ => Region(s, x.Assignment),
        };

        private void Staff(VisualElement list)
        {
            var s = Data.Scouts!;
            List<Column<ScoutRow>> Columns(string heading, bool ours)
            {
                var c = new List<Column<ScoutRow>>
                {
                    new Column<ScoutRow> { Title = "Name", Heading = heading, Width = 184, Left = true, ByName = x => x.Name.Split(' ').Last(), Text = x => x.Name, Class = _ => "strong" },
                    new Column<ScoutRow> { Title = "Rating", Width = 62, Tags = true, By = x => x.Skill, Draw = (cell, x) => cell.Tag(x.Skill, Heat.OfStaff(x.Skill)) },
                    new Column<ScoutRow> { Title = "Best", Help = "How sure he can get of a region on his own", Width = 54, By = x => x.Best, Text = x => $"{Words.N(x.Best * 100)}%", Class = x => "strong " + OfSure(x.Best) },
                    ours ? Cells.Written<ScoutRow>("Working", "", x => Doing(s, x), 240) : Cells.Written<ScoutRow>("Knows best", "", x => s.Regions[Array.IndexOf(x.Knows, x.Knows.Max())].Name, 240),
                };
                for (var i = 0; i < Short.Length; i++)
                {
                    var k = i;
                    c.Add(new Column<ScoutRow> { Title = Short[k], Help = $"How well he knows {s.Regions[k].Name}", Width = 48, By = x => x.Knows[k], Text = x => Words.N(x.Knows[k]), Class = x => Heat.OfStaff(x.Knows[k]) });
                }
                c.Add(Cells.Number<ScoutRow>("Salary", "A year, from the owner's budget and not the cap", x => x.Salary, x => Words.Money(x.Salary), 80));
                c.Add(Cells.Number<ScoutRow>("Yrs", "Years left", x => x.YearsLeft, width: 40));
                return c;
            }
            DataTable<ScoutRow> Table(string kind, string heading, IReadOnlyList<ScoutRow> rows, bool ours) => new DataTable<ScoutRow>(kind, Columns(heading, ours), rows, x => x.Id, (x, _) => Pressed(x.Id), by: "Rating");
            if (s.Scouts.Count == 0) list.Text("You have no scouts. Hire some below, or you'll draft blind.", "dim");
            else Rows(list, Table("scouts", $"Yours, {s.Scouts.Count} of {s.MostScouts}", s.Scouts, true), x => x.Id);
            // What they know together.
            list.Add(new DataTable<RegionRow>("regions", new List<Column<RegionRow>>
            {
                new Column<RegionRow> { Title = "Region", Heading = "What you know", Width = 184, Left = true, ByName = r => r.Name, Text = r => r.Name, Class = _ => "strong" },
                Cells.Written<RegionRow>("Leagues", "", r => r.Leagues, 262),
                Cells.Number<RegionRow>("Prospects", "In this year's class", r => r.Prospects, width: 84),
                new Column<RegionRow> { Title = "Sure", Help = "How sure your scouts are of it together", Width = 56, By = r => r.Sure, Text = r => $"{Words.N(r.Sure * 100)}%", Class = r => "strong " + OfSure(r.Sure) },
                new Column<RegionRow> { Title = "", Width = 170, Draw = (cell, r) => cell.Box("bar cell-bar").Box("bar-fill " + OfSure(r.Sure)).style.width = Length.Percent((float)r.Sure * 100) },
                Cells.Written<RegionRow>("From", "What each scout has seen of it", r => r.Reads.Count == 0 ? "Nobody has been" : string.Join(", ", r.Reads.Select(x => $"{x.Scout.Split(' ').Last()} {Words.N(x.Read * 100)}%")), 350),
            }, s.Regions, r => "region " + r.Id, by: "Sure"), "after");
            if (s.Pool.Count > 0) Rows(list, Table("scouts for hire", "Could be hired", s.Pool, false), x => x.Id);
        }

        private void ScoutSheet(VisualElement side)
        {
            var s = Data.Scouts;
            if (s == null) return;
            if (Scout is not { } x)
            {
                side.Text("Your scouts", "side-title");
                side.Text("Nobody works for you yet.", "who-text soft");
                return;
            }
            var ours = s.Scouts.Contains(x);
            side.Text(x.Name, "who-name").style.fontSize = Mathf.Clamp(620f / x.Name.Length, 26, 40);
            var now = side.Box("who-now");
            now.Tag(x.Skill, Heat.OfStaff(x.Skill));
            now.Text($"Scout, {Words.Money(x.Salary)} a year for {Words.Some(x.YearsLeft, "season")}", "who-text beside");
            side.Text($"On his own he can get {Words.N(x.Best * 100)}% sure of a region. Two scouts in one place learn more together.", "who-text soft");
            if (!ours)
            {
                side.Text("What he knows", "section spaced");
                Knows(side, s, x);
                if (s.Scouts.Count >= s.MostScouts) side.Text($"You have {s.MostScouts} scouts, which is as many as there may be.", "who-text");
                else side.Press("Hire him", () => Frame.Do(Frame.League.HireStaff(x.Id), () => Frame.Say($"{x.Name} works for you now.")), "solid first offer-make").name = "hire";
                return;
            }
            side.Text("Now", "section spaced");
            side.Text(Doing(s, x) + ".", "who-text");
            foreach (var (p, sure) in x.Following) side.Said($"{p.Name}, {p.Pos}", $"{Words.N(sure * 100)}%", OfSure(sure));
            side.Press("Send him somewhere", () => Choose(s, x, "Where does he go?", w => Send(x, w)), "solid first offer-make").name = "send";
            var foot = side.Box("side-foot");
            if (s.Window != null) foot.Press(x.Trips.Count > 0 ? "Change his trips" : "Plan his trips", () => Plan(s, x), "solid").name = "plan";
            foot.Press("Let him go", () => Frame.Sure($"Let {x.Name} go?", "He's paid what's left of his deal, and what he knows of this year's class stays with you.", "Let him go", () => Frame.Do(Frame.League.ReleaseStaff(x.Id))), "solid").name = "release";
            if (x.Trips.Count > 0)
            {
                side.Text(x.TripsNextSeason ? "His trips next season" : "His trips", "section spaced");
                var season = Data.Scouts!.Season + (x.TripsNextSeason ? 1 : 0);
                foreach (var t in x.Trips)
                    side.Said($"{Where(s, t.Where, t.Players.Select(p => p.Id).ToList())}{(t.Now ? ", now" : "")}", $"{Words.Date(season, t.From).Split(',').Last().Trim()} to {Words.Date(season, t.To).Split(',').Last().Trim()}", t.Now ? "ours" : t.Done ? "soft" : "");
                side.Press("Clear his trips", () => Frame.Do(Frame.League.PlanTrips(x.Id, Array.Empty<(double, string, IReadOnlyList<string>?)>())), "solid offer-make").name = "clear";
            }
            side.Text("What he knows", "section spaced");
            Knows(side, s, x);
        }

        private static void Knows(VisualElement side, ScoutsPage s, ScoutRow x)
        {
            foreach (var (r, i) in s.Regions.Select((r, i) => (r, i)).OrderByDescending(p => x.Knows[p.i])) side.Skill(r.Name, x.Knows[i], Heat.OfStaff(x.Knows[i]));
        }

        private string Where(ScoutsPage s, string where, IReadOnlyList<string>? players) =>
            where == "auto" ? "His own choice" : where != "players" ? Region(s, where) : players?.Count == 1 && Data.Draft.Class.Find(r => r.Player.Id == players[0]) is { } one ? one.Player.Name : Words.Some(players?.Count ?? 0, "prospect");

        /// <summary>Somewhere to send him: a region, wherever he likes, or after prospects being watched.</summary>
        private void Choose(ScoutsPage s, ScoutRow x, string title, Action<(string Where, IReadOnlyList<string>? Players)> then)
        {
            var panel = Frame.OpenAsk(title);
            panel.AddToClassList("wide");
            var two = panel.Box("ask-two");
            var (left, right) = (two.Box("ask-half"), two.Box("ask-half"));
            left.Press("Wherever he likes", () => then(("auto", null)), "pop-item first").name = "to auto";
            foreach (var (r, i) in s.Regions.Select((r, i) => (r, i)))
            {
                var b = (i < 4 ? left : right).Press("", () => then((r.Id, null)), "pop-item choice");
                b.name = "to " + r.Id;
                b.Text(r.Name, "choice-name");
                b.Text($"knows {Words.N(x.Knows[i])}", "choice-how " + Heat.OfStaff(x.Knows[i]));
                b.Text($"you're {Words.N(r.Sure * 100)}% sure", "choice-how " + OfSure(r.Sure));
            }
            if (s.CanFollow)
            {
                var watched = Data.Draft.Class.Where(r => r.Watched).GroupBy(r => r.LeagueName).ToList();
                right.Text(watched.Count == 0 ? "To send him after prospects, watch some first." : "Or after those you're watching", "section spaced");
                foreach (var g in watched)
                {
                    var ids = g.Take(s.MostFollowed).Select(r => r.Player.Id).ToList();
                    right.Press($"{g.Key}: {string.Join(", ", g.Take(3).Select(r => r.Player.LastName))}{(g.Count() > 3 ? $" and {Math.Min(g.Count(), s.MostFollowed) - 3} more" : "")}", () => then(("players", ids)), "pop-item").name = "after " + g.Key;
                }
            }
            panel.Box("ask-foot").Press("Cancel", () => Frame.Shut(), "solid");
            Frame.LandOn("");
        }

        private void Send(ScoutRow x, (string Where, IReadOnlyList<string>? Players) to)
        {
            Frame.Shut();
            Frame.Do(to.Where == "players" ? Frame.League.FollowProspects(x.Id, to.Players!) : Frame.League.AssignScout(x.Id, to.Where), () => Frame.Say($"{x.Name}: {Where(Data.Scouts!, to.Where, to.Players)}."));
        }

        // ------------------------------------------------------------------ trips

        private void Plan(ScoutsPage s, ScoutRow x)
        {
            var trips = x.Trips.Where(t => !t.Done).Select(t => (t.Weeks, t.Where, Players: (IReadOnlyList<string>?)(t.Where == "players" ? t.Players.Select(p => p.Id).ToList() : null))).ToList();
            var most = s.Window!.Value.Weeks;
            // (One that's under way is planned again from today.)
            while (trips.Count > 1 && trips.Sum(t => t.Weeks) > most) trips.RemoveAt(trips.Count - 1);
            if (trips.Count == 1 && trips[0].Weeks > most) trips[0] = (most, trips[0].Where, trips[0].Players);
            Trips(s, x, trips, most);
        }

        private void Trips(ScoutsPage s, ScoutRow x, List<(double Weeks, string Where, IReadOnlyList<string>? Players)> trips, double most)
        {
            var panel = Frame.OpenAsk($"{x.Name}'s trips");
            panel.AddToClassList("wide");
            var left = panel.Text("", "ask-words");
            void Say()
            {
                var over = most - trips.Sum(t => t.Weeks);
                left.text = $"{(s.Window!.Value.NextSeason ? "Next season is" : "There are")} {Words.Some(most, "week")}{(s.Window.Value.NextSeason ? " long" : " left")}. {(over < 0 ? $"That's {Words.Some(-over, "week")} too many." : over == 0 ? "They're all planned." : $"{Words.Some(over, "week")} not planned: he stays on his last trip.")}";
                left.EnableInClassList("warn", over < 0);
            }
            for (var i = 0; i < trips.Count; i++)
            {
                var k = i;
                var row = panel.Box("trip");
                row.Add(new Dial(Where(s, trips[k].Where, trips[k].Players), 1, most, trips[k].Weeks, 1, v =>
                {
                    trips[k] = (v, trips[k].Where, trips[k].Players);
                    Say();
                }, v => Words.Some(v, "week")), i == 0 ? "first" : "");
                row.Press("Remove", () =>
                {
                    trips.RemoveAt(k);
                    Trips(s, x, trips, most);
                }, "solid").name = $"remove {k}";
            }
            Say();
            if (trips.Count < s.MostTrips)
                panel.Press("Add a trip", () => Choose(s, x, "Where does he go next?", w =>
                {
                    trips.Add((Math.Max(1, Math.Min(4, most - trips.Sum(t => t.Weeks))), w.Where, w.Players));
                    Trips(s, x, trips, most);
                }), "pop-item" + (trips.Count == 0 ? " first" : "")).name = "add trip";
            var foot = panel.Box("ask-foot");
            foot.Press("Cancel", () => Frame.Shut(), "solid");
            foot.Press("Send him", () =>
            {
                var planned = Frame.League.PlanTrips(x.Id, trips);
                Frame.Do(planned, () =>
                {
                    Frame.Shut();
                    Frame.Say(trips.Count == 0 ? $"{x.Name} has no trips planned." : $"{x.Name} has {Words.Some(trips.Count, "trip")} planned.");
                });
            }, "solid").name = "yes";
            Frame.LandOn("");
        }
    }
}
