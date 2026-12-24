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
    public sealed class MarketData
    {
        public RoomInfo Room = null!;
        public FreeAgentsPage? Market;
        public RestrictedPage? Restricted;
        public WaiversPage? Wire;
        public OwnDealsPage? Own;
    }

    /// <summary>Who can be signed and what it takes: the market, restricted free agents, waivers, and the player's own before they get there.</summary>
    public sealed class FreeAgentsScreen : ManPage<MarketData>
    {
        public static readonly string[] Views = { "Overview", "Ratings", "Size and traits", "Restricted", "Waivers", "Your own" };
        private const int Restricted = 3, Wire = 4, Own = 5;
        private static int _view;
        /// <summary>The stage of the summer it was last opened in: a new one opens on what it's about.</summary>
        private static string? _stage;
        private static readonly string[] Positions = { "All", "Forwards", "C", "Wing", "D", "G" };

        /// <summary>Who's shown: the market, or those who have signed.</summary>
        private static int _show, _pos;
        private static double _overall, _oldest = 99, _asks = 1e9;
        private static int _grade, _years, _only;

        private readonly OfferForm _offer = new OfferForm();

        public FreeAgentsScreen(string? stage = "")
        {
            if (stage == "" || stage == _stage) return;
            _stage = stage;
            _view = stage is "draft" or "re-sign" ? Own : 0;
        }

        public override string Title => "Free agents";
        public override string Tab => "Free agents";
        public override bool Turns => true;
        public override void Turn(int by) => Show(Mathf.Clamp(_view + by, 0, Views.Length - 1));
        public override string Press => Aside ? "Select" : _view switch
        {
            Wire => "Claim him", < Restricted when _show == 1 || Data?.Market is { Bidding: false, Signing: false } => "His page", Own when Data?.Own is { Deciding: false } => "Make an offer", Own => "Decide", _ => "Make an offer",
        };
        public override string? Option => _view switch { < Restricted => "Filter", Own when Data?.Own is { Deciding: true } o && o.Players.Any(Undone) => "Qualify them all", _ => null };

        private static bool Undone(OwnDealRow r) => r is { Status: "RFA", Qualified: false, LettingGo: false, Agreed: null };

        protected override async Task<MarketData> Read(ILeague league)
        {
            var d = new MarketData();
            switch (_view)
            {
                case Restricted: d.Room = (d.Restricted = await league.Restricted().ConfigureAwait(false)).Room; break;
                case Wire: d.Room = (d.Wire = await league.WaiverWire().ConfigureAwait(false)).Room; break;
                case Own: d.Room = (d.Own = await league.OwnDeals().ConfigureAwait(false)).Room; break;
                default: d.Room = (d.Market = await league.FreeAgents().ConfigureAwait(false)).Room; break;
            }
            return d;
        }

        public void Show(int view)
        {
            if (view == _view) return;
            var asked = Asked(view);
            (_view, At, Scroll) = (view, null, Vector2.zero);
            _offer.Forget();
            if (asked) Frame.Reframe();
            else Frame.Again();
        }

        private bool Asked(int view) => Data != null && view switch { Restricted => Data.Restricted != null, Wire => Data.Wire != null, Own => Data.Own != null, _ => Data.Market != null };

        protected override void Chosen() => _offer.Forget();

        public override IEnumerable<(string Strong, string Soft, bool Warn)> Facts
        {
            get
            {
                var r = Data.Room;
                if (r.Days > 0) yield return ($"Day {Words.N(r.Day)}", $"of {Words.N(r.Days)}", false);
                yield return (Words.Money(r.Room), "cap room", r.Room < 0);
                if (r.Offers > 0) yield return (Words.Money(r.Offered), "in offers out", r.Offered > r.Room);
                if (_view == Wire && Data.Wire != null) yield return (Words.Place(Data.Wire.Place), "in line to claim", false);
                yield return ($"{r.Healthy} of {r.HealthyMost}", "healthy", r.Healthy > r.HealthyMost);
                yield return ($"{r.Contracts} of {r.ContractsMost}", "contracts", r.Contracts >= r.ContractsMost);
            }
        }

        internal override void Draw(VisualElement into)
        {
            var (sheet, _) = Sheets(into);
            var bar = sheet.Views(Views, _view, Show);
            if (!Asked(_view)) return; // (still being asked for)
            if (_view < Restricted) bar.Text(Counted(), "bar-words soft");
            if (Option != null) bar.Option(Option, Opt);
            var list = Listing(sheet);
            if (_view == Restricted) RestrictedMen(list);
            else if (_view == Wire) OnWaivers(list);
            else if (_view == Own) Ours(list);
            else if (_show == 1) Signed(list);
            else Market(list);
            Keep();
        }

        public override void Opt()
        {
            if (_view < Restricted) Filter();
            else if (Option != null)
            {
                var n = Data.Own!.Players.Count(Undone);
                Frame.Sure($"Qualify {(n == 1 ? "him" : $"all {n}")}?", "A qualifying offer is for one year. It keeps your right to match whatever another team offers him. If you make none, he's free to sign anywhere.", "Qualify", () => Frame.Do(Frame.League.QualifyEveryone(true)));
            }
        }

        // ------------------------------------------------------------------ the market

        /// <summary>Before it opens, those on their way are in it too.</summary>
        private List<FreeAgentRow> All => Data.Market!.Coming.Concat(Data.Market.Players).ToList();

        private bool Fits(FreeAgentRow r)
        {
            var p = r.Player;
            return (_pos switch { 0 => true, 1 => p.Pos is not ("D" or "G"), 2 => p.Pos == "C", 3 => p.Pos is "LW" or "RW", 4 => p.Pos == "D", _ => p.Pos == "G" })
                && p.Overall >= _overall && p.Age <= _oldest && r.Terms.AskSalary <= _asks && (_grade == 0 || Grades.IndexOf(p.Grade) <= _grade) && (_years == 0 || r.Terms.AskYears <= _years)
                && _only switch { 1 => r.Mine != null, 2 => r.Terms.InterestScore >= 50, 3 => p.Injury == null, _ => true };
        }

        private static readonly List<string> Grades = new List<string> { "A+", "A", "A-", "B+", "B", "B-", "C+", "C", "C-", "D", "F" };

        private string Counted()
        {
            var (all, fit) = (All.Count, All.Count(Fits));
            return _show == 1 ? $"{Data.Market!.Signed.Count} have signed" : fit == all ? $"{all} players" : $"{fit} of {all} players";
        }

        private void Market(VisualElement list)
        {
            var m = Data.Market!;
            var open = m.Bidding || m.Signing;
            if (!open) list.Text(m.Coming.Count > 0 ? "Nobody can be signed yet. These are the men whose deals are up, and what their teams mean to do." : "Nobody can be signed just now.", "deal-asked");
            var rows = All.Where(Fits).ToList();
            var mine = rows.Where(r => r.Mine != null).ToList();
            // (Those with an offer of yours in are over the others.)
            if (mine.Count > 0) Men(list, "market", mine, r => r.Player, g => Columns(g, m), "OVR", "Your offers", marked: _ => true);
            Men(list, "market", rows.Where(r => r.Mine == null).ToList(), r => r.Player, g => Columns(g, m), "OVR", mine.Count > 0 ? "Everybody else" : null);
            if (rows.Count == 0) list.Text("Nobody like that.", "dim");
        }

        private List<Column<FreeAgentRow>> Columns(bool goalies, FreeAgentsPage m)
        {
            PlayerInfo Of(FreeAgentRow r) => r.Player;
            var c = ManSheet.Him<FreeAgentRow>(Of);
            if (_view == 0)
            {
                c.Add(ManSheet.Style<FreeAgentRow>(Of, 4));
                c.AddRange(ManSheet.Stats<FreeAgentRow>(Of, goalies).Take(m.Coming.Count > 0 ? 4 : 5));
            }
            else if (_view == 1) c.AddRange(ManSheet.Ratings<FreeAgentRow>(Of, goalies, 62));
            else
            {
                c.Add(Cells.Number<FreeAgentRow>("Height", "", r => r.Player.Height, r => Words.Height(r.Player.Height), 64));
                c.Add(Cells.Number<FreeAgentRow>("Weight", "In pounds", r => r.Player.Weight, width: 66));
                c.Add(Cells.Written<FreeAgentRow>("From", "", r => Words.Country(r.Player.Nationality), 120, 2));
                c.Add(ManSheet.Style<FreeAgentRow>(Of));
                c.Add(Cells.Traits<FreeAgentRow>(Of));
                c.Add(Cells.Written<FreeAgentRow>("Coaching", "How well he takes to being coached", r => r.Player.Coachability, 120));
                c.Add(Cells.Number<FreeAgentRow>("Career", "Games he has played in the league", r => r.CareerGames, width: 66));
            }
            c.Add(Cells.Number<FreeAgentRow>("Asks", "What he asks you for, a year", r => r.Terms.AskSalary, r => Words.Money(r.Terms.AskSalary), 80, style: "strong"));
            c.Add(Cells.Number<FreeAgentRow>("Yrs", "How many seasons he asks for", r => r.Terms.AskYears, width: 38));
            if (_view != 0) return c;
            c.Add(Interest<FreeAgentRow>(r => r.Terms));
            if (m.Bidding)
            {
                c.Add(Cells.Number<FreeAgentRow>("Offers", "Teams with an offer in", r => r.Offers, r => r.Offers == 0 ? "–" : Words.N(r.Offers), 54));
                c.Add(new Column<FreeAgentRow>
                {
                    Title = "Decides", Help = "He listens for a few days after his first offer", Width = 76, By = r => -(r.DecidesIn ?? 99), Text = r => r.DecidesIn is double d ? Due(d) : r.Holdouts > 0 ? "Said no" : "–",
                    Class = r => r.DecidesIn is <= 1 ? "hot-2" : "",
                });
            }
            else if (m.Coming.Count > 0)
            {
                c.Add(Cells.Team<FreeAgentRow>("With", r => r.Player.Team, 154, "Nobody"));
                c.Add(Cells.Written<FreeAgentRow>("Then", "What he is when his deal ends, and what his team means to do", After, 110));
            }
            return c;
        }

        private static string After(FreeAgentRow r) => r.Status == "" ? "Free now" : r.LettingGo ? "Being let go" : r.Qualified ? "Qualified" : r.Status == "RFA" ? "Restricted" : "Free to go";

        private static Column<T> Interest<T>(Func<T, DealTerms> of) => new Column<T>
        {
            Title = "In you", Help = "How much he'd like to play for you", Width = 88, Left = true, By = r => of(r).InterestScore, Text = r => ManSheet.Feeling(of(r).Interest), Class = r => ManSheet.OfInterest(of(r).InterestScore),
        };

        private static string Due(double d) => d <= 0 ? "Today" : d <= 1 ? "Tomorrow" : $"{Words.N(d)} days";

        private void Signed(VisualElement list)
        {
            var m = Data.Market!;
            if (m.Signed.Count == 0) list.Text(m.Bidding ? "Nobody yet. Men sign as they make up their minds." : "Nobody has signed this summer.", "dim");
            else
            {
                var table = new DataTable<(double Day, PlayerRef Player, TeamInfo Team, DealInfo Deal, double Bidders)>("signed", new List<Column<(double Day, PlayerRef Player, TeamInfo Team, DealInfo Deal, double Bidders)>>
                {
                    new Column<(double Day, PlayerRef Player, TeamInfo Team, DealInfo Deal, double Bidders)> { Title = "Name", Width = 230, Left = true, ByName = r => r.Player.LastName, Text = r => r.Player.Name, Class = _ => "strong" },
                    Cells.Written<(double Day, PlayerRef Player, TeamInfo Team, DealInfo Deal, double Bidders)>("Pos", "", r => r.Player.Pos, 60),
                    Cells.Team<(double Day, PlayerRef Player, TeamInfo Team, DealInfo Deal, double Bidders)>("Signed with", r => r.Team, 220),
                    Cells.Number<(double Day, PlayerRef Player, TeamInfo Team, DealInfo Deal, double Bidders)>("Salary", "Salary a year", r => r.Deal.Salary, r => Words.Money(r.Deal.Salary), 100, style: "strong"),
                    Cells.Number<(double Day, PlayerRef Player, TeamInfo Team, DealInfo Deal, double Bidders)>("Years", "", r => r.Deal.Years, width: 70),
                    Cells.Number<(double Day, PlayerRef Player, TeamInfo Team, DealInfo Deal, double Bidders)>("Offers", "Teams that had an offer in", r => r.Bidders, width: 80),
                    Cells.Number<(double Day, PlayerRef Player, TeamInfo Team, DealInfo Deal, double Bidders)>("Day", "The day of free agency he signed", r => r.Day, width: 70),
                }, m.Signed, r => r.Player.Id, (r, _) => Frame.OpenPlayer(r.Player.Id, m.Signed.Select(x => x.Player.Id).ToList()), marked: r => r.Team.Id == Frame.Overview?.MyTeam?.Id);
                table.Lead();
                list.Add(table);
            }
            if (m.Refused.Count == 0) return;
            list.Text("Turned down every offer", "side-title in spaced");
            foreach (var r in m.Refused)
                list.Box("in").Said(r.Player.Name, $"Day {Words.N(r.Day)}, {Words.Some(r.Bidders, "offer")}{(r.Mine ? ", one of them yours" : "")}{(r.Since ? ". He has signed since" : "")}");
        }

        private void Filter()
        {
            var panel = Frame.OpenAsk("Who to show");
            void Pick<TV>(string label, (string Words, TV To)[] options, TV now, Action<TV> set) => panel.Pick(label, options.Select(o => o.Words).ToArray(), Math.Max(0, Array.FindIndex(options, o => Equals(o.To, now))), i =>
            {
                set(options[i].To);
                (At, Scroll) = (null, Vector2.zero);
                Frame.Reframe();
            });
            panel.AddToClassList("wide");
            Pick("Show", new[] { ("Who can be had", 0), ("Who has signed", 1) }, _show, v => _show = v);
            Pick("Position", Positions.Select((p, i) => (p, i)).ToArray(), _pos, v => _pos = v);
            Pick("Overall", new[] { ("Any", 0d), ("65 up", 65d), ("70 up", 70d), ("75 up", 75d), ("80 up", 80d) }, _overall, v => _overall = v);
            Pick("Potential", new[] { ("Any", 0), ("A- or better", 2), ("B- or better", 5), ("C- or better", 8) }, _grade, v => _grade = v);
            Pick("Age", new[] { ("Any", 99d), ("24 or less", 24d), ("28 or less", 28d), ("32 or less", 32d) }, _oldest, v => _oldest = v);
            Pick("Asks", new[] { ("Any", 1e9), ("$1M or less", 1e6), ("$3M or less", 3e6), ("$6M or less", 6e6) }, _asks, v => _asks = v);
            Pick("Years", new[] { ("Any", 0), ("1", 1), ("Up to 2", 2), ("Up to 4", 4) }, _years, v => _years = v);
            Pick("Only", new[] { ("Everybody", 0), ("Your offers", 1), ("Who'd like it here", 2), ("Healthy", 3) }, _only, v => _only = v);
            var foot = panel.Box("ask-foot");
            foot.Press("Everybody", () =>
            {
                (_show, _pos, _overall, _oldest, _asks, _grade, _years, _only, At) = (0, 0, 0, 99, 1e9, 0, 0, 0, null);
                Frame.Shut();
                Frame.Reframe();
            }, "solid");
            foot.Press("Done", () => Frame.Shut(), "solid first");
            Frame.LandOn("");
        }

        // ------------------------------------------------------------------ restricted

        private void RestrictedMen(VisualElement list)
        {
            var r = Data.Restricted!;
            if (!r.Known)
            {
                list.Text("A restricted free agent's team can match what anybody offers him, if it has made him a qualifying offer. They're known when free agency opens. Until then, your own are under Your own.", "dim wrap");
                Costs(list);
                return;
            }
            List<Column<RestrictedRow>> C(bool goalies, bool ours)
            {
                PlayerInfo Of(RestrictedRow x) => x.Player;
                var c = ManSheet.Him<RestrictedRow>(Of);
                if (!ours) c.Add(Cells.Team<RestrictedRow>("Team", x => x.Team, 154));
                c.AddRange(ManSheet.Stats<RestrictedRow>(Of, goalies).Take(4));
                c.Add(Cells.Salary<RestrictedRow>(Of, 3));
                c.Add(Cells.Number<RestrictedRow>("Qualified", "His qualifying offer, for a year", x => x.Qualified, x => Words.Money(x.Qualified), 80));
                c.Add(Cells.Number<RestrictedRow>("Asks", "What he asks you for, a year", x => x.Terms?.AskSalary ?? 0, x => x.Terms == null ? "–" : Words.Money(x.Terms.AskSalary), 80, style: "strong"));
                c.Add(Cells.Number<RestrictedRow>("Yrs", "How many seasons he asks for", x => x.Terms?.AskYears ?? 0, x => x.Terms == null ? "–" : Words.N(x.Terms.AskYears), 38));
                c.Add(Cells.Written<RestrictedRow>("Where it stands", "", x => Stands(x, ours), 152));
                return c;
            }
            if (r.Ours.Count > 0) Men(list, "restricted ours", r.Ours, x => x.Player, g => C(g, true), "OVR", "Your own");
            else list.Text("None of yours are restricted free agents.", "dim");
            if (r.Others.Count > 0) Men(list, "restricted", r.Others, x => x.Player, g => C(g, false), "OVR", "Other teams'", marked: x => x.Mine != null);
            else list.Text("No other team has one who isn't signed.", "dim");
            Costs(list);
        }

        private void Costs(VisualElement list)
        {
            var box = list.Box("next-cap");
            box.Text("What an offer sheet costs", "section");
            foreach (var (from, to, picks, have) in Data.Restricted!.Costs)
                box.Said(to == null ? $"{Words.Money(from)} up" : from == 0 ? $"Under {Words.Money(to.Value)}" : $"{Words.Money(from)} to {Words.Money(to.Value)}", have ? picks : picks + " (not all yours)", have ? "" : "warn");
            box.Text("You pay with your own picks. If his team matches, you pay nothing and he stays.", "who-text soft spaced");
        }

        private string Stands(RestrictedRow r, bool ours)
        {
            if (r.Mine != null) return "Your sheet is with him";
            if (r.SignedSheet) return !ours ? "Has signed a sheet" : r.Decision == "match" ? "You're matching" : r.Decision == "decline" ? "You're letting him go" : "Signed a sheet: decide";
            return r.Status switch
            {
                "signed" => "Signed", "awarded" => $"Awarded {Words.Money(r.Award?.Salary ?? 0)}", "departed" => "Gone to another team", "walked" => "You walked away",
                _ => r.Arbitration ? "Arbitration" : Data.Restricted!.Open ? "Open to a sheet" : "Holding out",
            };
        }

        private void RestrictedSheet(VisualElement side)
        {
            var page = Data.Restricted!;
            var r = page.Ours.Concat(page.Others).FirstOrDefault(x => x.Player.Id == Him);
            if (r != null)
            {
                var ours = page.Ours.Contains(r);
                side.Who(r.Player, $"Qualified at {Words.Money(r.Qualified)} for a year. {(r.Arbitration ? "He has asked for arbitration, which settles it when training camp opens." : r.Status == "unsigned" ? "He's holding out for more." : "")}");
                if (ours && r.Sheet != null)
                {
                    side.Text($"An offer sheet from {r.SheetFrom!.City}", "section spaced");
                    side.Said("For", ManSheet.Terms(r.Sheet));
                    side.Said("If you let him go, you get", r.Owed.Count == 0 ? "Nothing" : string.Join(", ", r.Owed));
                    side.Text(r.Decision == "match" ? "You're matching it. It's done tomorrow." : r.Decision == "decline" ? "You're letting him go. It's done tomorrow." : "Decide before tomorrow, or your assistant does.", "who-text spaced");
                    var foot = side.Box("side-foot");
                    foot.Press("Match it", () => Frame.Do(Frame.League.DecideSheet(Him, true)), "solid first");
                    foot.Press("Let him go", () => Frame.Do(Frame.League.DecideSheet(Him, false)), "solid");
                }
                else if (r.CanWalkAway)
                {
                    side.Text($"He was awarded {ManSheet.Terms(r.Award!)}. From {Words.Money(page.WalkAway)} a year up, you can walk away, and he's free to sign with anybody.", "who-text spaced");
                    side.Press("Walk away from it", () => Frame.Sure($"Walk away from {r.Player.Name}?", "He's an unrestricted free agent from now on, and you get nothing for him.", "Walk away", () => Frame.Do(Frame.League.DeclineAward(Him))), "solid first offer-make");
                }
                else if (r.Terms is { } t)
                {
                    side.Wants(t, ours ? 8 : RestrictedFreeAgents.MaxSheetYears);
                    if (ours)
                    {
                        _offer.For(Him, t, null);
                        _offer.Draw(side, "Your offer", t, 8, true, f => $"{f.Against(t)}He'll hear you out {Words.Some(t.AttemptsLeft, "more time")}.", "Make the offer", f => Extend(f));
                    }
                    else
                    {
                        _offer.For(Him, t, r.Mine);
                        if (r.Mine == null && _offer.Salary <= r.Qualified) _offer.Salary = r.Qualified + 100_000;
                        _offer.Draw(side, r.Mine == null ? "An offer sheet" : $"Your sheet: {ManSheet.Terms(r.Mine)}", t, RestrictedFreeAgents.MaxSheetYears, false, f =>
                        {
                            var cost = page.CostOf(f.Salary);
                            return $"{f.Against(t)}If {r.Team.City} don't match, you owe them {char.ToLowerInvariant(cost.Picks[0]) + cost.Picks.Substring(1)}{(cost.Have ? "" : ", which you no longer have")}. Cap room after: {Words.Money(Data.Room.Room - f.Salary)}.";
                        }, r.Mine == null ? "Send the sheet" : "Change the sheet", f => Frame.Do(Frame.League.OfferSheet(Him, f.Salary, f.Years), () =>
                        {
                            _offer.Forget();
                            Frame.Say($"The sheet is with {r.Player.Name}. If he signs it, {r.Team.City} have a day to match.");
                        }));
                        if (r.Mine != null) side.Press("Take it back", () => Frame.Do(Frame.League.WithdrawSheet(Him), _offer.Forget), "solid offer-make");
                    }
                }
                HisPage(side);
            }
        }

        // ------------------------------------------------------------------ waivers

        private void OnWaivers(VisualElement list)
        {
            var w = Data.Wire!;
            PlayerInfo Of(WaiverRow r) => r.Player;
            if (!w.Open) list.Text("Waivers run from training camp to the end of the regular season.", "dim");
            else if (w.Players.Count == 0) list.Text("Nobody is on waivers today.", "dim");
            else
                Men(list, "waivers", w.Players, Of, g =>
                {
                    var c = ManSheet.Him<WaiverRow>(Of);
                    c.Add(Cells.Team<WaiverRow>("From", r => r.From, 150));
                    c.AddRange(ManSheet.Stats<WaiverRow>(Of, g, 2));
                    c.Add(Cells.Salary<WaiverRow>(Of));
                    c.Add(Cells.Years<WaiverRow>(Of));
                    c.Add(Cells.Written<WaiverRow>("Kind", "", r => Words.Deal(r.Player), 100));
                    c.Add(Cells.Written<WaiverRow>("Put there", "", r => Words.Since(Frame.Overview!, r.Season, r.Day), 90, 1));
                    c.Add(Cells.Written<WaiverRow>("", "", r => r.Ours ? "Yours" : r.Claimed ? "Claimed" : "", 80, style: "hot-3"));
                    return c;
                }, "OVR", "On waivers today", marked: r => r.Claimed);
            list.Text("Lately", "side-title in spaced");
            if (w.Lately.Count == 0) list.Text("Nobody has been on waivers this season.", "dim");
            else
            {
                var lately = new DataTable<(double Season, double Day, TeamInfo Team, string PlayerId, string Text)>("lately", new List<Column<(double Season, double Day, TeamInfo Team, string PlayerId, string Text)>>
                {
                    new Column<(double Season, double Day, TeamInfo Team, string PlayerId, string Text)> { Title = "When", Width = 80, Left = true, Text = t => Words.Since(Frame.Overview!, t.Season, t.Day) },
                    new Column<(double Season, double Day, TeamInfo Team, string PlayerId, string Text)> { Title = "Team", Width = 160, Left = true, Draw = (cell, t) => { cell.Logo(t.Team, "crest-row"); cell.Text(t.Team.City, "cell-plain"); } },
                    new Column<(double Season, double Day, TeamInfo Team, string PlayerId, string Text)> { Title = "What", Width = 560, Left = true, Text = t => t.Text, Class = _ => "strong" },
                }, w.Lately, t => "lately " + t.PlayerId, (t, _) => Frame.OpenPlayer(t.PlayerId));
                if (w.Players.Count == 0) lately.Lead();
                list.Add(lately);
            }
        }

        private void WaiverSheet(VisualElement side)
        {
            var w = Data.Wire!;
            if (w.Players.Find(r => r.Player.Id == Him) is { } r)
            {
                side.Who(r.Player, $"{Words.Money(r.Player.Salary ?? 0)} a year for {Words.Some(r.Player.YearsLeft, "season")}, {Words.Deal(r.Player).ToLowerInvariant()}.");
                var why = r.Ours ? "You put him there. If nobody claims him by tomorrow, he goes down." : !r.FitsContracts ? $"You have {w.Room.ContractsMost} contracts, which is as many as there may be." : !r.FitsCap ? "His salary doesn't fit under your cap." : null;
                side.Text(why ?? $"He's yours tomorrow if no team before you in line claims him. You'd have {r.Healthy} healthy men of {w.Room.HealthyMost}{(r.Healthy > w.Room.HealthyMost ? ", so somebody would have to go down" : "")}.", "who-text spaced" + (why != null && !r.Ours ? " warn" : ""));
                if (!r.Ours && (why == null || r.Claimed)) side.Press(r.Claimed ? "Take the claim back" : "Claim him", () => Frame.Do(Frame.League.ClaimWaiver(Him, !r.Claimed)), "solid first offer-make").name = "claim";
                HisPage(side);
            }
            side.Text("Who's first in line", "side-title spaced");
            foreach (var (t, i) in w.Order.Select((t, i) => (t, i)))
            {
                var row = side.Said($"{i + 1}  {t.Team.City}", $"{Words.Record(t)}  ·  {Words.N(t.Pts)} pts");
                if (i + 1 == w.Place) row.AddToClassList("ours");
            }
            if (w.Free.Count == 0) return;
            side.Text("Yours who can go down without it", "section spaced");
            foreach (var (p, why) in w.Free) side.Said(p.Name, Words.First(why));
        }

        // ------------------------------------------------------------------ your own

        private void Ours(VisualElement list)
        {
            var o = Data.Own!;
            PlayerInfo Of(OwnDealRow r) => r.Player;
            if (o.Players.Count == 0) list.Text(o.Room.Stage == "season" ? "Nobody of yours is in the last year of his deal." : "None of your deals are up.", "dim");
            Men(list, "own", o.Players, Of, g =>
            {
                var c = ManSheet.Him<OwnDealRow>(Of);
                c.Add(ManSheet.Style<OwnDealRow>(Of, 5));
                c.AddRange(ManSheet.Stats<OwnDealRow>(Of, g).Take(4));
                c.Add(new Column<OwnDealRow> { Title = "Then", Help = "What he is if nothing is done: an unrestricted or a restricted free agent", Width = 48, Left = true, ByName = r => r.Status, Text = r => r.Status });
                c.Add(Cells.Number<OwnDealRow>("Had", "What he makes now", r => r.Player.Salary ?? 0, r => Words.Money(r.Player.Salary ?? 0), 72, 3));
                c.Add(Cells.Number<OwnDealRow>("Asks", "What he asks you for, a year", r => r.Terms.AskSalary, r => Words.Money(r.Terms.AskSalary), 74, style: "strong"));
                c.Add(Cells.Number<OwnDealRow>("Yrs", "How many seasons he asks for", r => r.Terms.AskYears, width: 38));
                c.Add(Cells.Number<OwnDealRow>("Must offer", "The qualifying offer that keeps your right to match", r => r.MustOffer ?? 0, r => r.MustOffer is double m ? Words.Money(m) : "–", 80));
                c.Add(Interest<OwnDealRow>(r => r.Terms));
                c.Add(new Column<OwnDealRow> { Title = "You", Width = 116, Left = true, ByName = Doing, Text = Doing, Class = r => Doing(r) switch { "Undecided" => "soft", "Letting go" => "hot-1", "He came back" => "hot-3", _ => "up" } });
                return c;
            }, "OVR", o.Room.Stage == "season" ? "Last year of his deal" : null);
            var next = list.Box("next-cap");
            next.Text("Next season's cap", "section");
            next.Said("Signed for already", Words.Money(o.Committed));
            next.Said("With new deals and qualifying offers", Words.Money(o.WithKept));
            next.Said("Left under the cap", Words.Money(o.Room.Cap - o.WithKept), o.Room.Cap < o.WithKept ? "warn" : "up");
        }

        private static string Doing(OwnDealRow r) => r.Agreed != null ? $"Signed, {Words.Money(r.Agreed.Salary)}" : r.Pending != null ? "Offer made" : r.LettingGo ? "Letting go" : r.Answer == "counter" ? "He came back" : r.Qualified ? "Qualified" : "Undecided";

        private void OwnSheet(VisualElement side)
        {
            var o = Data.Own!;
            if (o.Players.Find(x => x.Player.Id == Him) is not { } r) return;
            var p = r.Player;
            side.Who(p, $"{Words.Money(p.Salary ?? 0)} now. Then he's {(r.Status == "RFA" ? "a restricted" : "an unrestricted")} free agent.");
            if (r.Agreed != null)
            {
                side.Text($"He has agreed to {ManSheet.Terms(r.Agreed)}.", "ask-answer");
                HisPage(side);
                return;
            }
            side.Wants(r.Terms);
            if (r.MustOffer is double must)
            {
                side.Text($"Qualify him, for {Words.Money(must)} a year, and he'd {(r.WouldAnswer switch { "accept" => "take it", "arbitration" => $"go to arbitration, which would give him about {Words.Money(r.Award ?? must)}", _ => "hold out for more" })}.", "who-text spaced");
            }
            if (r.Said != "" && r.Pending == null) side.Text(r.Said, "ask-answer said-back");
            if (r.Pending != null)
            {
                side.Text($"He's thinking about {ManSheet.Terms(r.Pending)}. You'll hear tomorrow.", "ask-answer said-back");
                side.Press("Take the offer back", () => Frame.Do(Frame.League.WithdrawExtension(Him)), "solid first offer-make");
            }
            else if (r.CanOffer && !r.LettingGo)
            {
                if (r.Counter != null) side.Press($"Take his {ManSheet.Terms(r.Counter)}", () => Frame.Do(Frame.League.AcceptCounter(Him), () => Frame.Say($"{p.Name} stays.")), "solid offer-make").name = "accept counter";
                _offer.For(Him, r.Terms, r.Counter);
                _offer.Draw(side, "Your offer", r.Terms, 8, true, f => $"{f.Against(r.Terms)}{(o.NextDay ? "He answers tomorrow. " : "")}He'll hear you out {Words.Some(r.Terms.AttemptsLeft, "more time")}.", "Make the offer", Extend);
            }
            var foot = side.Box("side-foot");
            if (o.Deciding)
            {
                if (r.Status == "RFA" && !r.LettingGo) foot.Press(r.Qualified ? "Don't qualify him" : "Qualify him", () => Frame.Do(Frame.League.Qualify(Him, !r.Qualified)), "solid").name = "qualify";
                foot.Press(r.LettingGo ? "Keep talking" : "Let him go", () => Frame.Do(Frame.League.LetGo(Him, !r.LettingGo)), "solid").name = "let go";
            }
            HisPage(side, foot);
        }

        private void Extend(OfferForm f)
        {
            var asked = Frame.League.OfferExtension(Him, f.Salary, f.Years, f.TwoWay);
            Frame.Do(asked, () => f.Answered(Frame, asked.Result));
        }

        // ------------------------------------------------------------------ beside it

        protected override void Pressed(string id)
        {
            var closed = _view < Restricted && Data.Market is { Bidding: false, Signing: false };
            if (closed && (Device.Pad || id == Him)) Frame.OpenPlayer(id, Everybody);
            else base.Pressed(id);
        }

        protected override void Sheet(VisualElement side)
        {
            if (_view == Restricted) RestrictedSheet(side);
            else if (_view == Wire) WaiverSheet(side);
            else if (_view == Own) OwnSheet(side);
            else MarketSheet(side);
        }

        private void HisPage(VisualElement side, VisualElement? foot = null)
        {
            var id = Him;
            (foot ?? side.Box("side-foot")).Press("His page", () => Frame.OpenPlayer(id, Everybody), "solid").name = "his page";
        }

        private void MarketSheet(VisualElement side)
        {
            var m = Data.Market!;
            if (All.Find(x => x.Player.Id == Him) is not { } r || _show == 1)
            {
                side.Text(_show == 1 ? "Signed so far" : "Free agents", "side-title");
                side.Text("During free agency, offers are sealed. A man listens for a few days after his first one, then takes the one he likes best, or none. What's left can be signed on the spot from training camp on.", "who-text");
                return;
            }
            var t = r.Terms;
            side.Who(r.Player, r.Ours ? "He's yours until free agency opens." : null);
            side.Wants(t);
            if (m.Bidding || m.Signing)
            {
                _offer.For(Him, t, r.Mine);
                var others = r.Offers - (r.Mine != null ? 1 : 0);
                _offer.Draw(side, r.Mine == null ? "Your offer" : $"Your offer: {ManSheet.Terms(r.Mine)}", t, 8, true, f =>
                {
                    var after = $"Cap room after: {Words.Money(Data.Room.Room - f.Salary)}.";
                    if (!m.Bidding) return $"{f.Against(t)}He'll hear you out {Words.Some(t.AttemptsLeft, "more time")}. {after}";
                    var rivals = others == 0 ? "Nobody else has made him an offer. " : $"{Words.Some(others, "other team is", "other teams are")} in on him. ";
                    var due = r.DecidesIn is double d ? $"He decides {(d <= 0 ? "today" : d <= 1 ? "tomorrow" : $"in {Words.N(d)} days")}. " : r.Holdouts > 0 ? "He turned down everybody before. " : "He'll listen for a few days. ";
                    return f.Against(t) + rivals + due + after;
                }, r.Mine == null ? "Make the offer" : "Change the offer", f =>
                {
                    var asked = Frame.League.OfferFreeAgent(Him, f.Salary, f.Years, f.TwoWay);
                    Frame.Do(asked, () => f.Answered(Frame, asked.Result));
                });
                if (r.Mine != null) side.Press("Take it back", () => Frame.Do(Frame.League.WithdrawBid(Him), _offer.Forget), "solid offer-make");
            }
            HisPage(side);
        }
    }
}
