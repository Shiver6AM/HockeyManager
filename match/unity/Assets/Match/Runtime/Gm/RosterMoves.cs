#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using HockeyGM.Season;
using UnityEngine.UIElements;

namespace HockeyGM.Game.Gm
{
    /// <summary>What's done with one of your own, from a button in his row or on his page: a press each, and a second to let him go.</summary>
    internal static class RosterActs
    {
        /// <summary>
        /// A button in a row is pressed: the row itself is where a gamepad goes back to when the page has been drawn again. (Buttons
        /// are named for what they say, so it would go to the first row with the same one, and a second press would be about somebody else.)
        /// </summary>
        private static void Stay(LeagueView frame)
        {
            for (var at = frame.Root.focusController?.focusedElement as VisualElement; at != null; at = at.parent)
                if (at.ClassListContains("data-row"))
                {
                    at.Focus();
                    return;
                }
        }

        public static void Do(LeagueView frame, Task task, string said)
        {
            Stay(frame);
            frame.Do(task, () => frame.Say(said));
        }

        public static void Extend(LeagueView frame, string id)
        {
            Stay(frame);
            var asked = frame.League.PlayerPage(id);
            frame.Do(asked, () =>
            {
                if (asked.Result != null) OfferPanel.Open(frame, asked.Result);
            });
        }

        public static void SendDown(LeagueView frame, string id)
        {
            Stay(frame);
            var asked = frame.League.SendDown(id);
            frame.Do(asked, () => frame.Say(asked.Result));
        }

        public static void CallUp(LeagueView frame, string id, string name) => Do(frame, frame.League.CallUp(id), $"{name} is with the team.");

        public static void Release(LeagueView frame, string id, string name, (double PerSeason, double Seasons, double Total)? buyout)
        {
            Stay(frame);
            frame.Sure($"Release {name}?", buyout is { PerSeason: > 0 } b
                    ? $"The rest of his contract is bought out: {Words.Money(b.PerSeason)} against your cap for {Words.Some(b.Seasons, "season")}. Any team can sign him."
                    : "Any team can sign him, and there's nothing left to pay.", "Release him",
                () => frame.Do(frame.League.Release(id), () => frame.Say($"{name} is a free agent.")));
        }

        /// <summary>What going down takes, for whoever points at the button.</summary>
        public static string Down(string? exempt) => exempt != null ? $"No waivers: {exempt}" : "He has to clear waivers: any team can take him until the next day is played";
    }

    /// <summary>
    /// Several men up and down at once, with what it comes to before it's done: press those who go, and make the moves. The website's
    /// "Roster moves".
    /// </summary>
    internal sealed class RosterMoves
    {
        private const int Smallest = 20;
        private static readonly (string Pos, string Many, int Least)[] Kinds = { ("F", "forwards", 12), ("D", "defensemen", 6), ("G", "goalies", 2) };

        private readonly LeagueView _frame;
        private readonly TeamPage _team;
        private readonly HashSet<string> _picked = new HashSet<string>();
        private readonly VisualElement _sum;
        private readonly Button _make;

        public static void Open(LeagueView frame, TeamPage team) => _ = new RosterMoves(frame, team);

        private RosterMoves(LeagueView frame, TeamPage team)
        {
            (_frame, _team) = (frame, team);
            var panel = frame.OpenAsk("Roster moves");
            panel.AddToClassList("team-moves");
            panel.Text("Press those to send down, on the left, and those to call up, on the right.", "ask-words");
            var two = panel.Box("team-moves-lists");
            var men = team.Players.Where(p => !p.OnWaivers).OrderBy(p => Array.FindIndex(Kinds, k => k.Pos == Kind(p))).ThenByDescending(p => p.Overall).ToList();
            List(two, "Send down", men.Where(p => !p.Farm).ToList());
            List(two, "Call up", men.Where(p => p.Farm).ToList());
            _sum = panel.Box("team-moves-sum");
            var foot = panel.Box("ask-foot");
            foot.Press("Cancel", () => frame.Shut(), "solid");
            _make = foot.Press("Make the moves", Make, "solid first");
            Sum();
            if (men.Count > 0) frame.LandOn(men[0].Id);
        }

        private static string Kind(PlayerInfo p) => p.Goalie ? "G" : p.Pos == "D" ? "D" : "F";

