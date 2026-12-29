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
    /// <summary>The fantasy draft a new league can begin with: every team picks its men from one pool, 23 rounds of it. Whose pick it is stands over every view.</summary>
    public sealed class FantasyScreen : DraftRoom<FantasyPage>
    {
        public static readonly string[] Views = { "Available", "Your team", "Your list", "Picks so far" };
        private const int Available = 0, Team = 1, Listed = 2;
        private static int _view;
        private static int _pos, _best, _years;
        private static double _oldest = 99, _youngest, _most = 1e9;
        private static bool _fits, _healthy;
        private static string _type = "", _ends = "";

        public override string Title => "Fantasy draft";
        public override string Tab => "Draft";
        public override void Turn(int by) => Show(Mathf.Clamp(_view + by, 0, Views.Length - 1));
        public override string Press => "His page";
        public override (string Words, Action Act)? Moves => Data == null || Data.Done ? null
            : !Data.Started ? ("Start the draft", Start) : (Data.Auto ? "Pick for myself again" : "Let the computer pick", Auto);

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
                yield return ($"{Data.Forwards}/12", "forwards", false);
                yield return ($"{Data.Defense}/6", "defense", false);
                yield return ($"{Data.Goalies}/2", "goalies", false);
                yield return (Words.N(Data.MyPicksLeft), "picks left", false);
                yield return (Words.Money(Data.Room), CapWords.Label(Data.Season), Data.Room < 0);
                yield return (Words.Money(Data.Payroll), "payroll", false);
            }
        }

        private bool Fits(FantasyRow r)
        {
            var p = r.Player;
            return Plays(p, _pos) && (_type == "" || p.Archetype == _type) && p.Age <= _oldest && p.Age >= _youngest && (p.Salary ?? 0) <= _most && p.Overall >= _best
                && (_years == 0 || (_years == 4 ? p.YearsLeft >= 4 : Math.Abs(p.YearsLeft - _years) < 0.5)) && (_ends == "" || (_ends == "ELC" ? p.EntryLevel : p.ExpiresAs == _ends))
                && (!_healthy || p.Injury == null) && (!_fits || r.Problem == null);
        }

        internal override void Draw(VisualElement into)
        {
            Begin();
            if (!Data.Done) Strip(into.Box("roster draft-now"));
            var sheet = into.Box("roster");
            sheet.Views(Views, _view, Show);
            if (Data.Done) sheet.Text("The fantasy draft is over. Every team has its men.", "dim");
            else if (_view == Available) TheRest(sheet);
            else if (_view == Team) Ours(sheet);
            else if (_view == Listed)
            {
                var rows = Data.MyList.Select(id => Data.Players.Find(r => r.Player.Id == id)).Where(r => r != null).Select(r => r!).ToList();
                if (rows.Count == 0) sheet.Text("Your list is empty. Press + List beside somebody who's available. When you're picked for, your list comes first.", "dim wrap");
                else Players(sheet, "fantasy list", rows, false);
            }
            else Picks(sheet);
        }

        // ------------------------------------------------------------------ whose pick it is

        private void Strip(VisualElement strip)
        {
            var may = Frame.Overview?.CanAdvance == true;
            if (!Data.Started || Data.Now is not { } now)
            {
                var row = strip.Box("draft-clock");
                var words = row.Box("draft-who wide");
                words.Text("The draft hasn't started", "draft-team");
                words.Text($"{Words.N(Data.Rounds)} rounds, and the order turns round after each. The others pick by themselves, and it stops whenever you're on the clock.", "who-text");
                if (may) row.Press("Start the fantasy draft", Start, "solid first").name = "start";
            }
            else
            {
                var row = OnTheClock(strip, now, $" of {Data.Picks.Count}");
                if (!now.Mine && Data.MyNext is { } next) row.Text($"Your next is {Words.Place((int)next.Overall)}", "who-text soft");
                row.Box("apart");
                if (Frame.Overview?.MyTeam != null) row.Press(Data.Auto ? "Pick for myself again" : "Let the computer pick for me", Auto, "solid").name = "auto";
            }
            strip.Text("Players keep their contracts, so watch the cap. Every team needs at least 12 forwards, 6 on defense and 2 goalies. Afterwards the farm teams are stocked, the rest become free agents, and the league goes on to "
                + (Data.Then switch { "re-sign" => "the week to keep your own men", "draft" => "the entry draft", _ => "training camp and opening night" }) + ".", "draft-note");
        }

        private void Start() => Frame.Do(Frame.League.RunFantasy());

        private void Auto()
        {
            if (Data.Auto) Frame.Do(Frame.League.FantasyAuto(false));
            else Frame.Sure("Let the computer pick?", $"It makes your other {Words.Some(Data.MyPicksLeft, "pick")}, from your list first, and the draft is over in a moment.", "Let it pick", () => Frame.Do(Frame.League.FantasyAuto(true)));
        }

        // ------------------------------------------------------------------ who's left

        private void List(IReadOnlyList<string> ids) => Frame.Do(Frame.League.FantasyList(ids));

        private IEnumerable<RowAct> Take(FantasyRow r)
        {
            if (Data.MyTurn) yield return new RowAct("Draft", () => Frame.Do(Frame.League.FantasyPick(r.Player.Id), () => Frame.Say($"{r.Player.Name} is yours."))) { Main = true, Why = r.Problem };
        }

        private void TheRest(VisualElement sheet)
        {
            var chips = Chips(sheet);
            PositionChips(chips, _pos, v => _pos = v);
            chips.Box("draft-gap");
            var types = Data.Players.Select(r => r.Player.Archetype).Distinct().OrderBy(x => x).Select(x => (x, x)).Prepend(("All types", "")).ToList();
            Chip(chips, _type == "" ? "All types" : _type, _type != "", () => OneOf("Which type?", types, _type, v =>
            {
                _type = v;
                Afresh();
            }), "The kind of player he is");
            Chip(chips, "Who you can take", _fits, () =>
            {
                _fits = !_fits;
                Afresh();
            }, "Only those your cap and your roster have room for");
            var more = new[] { _oldest < 99, _youngest > 0, _most < 1e9, _best > 0, _years > 0, _ends != "", _healthy }.Count(x => x);
            Chip(chips, more == 0 ? "More filters" : $"More filters, {more} on", more > 0, Filter);
            if (more > 0 || _pos > 0 || _type != "" || _fits) Chip(chips, "Clear", false, Everybody);
            chips.Box("apart");
            var rows = Data.Players.Where(Fits).ToList();
            chips.Text($"{rows.Count} available", "bar-words soft");
            if (rows.Count == 0) sheet.Text("Nobody like that.", "dim");
            else Players(sheet, "fantasy", rows, true);
        }

        /// <param name="sorts">False keeps them in the player's own order.</param>
        private void Players(VisualElement sheet, string kind, IReadOnlyList<FantasyRow> rows, bool sorts)
        {
            PlayerInfo Of(FantasyRow r) => r.Player;
            var c = ManSheet.Him<FantasyRow>(Of, 230);
            c.Insert(3, Cells.Number<FantasyRow>("Ht", "Height", r => r.Player.Height, r => Words.Height(r.Player.Height), 54, 4));
            c.Insert(4, Cells.Number<FantasyRow>("Wt", "Weight in pounds", r => r.Player.Weight, width: 50, spare: 4));
            c.Add(ManSheet.Style<FantasyRow>(Of));
            c.Add(Cells.Traits<FantasyRow>(Of, 2));
            c.Add(Cells.Salary<FantasyRow>(Of));
            c.Add(Cells.Years<FantasyRow>(Of));
            c.Add(Cells.Written<FantasyRow>("Then", "What he is when his contract ends", r => r.Player.ExpiresAs, 60, 3, "soft"));
            c.Add(Cells.Number<FantasyRow>("Value", "What he's worth to your team: how good he is, how good he could be if he's young, his age and his salary", r => r.Worth, r => r.Worth.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture), 66, style: "strong"));
            if (!sorts)
            {
                foreach (var x in c) (x.By, x.ByName) = (null, null);
                c.Insert(0, new Column<FantasyRow> { Title = "#", Width = 36, Place = true });
            }
            c.Add(Acts<FantasyRow>(sorts ? 170 : 332, r => r.Player.Id, r => Frame.Overview?.MyTeam == null ? Array.Empty<RowAct>() : sorts ? Take(r).Append(Listing(Data.MyList, r.Player.Id, List)) : Take(r).Concat(Moving(Data.MyList, r.Player.Id, List))));
            Put(sheet, new DataTable<FantasyRow>(kind, c, rows, r => r.Player.Id, (r, shown) => Frame.OpenPlayer(r.Player.Id, shown.Select(x => x.Player.Id).ToList()), by: sorts ? "Value" : null));
        }

        // ------------------------------------------------------------------ who's gone

        private void Ours(VisualElement sheet)
        {
            if (Data.Mine.Count == 0)
            {
                sheet.Text("You haven't picked anybody yet. It takes 12 forwards, 6 on defense and 2 goalies to dress a team.", "dim wrap");
                return;
            }
            var tables = new List<DataTable<PlayerInfo>>();
            foreach (var goalies in new[] { false, true })
            {
                var men = Data.Mine.Where(p => p.Goalie == goalies).ToList();
                if (men.Count == 0) continue;
                var c = ManSheet.Him<PlayerInfo>(p => p, 210);
                c[0].Heading = goalies ? "Goalies" : "Skaters";
                c.AddRange(ManSheet.Ratings<PlayerInfo>(p => p, goalies));
                c.Add(Cells.Salary<PlayerInfo>(p => p));
                c.Add(Cells.Years<PlayerInfo>(p => p));
                tables.Add(Put(sheet, new DataTable<PlayerInfo>("fantasy team", c, men, p => p.Id, (p, shown) => Frame.OpenPlayer(p.Id, shown.Select(x => x.Id).ToList()), by: "OVR"), tables.Count > 0));
            }
            DataTable<PlayerInfo>.Joined(tables);
        }

        private void Picks(VisualElement sheet)
        {
            var made = Data.Picks.Where(p => p.Player != null).Reverse().ToList();
            if (made.Count == 0)
            {
                sheet.Text("Nobody has been picked yet.", "dim");
                return;
            }
            PlayerInfo Of(PickRow p) => p.Player!;
            Put(sheet, new DataTable<PickRow>("fantasy picks", new List<Column<PickRow>>
            {
                Cells.Number<PickRow>("Pick", "Overall", p => p.Overall, p => Words.N(p.Overall), 56, style: "strong"),
                Cells.Number<PickRow>("Rd", "Round", p => p.Round, p => Words.N(p.Round), 44),
                Cells.Team<PickRow>("Team", p => p.Team, 200), Cells.Name<PickRow>(Of, 230), Cells.Pos<PickRow>(Of), Cells.Age<PickRow>(Of), Cells.Overall<PickRow>(Of), Cells.Potential<PickRow>(Of), ManSheet.Style<PickRow>(Of), Cells.Salary<PickRow>(Of), Cells.Years<PickRow>(Of),
            }, made, p => Of(p).Id, (p, shown) => Frame.OpenPlayer(Of(p).Id, shown.Select(x => Of(x).Id).ToList()), p => p.Mine, "Pick"));
        }

        // ------------------------------------------------------------------ the rest of the filters

        private void Everybody()
        {
            (_pos, _oldest, _youngest, _most, _fits, _best, _years, _ends, _healthy, _type) = (0, 99, 0, 1e9, false, 0, 0, "", false, "");
            Afresh();
        }

        private void Filter()
        {
            var panel = Frame.OpenAsk("Who to show");
            panel.AddToClassList("wide");
            void Pick<TV>(string label, (string Words, TV To)[] options, TV now, Action<TV> set) => panel.Pick(label, options.Select(o => o.Words).ToArray(), Math.Max(0, Array.FindIndex(options, o => Equals(o.To, now))), i =>
            {
                set(options[i].To);
                Afresh();
            });
            Pick("Oldest", new[] { ("Any", 99d), ("24", 24d), ("28", 28d), ("32", 32d) }, _oldest, v => _oldest = v);
            Pick("Youngest", new[] { ("Any", 0d), ("22", 22d), ("25", 25d), ("29", 29d) }, _youngest, v => _youngest = v);
            Pick("Salary", new[] { ("Any", 1e9), ("$1M or less", 1e6), ("$3M or less", 3e6), ("$6M or less", 6e6) }, _most, v => _most = v);
            Pick("Years left", new[] { ("Any", 0), ("1", 1), ("2", 2), ("3", 3), ("4 or more", 4) }, _years, v => _years = v);
            Pick("When it ends", new[] { ("Any", ""), ("UFA", "UFA"), ("RFA", "RFA"), ("Entry level", "ELC") }, _ends, v => _ends = v);
            Pick("Overall", new[] { ("Any", 0), ("65 and up", 65), ("70 and up", 70), ("75 and up", 75), ("80 and up", 80) }, _best, v => _best = v);
            Pick("Health", new[] { ("Everybody", false), ("Healthy", true) }, _healthy, v => _healthy = v);
            var foot = panel.Box("ask-foot");
            foot.Press("Everybody", () =>
            {
                Frame.Shut();
                Everybody();
            }, "solid");
            foot.Press("Done", () => Frame.Shut(), "solid first");
            Frame.LandOn("");
        }
    }
}
