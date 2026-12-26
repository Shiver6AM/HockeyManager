#nullable enable
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using HockeyGM.Season;
using UnityEngine.UIElements;

namespace HockeyGM.Game.Gm
{
    /// <summary>Every team in the league, to choose one to run. Take one over from here, or have a look at it first.</summary>
    public sealed class PickTeamScreen : LeaguePage<List<TeamListing>>
    {
        public override string Title => "Choose a team";
        public override IEnumerable<(string Strong, string Soft, bool Warn)> Facts => new[] { ("", "The number is how strong its lineup is", false) };
        public override string Tab => "My team";
        protected override Task<List<TeamListing>> Read(ILeague league) => league.Teams();

        internal override void Draw(VisualElement into)
        {
            var all = into.Box("pick");
            foreach (var division in Data.GroupBy(t => (t.Team.Conference, t.Team.Division)))
            {
                var col = all.Box("sheet pick-division");
                col.Text($"{division.Key.Division}, {division.Key.Conference}", "section");
                foreach (var t in division)
                {
                    var row = col.Press("", () => Frame.OpenTeam(t.Team.Id), "line opens tall");
                    row.name = $"pick {t.Team.Id}";
                    row.Logo(t.Team, "crest-pick");
                    var words = row.Box("line-words");
                    words.Text(t.Team.City, "line-name");
                    words.Text(t.Team.Name, "dim small");
                    row.Text(t.Rating.ToString("0.0", CultureInfo.InvariantCulture), "tag wide " + Heat.OfTeam(t.Rating));
                    if (t.Taken && !t.Mine) row.Text(Frame.Overview!.Friends?.Members.Find(m => m.TeamId == t.Team.Id)?.Name ?? "A manager", "dim small taken");
                    else if (Frame.Overview!.MyTeam == null) row.Box().Acts(new[] { new RowAct("Manage", () => Frame.Do(Frame.League.ClaimTeam(t.Team.Id), () => Frame.Tab("Home"))) { Help = $"Take over {t.Team.City}" } });
                }
            }
        }
    }
}
