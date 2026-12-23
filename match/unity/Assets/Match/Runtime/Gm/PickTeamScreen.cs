#nullable enable
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using HockeyGM.Season;
using UnityEngine.UIElements;

namespace HockeyGM.Game.Gm
{
    /// <summary>Every team in the league, to choose one to run. Each opens its own page, where you take it over.</summary>
    public sealed class PickTeamScreen : LeaguePage<List<TeamListing>>
    {
        public override string Title => "Choose a team";
        public override string Sub => "The number is how strong its lineup is";
        public override string Tab => "My team";
        protected override Task<List<TeamListing>> Read(ILeague league) => league.Teams();

        internal override void Draw(VisualElement into)
        {
            var strong = Data.OrderByDescending(t => t.Rating).ToList();
            var all = into.Box("pick");
            foreach (var division in Data.GroupBy(t => (t.Team.Conference, t.Team.Division)))
            {
                var col = all.Box("sheet pick-division");
                col.Text($"{division.Key.Division.ToUpperInvariant()}, {division.Key.Conference.ToUpperInvariant()}", "section");
                foreach (var t in division)
                {
                    var row = col.Press("", () => Frame.OpenTeam(t.Team.Id), "line opens tall");
                    row.name = $"pick {t.Team.Id}";
                    row.Logo(t.Team, "crest-pick");
                    var words = row.Box("line-words");
                    words.Text(t.Team.City, "line-name");
                    words.Text(t.Team.Name, "dim small");
                    var place = strong.IndexOf(t);
                    row.Text(t.Rating.ToString("0.0", CultureInfo.InvariantCulture), "line-big " + (place < 8 ? "tone-top" : place < 16 ? "tone-good" : place < 24 ? "tone-fair" : "tone-low"));
                }
            }
        }
    }
}
