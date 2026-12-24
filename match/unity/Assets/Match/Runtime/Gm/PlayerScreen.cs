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
        public override bool Turns => true;
        public override string? Steps => _beside.Count > 1 ? "Next player" : null;
        private PlayerInfo P => Data.Player;

        protected override async Task<PlayerPage> Read(ILeague league) => await league.PlayerPage(Id).ConfigureAwait(false) ?? throw new InvalidOperationException("He has retired.");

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
            var bar = about.Views(Views, _view, Show);
            if (_beside.Count > 1 && !Device.Pad)
            {
                bar.Press("Previous", () => Step(-1), "solid").name = "player before";
                bar.Press("Next", () => Step(1), "solid").name = "player after";
            }
            var body = about.Box("man-body");
            if (_view == 0) Overview(body);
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
            if (Data.CanExtend) Add(Data.Offer == null ? "Offer a contract" : "Change the offer", () => OfferPanel.Open(Frame, Data), true);
            if (Data.CanCallUp) Add("Call up", () => Do(league.CallUp(Id), $"{P.Name} is with the team."), true);
            if (Data.CanSign)
            {
                Add("Sign to the farm", () => Do(league.SignProspect(Id, true), $"{P.Name} signs his entry-level deal and reports to the farm."), true);
                Add("Sign for the team", () => Do(league.SignProspect(Id, false), $"{P.Name} signs his entry-level deal and joins the team."));
            }
            if (Data.CanSend)
                Add("Send down", () =>
                {
                    void Go()
                    {
                        var asked = league.SendDown(Id);
                        Frame.Do(asked, () => Frame.Say(asked.Result));
                    }
                    if (Data.Exempt != null) Go();
                    else Frame.Sure($"Send {P.Name} down?", "He has to clear waivers first, so any team can take him until the next day is played.", "Put him on waivers", Go);
                });
            if (Data.CanWatch) Add(Data.Watched ? "Stop watching him" : "Watch him", () => Do(league.WatchProspect(Id, !Data.Watched), Data.Watched ? $"{P.Name} is off your list." : $"{P.Name} is on your list for the draft."), true);
            if (P.Team != null && !Data.Mine && Frame.Overview!.MyTeam != null) Add("Trade for him", () => Frame.Go(TradesScreen.For(league, P.Team.Id, Id)));
            if (P.Team != null && !Data.Mine) Add("His team", () => Frame.OpenTeam(P.Team.Id));
            Add("His look", () => Frame.OpenLook(P));
            if (Data.CanRelease)
                Add("Release", () => Frame.Sure($"Release {P.Name}?", Data.Buyout is { PerSeason: > 0 } b
                        ? $"The rest of his contract is bought out: {Words.Money(b.PerSeason)} against your cap for {Words.Some(b.Seasons, "season")}. Any team can sign him."
                        : "Any team can sign him, and there's nothing left to pay.", "Release him",
                    () => Do(league.Release(Id), $"{P.Name} is a free agent.")));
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
            for (var i = 0; i < P.Ratings.Length; i++) left.Skill(names[i], P.Ratings[i]);

            right.Text("Contract", "section");
            PlayerCard.Contract(right, P, Frame.Overview!);
            if (Data.Buyout is { PerSeason: > 0 } b) right.Said("To buy him out", $"{Words.Money(b.PerSeason)} a year for {Words.N(b.Seasons)}").tooltip = $"{Words.Money(b.Total)} in all, against your cap";
            if (Data.Offer is { } sent) right.Said("Your offer", $"{Words.Money(sent.Salary)} for {Words.Some(sent.Years, "season")}, waiting");
            if (Data.Interest != null)
            {
                var stay = right.Said("Wants to stay", Data.Interest);
                stay.tooltip = string.Join("\n", Data.Reasons.Select(x => (x.Good ? "+ " : "− ") + x.Why));
                stay.pickingMode = PickingMode.Position;
            }
            if (P.Traits.Count > 0) right.Text("Traits", "section spaced");
            foreach (var t in P.Traits.Take(4))
            {
                var row = right.Box("who-trait");
                row.Box($"trait tier-{t.Tier}");
                var said = row.Box("trait-words");
                said.Text($"{t.Label}, {t.TierName.ToLowerInvariant()}", "strong");
                said.Text(t.Help, "who-text");
            }

            if (Data.Career.Count > 0) Seasons(body, Data.Career.Take(1).ToList(), "Season");
            if (Data.Games.Count > 0 && P.Team != null) PlayerCard.LastGames(body, Data, 6, true);
        }

        private void Skills(VisualElement body)
        {
            var top = body.Box("man-two");
            var (left, right) = (Column(top), Column(top, "last"));
            if (P.Roles.Length > 0)
            {
                left.Text("What he's good for", "section");
                foreach (var (value, i) in P.Roles.Select((v, i) => (v, i)).OrderByDescending(x => x.v)) left.Skill(Words.Roles[i], value);
            }
            right.Text("Season against what's expected", "section");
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
            right.Text("Injuries", "section");
            if (Data.Injuries.Count == 0) right.Text("None on his record.", "who-text");
            foreach (var x in Data.Injuries.Take(5)) right.Said(x.What, $"{Words.Season(x.Season)}, {Words.Some(x.Days, "day")}");
            right.Text("Awards", "section spaced");
            if (Data.Awards.Count == 0) right.Text("None yet.", "who-text");
            foreach (var x in Data.Awards.Take(6)) right.Said(x.Award, $"{Words.Season(x.Season)}, {x.Note}");
        }

        private void Career(VisualElement body)
        {
            if (Data.Career.Count == 0)
            {
                body.Text("He hasn't played yet. A row is added for every season.", "who-text");
                return;
            }
            var (nhl, minor) = (Data.Career.Where(x => x.Skater != null || x.Goalie != null || x.Minor == null).ToList(), Data.Career.Where(x => x.MinorGp > 0).ToList());
            if (nhl.Count > 0) Seasons(body, nhl, "Season");
            var cups = Data.Career.Where(x => x.PlayoffSkater != null || x.PlayoffGoalie != null).ToList();
            if (cups.Count > 0) Seasons(body, cups, "Playoffs", true);
            if (minor.Count == 0) return;
            body.Add(new DataTable<CareerRow>("minor", new List<Column<CareerRow>>
            {
                new Column<CareerRow> { Title = "Elsewhere", Width = 110, Left = true, Text = x => Words.Season(x.Season), Class = _ => "strong" },
                new Column<CareerRow> { Title = "Team", Width = 300, Left = true, Text = x => x.Minor ?? "" },
                Cells.Number<CareerRow>("Age", "", x => x.Age),
                Cells.Number<CareerRow>("GP", "Games played", x => x.MinorGp),
                Cells.Number<CareerRow>("G", "Goals", x => x.MinorG),
                Cells.Number<CareerRow>("A", "Assists", x => x.MinorA),
                Cells.Number<CareerRow>("P", "Points", x => x.MinorG + x.MinorA, style: "strong"),
            }, minor, x => $"minor {Words.N(x.Season)}"), "spaced");
        }

        /// <summary>A row a season: the regular one, or the play-offs.</summary>
        private void Seasons(VisualElement body, IReadOnlyList<CareerRow> rows, string title, bool playoffs = false)
        {
            var c = new List<Column<CareerRow>>
            {
                new Column<CareerRow> { Title = title, Width = 104, Left = true, Text = x => Words.Season(x.Season), Class = _ => "strong" },
                Cells.Team<CareerRow>("Team", x => x.Team, 150),
                Cells.Number<CareerRow>("Age", "", x => x.Age, width: 46, spare: 3),
            };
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
                Column<CareerRow> G(string t, string help, Func<GoalieLine, string> of, int width = 60, string style = "") =>
                    new Column<CareerRow> { Title = t, Help = help, Width = width, Text = x => (playoffs ? x.PlayoffGoalie : x.Goalie) is { } g ? of(g) : "–", Class = _ => style };
                c.AddRange(new[]
                {
                    G("GP", "Games played", g => Words.N(g.Gp)), G("W", "Wins", g => Words.N(g.W)), G("L", "Losses", g => Words.N(g.L)), G("OTL", "Losses in overtime or a shootout", g => Words.N(g.Otl)),
                    G("SV%", "Save percentage", g => Words.Pct(g.SavePct), 72, "strong"), G("GAA", "Goals against a game", g => Words.Average(g.Average), 66), G("SO", "Shutouts", g => Words.N(g.So)), G("Shots", "Shots against", g => Words.N(g.Sa), 76),
                });
            }
            else
            {
                Column<CareerRow> S(string t, string help, Func<SkaterLine, string> of, int width = 48, int spare = 0, string style = "") =>
                    new Column<CareerRow> { Title = t, Help = help, Width = width, Spare = spare, Text = x => (playoffs ? x.PlayoffSkater : x.Skater) is { } s ? of(s) : "–", Class = _ => style };
                c.AddRange(new[]
                {
                    S("GP", "Games played", s => Words.N(s.Gp)), S("G", "Goals", s => Words.N(s.G)), S("A", "Assists", s => Words.N(s.A)), S("P", "Points", s => Words.N(s.P), style: "strong"),
                    S("+/−", "Goals for less goals against at even strength", s => Words.Signed(s.Pm)), S("PIM", "Penalty minutes", s => Words.N(s.Pim), 50), S("PPG", "Power-play goals", s => Words.N(s.Ppg), 50), S("PPA", "Power-play assists", s => Words.N(s.Ppa), 50, 4),
                    S("SHG", "Short-handed goals", s => Words.N(s.Shg), 50, 6), S("GWG", "Game-winning goals", s => Words.N(s.Gwg), 54, 5), S("Shots", "Shots on goal", s => Words.N(s.Sog), 62), S("Hits", "", s => Words.N(s.Hits), 52), S("Blk", "Shots blocked", s => Words.N(s.Blk), 48),
                    S("FO%", "Faceoffs won", s => s.Fow + s.Fol >= 10 ? $"{s.Fow / (s.Fow + s.Fol) * 100:0}" : "–", 52, 7), S("Ice time", "Ice time a game", s => Words.Time(s.PerGame), 84),
                });
            }
            body.Add(new DataTable<CareerRow>($"career {title} {P.Goalie}", c, rows, x => $"season {Words.N(x.Season)}"), "spaced");
        }
    }
}
