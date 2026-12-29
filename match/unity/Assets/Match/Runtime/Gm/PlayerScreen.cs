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
    /// <summary>A player's own page: him on the left with what can be done with him, and everything about him in three views.</summary>
    public sealed class PlayerScreen : LeaguePage<PlayerPage>
    {
        public static readonly string[] Views = { "Overview", "Skills", "Career" };
        private static int _view;

        public readonly string Id;
        private readonly IReadOnlyList<string> _beside;

        public PlayerScreen(string id, IReadOnlyList<string> beside) => (Id, _beside) = (id, beside);

        public override string Title => Data?.Player.Name ?? "";
        public override bool Turns => Data is not { Retired: not null };
        public override string? Steps => _beside.Count > 1 ? "Next player" : null;
        private PlayerInfo P => Data.Player;

        protected override async Task<PlayerPage> Read(ILeague league) => await league.PlayerPage(Id).ConfigureAwait(false) ?? throw new InvalidOperationException("He isn't in the league.");

        public override void Turn(int by) => Show(Mathf.Clamp(_view + by, 0, Views.Length - 1));

        public void Show(int view)
        {
            if (view == _view) return;
            _view = view;
            Frame.Redraw();
        }

        public override void Step(int by)
        {
            if (_beside.Count < 2) return;
            var i = _beside.ToList().IndexOf(Id);
            Frame.Swap(new PlayerScreen(_beside[(i + by + _beside.Count) % _beside.Count], _beside) { At = At });
        }

        public override IEnumerable<(string Strong, string Soft, bool Warn)> Facts
        {
            get
            {
                if (Data.Retired is { } r)
                {
                    yield return ("Retired", $"after {Words.Season(r.After)}", false);
                    yield break;
                }
                if (P.Team == null) yield return (P.Prospect ? "Draft prospect" : "Free agent", "", false);
                else yield return (P.Team.City, P.Farm ? "farm team" : Data.Plays.Count == 0 && P.Salary == null ? "prospect" : "", false);
                if (P.Skater is { P: > 0 } && Data.TeamRank > 0) yield return (Words.Place(Data.TeamRank), "in team scoring", false);
                if (P.Injury != null) yield return (Words.Out(P), P.Injury.ToLowerInvariant(), true);
                if (P.OnWaivers) yield return ("On waivers", "", true);
            }
        }

        internal override void Draw(VisualElement into)
        {
            var page = into.Box("man");
            Him(page.Box("man-him"));
            var about = page.Box("man-about");
            var bar = Data.Retired == null ? about.Views(Views, _view, Show) : about.Box("roster-bar");
            if (_beside.Count > 1 && !Device.Pad)
            {
                bar.Press("Previous", () => Step(-1), "solid").name = "player before";
                bar.Press("Next", () => Step(1), "solid").name = "player after";
            }
            var body = about.Box("man-body");
            if (Data.Retired != null) Career(body);
            else if (_view == 0) Overview(body);
            else if (_view == 1) Skills(body);
            else Career(body);
        }

        // ------------------------------------------------------------------ him

        private void Him(VisualElement him)
        {
            var picture = him.Box("man-picture");
            Frame.Portrait(picture.Box("man-photo"), P, true);
            var line = him.Box("man-line");
            line.Text(P.Name, "who-name man-name").style.fontSize = Mathf.Clamp(960f / P.Name.Length, 34, 62);
            if (Data.Retired is { } r)
            {
                line.Tag(r.Best, null, "large");
                him.Text($"{Words.First(Words.Position(P.Pos))}. Retired after {Words.Season(r.After)}. The number is the best he ever was.", "who-text man-words");
                var was = him.Box("man-facts");
                if (P.Team != null) was.Said("Last played for", $"{P.Team.City} {P.Team.Name}");
                foreach (var x in Data.Awards) was.Said(x.Award, Words.Season(x.Season));
                if (P.Team != null) him.Box("man-does").Press("His last team", () => Frame.OpenTeam(P.Team.Id), "solid");
                return;
            }
            if (P.Scouted)
            {
                line.Moved(P.Change, "large");
                line.Tag(P.Overall, null, "large");
            }
            else line.Text("?", "tag plain large");
            him.Text(P.Scouted ? $"{Words.About(P)}. {P.Projection}." : $"{Words.About(P)}. Your scouts haven't watched him yet.", "who-text man-words");
            var facts = him.Box("man-facts");
            if (P.Scouted)
            {
                var could = facts.Said("Could reach", "");
                could.Pot(P.Grade);
            }
            facts.Said("Height and weight", $"{Words.Height(P.Height)}, {Words.N(P.Weight)} lb");
            facts.Said(P.Goalie ? "Catches" : "Shoots", P.Shoots == "R" ? "Right" : "Left");
            facts.Said("From", Words.Country(P.Nationality));
            facts.Said("Plays", Data.Plays.Count > 0 ? string.Join(", ", Data.Plays) : P.Farm ? "For the farm team" : P.Injury != null ? "Hurt" : P.Positions);
            facts.Said("Drafted", Data.Draft is { } d ? $"{Words.N(d.Season)}, {Words.Place((int)d.Overall)} by {d.Team.City}" : P.Prospect ? "Not yet" : "Before the league began");
            if (P.Scouted)
            {
                facts.Said("Coaching", $"{P.Coachability}, {Words.N(Data.Coachability)}");
                facts.Said("Trade value", Words.N(P.TradeValue));
            }
            Actions(him.Box("man-does"));
        }

        /// <summary>What can be done with him, and his looks, which are anyone's to choose.</summary>
        private void Actions(VisualElement does)
        {
            var league = Frame.League;
            void Add(string words, Action act, bool main = false) => does.Press(words, act, main ? "solid first" : "solid");
            if (Data.CanExtend) Add(Data.Offer == null ? "Extend" : "Change offer", () => OfferPanel.Open(Frame, Data), true);
            if (Data.CanCallUp) Add("Call up", () => RosterActs.CallUp(Frame, Id, P.Name), true);
            if (Data.CanSign)
            {
                Add("Sign to the farm", () => Do(league.SignProspect(Id, true), $"{P.Name} signs his entry-level deal and reports to the farm."), true);
                Add("Sign for the team", () => Do(league.SignProspect(Id, false), $"{P.Name} signs his entry-level deal and joins the team."));
            }
            if (Data.CanSend)
                Add(Data.Exempt == null ? "Send down, on waivers" : "Send down", () => RosterActs.SendDown(Frame, Id));
            if (Data.CanWatch) Add(Data.Watched ? "Stop watching him" : "Watch him", () => Do(league.WatchProspect(Id, !Data.Watched), Data.Watched ? $"{P.Name} is off your list." : $"{P.Name} is on your list for the draft."), true);
            if (P.Team != null && !Data.Mine && Frame.Overview!.MyTeam != null) Add("Trade for him", () => Frame.Go(TradesScreen.For(league, P.Team.Id, Id)));
            if (P.Team != null && !Data.Mine) Add("His team", () => Frame.OpenTeam(P.Team.Id));
            Add("His look", () => Frame.OpenLook(P));
            if (Data.CanRelease)
                Add("Release", () => RosterActs.Release(Frame, Id, P.Name, Data.Buyout));
        }

        private void Do(Task task, string said) => Frame.Do(task, () => Frame.Say(said));

        // ------------------------------------------------------------------ the views

        private static VisualElement Column(VisualElement row, string classes = "") => row.Box("man-column " + classes);

        private void Overview(VisualElement body)
        {
            var top = body.Box("man-two");
            var (left, right) = (Column(top), Column(top, "last"));
            left.Text("Ratings", "section");
            if (P.Ratings.Length == 0) left.Text("Nobody on your staff has watched him enough to say.", "who-text");
            var names = P.Goalie ? Words.GoalieLong : Words.SkaterLong;
            for (var i = 0; i < P.Ratings.Length; i++) Skill(left, names[i], P.Ratings[i], i < Data.RatingGains.Length ? Data.RatingGains[i] : 0);
            if (P.Roles.Length > 0)
            {
                left.Text("What he's good for", "section spaced");
                Roles(left);
            }

            right.Text("Contract", "section");
            PlayerCard.Contract(right, P, Frame.Overview!);
            if (Data.MinorSalary is double less) right.Said("On the farm", $"${Words.N(less / 1000)}K a year");
            if (Data.Buyout is { PerSeason: > 0 } b) right.Said("To buy him out", $"{Words.Money(b.PerSeason)} a year for {Words.N(b.Seasons)}").tooltip = $"{Words.Money(b.Total)} in all, against your cap";
            if (Data.Offer is { } sent) right.Said("Your offer", $"{Words.Money(sent.Salary)} for {Words.Some(sent.Years, "season")}, waiting");
            else if (Data.Answer is { } said) right.Text($"{(said.Result == "counter" ? "He countered" : "He turned your offer down")}: {said.Message}", "who-text");
            if (Data.Interest != null)
            {
                var stay = right.Said("Wants to stay", Data.Interest);
                stay.tooltip = string.Join("\n", Data.Reasons.Select(x => (x.Good ? "+ " : "− ") + x.Why));
                stay.pickingMode = PickingMode.Position;
            }
            if (P.Traits.Count > 0) right.Text("Traits", "section spaced");
            foreach (var t in P.Traits)
            {
                var row = right.Box("who-trait");
                row.Box($"trait tier-{t.Tier}");
                var said = row.Box("trait-words");
                said.Text($"{t.Label}, {t.TierName.ToLowerInvariant()}", "strong");
                said.Text(t.Help, "who-text");
            }

            right.Text("How it's going", "section spaced");
            right.Said(Data.SeasonOver ? "Last season" : "This season", Data.SeasonLabel ?? "Too early to say");
            if (Data.SeasonLabel != null) right.Said("What that does for him this summer", Math.Abs(Data.SeasonBonus) < 0.05 ? "Nothing either way" : $"{Words.Gain(Data.SeasonBonus)} overall", Heat.OfGain(Data.SeasonBonus, 0.05));
            right.Said("Skills coach", Data.Training is { } work ? $"{work.Coach}, {work.Skill.ToLowerInvariant()}, {Words.Gain(work.Pace)} a season" : "Nobody");
            if (Data.Gains.Count > 0) right.Said("Added this season", string.Join(", ", Data.Gains.Select(x => $"{Words.Signed(x.Points)} {x.Skill.ToLowerInvariant()}")), "up");
            foreach (var x in Data.Awards) right.Said(x.Award, Words.Season(x.Season));

            if (Data.Career.Count > 0) Seasons(body, Data.Career.Take(1).ToList(), "Season");
            if (Data.Games.Count > 0 && P.Team != null) PlayerCard.LastGames(body, Data, 6, true);
        }

        /// <summary>A rating, and what coaching has added to it.</summary>
        private static void Skill(VisualElement into, string name, double value, double gained)
        {
            into.Skill(name, value);
            if (gained <= 0) return;
            var row = into[into.childCount - 1];
            row.Insert(row.childCount - 1, new VisualElement { tooltip = "Added by skills coaching" });
            row[row.childCount - 2].Text($"+{Words.N(gained)}", "team-gained");
        }

        /// <summary>His jobs, what he does best first.</summary>
        private void Roles(VisualElement into)
        {
            foreach (var (value, i) in P.Roles.Select((v, i) => (v, i)).OrderByDescending(x => x.v))
            {
                Skill(into, Words.Roles[i], value, i < Data.RoleGains.Length ? Data.RoleGains[i] : 0);
                into[into.childCount - 1].tooltip = Words.RoleHelp[i];
                into[into.childCount - 1].pickingMode = PickingMode.Position;
            }
        }

        private void Skills(VisualElement body)
        {
            var top = body.Box("man-two");
            var (left, right) = (Column(top), Column(top, "last"));
            if (P.Roles.Length > 0)
            {
                left.Text("What he's good for", "section");
                Roles(left);
            }
            right.Text(Data.SeasonOver ? "Last season against what was expected" : "Season against what's expected", "section");
            if (Data.SeasonLabel == null) right.Text("He hasn't played enough yet to say.", "who-text");
            else
            {
                var said = right.Box("who-now");
                said.Text(Data.SeasonLabel, "strong");
                said.Text(Math.Abs(Data.SeasonBonus) < 0.3 ? "He'll grow at his normal pace this summer." : Data.SeasonBonus > 0 ? $"Worth about {Words.Gain(Data.SeasonBonus)} this summer." : $"It'll cost him about {Words.Gain(Data.SeasonBonus)} this summer.", "who-text beside " + Heat.OfGain(Data.SeasonBonus, 0.3));
                foreach (var (label, z, weight) in Data.SeasonParts.OrderByDescending(x => x.Weight))
                {
                    var row = right.Box("skill");
                    row.Text(label.Replace(" (+/- vs team)", ""), "skill-name");
                    var track = row.Box("bar both");
                    var fill = track.Box("bar-fill " + Heat.OfGain(z));
                    var wide = Mathf.Clamp((float)Math.Abs(z) / 2.5f, 0.02f, 1) * 50;
                    (fill.style.position, fill.style.left, fill.style.width) = (Position.Absolute, Length.Percent(z < 0 ? 50 - wide : 50), Length.Percent(wide));
                    track.Box("bar-middle");
                    row.Text($"{Words.N(weight * 100)}% of it", "skill-value soft");
                }
                right.Text($"Against {(P.Goalie ? "other goalies" : "others of his position, ratings and minutes")}, for every 60 minutes. In all he's {Math.Abs(Data.SeasonZ):0.0} standard deviations {(Data.SeasonZ < 0 ? "below" : "above")} what's expected.", "who-text");
            }

            var under = body.Box("man-two spaced");
            (left, right) = (Column(under), Column(under, "last"));
            left.Text("Skills coaching", "section");
            left.Text(Data.Training is { } t ? $"{t.Coach} is working on his {t.Skill.ToLowerInvariant()}: {Words.N(t.Progress * 100)}% of the way to the next point, at a pace of {Words.Gain(t.Pace)} a season."
                : P.Team == null ? "Nobody's working with him." : $"Nobody's working with him. He's {Words.N(Data.Coachability)} out of 99 to coach: {P.Coachability.ToLowerInvariant()}.", "who-text");
            foreach (var (skill, points) in Data.Gains) left.Said($"Gained this season, {skill.ToLowerInvariant()}", Words.Signed(points), "up");
            if (Data.Could.Count > 0)
            {
                left.Add(new DataTable<(string Skill, string Coach, double Points)>("could", new[]
                {
                    new Column<(string Skill, string Coach, double Points)> { Title = "What your coaches could add", Width = 260, Left = true, Text = x => x.Skill, Class = _ => "strong" },
                    new Column<(string Skill, string Coach, double Points)> { Title = "Coach", Width = 170, Left = true, Text = x => x.Coach },
                    new Column<(string Skill, string Coach, double Points)> { Title = "A season", Width = 80, Text = x => Words.Gain(x.Points), Class = _ => "up" },
                }, Data.Could, x => x.Skill), "spaced");
            }
            right.Text(Data.Injuries.Count == 0 ? "Injuries" : $"Injuries: {Data.Injuries.Count}, about {Words.Some(Data.Injuries.Sum(x => x.Days), "day")} out", "section");
            var since = Data.InjuriesSince is { } s ? $" They've been written down since {Words.Date(s.Season, s.Day)}, {Words.Season(s.Season)}." : "";
            if (Data.Injuries.Count == 0) right.Text($"None on his record.{since}", "who-text");
            foreach (var x in Data.Injuries)
                right.Said($"{x.What}, {Words.Date(x.Season, x.Day)}, {Words.Season(x.Season)}", $"{(x.HowBad == "" ? "" : Words.First(x.HowBad.Replace('-', ' ')) + ", ")}{Words.Some(x.Days, "day")}{(x.Now ? ", out now" : "")}", x.Now ? "team-bad" : "");
            if (Data.Injuries.Count > 0) right.Text($"The days are what was expected when he was hurt.{since}", "who-text");
            right.Text("Awards", "section spaced");
            if (Data.Awards.Count == 0) right.Text("None yet.", "who-text");
            foreach (var x in Data.Awards) right.Said(x.Award, $"{Words.Season(x.Season)}, {x.Note}");
        }

        private void Career(VisualElement body)
        {
            if (Data.Career.Count == 0)
            {
                body.Text("He hasn't played yet. A row is added for every season.", "who-text");
                return;
            }
            // (As on the website: the first season first, and what they come to under the last.)
            var all = Enumerable.Reverse(Data.Career).ToList();
            Charts(body, all);
            var (nhl, minor) = (all.Where(x => x.Skater != null || x.Goalie != null || x.Minor == null).ToList(), all.Where(x => x.MinorGp > 0).ToList());
            if (nhl.Count > 0) Seasons(body, nhl, "Regular season");
            var cups = all.Where(x => x.PlayoffSkater != null || x.PlayoffGoalie != null).ToList();
            if (cups.Count > 0) Seasons(body, cups, "Playoffs", true);
            else body.Text("No playoff games yet.", "who-text spaced");
            if (minor.Count == 0) return;
            var c = new List<Column<CareerRow>>
            {
                new Column<CareerRow> { Title = "Elsewhere", Width = 104, Left = true, Text = x => Words.Season(x.Season), Class = _ => "strong" },
                new Column<CareerRow> { Title = "Team", Width = 250, Left = true, Text = x => x.Minor ?? "" },
                new Column<CareerRow> { Title = "Whose", Help = "Who held his rights, or whose farm team it was", Width = 130, Left = true, Text = x => x.Owner?.City ?? "–" },
                Cells.Number<CareerRow>("Age", "", x => x.Age, width: 46),
                Cells.Number<CareerRow>("GP", "Games played", x => x.MinorGp, width: 50),
            };
            if (P.Goalie)
                c.AddRange(new[]
                {
                    Cells.Number<CareerRow>("W", "Wins", x => x.MinorW, width: 48), Cells.Number<CareerRow>("L", "Losses", x => x.MinorL, width: 48),
                    Cells.Number<CareerRow>("SV%", "Save percentage", x => x.MinorSa > 0 ? 1 - x.MinorGa / x.MinorSa : 0, x => Words.Pct(x.MinorSa > 0 ? 1 - x.MinorGa / x.MinorSa : (double?)null), 60, style: "strong"),
                    Cells.Number<CareerRow>("GAA", "Goals against a game", x => x.MinorGp > 0 ? -x.MinorGa / x.MinorGp : 0, x => Words.Average(x.MinorGp > 0 ? x.MinorGa / x.MinorGp : (double?)null), 60),
                    Cells.Number<CareerRow>("SO", "Shutouts", x => x.MinorSo, width: 48), Cells.Number<CareerRow>("SA", "Shots against", x => x.MinorSa, width: 60), Cells.Number<CareerRow>("GA", "Goals against", x => x.MinorGa, width: 54),
                });
            else
                c.AddRange(new[]
                {
                    Cells.Number<CareerRow>("G", "Goals", x => x.MinorG, width: 48), Cells.Number<CareerRow>("A", "Assists", x => x.MinorA, width: 48), Cells.Number<CareerRow>("P", "Points", x => x.MinorG + x.MinorA, width: 50, style: "strong"),
                    Cells.Number<CareerRow>("+/−", "Goals for less goals against at even strength", x => x.MinorPm, x => Words.Signed(x.MinorPm), 54), Cells.Number<CareerRow>("PIM", "Penalty minutes", x => x.MinorPim, width: 54),
                });
            body.Add(new DataTable<CareerRow>("minor", c, minor, x => $"minor {Words.N(x.Season)}"), "spaced");
        }

        /// <summary>What he did and how good he was, a season at a time, once there's more than one.</summary>
        private void Charts(VisualElement body, List<CareerRow> rows)
        {
            var years = rows.Where(x => (x.Skater?.Gp ?? x.Goalie?.Gp ?? 0) > 0).GroupBy(x => x.Season).OrderBy(g => g.Key).ToList();
            if (years.Count < 2) return;
            var all = body.Box("charts team-charts");
            void Chart(string title, string end, List<double?> at, double step, double least, Func<double, string> words, bool bars = false)
            {
                var known = at.Where(x => x != null).Select(x => x!.Value).DefaultIfEmpty(0).ToList();
                var lo = bars ? 0 : Math.Max(least, Math.Floor(known.Min() / step) * step);
                var hi = Math.Max(lo + step, Math.Ceiling(known.Max() / step) * step);
                var one = all.Box("chart-box");
                one.Text(title, "section");
                one.Add(new LineChart(new[] { new ChartLine { Name = end, At = at, Bars = bars } }, lo, hi, step * Math.Max(1, Math.Ceiling((hi - lo) / step / 5)), words, Words.Season(years[0].Key), Words.Season(years[^1].Key)) { Steps = i => Words.Season(years[i].Key) });
            }
            if (P.Goalie)
            {
                var pct = years.Select(g => g.Sum(x => x.Goalie?.Sa ?? 0) is var sa && sa > 0 ? 1 - g.Sum(x => x.Goalie?.Ga ?? 0) / sa : (double?)null).ToList();
                Chart("Save percentage by season", Words.Pct(pct[^1]), pct, 0.01, 0, v => Words.Pct(v));
            }
            else
            {
                var points = years.Select(g => (double?)g.Sum(x => x.Skater?.P ?? 0)).ToList();
                Chart("Points by season", Words.Some(points[^1]!.Value, "point"), points, 10, 0, Words.N, true);
            }
            // (The season that's on has no rating of its own yet: it's what he is now.)
            var rated = years.Select(g => g.Max(x => x.Overall ?? (P.Scouted ? P.Overall : (double?)null))).ToList();
            Chart("Overall by season", Words.N(rated[^1] ?? 0), rated, 5, 0, Words.N);
        }

        /// <summary>A row a season: the regular one, or the play-offs. With more than one, what they come to is under them.</summary>
        private void Seasons(VisualElement body, IReadOnlyList<CareerRow> rows, string title, bool playoffs = false)
        {
            var sum = Data.InAll;
            var shown = rows.Count > 1 ? rows.Append(sum).ToList() : rows;
            // (All of the website's columns, in the width there is beside him.)
            var c = new List<Column<CareerRow>>
            {
                new Column<CareerRow> { Title = title, Width = 84, Left = true, Text = x => x == sum ? "In all" : Words.Season(x.Season), Class = _ => "strong" },
                new Column<CareerRow>
                {
                    Title = "Team", Width = 92, Left = true, Draw = (cell, x) =>
                    {
                        if (x.Team == null) return;
                        cell.Logo(x.Team, "crest-row");
                        cell.Text(x.Team.Abbr, "cell-plain");
                    },
                },
                Cells.Number<CareerRow>("Age", "", x => x.Age, x => x == sum ? "" : Words.N(x.Age), 40, 3),
            };
            c[^1].By = null;
            if (rows.Count > 1 && !playoffs)
                c.Add(new Column<CareerRow>
                {
                    Title = "OVR", Help = "Overall rating at the end of it", Width = 54, Tags = true, Draw = (cell, x) =>
                    {
                        if (x.Overall is double v) cell.Tag(v);
                    },
                });
            if (P.Goalie)
            {
                Column<CareerRow> G(string t, string help, Func<GoalieLine, string> of, int width = 52, string style = "") =>
                    new Column<CareerRow> { Title = t, Help = help, Width = width, Text = x => (playoffs ? x.PlayoffGoalie : x.Goalie) is { } g ? of(g) : "–", Class = x => x == sum ? "strong" : style };
                c.AddRange(new[]
                {
                    G("GP", "Games played", g => Words.N(g.Gp)), G("GS", "Games started", g => Words.N(g.Gs)), G("W", "Wins", g => Words.N(g.W)), G("L", "Losses", g => Words.N(g.L)), G("OTL", "Losses in overtime or a shootout", g => Words.N(g.Otl)),
                    G("SA", "Shots against", g => Words.N(g.Sa), 62), G("GA", "Goals against", g => Words.N(g.Ga), 56), G("SV%", "Save percentage", g => Words.Pct(g.SavePct), 64, "strong"), G("GAA", "Goals against a game", g => Words.Average(g.Average), 60), G("SO", "Shutouts", g => Words.N(g.So)),
                });
            }
            else
            {
                Column<CareerRow> S(string t, string help, Func<SkaterLine, string> of, int width = 42, int spare = 0, string style = "") =>
                    new Column<CareerRow> { Title = t, Help = help, Width = width, Spare = spare, Text = x => (playoffs ? x.PlayoffSkater : x.Skater) is { } s ? of(s) : "–", Class = x => x == sum ? "strong" : style };
                c.AddRange(new[]
                {
                    S("GP", "Games played", s => Words.N(s.Gp), 44), S("G", "Goals", s => Words.N(s.G), 40), S("A", "Assists", s => Words.N(s.A), 40), S("P", "Points", s => Words.N(s.P), 46, style: "strong"),
                    S("+/−", "Goals for less goals against at even strength", s => Words.Signed(s.Pm), 46), S("PIM", "Penalty minutes", s => Words.N(s.Pim), 44), S("PPG", "Power-play goals", s => Words.N(s.Ppg), 44), S("PPA", "Power-play assists", s => Words.N(s.Ppa), 44, 4),
                    S("SHG", "Short-handed goals", s => Words.N(s.Shg), 44, 6), S("GWG", "Game-winning goals", s => Words.N(s.Gwg), 48, 5), S("SOG", "Shots on goal", s => Words.N(s.Sog), 50), S("S%", "How many of his shots go in", s => s.Sog > 0 ? $"{s.G / s.Sog * 100:0.0}" : "–", 48, 8),
                    S("Hits", "", s => Words.N(s.Hits), 44), S("Blk", "Shots blocked", s => Words.N(s.Blk), 44), S("FO%", "Faceoffs won", s => s.Fow + s.Fol >= 10 ? $"{s.Fow / (s.Fow + s.Fol) * 100:0}" : "–", 46, 7), S("TOI", "Ice time a game", s => Words.Time(s.PerGame), 60),
                });
            }
            body.Add(new DataTable<CareerRow>($"career {title} {P.Goalie}", c, shown, x => x == sum ? "in all" : $"season {Words.N(x.Season)}"), "spaced");
        }
    }
}
