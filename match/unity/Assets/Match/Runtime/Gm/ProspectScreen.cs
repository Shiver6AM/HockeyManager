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
    /// <summary>A prospect's own sheet, with the board he was opened from down the left: what he has done, what the scouts say, and who's ahead of him.</summary>
    public sealed class ProspectScreen : ManPage<DraftPage>
    {
        private readonly IReadOnlyList<string> _beside;
        private int _second;

        public ProspectScreen(string id, IReadOnlyList<string> beside) => (Him, _beside) = (id, beside);

        public override string Title => "Draft";
        public override string Press => Aside ? "Select" : Data?.MyTurn == true ? "Draft him" : "What to do";
        public override string? Option => R == null ? null : Data.On ? Data.MyList.Contains(Him) ? "Take off my list" : "Put on my list" : R.Watched ? "Stop watching" : "Watch him";
        public override bool Sorts => false;
        public override string? Steps => "Next prospect";
        public override (string Words, Action Act)? Moves => Data == null ? null : DraftMoves.Next(Frame, Data);
        public override IEnumerable<(string Strong, string Soft, bool Warn)> Facts => DraftMoves.Facts(Data);

        private ClassRow? R => Data?.Class.Find(r => r.Player.Id == Him);

        protected override Task<DraftPage> Read(ILeague league) => league.Draft();

        public override void Step(int by)
        {
            var all = Everybody;
            if (all.Count == 0) return;
            Choose(all[(all.ToList().IndexOf(Him) + by + all.Count) % all.Count]);
            Out();
        }

        public override void Opt()
        {
            if (R is not { } r) return;
            if (!Data.On)
            {
                Frame.Do(Frame.League.WatchProspect(Him, !r.Watched));
                return;
            }
            var on = Data.MyList.Contains(Him);
            Frame.Do(Frame.League.SetDraftList(on ? Data.MyList.Where(id => id != Him).ToList() : Data.MyList.Append(Him).ToList()), () => Frame.Say(on ? $"{r.Player.Name} is off your list." : $"{r.Player.Name} is {Words.Place(Data.MyList.Count + 1)} on your list."));
        }

        internal override void Draw(VisualElement into)
        {
            var (sheet, _) = Sheets(into, "prospect");
            sheet.parent.AddToClassList("prospects");
            var bar = sheet.Box("roster-bar");
            bar.Text("The board", "bar-words strong");
            var list = Listing(sheet);
            var rows = _beside.Select(id => Data.Class.Find(r => r.Player.Id == id)).Where(r => r != null).Select(r => r!).ToList();
            if (rows.Count == 0) rows = Data.Class;
            Column<ClassRow> Fixed(Column<ClassRow> c)
            {
                (c.By, c.ByName) = (null, null);
                return c;
            }
            Rows(list, new DataTable<ClassRow>("the board", new List<Column<ClassRow>>
            {
                Fixed(DraftScreen.Named<ClassRow>(r => r.Player, r => r.Watched, 200)),
                Fixed(Cells.Pos<ClassRow>(r => r.Player)),
                new Column<ClassRow> { Title = "Grade", Width = 58, Tags = true, Draw = (cell, r) => { if (r.Player.Scouted) cell.Pot(r.Player.Grade); else cell.Text("–", "soft"); } },
                new Column<ClassRow> { Title = "CSS", Help = "Central Scouting's ranking", Width = 46, Text = r => r.Rank is double k ? Words.N(k) : "–" },
            }, rows, r => r.Player.Id, (r, _) => Pressed(r.Player.Id), r => Data.MyList.Contains(r.Player.Id)), r => r.Player.Id);
            Keep();
        }

        protected override void Sheet(VisualElement side)
        {
            if (R is not { } r)
            {
                side.Text("He's gone. Somebody has drafted him.", "who-text");
                return;
            }
            var p = r.Player;
            var page = side.Box("prospect-page");
            var picture = page.Box("prospect-picture");
            Frame.Portrait(picture.Box("prospect-photo"), p, true);
            var words = page.Box("prospect-words");
            words.Text(p.Name, "who-name").style.fontSize = Mathf.Clamp(960f / p.Name.Length, 40, 66);
            words.Text($"{Words.First(Words.Position(p.Pos))}, {Words.Style(p).ToLowerInvariant()}, {(p.Goalie ? "catches" : "shoots")} {(p.Shoots == "R" ? "right" : "left")}{(p.Positions.Contains("/") ? $", plays {p.Positions}" : "")}", "who-text");
            words.Text($"{Words.Height(p.Height)}, {Words.N(p.Weight)} lb, {Words.Country(p.Nationality)}, {Words.N(r.Age)}", "who-text");
            words.Text($"{r.Club}, {r.LeagueName}: {Season(r)}", "who-text");
            if (r.Rank is double rank)
            {
                var css = words.Box("who-now");
                css.Text($"Central Scouting: {Words.Place((int)rank)} in the class", "who-text");
                css.Text(r.Climbed == 0 ? "" : $"{(r.Climbed > 0 ? "up" : "down")} {Words.N(Math.Abs(r.Climbed))}", "who-text beside " + Heat.OfGain(r.Climbed));
                words.Text($"{Words.Place((int)(r.InList ?? 0))} of the {Listed(r.List)}", "who-text");
            }

            words.Text("Your scouts say", "section spaced");
            if (!p.Scouted) words.Text($"Nobody has watched him enough to say. Send a scout to {r.Region}, or after him.", "who-text");
            else
            {
                var now = words.Box("who-now");
                now.Text(Words.First(p.Projection), "who-text");
                now.Pot(p.Grade, "beside");
                now.Text(r.Sure >= 0.7 ? "They're sure" : r.Sure >= 0.5 ? "They're fairly sure" : r.Sure >= 0.3 ? "They're not very sure" : "It's little more than a guess", "who-text beside");
                now.Text($"{Words.N(r.Sure * 100)}%", "who-text beside " + DraftScreen.OfSure(r.Sure));
                now = words.Box("who-now");
                now.Text("Now", "who-text");
                now.Tag(p.Overall, null, "beside");
                if (p.Coachability != "") now.Text($"{p.Coachability switch { "Average" => "Average to coach", var c => c }}{(p.Traits.Count > 0 ? ", " + string.Join(", ", p.Traits.Select(t => $"{t.Label} ({t.TierName.ToLowerInvariant()})")) : "")}", "who-text beside");
                var names = p.Goalie ? Words.GoalieLong : Words.SkaterLong;
                for (var i = 0; i < names.Length && i < p.Ratings.Length; i++) words.Skill(names[i], p.Ratings[i]);
            }
            if (r.FollowedBy.Count > 0) words.Text($"{string.Join(" and ", r.FollowedBy)} {(r.FollowedBy.Count == 1 ? "is" : "are")} following him.", "who-text soft");

            words.Text("On your team", "section spaced");
            words.Text(Ahead(p), "who-text");

            var foot = words.Box("side-foot spaced");
            if (Data.MyTurn) foot.Press("Draft him", () => DraftMoves.Pick(Frame, p), "solid first").name = "draft him";
            if (Data.On) foot.Press(Data.MyList.Contains(p.Id) ? "Take off my list" : "Put on my list", Opt, Data.MyTurn ? "solid" : "solid first").name = "list";
            foot.Press(r.Watched ? "Stop watching" : "Watch him", () => Frame.Do(Frame.League.WatchProspect(p.Id, !r.Watched)), Data.On ? "solid" : "solid first").name = "watch";
            if (!Data.On) foot.Press("Send a scout", () => SendScout(r), "solid").name = "send";
        }

        private static string Season(ClassRow r) => r.Gp == 0 ? "hasn't played yet"
            : r.Player.Goalie ? $"{Words.Some(r.W, "win")} in {Words.N(r.Gp)}, {Words.Pct(r.SavePct)}, {Words.Average(r.Average)} against a game"
            : $"{Words.Some(r.G, "goal")}, {Words.Some(r.A, "assist")} in {Words.N(r.Gp)}, {r.P / r.Gp:0.00} a game, +/− {Words.Signed(r.Pm).TrimStart('+')}";

        private static string Listed(string list) => list switch { "NA skaters" => "North American skaters", "Intl skaters" => "international skaters", "NA goalies" => "North American goalies", "Intl goalies" => "international goalies", _ => list };

        /// <summary>The men the team has where he plays.</summary>
        private string Ahead(PlayerInfo p)
        {
            var men = Data.Own.Where(m => m.Pos == p.Pos).ToList();
            if (men.Count == 0) return $"You have nobody at {Words.Position(p.Pos)}.";
            var best = men.Take(3).Select(m => $"{m.Name} is {Words.N(m.Overall)} at {Words.N(m.Age)}").ToList();
            var young = men.Count(m => m.Age <= 22);
            return $"{string.Join(", ", best)}. {(young == 0 ? "Nobody at his position is under 23." : $"{Words.Some(young, "man", "men")} at his position {(young == 1 ? "is" : "are")} under 23.")}";
        }

        /// <summary>Choose which scout goes after him.</summary>
        private void SendScout(ClassRow r)
        {
            var asked = Frame.League.Scouts();
            Frame.Do(asked, () =>
            {
                var s = asked.Result;
                if (!s.CanFollow || s.Scouts.Count == 0)
                {
                    Frame.Say(s.Scouts.Count == 0 ? "You have no scouts. Hire one under Scouts." : "Scouts follow prospects while they're playing, from opening night.");
                    return;
                }
                var panel = Frame.OpenAsk($"Who goes after {r.Player.Name}?");
                panel.Text($"He plays in the {r.LeagueName}. A scout follows up to {s.MostFollowed} prospects of one league, and learns nothing new about a region meanwhile.", "ask-words");
                foreach (var scout in s.Scouts.OrderByDescending(x => x.Skill))
                {
                    var with = scout.FollowsIn != "" && scout.Following.Count > 0 && scout.Following.Count < s.MostFollowed && Data.Class.Find(x => x.Player.Id == scout.Following[0].Player.Id)?.LeagueName == r.LeagueName;
                    var ids = (with ? scout.Following.Select(x => x.Player.Id) : Array.Empty<string>()).Append(r.Player.Id).Distinct().ToList();
                    panel.Press($"{scout.Name}, {Words.N(scout.Skill)}. {DraftScreen.Doing(s, scout)}{(with ? ", and him too" : "")}", () =>
                    {
                        Frame.Shut();
                        Frame.Do(Frame.League.FollowProspects(scout.Id, ids), () => Frame.Say($"{scout.Name} is following {r.Player.Name}."));
                    }, "pop-item").name = "scout " + scout.Id;
                }
                panel.Box("ask-foot").Press("Cancel", () => Frame.Shut(), "solid");
                Frame.LandOn("");
            });
        }

        internal override void Tick(float dt)
        {
            if (DraftMoves.Ticked(Data, ref _second, -1)) Frame.Tell();
        }
    }
}
