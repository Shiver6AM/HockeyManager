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
    // The scouts: what's known of each region, who they are, where they go, and who could be hired. What's planned for one opens under his row.
    public sealed partial class DraftScreen
    {
        private static readonly string[] Short = { "West", "Ont", "Que", "USA", "Swe", "Fin", "Rus", "Cen" };

        /// <summary>One stop of the trips being planned.</summary>
        private sealed class Stop
        {
            public double Weeks;
            public string Where = "auto";
            public List<string>? Players;
        }

        /// <summary>What's open under a scout's row, "send", "follow" or "trips", and whose row it is.</summary>
        private string _what = "", _whose = "";
        private VisualElement? _under;
        private DataTable<ScoutRow>? _ours;
        private List<Stop> _stops = new List<Stop>();
        /// <summary>Which stop prospects are being chosen for, or -1 when he's sent after them now.</summary>
        private int _stop = -1;
        private string _playsIn = "";
        private List<string> _chosen = new List<string>();
        private bool _seenOnly;

        public override string? Within => _what == "" ? null : _what == "follow" ? "Back" : "Close it";
        public override void Out()
        {
            if (_what == "follow") Unfollow();
            else Close(true);
        }

        private void Close(bool draw)
        {
            var whose = _whose;
            (_what, _whose, _under, _stop) = ("", "", null, -1);
            if (!draw || _ours == null || whose == "") return;
            if (_ours.Opened == whose) _ours.Toggle(whose);
            _ours.Q<Button>(whose)?.Focus();
        }

        private void Open(ScoutRow x, string what)
        {
            if (_whose == x.Id && _what == what)
            {
                Close(true);
                return;
            }
            if (_ours!.Opened == x.Id) _ours.Toggle(x.Id);
            (_what, _whose, _stop) = (what, x.Id, -1);
            if (what == "trips") _stops = Start(Data.Scouts!, x);
            _ours.Toggle(x.Id);
            if (Device.Pad) Able().FirstOrDefault()?.Focus();
        }

        /// <summary>What's open is about something else now, or has changed: drawn again, and still on the same button.</summary>
        private void Refill()
        {
            if (_under == null || Data.Scouts?.Scouts.Find(s => s.Id == _whose) is not { } x) return;
            var at = _under.focusController?.focusedElement is Button b && _under.Contains(b) ? b.name : null;
            Fill(x, _under);
            if (at != null || Device.Pad) (Able().Find(y => y.name == at) ?? Able().FirstOrDefault())?.Focus();
        }

        private List<Button> Able() => _under?.Query<Button>().Where(b => b.enabledSelf && b.focusable).ToList() ?? new List<Button>();

        private void Fill(ScoutRow x, VisualElement under)
        {
            _under = under;
            under.Clear();
            under.AddToClassList("draft-form");
            var s = Data.Scouts!;
            if (_what == "send") SendForm(under, s, x);
            else if (_what == "follow") FollowForm(under, s, x);
            else if (_what == "trips") TripsForm(under, s, x);
        }

        internal static string Region(ScoutsPage s, string? id) => s.Regions.Find(r => r.Id == id)?.Name ?? "";

        /// <summary>What he's doing now: "Sweden, by his own choice".</summary>
        internal static string Doing(ScoutsPage s, ScoutRow x) => x.Assignment switch
        {
            "players" => $"Following {Words.Some(x.Following.Count, "prospect")}", "auto" => x.RegionId == null ? "Between trips" : $"{Region(s, x.RegionId)}, head scout's call", _ => Region(s, x.Assignment),
        };

        private void Staff(VisualElement sheet)
        {
            var s = Data.Scouts!;
            _ours = null;
            sheet.Text($"Every day in a region makes you surer of its prospects, faster with a skilled scout who knows it{(s.Head is { } head ? $" and a good head scout: {head.Name} is rated {Words.N(head.Skill)}" : "")}. One man only sees so much of a region, so knowing it well takes two. It starts again with each new class.", "draft-note top");

            sheet.Add(new DataTable<RegionRow>("regions", new List<Column<RegionRow>>
            {
                new Column<RegionRow> { Title = "Region", Heading = "Regions", Width = 190, Left = true, Text = r => r.Name, Class = _ => "strong" },
                new Column<RegionRow> { Title = "Leagues", Width = 260, Left = true, Text = r => r.Leagues },
                new Column<RegionRow> { Title = "Prospects", Help = "In this year's class", Width = 90, Text = r => Words.N(r.Prospects) },
                new Column<RegionRow> { Title = "Sure", Help = "How sure your scouts are of it together", Width = 60, Text = r => $"{Words.N(r.Sure * 100)}%", Class = r => "strong " + OfSure(r.Sure) },
                new Column<RegionRow> { Width = 150, Draw = (cell, r) => cell.Box("bar cell-bar").Box("bar-fill " + OfSure(r.Sure)).style.width = Length.Percent((float)r.Sure * 100) },
                new Column<RegionRow> { Title = "There now", Width = 300, Left = true, Text = r => r.Here.Count == 0 ? "Nobody" : string.Join(", ", r.Here), Class = r => r.Here.Count == 0 ? "soft" : "" },
                new Column<RegionRow> { Title = "What each has seen", Help = "Each scout's own read of it this season. Together they see what one would miss.", Width = 420, Left = true, Text = r => string.Join(", ", r.Reads.Select(x => $"{x.Scout.Split(' ').Last()} {Words.N(x.Read * 100)}%")) },
            }, s.Regions, r => "region " + r.Id));

            sheet.Text($"Your scouts, {s.Scouts.Count} of {s.MostScouts}. They're paid {Words.Money(s.Payroll)} a year.", "section draft-title");
            if (s.Scouts.Count == 0) sheet.Text("You have no scouts. Hire some below, or you'll draft blind.", "dim");
            else
            {
                var columns = Scouted(s, "Yours");
                columns.Insert(3, Cells.Written<ScoutRow>("Working", "Where he is, and what he adds in a day there", x => Doing(s, x) + (x.PerDay is double d ? $", +{d.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)} a day" : ""), 270));
                columns.Insert(4, new Column<ScoutRow> { Title = "Then", Help = "His schedule from here", Width = 190, Left = true, Spare = 1, Text = x => Then(s, x), Class = _ => "soft" });
                columns.Add(Acts<ScoutRow>(316, x => x.Id, x => new[]
                {
                    new RowAct("Send", () => Open(x, "send")) { Main = true, Help = "Choose where he goes now" },
                    new RowAct("Schedule", () => Open(x, "trips")) { Help = "Plan his trips, one after another", Why = s.Window == null ? "The regular season is over. He keeps his assignment until the draft." : null },
                    new RowAct(x.Settlement > 0 ? $"Let go, {Words.Money(x.Settlement)}" : "Let go", () => Frame.Do(Frame.League.ReleaseStaff(x.Id), () => Frame.Say($"{x.Name} doesn't work for you any more."))) { Harsh = true, Help = "Half of what's left on his deal after this season is paid out" },
                }));
                _ours = new DataTable<ScoutRow>("scouts", columns, s.Scouts, x => x.Id, (x, _) => Open(x, "send"), by: "Rating") { Below = Fill };
                Put(sheet, _ours);
                if (_what != "" && s.Scouts.Any(x => x.Id == _whose)) _ours.Toggle(_whose);
                else (_what, _whose) = ("", "");
            }

            sheet.Text("Scouts available", "section draft-title");
            var full = s.Scouts.Count >= s.MostScouts;
            if (full) sheet.Text($"Your staff is full ({s.MostScouts}). Let a scout go to hire another.", "draft-note");
            if (s.Pool.Count == 0)
            {
                sheet.Text("Nobody is looking for work.", "dim");
                return;
            }
            var pool = Scouted(s, "For hire");
            pool.Insert(3, Cells.Written<ScoutRow>("Knows best", "", x => s.Regions[Array.IndexOf(x.Knows, x.Knows.Max())].Name, 270));
            pool.Add(Acts<ScoutRow>(90, x => x.Id, x => new[]
            {
                new RowAct("Hire", () => Frame.Do(Frame.League.HireStaff(x.Id), () => Frame.Say($"{x.Name} works for you now."))) { Main = true, Why = full ? $"Your staff is full ({s.MostScouts}). Let a scout go to hire another." : null },
            }));
            Put(sheet, new DataTable<ScoutRow>("scouts for hire", pool, s.Pool, x => x.Id, (x, _) => Frame.Say($"{x.Name} asks {Words.Money(x.Salary)} a year for {Words.Some(x.YearsLeft, "season")}. Press Hire to take him on."), by: "Rating"));
        }

        /// <summary>What there is to say about any scout.</summary>
        private static List<Column<ScoutRow>> Scouted(ScoutsPage s, string heading)
        {
            var c = new List<Column<ScoutRow>>
            {
                new Column<ScoutRow> { Title = "Name", Heading = heading, Width = 176, Left = true, ByName = x => x.Name.Split(' ').Last(), Text = x => x.Name, Class = _ => "strong" },
                new Column<ScoutRow> { Title = "Rating", Help = "How well he judges a prospect", Width = 62, Tags = true, By = x => x.Skill, Draw = (cell, x) => cell.Tag(x.Skill, Heat.OfStaff(x.Skill)) },
                new Column<ScoutRow> { Title = "Best", Help = "The most he can learn about a region on his own. A second scout there adds to it.", Width = 54, By = x => x.Best, Text = x => $"{Words.N(x.Best * 100)}%", Class = x => "strong " + OfSure(x.Best) },
            };
            for (var i = 0; i < Short.Length; i++)
            {
                var k = i;
                c.Add(new Column<ScoutRow> { Title = Short[k], Help = $"How well he knows {s.Regions[k].Name}", Width = 44, By = x => x.Knows[k], Text = x => Words.N(x.Knows[k]), Class = x => Heat.OfStaff(x.Knows[k]) });
            }
            c.Add(Cells.Number<ScoutRow>("Salary", "A year, from the owner's budget and not the cap", x => x.Salary, x => Words.Money(x.Salary), 76));
            c.Add(Cells.Number<ScoutRow>("Yrs", "Years left", x => x.YearsLeft, width: 38));
            return c;
        }

        /// <summary>What's still ahead on his schedule: "Sweden Nov 28, then Finland".</summary>
        private string Then(ScoutsPage s, ScoutRow x)
        {
            var ahead = x.Trips.Where(t => !t.Done && !t.Now).ToList();
            return ahead.Count == 0 ? "" : $"{Name(s, ahead[0])} {Day(Trips(s, x), ahead[0].From)}{(ahead.Count > 1 ? $", and {ahead.Count - 1} more" : "")}";
        }

        private static double Trips(ScoutsPage s, ScoutRow x) => s.Season + (x.TripsNextSeason ? 1 : 0);
        private static string Day(double season, double day) => Words.Date(season, day).Split(',').Last().Trim();
        private string Name(ScoutsPage s, TripRow t) => Where(s, t.Where, t.Players.Select(p => p.Id).ToList());

        private string Where(ScoutsPage s, string where, IReadOnlyList<string>? players) =>
            where == "auto" ? "Head scout's call" : where != "players" ? Region(s, where) : players is not { Count: > 0 } ? "Specific prospects" : players.Count == 1 && One(players[0]) is { } one ? one.Player.Name : $"{Words.Some(players.Count, "prospect")}{(One(players[0]) is { } first ? $" in the {first.LeagueName}" : "")}";

        private ClassRow? One(string id) => Data.Draft.Class.Find(r => r.Player.Id == id);

        // ------------------------------------------------------------------ where he goes now

        /// <summary>Everywhere he could go, each with how well he knows it and how sure you are of it.</summary>
        private static void Places(VisualElement into, ScoutsPage s, ScoutRow x, string now, string? noPlayers, Action<string> go)
        {
            var places = into.Box("draft-places");
            void Place(string id, string name, double? knows, double? sure, string? why = null)
            {
                var b = places.Press("", () => go(id), "pop-item choice" + (id == now ? " on" : ""));
                b.name = "to " + id;
                b.SetEnabled(why == null);
                b.tooltip = why ?? "";
                b.Text(name, "choice-name");
                if (knows is double k) b.Text($"knows {Words.N(k)}", "choice-how " + Heat.OfStaff(k));
                if (sure is double y) b.Text($"{Words.N(y * 100)}% sure", "choice-how " + OfSure(y));
            }
            Place("auto", "Head scout's call", null, null);
            for (var i = 0; i < s.Regions.Count; i++) Place(s.Regions[i].Id, s.Regions[i].Name, x.Knows[i], s.Regions[i].Sure);
            Place("players", "Specific prospects…", null, null, noPlayers);
            if (noPlayers != null) into.Text(noPlayers, "draft-note");
        }

        private void SendForm(VisualElement under, ScoutsPage s, ScoutRow x)
        {
            under.Text($"Where {x.Name} goes now{(x.Trips.Count > 0 ? ". This takes the place of his schedule" : "")}", "section");
            Places(under, s, x, x.Assignment, s.FollowNote, id =>
            {
                if (id == "players") Follow(x, -1);
                else Finished(Frame.League.AssignScout(x.Id, id), $"{x.Name}: {Where(s, id, null)}.");
            });
            if (x.Following.Count == 0 && x.Trips.Count == 0) return;
            var two = under.Box("draft-balls");
            if (x.Following.Count > 0)
            {
                var one = two.Box("draft-half");
                one.Text($"Following {x.Following.Count} in the {One(x.Following[0].Player.Id)?.LeagueName ?? x.FollowsIn}", "section");
                foreach (var (p, sure) in x.Following) one.Said($"{p.Name}, {p.Pos}", $"{Words.N(sure * 100)}% sure", OfSure(sure));
            }
            if (x.Trips.Count > 0)
            {
                var one = two.Box("draft-half");
                one.Text(x.TripsNextSeason ? $"His schedule for {Words.Season(s.Season + 1)}" : "His schedule", "section");
                for (var i = 0; i < x.Trips.Count; i++)
                {
                    var t = x.Trips[i];
                    one.Said($"{Name(s, t)}{(t.Now ? ", now" : t.Done ? ", done" : "")}", $"{Day(Trips(s, x), t.From)} to {(i == x.Trips.Count - 1 ? "season's end" : Day(Trips(s, x), t.To))}", t.Now ? "ours" : t.Done ? "soft" : "");
                }
            }
        }

        /// <summary>Something has been decided about him: what was open closes once it's done.</summary>
        private void Finished(Task done, string said) => Frame.Do(done, () =>
        {
            Close(false);
            Frame.Say(said);
        });

        // ------------------------------------------------------------------ after particular prospects

        /// <param name="stop">The stop of his schedule it's for, or -1 to go now.</param>
        private void Follow(ScoutRow x, int stop)
        {
            _chosen = (stop >= 0 ? _stops[stop].Players : x.Following.Select(f => f.Player.Id))?.Where(id => One(id) != null).ToList() ?? new List<string>();
            _playsIn = _chosen.Count > 0 ? One(_chosen[0])!.LeagueName : "";
            (_what, _stop) = ("follow", stop);
            Refill();
        }

        /// <summary>Back to where the prospects were asked for.</summary>
        private void Unfollow()
        {
            _what = _stop >= 0 ? "trips" : "send";
            _stop = -1;
            Refill();
        }

        private void FollowForm(VisualElement under, ScoutsPage s, ScoutRow x)
        {
            var all = Data.Draft.Class;
            double Knows(string region) => s.Regions.FindIndex(r => r.Id == region) is >= 0 and var i ? x.Knows[i] : 0;
            // (The leagues of the regions he knows best first.)
            var leagues = all.GroupBy(r => r.LeagueName).Select(g => (Name: g.Key, g.First().RegionId, Count: g.Count(), Knows: Knows(g.First().RegionId))).OrderByDescending(l => l.Knows).ThenByDescending(l => l.Count).ToList();
            if (leagues.Count == 0) return;
            if (leagues.All(l => l.Name != _playsIn)) _playsIn = leagues[0].Name;
            var league = leagues.Find(l => l.Name == _playsIn);

            var head = under.Box("draft-clock");
            head.Text($"{x.Name} follows up to {s.MostFollowed} prospects of one league. The fewer he follows, the faster he learns about them, and faster still in a region he knows.", "who-text draft-who wide");
            var use = head.Press(_stop >= 0 ? $"Use {_chosen.Count}" : $"Follow {_chosen.Count}", () =>
            {
                if (_stop >= 0)
                {
                    _stops[_stop].Players = _chosen.ToList();
                    Unfollow();
                }
                else Finished(Frame.League.FollowProspects(x.Id, _chosen), $"{x.Name} is following {Words.Some(_chosen.Count, "prospect")}.");
            }, "solid first");
            use.name = "follow them";
            use.SetEnabled(_chosen.Count > 0);
            head.Press("Back", Unfollow, "solid").name = "back";

            var chips = under.Box("draft-leagues");
            foreach (var l in leagues)
                Chip(chips, $"{l.Name}, {l.Count}", l.Name == _playsIn, () =>
                {
                    if (_playsIn == l.Name) return;
                    _playsIn = l.Name;
                    _chosen.Clear();
                    Refill();
                }, $"{Region(s, l.RegionId)}. He knows it {Words.N(l.Knows)}.");
            var men = all.Where(r => r.LeagueName == _playsIn && (!_seenOnly || r.Player.Scouted)).ToList();
            var line = under.Box("draft-clock");
            line.Text($"{Region(s, league.RegionId)}, which he knows {Words.N(league.Knows)}. {_chosen.Count} of {s.MostFollowed} chosen.", "who-text draft-who wide");
            Chip(line, "Scouted only", _seenOnly, () =>
            {
                _seenOnly = !_seenOnly;
                Refill();
            });
            var watched = men.Where(r => r.Watched).Take(s.MostFollowed).Select(r => r.Player.Id).ToList();
            if (watched.Count > 0) Chip(line, $"Those you're watching, {watched.Count}", false, () =>
            {
                _chosen = watched;
                Refill();
            });

            void Turn(ClassRow r)
            {
                if (!_chosen.Remove(r.Player.Id) && _chosen.Count < s.MostFollowed) _chosen.Add(r.Player.Id);
                Refill();
            }
            var table = new DataTable<ClassRow>("follow", new List<Column<ClassRow>>
            {
                Named<ClassRow>(r => r.Player, r => r.Watched, 190, r => r.FollowedBy),
                Position(),
                Cells.Number<ClassRow>("Age", "On draft day", r => r.Age, width: 44),
                Cells.Written<ClassRow>("Club", "", r => r.Club, 170),
                Cells.Number<ClassRow>("GP", "Games this season", r => r.Gp, width: 44),
                Cells.Number<ClassRow>("P", "Points", r => r.Player.Goalie ? -1 : r.P, r => r.Player.Goalie ? "–" : Words.N(r.P), 44, style: "strong"),
                Ranked(), Overall(), Grade(), Projection(), Sure(),
                Acts<ClassRow>(110, r => r.Player.Id, r => new[] { _chosen.Contains(r.Player.Id) ? new RowAct("Following", () => Turn(r)) { On = true } : new RowAct("Follow", () => Turn(r)) { Why = _chosen.Count >= s.MostFollowed ? $"He can follow {s.MostFollowed}" : null } }),
            }, men, r => r.Player.Id, (r, _) => Turn(r), r => _chosen.Contains(r.Player.Id), "CSS");
            under.Add(table, "");
            // (All of them, so it's as tall as it was when it's drawn again.)
            if (men.Count > 0) table.Reach(table.Shown[^1].Player.Id);
        }

        // ------------------------------------------------------------------ his schedule

        /// <summary>Start from what's still ahead on his schedule, or from what he's doing now.</summary>
        private static List<Stop> Start(ScoutsPage s, ScoutRow x)
        {
            var (most, next) = s.Window!.Value;
            var stops = new List<Stop>();
            if (x.Trips.Count > 0 && x.TripsNextSeason == next)
            {
                foreach (var t in x.Trips.Where(t => !t.Done))
                {
                    if (most <= 0) break;
                    // (One that's under way is planned again from today.)
                    var weeks = Math.Min(most, next ? t.Weeks : Math.Max(1, Math.Ceiling((t.To + 1 - Math.Max(s.Day, t.From)) / 7)));
                    most -= weeks;
                    stops.Add(new Stop { Weeks = weeks, Where = t.Where, Players = t.Where == "players" ? t.Players.Select(p => p.Id).ToList() : null });
                }
                if (stops.Count > 0) return stops;
            }
            var players = x.Assignment == "players";
            stops.Add(new Stop { Weeks = Math.Min(4, s.Window.Value.Weeks), Where = next && players ? "auto" : x.Assignment, Players = !next && players ? x.Following.Select(f => f.Player.Id).ToList() : null });
            return stops;
        }

        private void TripsForm(VisualElement under, ScoutsPage s, ScoutRow x)
        {
            if (s.Window is not { } w) return;
            var (season, start) = w.NextSeason ? (s.Season + 1, 0) : (s.Season, s.Day);
            under.Text($"{(w.NextSeason ? $"His travel next season, {Words.Season(season)}: {Words.Some(w.Weeks, "week")} of regular season." : $"The rest of his season: {Words.Some(w.Weeks, "week")} left, starting today.")} Each stop runs for its weeks, one after another, and the last carries on to the draft.{(w.NextSeason ? " Next season's class isn't known yet, so prospects can't be followed until it starts." : "")}", "who-text");
            var dates = new List<Label>();
            Label? total = null;
            Button? add = null, save = null;
            void Say()
            {
                var day = start;
                for (var i = 0; i < _stops.Count; i++)
                {
                    var to = day + _stops[i].Weeks * 7;
                    dates[i].text = $"{Day(season, day)} to {(i == _stops.Count - 1 ? "season's end" : Day(season, to - 1))}";
                    day = to;
                }
                var planned = _stops.Sum(t => t.Weeks);
                var left = w.Weeks - planned;
                total!.text = $"{Words.N(planned)} of {Words.Some(w.Weeks, "week")} planned{(left > 0 ? $", {Words.N(left)} to go" : left < 0 ? $", {Words.N(-left)} too many" : "")}";
                total.EnableInClassList("warn", left < 0);
                add!.SetEnabled(left > 0 && _stops.Count < s.MostTrips);
                save!.SetEnabled(left >= 0 && _stops.All(t => t.Where != "players" || t.Players is { Count: > 0 }));
            }
            void Swap(int a, int b)
            {
                (_stops[a], _stops[b]) = (_stops[b], _stops[a]);
                Refill();
            }
            for (var i = 0; i < _stops.Count; i++)
            {
                var k = i;
                var row = under.Box("trip");
                row.Text($"{k + 1}", "pick-no");
                row.Press(Where(s, _stops[k].Where, _stops[k].Players), () => Ask(s, x, k), "solid draft-where").name = $"where {k}";
                var up = row.Press("Up", () => Swap(k, k - 1), "solid");
                var down = row.Press("Down", () => Swap(k, k + 1), "solid");
                var off = row.Press("Remove", () =>
                {
                    _stops.RemoveAt(k);
                    Refill();
                }, "solid");
                (up.name, down.name, off.name) = ($"up {k}", $"down {k}", $"remove {k}");
                up.SetEnabled(k > 0);
                down.SetEnabled(k < _stops.Count - 1);
                off.SetEnabled(_stops.Count > 1);
                row.Add(new Dial("For", 1, w.Weeks, _stops[k].Weeks, 1, v =>
                {
                    _stops[k].Weeks = v;
                    Say();
                }, v => Words.Some(v, "week")), "").name = $"weeks {k}";
                dates.Add(row.Text("", "draft-dates"));
            }
            var foot = under.Box("draft-foot");
            add = foot.Press("Add a stop", () =>
            {
                _stops.Add(new Stop { Weeks = Math.Max(1, Math.Min(4, w.Weeks - _stops.Sum(t => t.Weeks))) });
                Refill();
            }, "solid");
            total = foot.Text("", "who-text draft-total");
            foot.Box("apart");
            save = foot.Press("Save schedule", () => Finished(Frame.League.PlanTrips(x.Id, _stops.Select(t => (t.Weeks, t.Where, (IReadOnlyList<string>?)t.Players)).ToList()), $"{x.Name} has {Words.Some(_stops.Count, "stop")} planned."), "solid first");
            foot.Press("Cancel", () => Close(true), "solid");
            if (x.Trips.Count > 0) foot.Press("Clear schedule", () => Finished(Frame.League.PlanTrips(x.Id, Array.Empty<(double, string, IReadOnlyList<string>?)>()), $"{x.Name} has no schedule. He carries on with what he's doing."), "solid");
            Say();
        }

        /// <summary>Where a stop is.</summary>
        private void Ask(ScoutsPage s, ScoutRow x, int k)
        {
            var panel = Frame.OpenAsk($"Stop {k + 1}: where does he go?");
            panel.AddToClassList("wide");
            Places(panel, s, x, _stops[k].Where, s.FollowNote, id =>
            {
                Frame.Shut();
                _stops[k].Where = id;
                if (id != "players") _stops[k].Players = null;
                if (id == "players") Follow(x, k);
                else Refill();
            });
            panel.Box("ask-foot").Press("Cancel", () => Frame.Shut(), "solid");
            Frame.LandOn("to " + _stops[k].Where);
        }
    }
}
