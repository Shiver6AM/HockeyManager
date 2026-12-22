using System;
using System.Collections.Generic;
using System.Linq;

namespace HockeyGM.Season
{
    /// <summary>Something a manager is told: "you're on the clock", "your team went 2-1".</summary>
    public sealed class Notice
    {
        /// <summary>Whose manager it's for. Null: everyone.</summary>
        public string? TeamId;
        /// <summary>"trade", "draft", "advance", "offseason", "free-agency" or "commissioner".</summary>
        public string Kind = "";
        public string Text = "";
        /// <summary>The page it's about, as an address on the website: "/draft", "/player/p12".</summary>
        public string? Link;
        /// <summary>Players named in the text.</summary>
        public List<(string Id, string Name)> Players = new List<(string, string)>();

        // Once it has been delivered:
        public double Id;
        /// <summary>When, in milliseconds since 1970.</summary>
        public double At;
        public bool Read;
    }

    /// <summary>
    /// What managers are told after a league has moved on, worked out by comparing it with how it was. The twin of
    /// advanceNotices in the site's advance.ts.
    /// </summary>
    public sealed class Notices
    {
        private readonly League _league;
        private readonly string? _clock, _stage;
        private readonly int _signed, _holdouts, _transactions, _trades;
        private readonly List<KeyValuePair<string, List<string>>> _bids = new List<KeyValuePair<string, List<string>>>();
        private readonly HashSet<string> _sheets;
        private readonly Dictionary<string, string> _answers;
        private readonly List<string> _openOffers;

        /// <summary>Remember how things are now.</summary>
        public Notices(League league)
        {
            _league = league;
            var os = league.Offseason;
            _clock = Clock(Drafts.OnTheClock(league));
            _stage = os?.Stage;
            _signed = os?.FaLog?.Count ?? 0;
            _holdouts = os?.FaHoldoutLog?.Count ?? 0;
            _transactions = league.Transactions.Count;
            _trades = league.Trades?.Count ?? 0;
            if (os?.Bids != null)
                foreach (var b in os.Bids.Entries())
                    if (Human(b.Key)) _bids.Add(new KeyValuePair<string, List<string>>(b.Key, b.Value.Keys()));
            _sheets = new HashSet<string>(Cases().Where(c => c.Value.Status == "unsigned" && c.Value.Sheet != null).Select(c => c.Key));
            _answers = Answers().ToDictionary(r => r.Key, r => Answer(r.Value));
            _openOffers = (league.Trades ?? new List<TradeProposal>()).Where(IsOpenOffer).Select(t => t.Id).ToList();
        }

        private bool Human(string? team) => team != null && _league.Teams.TryGet(team, out var t) && t.Controller.Kind == "human";
        private static string? Clock(DraftPick? pick) => pick == null ? null : $"{Js.Text(pick.Overall)}:{pick.TeamId}";
        private static string Answer(OfferResponse r) => $"{Js.Text(r.Day)}:{r.Result}";
        private List<KeyValuePair<string, RfaCase>> Cases() => _league.Offseason?.Rfa?.Entries() ?? new List<KeyValuePair<string, RfaCase>>();
        private List<KeyValuePair<string, OfferResponse>> Answers() => _league.Offseason?.Responses?.Entries() ?? new List<KeyValuePair<string, OfferResponse>>();
        private bool IsOpenOffer(TradeProposal t) => t.Ai != null && t.Status == "pending" && Human(t.ToTeam);
        private string Name(string id) => _league.Players.TryGet(id, out var p) ? $"{p.FirstName} {p.LastName}" : id;
        private string City(string team) => _league.Teams[team].City;
        private string Assets(List<TradeAsset> xs) => xs.Count == 0 ? "nothing" : string.Join(", ", xs.Select(a => Trades.Describe(_league, a)));

        private Notice About(TradeProposal t, string text) => new Notice
        {
            TeamId = t.ToTeam,
            Kind = "trade",
            Text = text,
            Link = "/trades",
            Players = t.Give.Concat(t.Get).Where(a => a.Kind == "player" && _league.Players.Has(a.Id!)).Select(a => (a.Id!, Name(a.Id!))).ToList(),
        };

