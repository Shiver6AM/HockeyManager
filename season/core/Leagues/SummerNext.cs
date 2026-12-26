using System.Linq;

namespace HockeyGM.Season
{
    /// <summary>What there is to do at this point of the summer, in a sentence, and which page it's done on.</summary>
    public sealed class SummerNext
    {
        /// <summary>The draft room, his own men's contracts, the free agents, or his team. Nowhere while the season is looked back on.</summary>
        public enum Place { Nowhere, Draft, Own, FreeAgents, Team }

        public string Say = "";
        public Place Where;
        /// <summary>It's lost if the league is moved on without it.</summary>
        public bool First;
        /// <summary>His own men whose deals are up that nothing has been decided about.</summary>
        public int Undecided;

        internal static SummerNext? Of(League league, Team? mine)
        {
            if (league.Phase != "offseason" || league.Offseason is not { } os) return null;
            var n = new SummerNext();
            if (mine != null) n.Undecided = os.Expiring.Keys().Count(id => league.Players.TryGet(id, out var p) && p.TeamId == mine.Id && p.Extension == null && !os.Resign.Has(id) && !(os.Qualified != null && os.Qualified.Or(id, false)));
            switch (os.Stage)
            {
                case "fantasy-draft":
                    var pick = FantasyDrafts.OnTheClock(league)?.TeamId;
                    (n.Where, n.Say, n.First) = (Place.Draft, pick == null ? "Every player is in the pool." : pick == mine?.Id ? "You're on the clock." : $"{league.Teams[pick].City} are on the clock.", true);
                    break;
                case "draft":
                    var up = Drafts.OnTheClock(league)?.TeamId;
                    (n.Where, n.First) = (Place.Draft, true);
                    n.Say = os.Draft.LotteryHeld == false ? "The lottery decides who picks first. Then it's the draft." : up == null ? "The draft is over." : up == mine?.Id ? "You're on the clock." : $"{league.Teams[up].City} are on the clock.";
                    break;
                case "re-sign":
                    if (mine == null) n.Say = "The teams are signing their own men again.";
                    else if (n.Undecided > 0) (n.Where, n.First, n.Say) = (Place.Own, true, $"{Js.Text(n.Undecided)} of your men {(n.Undecided == 1 ? "has a deal" : "have deals")} running out that you haven't decided about.");
                    else (n.Where, n.Say) = (Place.Own, "You've decided about all of your own men. Free agency is next.");
                    break;
                case "free-agency":
                    (n.Where, n.Say) = (Place.FreeAgents, "The free agents are choosing their teams. The best go in the first days.");
                    break;
                case "training-camp":
                    if (mine == null) n.Say = "The teams are choosing who starts the season.";
                    else (n.Where, n.Say) = (Place.Team, $"Choose the {Js.Text(Farm.ActiveMax)} men who start the season.");
                    break;
                default:
                    n.Say = "The season is over. The lottery and the draft are next.";
                    break;
            }
            return n;
        }
    }
}
