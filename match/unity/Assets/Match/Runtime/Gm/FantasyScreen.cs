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
    /// <summary>The fantasy draft a new league can begin with: every team picks its men from one pool, 23 rounds of it.</summary>
    public sealed class FantasyScreen : ManPage<FantasyPage>
    {
        public static readonly string[] Views = { "Available", "Your team", "Your list", "Picks so far" };
        private const int Available = 0, Team = 1, Listed = 2, Made = 3;
        private static int _view;
        private static readonly string[] Positions = { "All", "Forwards", "C", "Wing", "D", "G" };
        private static int _pos;
        private static double _oldest = 99, _most = 1e9;
        private static bool _fits;

        public override string Title => "Fantasy draft";
        public override string Tab => "Draft";
        public override bool Turns => true;
        public override void Turn(int by) => Show(Mathf.Clamp(_view + by, 0, Views.Length - 1));
        public override bool Sorts => _view != Listed && base.Sorts;
        public override string Press => Aside ? "Select" : _view is Team or Made ? "His page" : Data?.MyTurn == true ? "Draft him" : "What to do";
        public override string? Option => _view == Available ? "Filter" : _view == Listed && Data?.MyList.Contains(Him) == true ? "Take him off" : null;
        public override (string Words, Action Act)? Moves => Data == null || Data.Done ? null
            : !Data.Started ? ("Start the draft", () => Frame.Do(Frame.League.RunFantasy())) : ("Let the computer pick", Auto);

        protected override async Task<FantasyPage> Read(ILeague league) => await league.Fantasy().ConfigureAwait(false) ?? new FantasyPage { Done = true };

        public void Show(int view)
        {
            if (view == _view) return;
            (_view, At, Scroll) = (view, null, Vector2.zero);
            Frame.Reframe();
        }

        public override IEnumerable<(string Strong, string Soft, bool Warn)> Facts
        {
            get
            {
                if (Data.Done) yield break;
                if (Data.Now is { } now) yield return (Data.Started ? Words.Place((int)now.Overall) : Words.Some(Data.Rounds, "round"), !Data.Started ? "from one pool" : now.Mine ? "pick, yours" : $"pick, {now.Team.City}", Data.MyTurn);
                yield return (Words.N(Data.MyPicksLeft), "picks left", false);
                yield return (Words.Money(Data.Room), "cap room", Data.Room < 0);
                yield return ($"{Data.Forwards} / {Data.Defense} / {Data.Goalies}", "forwards, defense, goalies", false);
            }
        }

        private bool Fits(FantasyRow r)
        {
            var p = r.Player;
            return (_pos switch { 0 => true, 1 => p.Pos is not ("D" or "G"), 2 => p.Pos == "C", 3 => p.Pos is "LW" or "RW", 4 => p.Pos == "D", _ => p.Pos == "G" })
                && p.Age <= _oldest && (p.Salary ?? 0) <= _most && (!_fits || r.Problem == null);
        }

        internal override void Draw(VisualElement into)
        {
            var (sheet, _) = Sheets(into);
            var bar = sheet.Views(Views, _view, Show);
            if (_view == Available) bar.Text(Data.Players.Count(Fits) is var n && n < Data.Players.Count ? $"{n} of {Data.Players.Count} players" : $"{n} players", "bar-words soft");
            if (Option != null) bar.Option(Option, Opt);
            var list = Listing(sheet);
            if (Data.Done) list.Text("The fantasy draft is over. Every team has its men.", "dim");
            else if (_view == Available)
            {
                if (!Data.Players.Any(Fits)) list.Text("Nobody like that.", "dim");
                else Players(list, "fantasy", Data.Players.Where(Fits).ToList(), true);
            }
            else if (_view == Team)
            {
                if (Data.Mine.Count == 0) list.Text("You haven't picked anybody yet. It takes 12 forwards, 6 on defense and 2 goalies to dress a team.", "dim wrap");
                else Men(list, "fantasy team", Data.Mine, p => p, g =>
                {
                    var c = ManSheet.Him<PlayerInfo>(p => p, 200);
                    c.AddRange(ManSheet.Ratings<PlayerInfo>(p => p, g, 58));
                    c.Add(Cells.Salary<PlayerInfo>(p => p));
                    c.Add(Cells.Years<PlayerInfo>(p => p));
                    return c;
                }, "OVR");
            }
            else if (_view == Listed)
            {
                var rows = Data.MyList.Select(id => Data.Players.Find(r => r.Player.Id == id)).Where(r => r != null).Select(r => r!).ToList();
                if (rows.Count == 0) list.Text("Your list is empty. The computer picks from it first when it picks for you.", "dim wrap");
                else Players(list, "fantasy list", rows, false);
            }
            else Picks(list);
            Keep();
        }

        /// <param name="sorts">False keeps them in the player's own order.</param>
        private void Players(VisualElement list, string kind, IReadOnlyList<FantasyRow> rows, bool sorts)
        {
            PlayerInfo Of(FantasyRow r) => r.Player;
            var c = ManSheet.Him<FantasyRow>(Of);
            c.Add(ManSheet.Style<FantasyRow>(Of, 3));
            // (Goalies are in with the others, so only what everybody has.)
            c.Add(Cells.Number<FantasyRow>("Size", "Height, and weight in pounds", r => r.Player.Height * 1000 + r.Player.Weight, r => $"{Words.Height(r.Player.Height)}  {Words.N(r.Player.Weight)}", 92, 4));
            c.Add(Cells.Traits<FantasyRow>(Of, 2));
            c.Add(Cells.Salary<FantasyRow>(Of));
            c.Add(Cells.Years<FantasyRow>(Of));
            c.Add(Cells.Number<FantasyRow>("Worth", "What he's worth to you: how good he is and could be, his age and his salary", r => r.Worth, r => $"{r.Worth:0.0}", 62, style: "strong"));
            c.Add(new Column<FantasyRow> { Title = "", Help = "Whether you can take him now", Width = 74, Left = true, Text = r => Data.MyList.Contains(r.Player.Id) ? "Listed" : r.Problem != null ? "Can't" : "", Class = r => Data.MyList.Contains(r.Player.Id) ? "hot-4" : "soft" });
            if (!sorts)
            {
                foreach (var x in c) (x.By, x.ByName) = (null, null);
                c.Insert(0, new Column<FantasyRow> { Title = "#", Width = 36, Place = true });
            }
            Rows(list, new DataTable<FantasyRow>(kind, c, rows, r => r.Player.Id, (r, _) => Pressed(r.Player.Id), by: sorts ? "Worth" : null), r => r.Player.Id);
        }

        private void Picks(VisualElement list)
        {
            var made = Data.Picks.Where(p => p.Player != null).Reverse().ToList();
            if (made.Count == 0)
            {
                list.Text("Nobody has been picked yet.", "dim");
                return;
            }
            PlayerInfo Of(PickRow p) => p.Player!;
            Rows(list, new DataTable<PickRow>("fantasy picks", new List<Column<PickRow>>
            {
                Cells.Number<PickRow>("Pick", "Overall", p => p.Overall, p => Words.N(p.Overall), 56, style: "strong"),
                Cells.Number<PickRow>("Rd", "Round", p => p.Round, p => Words.N(p.Round), 44),
                Cells.Team<PickRow>("Team", p => p.Team, 200), Cells.Name<PickRow>(Of, 230), Cells.Pos<PickRow>(Of), Cells.Age<PickRow>(Of), Cells.Overall<PickRow>(Of), Cells.Potential<PickRow>(Of), Cells.Salary<PickRow>(Of), Cells.Years<PickRow>(Of),
            }, made, p => Of(p).Id, (p, _) => Pressed(Of(p).Id), p => p.Mine, "Pick"), p => Of(p).Id);
        }

        protected override void Pressed(string id)
        {
            if (_view is Team or Made) Frame.OpenPlayer(id, Everybody);
            else base.Pressed(id);
        }

        protected override void Sheet(VisualElement side)
        {
            if (Data.Done) return;
            if (_view is Available or Listed && Data.Players.Find(r => r.Player.Id == Him) is { } r)
            {
                var p = r.Player;
                side.Who(p, $"{Words.Money(p.Salary ?? 0)} a year for {Words.Some(p.YearsLeft, "season")}.");
                if (r.Problem != null) side.Text(r.Problem + ".", "who-hurt");
                else if (!Data.MyTurn) side.Text(Data.Started ? $"{Data.Now?.Team.City} is picking." : "The draft hasn't started.", "who-text soft");
                else side.Press("Draft him", () => Frame.Do(Frame.League.FantasyPick(p.Id), () => Frame.Say($"{p.Name} is yours.")), "solid first offer-make").name = "draft him";
                var foot = side.Box("side-foot");
                var on = Data.MyList.Contains(p.Id);
                foot.Press(on ? "Take him off" : "Put on my list", () => List(on ? Data.MyList.Where(id => id != p.Id) : Data.MyList.Append(p.Id)), "solid").name = "list";
                foot.Press("His page", () => Frame.OpenPlayer(p.Id, Everybody), "solid").name = "his page";
                if (_view == Listed && Data.MyList.IndexOf(p.Id) is > 0 and var at)
                    side.Press("Move up", () =>
                    {
                        var ids = Data.MyList.ToList();
                        (ids[at - 1], ids[at]) = (ids[at], ids[at - 1]);
                        List(ids);
                    }, "solid offer-make").name = "up";
                if (p.Ratings.Length > 0)
                {
                    var names = p.Goalie ? Words.GoalieLong : Words.SkaterLong;
                    for (var i = 0; i < names.Length && i < p.Ratings.Length; i++) side.Skill(names[i], p.Ratings[i]);
                }
            }
            if (Data.Started) side.Press(Data.Auto ? "Pick for myself again" : "Let the computer pick", Auto, "solid offer-make").name = "auto";
            else side.Press("Start the draft", () => Frame.Do(Frame.League.RunFantasy()), "solid offer-make").name = "start";
            side.Text("Your team", "section spaced");
            side.Said("Forwards", $"{Data.Forwards}\u00a0of\u00a012", Data.Forwards >= 12 ? "gain" : "");
            side.Said("Defense", $"{Data.Defense}\u00a0of\u00a06", Data.Defense >= 6 ? "gain" : "");
            side.Said("Goalies", $"{Data.Goalies}\u00a0of\u00a02", Data.Goalies >= 2 ? "gain" : "");
            side.Said("Salaries", $"{Words.Money(Data.Payroll)} of {Words.Money(Data.Cap)}");
            if (Data.MyNext is { } next) side.Said("Your next pick", $"{Words.Place((int)next.Overall)}, round {Words.N(next.Round)}");
            var last = Data.Picks.Take(Data.Current).Reverse().Take(8).ToList();
            if (last.Count == 0) return;
            side.Text("Just picked", "section spaced");
            foreach (var x in last) side.Said($"{Words.N(x.Overall)}  {x.Team.City}", x.Player == null ? "" : $"{x.Player.LastName}, {x.Player.Pos}", x.Mine ? "ours" : "");
        }

        private void List(IEnumerable<string> ids) => Frame.Do(Frame.League.FantasyList(ids.ToList()));

        private void Auto()
        {
            if (Data.Auto) Frame.Do(Frame.League.FantasyAuto(false));
            else Frame.Sure("Let the computer pick?", $"It makes your other {Words.Some(Data.MyPicksLeft, "pick")}, from your list first, and the draft is over in a moment.", "Let it pick", () => Frame.Do(Frame.League.FantasyAuto(true)));
        }

        public override void Opt()
        {
            if (_view == Listed) List(Data.MyList.Where(id => id != Him));
            else if (_view == Available) Filter();
        }

        private void Filter()
        {
            var panel = Frame.OpenAsk("Who to show");
            panel.AddToClassList("wide");
            void Pick<TV>(string label, (string Words, TV To)[] options, TV now, Action<TV> set) => panel.Pick(label, options.Select(o => o.Words).ToArray(), Math.Max(0, Array.FindIndex(options, o => Equals(o.To, now))), i =>
            {
                set(options[i].To);
                (At, Scroll) = (null, Vector2.zero);
                Frame.Reframe();
            });
            Pick("Position", Positions.Select((p, i) => (p, i)).ToArray(), _pos, v => _pos = v);
            Pick("Age", new[] { ("Any", 99d), ("24 or less", 24d), ("28 or less", 28d), ("32 or less", 32d) }, _oldest, v => _oldest = v);
            Pick("Salary", new[] { ("Any", 1e9), ("$1M or less", 1e6), ("$3M or less", 3e6), ("$6M or less", 6e6) }, _most, v => _most = v);
            Pick("Only", new[] { ("Everybody", false), ("Who you can take", true) }, _fits, v => _fits = v);
            var foot = panel.Box("ask-foot");
            foot.Press("Everybody", () =>
            {
                (_pos, _oldest, _most, _fits, At) = (0, 99, 1e9, false, null);
                Frame.Shut();
                Frame.Reframe();
            }, "solid");
            foot.Press("Done", () => Frame.Shut(), "solid first");
            Frame.LandOn("");
        }
    }
}