        private static string? Began(string phase) => phase switch
        {
            "playoffs" => "The regular season is over. The playoffs are set!",
            "offseason" => "The season is over. Check the final standings and awards before the offseason begins.",
            "draft" => "The offseason has begun: players developed over the summer, and the entry draft is open.",
            "re-sign" => "The draft is complete. The re-signing window is open: decide on your expiring players.",
            "training-camp" => "Free agency is over. Training camp is open: promote prospects and trim to 23.",
            "regular-season" => "A new season has begun!",
            _ => null,
        };

        /// <summary>What there is to tell since: to one team's manager each, then to everybody.</summary>
        /// <param name="phases">Phases and off-season stages gone through, in order.</param>
        public (List<Notice> Team, List<string> All) Since(List<ScheduledGame> games, List<string> phases)
        {
            var L = _league;
            var team = new List<Notice>();
            var all = new List<string>();
            void Tell(string to, string kind, string text, string link) => team.Add(new Notice { TeamId = to, Kind = kind, Text = text, Link = link });

            // Your results.
            foreach (var t in L.Teams.Values().Where(t => Human(t.Id)))
            {
                int w = 0, l = 0, o = 0;
                foreach (var g in games)
                {
                    if (g.Home != t.Id && g.Away != t.Id) continue;
                    var r = g.Result!;
                    if (g.Home == t.Id ? r.HomeScore > r.AwayScore : r.AwayScore > r.HomeScore) w++;
                    else if (r.Overtime && string.IsNullOrEmpty(g.SeriesId)) o++;
                    else l++;
                }
                if (w + l + o > 0) Tell(t.Id, "advance", $"Your team went {w}-{l}{(o > 0 ? $"-{o}" : "")} in the latest games.", $"/team/{t.Id}");
            }
            // Phases and stages that began.
            foreach (var phase in phases)
                if (phase == "free-agency")
                {
                    if (_stage != "free-agency" && !all.Any(x => x.StartsWith("Free agency is open", StringComparison.Ordinal)))
                        all.Add($"Free agency is open: make your offers. Each player listens for {FreeAgency.ListenMin}-{FreeAgency.ListenMax} days from his first offer before deciding.");
                }
                else if (Began(phase) is string text) all.Add(text);
            if (phases.Contains("offseason") && !string.IsNullOrEmpty(L.Playoffs?.Champion))
            {
                var c = L.Teams[L.Playoffs!.Champion!];
                all.Add($"{c.City} {c.Name} are the champions!");
            }
            // The draft clock.
            var pick = Drafts.OnTheClock(L);
            if (pick != null && Human(pick.TeamId) && Clock(pick) != _clock) team.Add(OnTheClock(pick));
            // Answers to offers made during the re-signing week.
            foreach (var r in Answers())
                if (!(_answers.TryGetValue(r.Key, out var before) && before == Answer(r.Value)) && Human(r.Value.TeamId)) Tell(r.Value.TeamId, "offseason", r.Value.Message, "/re-sign");
            // Free agents who signed, for managers with a bid in.
            foreach (var r in (L.Offseason?.FaLog ?? new List<FaResult>()).Skip(_signed))
            {
                if (Human(r.TeamId)) Tell(r.TeamId, "free-agency", $"{Name(r.PlayerId)} accepted your offer.", "/free-agents");
                foreach (var b in _bids)
                    if (b.Key != r.TeamId && b.Value.Contains(r.PlayerId)) Tell(b.Key, "free-agency", $"{Name(r.PlayerId)} signed with {City(r.TeamId)} instead.", "/free-agents");
            }
            // Free agents who turned everybody down.
            foreach (var h in (L.Offseason?.FaHoldoutLog ?? new List<FaHoldout>()).Skip(_holdouts))
                foreach (var id in h.TeamIds)
                    if (Human(id)) Tell(id, "free-agency", $"{Name(h.PlayerId)} turned down every offer, yours included. He's back on the market and a little cheaper.", "/free-agents");
            // Restricted free agents: offer sheets to answer, and what came of sheets and hearings.
            foreach (var x in Cases())
            {
                var (id, c) = (x.Key, x.Value);
                if (c.Status != "unsigned" || c.Sheet == null || _sheets.Contains(id) || !Human(c.TeamId)) continue;
                var offer = c.Sheet.Offer;
                Tell(c.TeamId, "free-agency", $"{Name(id)} signed an offer sheet with {City(c.Sheet.FromTeam)} ({Js.Text(offer.Years)} yr × ${Js.Fixed(offer.Salary / 1e6, 2)}M). Match or decline before the next advance.", "/re-sign");
            }
            var wire = new List<Transaction>();
            foreach (var t in L.Transactions.Skip(_transactions))
            {
                RfaCase? c = null;
                L.Offseason?.Rfa?.TryGet(t.PlayerId, out c!);
                if (t.Type == "offer-sheet" && c != null)
                    foreach (var id in new[] { c.TeamId, c.Sheet?.FromTeam }.Distinct())
                        if (Human(id)) Tell(id!, "free-agency", t.Note, "/free-agents");
                if ((t.Type == "arbitration" || t.Type == "departure" && c != null) && Human(t.TeamId)) Tell(t.TeamId, "free-agency", t.Note, "/re-sign");
                // Waivers: your claim won, your player claimed, or through; a new name on the wire.
                if (t.Type == "waiver-claim")
                {
                    if (Human(t.TeamId)) Tell(t.TeamId, "offseason", $"You claimed {Name(t.PlayerId)} off waivers.", $"/player/{t.PlayerId}");
                    var from = L.Teams.Values().Find(x => t.Note.EndsWith($"{x.City} {x.Name}", StringComparison.Ordinal));
                    if (from != null && Human(from.Id)) Tell(from.Id, "offseason", $"{Name(t.PlayerId)} was claimed off waivers by {City(t.TeamId)}.", "/waivers");
                }
                if (t.Note.Contains("(cleared waivers)") && Human(t.TeamId)) Tell(t.TeamId, "offseason", $"{Name(t.PlayerId)} cleared waivers and reports to the farm team.", $"/player/{t.PlayerId}");
                if (t.Type == "waivers") wire.Add(t);
            }
            // (One line for the wire however many are on it: cut-down day puts dozens there.)
            foreach (var x in L.Teams.Values().Where(x => Human(x.Id)))
            {
                var others = wire.Where(t => t.TeamId != x.Id).ToList();
                if (others.Count == 1) Tell(x.Id, "offseason", $"{others[0].Note} by {City(others[0].TeamId)}. Claims close when the next day is played.", "/waivers");
                else if (others.Count > 1)
                {
                    var names = string.Join(", ", others.Take(3).Select(t => Name(t.PlayerId)));
                    Tell(x.Id, "offseason", $"{others.Count} players were placed on waivers ({names}{(others.Count > 3 ? $" and {others.Count - 3} more" : "")}). Claims close when the next day is played.", "/waivers");
                }
            }
            // AI teams calling, last so that they're on top of the list: offers off the table, then new ones.
            foreach (var id in _openOffers)
            {
                var t = L.Trades?.Find(x => x.Id == id);
                if (t == null || t.Status != "withdrawn" && t.Status != "invalid") continue;
                team.Add(About(t, $"{City(t.FromTeam)}'s trade offer is off the table ({Assets(t.Give)} for {Assets(t.Get)}). {(t.Status == "invalid" ? "It can no longer be made." : t.Note ?? "")}".Trim()));
            }
            foreach (var t in (L.Trades ?? new List<TradeProposal>()).Skip(_trades).Where(IsOpenOffer).ToList())
            {
                var left = AiOffers.DaysLeft(L, t);
                team.Add(About(t, $"{City(t.FromTeam)} made you a trade offer: {Assets(t.Give)} for {Assets(t.Get)}.{(left is double d ? $" It stands for {(d == 1 ? "today only" : $"{Js.Text(d)} days")}." : "")}"));
            }
            return (team, all);
        }

        internal static Notice OnTheClock(DraftPick pick) =>
            new Notice { TeamId = pick.TeamId, Kind = "draft", Text = $"You're on the clock: round {Js.Text(pick.Round)}, pick #{Js.Text(pick.Overall)}.", Link = "/draft" };
    }
}