        private void List(VisualElement two, string title, List<PlayerInfo> men)
        {
            var list = two.Add(new ScrollView(ScrollViewMode.Vertical) { horizontalScrollerVisibility = ScrollerVisibility.Hidden }, "team-moves-list");
            var pos = Cells.Pos<PlayerInfo>(p => p);
            pos.Width = 76;
            DataTable<PlayerInfo> table = null!;
            table = list.contentContainer.Add(new DataTable<PlayerInfo>($"moves {title}", new List<Column<PlayerInfo>>
            {
                Cells.Name<PlayerInfo>(p => p, 200, title), pos, Cells.Age<PlayerInfo>(p => p), Cells.Overall<PlayerInfo>(p => p), Cells.Salary<PlayerInfo>(p => p), Cells.Years<PlayerInfo>(p => p),
                new Column<PlayerInfo>
                {
                    Title = "Waivers", Help = "Whether he'd have to clear them to go down", Width = 78, Class = p => !p.Farm && _team.Notes[p.Id].Exempt == null ? "ends" : "soft",
                    Text = p => p.Farm ? "" : _team.Notes[p.Id].Covering ? "covering" : _team.Notes[p.Id].Exempt == null ? "yes" : "no",
                },
            }, men, p => p.Id, (p, _) =>
            {
                if (!_picked.Remove(p.Id)) _picked.Add(p.Id);
                foreach (var row in table.Query(className: "data-row").ToList())
                    if (row.name == p.Id) row.EnableInClassList("marked", _picked.Contains(p.Id));
                Sum();
            }, p => _picked.Contains(p.Id)), "");
        }

        private List<PlayerInfo> Going(bool up) => _team.Players.Where(p => _picked.Contains(p.Id) && p.Farm == up).ToList();

        /// <summary>What it would come to, and what's wrong with it.</summary>
        private void Sum()
        {
            _sum.Clear();
            var after = _team.Players.Where(p => !p.OnWaivers && p.Farm == _picked.Contains(p.Id)).ToList();
            var fit = after.Where(p => p.Injury == null).ToList();
            var by = _picked.Sum(id => _team.Notes[id].CapHitMoved - _team.Notes[id].CapHit);
            var room = _team.SalaryCap - _team.Payroll - by;
            var wrong = new List<string>();
            if (fit.Count > _team.ActiveMax) wrong.Add($"{fit.Count} healthy players: the limit is {_team.ActiveMax}.");
            foreach (var (pos, many, least) in Kinds)
                if (fit.Count(p => Kind(p) == pos) is var n && n < least) wrong.Add($"Only {n} healthy {many}: you need {least}.");
            if (after.Count < Smallest) wrong.Add($"You need at least {Smallest} players with the team.");
            if (room < 0 && _frame.Overview!.Phase != "offseason") wrong.Add($"That would put you {Words.Money(-room)} over the cap.");

            var line = _sum.Box("facts");
            void Say(string what, string how, bool bad = false)
            {
                var one = line.Box("fact");
                one.Text(how, "fact-value").EnableInClassList("team-bad", bad);
                one.Text(what, "fact-label");
            }
            Say("healthy", $"{fit.Count} of {_team.ActiveMax}", fit.Count > _team.ActiveMax);
            foreach (var (pos, many, least) in Kinds) Say(many, $"{fit.Count(p => Kind(p) == pos)}", fit.Count(p => Kind(p) == pos) < least);
            Say("against the cap", by == 0 ? "No change" : $"{(by > 0 ? "+" : "")}{Words.Money(by)}");
            Say($"{CapWords.Label(_team.Cap.Season)} after", Words.Money(room), room < 0);
            var claimed = Going(false).Where(p => _team.Notes[p.Id].Exempt == null).Select(p => p.Name).ToList();
            if (claimed.Count > 0) _sum.Text($"On waivers first, where any team can claim them: {string.Join(", ", claimed)}.", "who-text");
            if (_picked.Count > 0 && wrong.Count > 0) _sum.Text(string.Join(" ", wrong), "who-hurt");
            _make.SetEnabled(_picked.Count > 0 && wrong.Count == 0);
            _make.text = _picked.Count > 0 ? $"Make {Words.Some(_picked.Count, "move")}" : "Make the moves";
        }

        private void Make()
        {
            var (up, down) = (Going(true), Going(false));
            _frame.Shut();
            var asked = All(_frame.League, up, down);
            _frame.Do(asked, () => _frame.Say(asked.Result));
        }

        /// <summary>One up for one down while there are both, so there are never too few or too many in between. The dearest go down first, for the cap.</summary>
        private static async Task<string> All(ILeague league, List<PlayerInfo> up, List<PlayerInfo> down)
        {
            var (ups, downs) = (up.OrderBy(p => p.Salary ?? 0).ToList(), down.OrderByDescending(p => p.Salary ?? 0).ToList());
            var pairs = Math.Min(ups.Count, downs.Count);
            for (var i = 0; i < pairs; i++) await league.CallUp(ups[i].Id, downs[i].Id).ConfigureAwait(false);
            foreach (var p in downs.Skip(pairs)) await league.SendDown(p.Id).ConfigureAwait(false);
            foreach (var p in ups.Skip(pairs)) await league.CallUp(p.Id).ConfigureAwait(false);
            return $"{Words.Some(up.Count, "player")} called up, {down.Count} sent down. Anyone on waivers goes down if nobody claims him by the next day.";
        }
    }
}
