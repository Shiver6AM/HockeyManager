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
    public sealed class MarketData
    {
        public RoomInfo Room = null!;
        public FreeAgentsPage? Market;
        public RestrictedPage? Restricted;
        public WaiversPage? Wire;
        public OwnDealsPage? Own;
    }

    /// <summary>
    /// Who can be signed and what it takes: the market, restricted free agents, waivers, and the player's own before they get there. The website's
    /// free agents, waiver wire and re-signing pages, each a table as wide as the page with what can be done in the row.
    /// </summary>
    public sealed class FreeAgentsScreen : MovesPage<MarketData>
    {
        public static readonly string[] Views = { "Overview", "Ratings", "Size and traits", "Signed", "Restricted", "Waivers", "Your own" };
        private const int Done = 3, Restricted = 4, Wire = 5, Own = 6;
        private static int _view;
        /// <summary>The stage of the summer it was last opened in: a new one opens on what it's about.</summary>
        private static string? _stage;

        // Who's shown. Before free agency opens, that's first of all those on their way to it.
        private static bool _unsigned, _leaving, _oursToo, _keen;
        private static string _pos = "", _type = "", _health = "";
        private static Span _age = new Span(), _overall = new Span(), _grade = new Span(), _years = new Span(), _asks = new Span(), _points = new Span(), _games = new Span();

        /// <param name="own">Come to by the rail's Re-sign, which is there in the week for it. Free agents is then about everybody else's.</param>
        public FreeAgentsScreen(string? stage = "", bool own = false)
        {
            if (own) _view = Own;
            else if (stage == "re-sign" && _view == Own) _view = 0;
            if (stage == "" || stage == _stage) return;
            _stage = stage;
            if (!own) _view = stage == "draft" ? Own : 0;
        }

        /// <summary>One of its views, for something that's about it. The stage is the summer's, so that it isn't opened on what that is about.</summary>
        internal static FreeAgentsScreen On(string? stage, bool waivers)
        {
            (_stage, _view) = (stage, waivers ? Wire : Own);
            return new FreeAgentsScreen();
        }

        public override string Title => Tab;
        public override string Tab => _view == Own && Frame.On(LeagueView.ReSign) ? LeagueView.ReSign : "Free agents";
        public override bool Turns => true;
        public override void Turn(int by) => Show(Mathf.Clamp(_view + by, 0, Views.Length - 1));
        public override string Press => "His page";
        public override string? Option => _view == Own && Undone.Count > 0 ? "Qualify them all" : null;

        /// <summary>Restricted, and nothing settled about them.</summary>
        private List<OwnDealRow> Undone => Data?.Own is { Deciding: true } o ? o.Players.Where(r => r is { Status: "RFA", Qualified: false, LettingGo: false, Agreed: null }).ToList() : new List<OwnDealRow>();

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
            (_view, At, Scroll, Open) = (view, null, Vector2.zero, "");
            Offer.Forget();
            if (asked) Frame.Reframe();
            else Frame.Again();
        }

        private bool Asked(int view) => Data != null && view switch { Restricted => Data.Restricted != null, Wire => Data.Wire != null, Own => Data.Own != null, _ => Data.Market != null };

        public override IEnumerable<(string Strong, string Soft, bool Warn)> Facts
        {
            get
            {
                var r = Data.Room;
                if (r.Days > 0) yield return ($"Day {Words.N(r.Day)}", $"of {Words.N(r.Days)}", false);
                foreach (var fact in CapWords.Facts(r.Cap, r.NextCap)) yield return fact;
                if (r.Offers > 0) yield return (Words.Money(r.Cap.RoomIfTaken), $"if your {(r.Offers == 1 ? "offer is" : $"{r.Offers} offers are")} taken", r.Cap.RoomIfTaken < 0);
                if (_view == Wire && Data.Wire != null) yield return (Words.Place(Data.Wire.Place), "in line to claim", false);
                yield return ($"{r.Healthy} of {r.HealthyMost}", "healthy", r.Healthy > r.HealthyMost);
                yield return ($"{r.Contracts} of {r.ContractsMost}", "contracts", r.Contracts >= r.ContractsMost);
            }
        }

        internal override void Draw(VisualElement into)
        {
            Fresh();
            var sheet = into.Box("two-sheets").Box("roster");
            var bar = sheet.Views(Views, _view, Show);
            if (!Asked(_view)) return; // (still being asked for)
            if (Option != null) bar.Option(Option, Opt);
            if (_view == Restricted) RestrictedMen(sheet);
            else if (_view == Wire) OnWaivers(sheet);
            else if (_view == Own) Ours(sheet);
            else if (_view == Done) Signed(sheet);
            else Market(sheet);
            Settle();
        }

        public override void Opt()
        {
            if (Option != null) Frame.Do(Frame.League.QualifyEveryone(true));
        }

        // ------------------------------------------------------------------ what the tables share

        private static Column<T> Interest<T>(Func<T, DealTerms?> of) => new Column<T>
        {
            Title = "In you", Help = "How much he'd like to play for you", Width = 106, Left = true, By = r => of(r)?.InterestScore ?? Cells.None,
            Draw = (cell, r) =>
            {
                if (of(r) is not { } t) return;
                cell.Add(new Label(ManSheet.Feeling(t.Interest)) { tooltip = string.Join("\n", t.Reasons.Select(x => $"{(x.Good ? "+" : "−")} {x.Why}")) }, "cell-text strong " + ManSheet.OfInterest(t.InterestScore));
            },
        };

        private static Column<T> Asks<T>(Func<T, DealTerms?> of) => Cells.Number<T>("Asks", "What he asks you for, a year", r => of(r)?.AskSalary ?? 0, r => of(r) is { } t ? Words.Money(t.AskSalary) : "–", 78, style: "strong");
        private static Column<T> Term<T>(Func<T, DealTerms?> of) => Cells.Number<T>("Yrs", "How many seasons he asks for", r => of(r)?.AskYears ?? 0, r => of(r) is { } t ? Words.N(t.AskYears) : "–", 38);

        private static string Short(DealInfo d) => $"{Words.Money(d.Salary)} × {Words.N(d.Years)}";

        private string? Full => Data.Room.Contracts >= Data.Room.ContractsMost ? $"You have {Data.Room.ContractsMost} contracts, which is as many as there may be. Release somebody first." : null;

        /// <summary>A new deal for one of the player's own: he answers at once, or in the summer tomorrow.</summary>
        private Task Extend(string id, OfferForm f)
        {
            var asked = Frame.League.OfferExtension(id, f.Salary, f.Years, f.TwoWay);
            Frame.Do(asked, () =>
            {
                if (f.Answered(Frame, asked.Result)) Open = "";
            });
            return asked;
        }

        // ------------------------------------------------------------------ the market

        /// <summary>Those on their way to the market, until it opens, or those on it.</summary>
        private bool Pending => Data.Market!.Coming.Count > 0 && !_unsigned;

        private bool Fits(FreeAgentRow r)
        {
            var p = r.Player;
            if (Pending && (_leaving && !r.LettingGo || !_oursToo && r.Ours)) return false;
            return FilterBar.At(_pos, p.Pos) && (_type == "" || p.Archetype == _type) && _age.Has(p.Age) && _overall.Has(p.Overall) && _grade.Has(TargetAsk.Grades.ToList().IndexOf(p.Grade))
                && _years.Has(r.Terms.AskYears) && _asks.Has(r.Terms.AskSalary) && _points.Has(p.Skater?.P ?? 0) && _games.Has(p.Skater?.Gp ?? p.GoalieStats?.Gp ?? 0)
                && (_health == "" || _health == "injured" == (p.Injury != null)) && (!_keen || r.Terms.InterestScore >= 50);
        }

        private void Filters(VisualElement list, List<FreeAgentRow> all)
        {
            var m = Data.Market!;
            var bar = new FilterBar(Frame, Filtered);
            bar.One("Position", FilterBar.Positions, _pos, v => _pos = v);
            bar.One("Type", new[] { ("All", "") }.Concat(all.Select(r => r.Player.Archetype).Distinct().OrderBy(x => x, StringComparer.Ordinal).Select(x => (x, x))).ToList(), _type, v => _type = v);
            bar.Range("Age", _age, 17, 45);
            bar.Range("Overall", _overall, 40, 95);
            bar.Range("Potential", _grade, 0, TargetAsk.Grades.Count - 1, 1, FilterBar.Grade);
            bar.One("Health", FilterBar.Healths, _health, v => _health = v);
            bar.Range("Years wanted", _years, 1, 8);
            bar.Range("Asks", _asks, 0, 16_000_000, 250_000, Words.Money);
            bar.Range("Points", _points, 0, 120);
            bar.Range("Games", _games, 0, 84);
            bar.Toggle("Interested in us", _keen, v => _keen = v);
            if (Pending)
            {
                bar.Toggle("Only those being let go", _leaving, v => _leaving = v);
                bar.Toggle("Include my own", _oursToo, v => _oursToo = v);
            }
            bar.Clear(() =>
            {
                (_pos, _type, _health, _keen, _leaving, _oursToo) = ("", "", "", false, false, false);
                (_age, _overall, _grade, _years, _asks, _points, _games) = (new Span(), new Span(), new Span(), new Span(), new Span(), new Span(), new Span());
            });
            list.Add(bar);
        }

        private void Market(VisualElement list)
        {
            var m = Data.Market!;
            var r = Data.Room;
            if (m.Coming.Count > 0)
            {
                // (Two lists of the website's, one above the other there: here one press goes from one to the other.)
                var which = list.Box("moves-which");
                void Which(string words, bool unsigned) => which.Press(words, () =>
                {
                    (_unsigned, Scroll) = (unsigned, Vector2.zero);
                    Frame.Reframe();
                }, "segment" + (_unsigned == unsigned ? " on" : ""));
                var away = m.Coming.Count(x => x.LettingGo && !x.Ours);
                Which($"Pending free agents ({m.Coming.Count(x => !x.Ours)})", false);
                Which($"Available ({m.Players.Count})", true);
                which.Text(Pending ? $"Not re-signed yet. Their teams have until free agency opens{(away > 0 ? $"; {away} are expected to hit the market" : "")}." : "Free agency opens after the re-signing week.", "moves-soft");
            }
            else
                list.Text(m.Bidding ? "Offers are sealed. He listens for a few days after his first one, then takes the best he has. You can change yours or take it back until then. If none is good enough he comes back a little cheaper."
                    : m.Signing ? "He answers at once, and signs on the spot if he says yes." : "Nobody can be signed just now.", "deal-asked");
            if (m.Bidding && r.Cap.RoomIfTaken < 0) list.Text("Your offers add up to more than your cap room. That's allowed, but once some are taken, those you can't afford any more are dropped.", "deal-asked warn");
            var all = Pending ? m.Coming : m.Players;
            Filters(list, all);
            var rows = all.Where(Fits).ToList();
            var mine = rows.Where(x => x.Mine != null).ToList();
            // (Those with an offer of yours in are over the others.)
            Action<FreeAgentRow, VisualElement>? form = m.Bidding || m.Signing ? Bid : null;
            if (mine.Count > 0) Men(list, "market", mine, x => x.Player, g => Columns(g, m, true), $"Your offers ({mine.Count})", marked: _ => true, below: form);
            var rest = rows.Where(x => x.Mine == null).ToList();
            Men(list, "market", rest, x => x.Player, g => Columns(g, m, mine.Count > 0), $"{(Pending ? "Pending" : "Available")} ({rows.Count}{(rows.Count == all.Count ? "" : $" of {all.Count}")})", below: form);
            if (rows.Count == 0) list.Text("Nobody like that.", "dim");
        }

        private List<Column<FreeAgentRow>> Columns(bool goalies, FreeAgentsPage m, bool offered)
        {
            PlayerInfo Of(FreeAgentRow r) => r.Player;
            var c = new List<Column<FreeAgentRow>> { Cells.Name<FreeAgentRow>(Of, 196) };
            if (_view == 0)
            {
                c.Add(Cells.Traits<FreeAgentRow>(Of));
                if (Pending) c.Add(Cells.Team<FreeAgentRow>("Team", r => r.Player.Team, 150, "Nobody"));
                if (m.Bidding)
                    c.Add(new Column<FreeAgentRow>
                    {
                        Title = "Offers", Help = "Teams with an offer in. He listens for a few days after the first, then decides", Width = 160, Left = true, By = r => -(r.DecidesIn ?? 99), Text = Standing,
                        Class = r => r.DecidesIn is <= 0 ? "hot-1" : r.DecidesIn is <= 1 ? "hot-2" : r.DecidesIn == null ? "soft" : "",
                    });
            }
            c.AddRange(new[] { Cells.Pos<FreeAgentRow>(Of), Cells.Age<FreeAgentRow>(Of) });
            c[^2].Width = 72;
            if (_view == 0 && !Pending)
            {
                c.Add(Cells.Number<FreeAgentRow>("Ht", "Height", r => r.Player.Height, r => Words.Height(r.Player.Height), 54, 5));
                c.Add(Cells.Number<FreeAgentRow>("Wt", "Weight, in pounds", r => r.Player.Weight, width: 48, spare: 5));
            }
            c.AddRange(new[] { Cells.Overall<FreeAgentRow>(Of), Cells.Potential<FreeAgentRow>(Of) });
            if (_view == 1) c.AddRange(ManSheet.Ratings<FreeAgentRow>(Of, goalies, 62));
            else if (_view == 2)
            {
                c.Add(Cells.Number<FreeAgentRow>("Height", "", r => r.Player.Height, r => Words.Height(r.Player.Height), 64));
                c.Add(Cells.Number<FreeAgentRow>("Weight", "In pounds", r => r.Player.Weight, width: 66));
                c.Add(Cells.Written<FreeAgentRow>("From", "", r => Words.Country(r.Player.Nationality), 120, 2));
                c.Add(ManSheet.Style<FreeAgentRow>(Of));
                c.Add(Cells.Traits<FreeAgentRow>(Of));
                c.Add(Cells.Written<FreeAgentRow>("Coaching", "How well he takes to being coached", r => r.Player.Coachability, 120));
                c.Add(Career());
            }
            else
            {
                c.Add(ManSheet.Style<FreeAgentRow>(Of, Pending ? 4 : 0));
                if (!Pending) c.Add(Cells.Written<FreeAgentRow>("Nat", "Where he's from", r => r.Player.Nationality, 50, 7));
            }
            if (_view == 0 && Pending) c.Add(Cells.Written<FreeAgentRow>("Status", "What he is when his deal ends", r => r.Status, 62));
            c.AddRange(new[] { Asks<FreeAgentRow>(r => r.Terms), Term<FreeAgentRow>(r => r.Terms) });
            if (_view == 0)
            {
                c.Add(Interest<FreeAgentRow>(r => r.Terms));
                c.AddRange(ManSheet.Stats<FreeAgentRow>(Of, goalies).Take(Pending ? 4 : 5));
                if (!Pending)
                {
                    c.Add(Career(6));
                    c.Add(Cells.Written<FreeAgentRow>("Wants", "How long he wants it to be", r => r.Terms.Term, 150, 9));
                }
                else c.Add(Cells.Written<FreeAgentRow>("Outlook", "What his team means to do", Outlook, 190));
            }
            if (offered) c.Add(Cells.Written<FreeAgentRow>("Yours", "Your offer, a year and for how long", r => r.Mine == null ? "" : Short(r.Mine), 104, style: "strong"));
            if (m.Bidding || m.Signing || Pending && _oursToo) c.Add(Rows.Acts<FreeAgentRow>(offered ? 164 : 82, r => Does(r, m)));
            return c;
        }

        private static Column<FreeAgentRow> Career(int spare = 0) => Cells.Number<FreeAgentRow>("Career", "Games he has played in the league", r => r.CareerGames, width: 62, spare: spare);

        private static string Standing(FreeAgentRow r) => r.DecidesIn is double d ? $"{Words.Some(r.Offers, "offer")}, {(d <= 0 ? "decides today" : $"decides in {Words.N(d)}d")}" : r.Holdouts > 0 ? "Back on the market" : "No offers yet";

        private static string Outlook(FreeAgentRow r) => r.Ours ? "Yours to decide" : r.LettingGo ? "Expected to be free" : r.Qualified ? "Qualified" : "Undecided";

        private IEnumerable<RowAct> Does(FreeAgentRow r, FreeAgentsPage m)
        {
            var id = r.Player.Id;
            if (Pending)
            {
                if (r.Ours) yield return Act("Decide", () => Show(Own), "He's one of yours: go to him under Your own");
            }
            else if (m.Signing) yield return Act("Offer", () => Under(id), "Offer him a deal: he answers at once", why: r.Terms.AttemptsLeft <= 0 ? "He isn't talking to you any more" : null);
            else if (r.Mine == null) yield return Act("Offer", () => Under(id), "Make him a sealed offer");
            else
            {
                yield return Act("Change", () => Under(id), "Change what you've offered him");
                yield return Act("Withdraw", () => Frame.Do(Frame.League.WithdrawBid(id), () =>
                {
                    if (Open == id) Open = "";
                    Offer.Forget();
                }), "Take your offer back", harsh: true);
            }
        }

        private void Bid(FreeAgentRow r, VisualElement into)
        {
            var (m, t, id) = (Data.Market!, r.Terms, r.Player.Id);
            Offer.For(id, t, r.Mine);
            Offer.Under(into, new OfferTo
            {
                Terms = t, Sealed = m.Bidding, Counts = !m.Bidding, Make = m.Bidding ? r.Mine == null ? "Make the offer" : "Change it to" : "Offer", Room = Data.Room.Room, Season = Data.Room.Cap.Season, Blocked = Full, Close = () => Under(id),
                Says = f =>
                {
                    var after = $"{Words.Season(Data.Room.Cap.Season)} cap room after: {Words.Money(Data.Room.Room - f.Salary)}.";
                    if (!m.Bidding) return after;
                    var others = r.Offers - (r.Mine != null ? 1 : 0);
                    return $"{(others == 0 ? "Nobody else has made him an offer." : $"{Words.Some(others, "other team is", "other teams are")} in on him.")} {(r.Holdouts > 0 && r.DecidesIn == null ? "He turned down everybody before. " : "")}{after}";
                },
                Act = f =>
                {
                    var asked = Frame.League.OfferFreeAgent(id, f.Salary, f.Years, f.TwoWay);
                    Frame.Do(asked, () =>
                    {
                        if (f.Answered(Frame, asked.Result)) Open = "";
                    });
                    return asked;
                },
            });
        }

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
                Listed(list, table, r => r.Player.Id);
            }
            if (m.Refused.Count == 0) return;
            list.Text("Turned down every offer", "side-title in spaced");
            Listed(list, new DataTable<(double Day, PlayerRef Player, int Bidders, bool Mine, bool Since)>("refused", new List<Column<(double Day, PlayerRef Player, int Bidders, bool Mine, bool Since)>>
            {
                new Column<(double Day, PlayerRef Player, int Bidders, bool Mine, bool Since)> { Title = "Name", Width = 230, Left = true, ByName = r => r.Player.LastName, Text = r => r.Player.Name, Class = _ => "strong" },
                Cells.Written<(double Day, PlayerRef Player, int Bidders, bool Mine, bool Since)>("Pos", "", r => r.Player.Pos, 60),
                Cells.Written<(double Day, PlayerRef Player, int Bidders, bool Mine, bool Since)>("", "", r => string.Join(", ", new[] { r.Mine ? "one was yours" : "", r.Since ? "has signed since" : "" }.Where(x => x != "")), 390),
                Cells.Number<(double Day, PlayerRef Player, int Bidders, bool Mine, bool Since)>("Offers", "Offers he turned down", r => r.Bidders, width: 80),
                Cells.Number<(double Day, PlayerRef Player, int Bidders, bool Mine, bool Since)>("Day", "The day of free agency he did", r => r.Day, width: 70),
            }, m.Refused, r => r.Player.Id, (r, _) => Frame.OpenPlayer(r.Player.Id, m.Refused.Select(x => x.Player.Id).ToList()), marked: r => r.Mine), r => r.Player.Id);
        }

        // ------------------------------------------------------------------ restricted

        private void RestrictedMen(VisualElement list)
        {
            var r = Data.Restricted!;
            list.Text(r.Known ? $"His team can match whatever another offers him. During free agency an offer sheet can be sent to another team's; if yours signs one, you match it or take the picks. You can walk away from an award of {Words.Money(r.WalkAway)} or more in training camp."
                : "A restricted free agent's team can match what anybody offers him, if it has made him a qualifying offer. They're known when free agency opens. Until then, your own are under Your own.", "deal-asked");
            var costs = r.Costs.Select(c => $"{(c.To == null ? $"{Words.Money(c.From)} up" : c.From == 0 ? $"under {Words.Money(c.To.Value)}" : Words.Money(c.From))}: {char.ToLowerInvariant(c.Picks[0])}{c.Picks.Substring(1)}{(c.Have ? "" : " (not all yours)")}");
            list.Text($"An offer sheet that isn't matched costs your own picks, by the salary. {Words.First(string.Join("; ", costs))}.", "deal-asked");
            if (!r.Known) return;
            PlayerInfo Of(RestrictedRow x) => x.Player;
            List<Column<RestrictedRow>> C(bool goalies, bool ours)
            {
                var c = ManSheet.Him<RestrictedRow>(Of);
                if (!ours) c.Insert(1, Cells.Team<RestrictedRow>("Team", x => x.Team, 150));
                c.AddRange(ManSheet.Stats<RestrictedRow>(Of, goalies, 2).Take(4));
                c.Add(Cells.Salary<RestrictedRow>(Of, 3));
                c.Add(Cells.Number<RestrictedRow>("Qualified", "His qualifying offer, for a year", x => x.Qualified, x => Words.Money(x.Qualified), 84));
                c.AddRange(new[] { Asks<RestrictedRow>(x => x.Terms), Term<RestrictedRow>(x => x.Terms), Interest<RestrictedRow>(x => x.Terms) });
                c.Add(Cells.Written<RestrictedRow>("Where it stands", "", x => Stands(x, ours), ours ? 420 : 220));
                c.Add(Rows.Acts<RestrictedRow>(ours ? 200 : 180, x => Does(x, ours)));
                return c;
            }
            if (r.Ours.Count > 0) Men(list, "restricted ours", r.Ours, Of, g => C(g, true), $"Your own ({r.Ours.Count})", below: (x, into) => Sheet(x, into, true));
            else list.Text("None of yours are restricted free agents.", "dim");
            foreach (var x in r.Ours.Where(x => x.Sheet != null && x.Status == "unsigned"))
                list.Box("in moves-said").Said(x.Player.Name, $"Signed an offer sheet with {x.SheetFrom!.City}: {ManSheet.Terms(x.Sheet!)}. If you don't match, you get {(x.Owed.Count == 0 ? "nothing" : string.Join(", ", x.Owed))}. {(x.Decision == null ? "Decide before the next day, or your assistant does." : "It's settled the next day.")}");
            if (r.Others.Count > 0) Men(list, "restricted", r.Others, Of, g => C(g, false), $"Other teams' ({r.Others.Count})", marked: x => x.Mine != null, below: (x, into) => Sheet(x, into, false));
            else list.Text("No other team has one who isn't signed.", "dim");
        }

        private IEnumerable<RowAct> Does(RestrictedRow r, bool ours)
        {
            var id = r.Player.Id;
            if (ours && r.Sheet != null && r.Status == "unsigned")
            {
                yield return Act("Match", () => Frame.Do(Frame.League.DecideSheet(id, true)), "Keep him at those terms", main: r.Decision == null, on: r.Decision == "match");
                yield return Act("Take the picks", () => Frame.Do(Frame.League.DecideSheet(id, false)), "Let him go for what they owe you", on: r.Decision == "decline");
            }
            else if (r.CanWalkAway)
                yield return Act("Walk away", () => Frame.Sure($"Walk away from {r.Player.Name}?", "He's an unrestricted free agent from now on, and you get nothing for him.", "Walk away", () => Frame.Do(Frame.League.DeclineAward(id))), "Refuse what he was awarded", harsh: true);
            else if (!ours && r.Mine != null) yield return Act("Withdraw", () => Frame.Do(Frame.League.WithdrawSheet(id), Offer.Forget), "Take your offer sheet back", harsh: true);
            else if (r.Terms is { } t && (ours || !r.SignedSheet))
                yield return Act(ours ? "Offer" : "Offer sheet", () => Under(id), ours ? "Offer him a deal" : "Offer him a deal his team has to match, or lose him", why: ours && t.AttemptsLeft <= 0 ? "He isn't talking to you any more" : null);
        }

        private string Stands(RestrictedRow r, bool ours)
        {
            if (r.Mine != null) return $"Your sheet: {Short(r.Mine)}";
            if (r.SignedSheet && !ours) return "Signed a sheet, team deciding";
            if (r.Sheet != null && r.Status == "unsigned") return $"{r.SheetFrom!.City}: {Short(r.Sheet)}. You'd get {(r.Owed.Count == 0 ? "nothing" : string.Join(", ", r.Owed))}";
            return r.Status switch
            {
                "signed" => "Signed", "awarded" => $"Awarded {(r.Award == null ? "a deal" : Short(r.Award))}", "departed" => "Left on an offer sheet", "walked" => "You walked away",
                _ => r.Arbitration ? "Filed for arbitration" : ours ? "Unsigned, on his qualifying offer" : "Unsigned",
            };
        }

        private void Sheet(RestrictedRow r, VisualElement into, bool ours)
        {
            if (r.Terms is not { } t) return;
            var (page, id) = (Data.Restricted!, r.Player.Id);
            if (ours)
            {
                Offer.For(id, t, null);
                // (His qualifying offer counts against the cap until he signs.)
                Offer.Under(into, new OfferTo { Terms = t, Room = page.Room.Room + r.CapHit, Season = page.Room.Cap.Season, Act = f => Extend(id, f), Close = () => Under(id),
                    Says = f => $"{Words.Season(page.Room.Cap.Season)} cap room after: {Words.Money(page.Room.Room + r.CapHit - f.Salary)}, with his qualifying offer off it." });
                return;
            }
            // (It has to beat his qualifying offer.)
            Offer.For(id, t, new DealInfo { Salary = Math.Max(t.AskSalary, r.Qualified + 25_000), Years = Math.Min(RestrictedFreeAgents.MaxSheetYears, t.AskYears) });
            Offer.Under(into, new OfferTo
            {
                Terms = t, Longest = RestrictedFreeAgents.MaxSheetYears, Kinds = false, Sealed = true, Counts = false, Make = "Send the sheet", Room = page.Room.Room, Season = page.Room.Cap.Season, Blocked = Full, Close = () => Under(id),
                Says = f =>
                {
                    var cost = page.CostOf(f.Salary);
                    return $"If {r.Team.City} don't match, you owe them {char.ToLowerInvariant(cost.Picks[0]) + cost.Picks.Substring(1)}{(cost.Have ? "" : ", which you no longer have")}. {Words.Season(page.Room.Cap.Season)} cap room after: {Words.Money(page.Room.Room - f.Salary)}.";
                },
                Act = f =>
                {
                    var asked = Frame.League.OfferSheet(id, f.Salary, f.Years);
                    Frame.Do(asked, () =>
                    {
                        Open = "";
                        f.Forget();
                        Frame.Say($"The sheet is with {r.Player.Name}. If he signs it, {r.Team.City} have a day to match.");
                    });
                    return asked;
                },
            });
        }

        // ------------------------------------------------------------------ waivers

        private void OnWaivers(VisualElement list)
        {
            var w = Data.Wire!;
            PlayerInfo Of(WaiverRow r) => r.Player;
            list.Text($"A man who isn't exempt has to clear waivers before he can go to the farm. Any team can claim him, and his contract. If several do, the one with the worst record gets him, when the next day is played. You're {Words.Place(w.Place)} of {w.Order.Count}.", "deal-asked");
            if (!w.Open) list.Text("Waivers run from training camp to the end of the regular season.", "dim");
            else if (w.Players.Count == 0) list.Text("Nobody is on waivers right now.", "dim");
            else
                Men(list, "waivers", w.Players, Of, g =>
                {
                    var c = ManSheet.Him<WaiverRow>(Of);
                    c.Insert(1, Cells.Traits<WaiverRow>(Of));
                    c.Insert(2, Cells.Team<WaiverRow>("From", r => r.From, 150));
                    c.AddRange(ManSheet.Stats<WaiverRow>(Of, g, 2));
                    c.Add(Cells.Salary<WaiverRow>(Of));
                    c.Add(Cells.Years<WaiverRow>(Of));
                    c.Add(Cells.Written<WaiverRow>("Kind", "", r => Words.Deal(r.Player), 100));
                    c.Add(Cells.Written<WaiverRow>("Placed", "", r => Words.Since(Frame.Overview!, r.Season, r.Day), 80, 1));
                    c.Add(Cells.Written<WaiverRow>("", "", r => r.Ours ? "Yours" : r.Healthy > w.Room.HealthyMost ? "You'd have to send somebody down" : "", 270, style: "soft"));
                    c.Add(Rows.Acts<WaiverRow>(140, Does));
                    return c;
                }, $"On waivers ({w.Players.Count})", marked: r => r.Claimed);

            var three = list.Box("moves-three");
            var left = three.Box("moves-wide");
            left.Text("Recent waiver moves", "side-title");
            if (w.Lately.Count == 0) left.Text("No waiver moves yet this season.", "dim");
            else
                Listed(left, new DataTable<(double Season, double Day, TeamInfo Team, string PlayerId, string Text)>("lately", new List<Column<(double Season, double Day, TeamInfo Team, string PlayerId, string Text)>>
                {
                    new Column<(double Season, double Day, TeamInfo Team, string PlayerId, string Text)> { Title = "When", Width = 80, Left = true, Text = t => Words.Since(Frame.Overview!, t.Season, t.Day) },
                    new Column<(double Season, double Day, TeamInfo Team, string PlayerId, string Text)> { Title = "Team", Width = 150, Left = true, Draw = (cell, t) => { cell.Logo(t.Team, "crest-row"); cell.Text(t.Team.City, "cell-plain"); } },
                    new Column<(double Season, double Day, TeamInfo Team, string PlayerId, string Text)> { Title = "What", Width = 520, Left = true, Text = t => t.Text, Class = t => t.Text.Contains("claimed off") ? "strong" : "" },
                }, w.Lately, t => "lately " + t.PlayerId, (t, _) => Frame.OpenPlayer(t.PlayerId)), t => "lately " + t.PlayerId);
            var line = three.Box("moves-narrow");
            line.Text("Who's first in line", "side-title");
            foreach (var (t, i) in w.Order.Select((t, i) => (t, i)))
            {
                var row = line.Said($"{i + 1}  {t.Team.City}", $"{Words.Record(t)}, {Words.N(t.Pts)} pts");
                if (i + 1 == w.Place) row.AddToClassList("ours");
            }
            if (w.Free.Count == 0) return;
            var free = three.Box("moves-narrow");
            free.Text("Yours who can go down without it", "side-title");
            foreach (var (p, why) in w.Free) free.Said(p.Name, Words.First(why));
        }

        private IEnumerable<RowAct> Does(WaiverRow r)
        {
            var id = r.Player.Id;
            if (r.Ours) yield break;
            if (r.Claimed) yield return Act("Withdraw claim", () => Frame.Do(Frame.League.ClaimWaiver(id, false)), on: true);
            else yield return Act("Claim", () => Frame.Do(Frame.League.ClaimWaiver(id, true)), "He's yours if no team before you in line claims him", main: true, why: !r.FitsCap ? "Not enough cap room" : !r.FitsContracts ? $"You have {Data.Room.ContractsMost} contracts, which is as many as there may be" : null);
        }

        // ------------------------------------------------------------------ your own

        private void Ours(VisualElement list)
        {
            var o = Data.Own!;
            PlayerInfo Of(OwnDealRow r) => r.Player;
            Line(list, CapWords.Sum(o.Next));
            if (CapWords.Without(o.Next, o.Room.Stage != "season") is { Length: > 0 } without) list.Text(without, "deal-asked");
            if (o.Deciding)
                list.Text("He gets three offers from you, and answers the next day. A restricted man you qualify stays yours, though others can send him an offer sheet. Those you don't decide on, your assistant does when free agency opens, and the ones he keeps use up cap room.", "deal-asked");
            if (Undone is { Count: > 0 } undone)
                list.Text($"{Words.Some(undone.Count, "restricted man", "restricted men")} without a deal or a qualifying offer: {Words.Money(undone.Sum(r => r.MustOffer ?? 0))} to qualify {(undone.Count == 1 ? "him" : "them all")}.", "deal-asked");
            if (o.Players.Count == 0) list.Text(o.Room.Stage == "season" ? "Nobody of yours is in the last year of his deal." : o.Deciding ? "None of your deals are up." : "That's been decided. Your restricted free agents are under Restricted.", "dim");
            Men(list, "own", o.Players, Of, g =>
            {
                var c = ManSheet.Him<OwnDealRow>(Of);
                (c[0].Width, c[1].Width) = (180, 70);
                c.Add(new Column<OwnDealRow> { Title = "Then", Help = "What he is if nothing is done: an unrestricted or a restricted free agent", Width = 48, Left = true, ByName = r => r.Status, Text = r => r.Status });
                c.Add(Interest<OwnDealRow>(r => r.Terms));
                c.AddRange(ManSheet.Stats<OwnDealRow>(Of, g, 3).Take(4));
                c.Add(Cells.Number<OwnDealRow>("Had", "What he makes now", r => r.Player.Salary ?? 0, r => Words.Money(r.Player.Salary ?? 0), 72, 5));
                c.AddRange(new[] { Asks<OwnDealRow>(r => r.Terms), Term<OwnDealRow>(r => r.Terms) });
                c.Add(Cells.Written<OwnDealRow>("Qualifying offer", "What keeps your right to match for a year, and how he'd take it", Qualifying, 200));
                c.Add(new Column<OwnDealRow> { Title = "Where it stands", Width = 168, Left = true, ByName = Doing, Text = Doing, Class = r => r.Agreed != null || r.Qualified ? "up" : r.Pending != null ? "" : r.LettingGo ? "hot-1" : r.Answer == "counter" ? "hot-3" : "soft" });
                c.Add(Rows.Acts<OwnDealRow>(o.Players.Any(r => r.Counter != null && r.CanOffer && r.Agreed == null) ? 372 : !o.Deciding ? 158 : o.Players.Any(r => r.Pending != null) ? 320 : 236, Does));
                return c;
            }, $"{(o.Room.Stage == "season" ? "Last year of his deal" : "Your expiring players")} ({o.Players.Count})", below: Renew);
            var said = o.Players.Where(r => r.Said != "" && r.Agreed == null).ToList();
            if (said.Count == 0) return;
            list.Text("What they said", "side-title in spaced");
            foreach (var r in said) list.Box("in moves-said").Said(r.Player.Name, r.Said);
        }

        private static string Qualifying(OwnDealRow r) => r.MustOffer is not double must || r.Agreed != null ? "–"
            : $"{Words.Money(must)}, {r.WouldAnswer switch { "accept" => "he'd take it", "arbitration" => $"arbitration ({Words.Money(r.Award ?? must)})", _ => "he'd hold out" }}";

        private static string Doing(OwnDealRow r) => r.Agreed != null ? $"Agreed: {Short(r.Agreed)}" : r.Pending != null ? $"Offer out: {Short(r.Pending)}" : r.LettingGo ? "Letting him go" : r.Answer == "counter" && r.Counter != null ? $"He'd take {Short(r.Counter)}" : r.Qualified ? "Qualified" : "Undecided";

        private IEnumerable<RowAct> Does(OwnDealRow r)
        {
            var (o, id) = (Data.Own!, r.Player.Id);
            if (r.Agreed != null) yield break;
            if (r.Counter != null && r.CanOffer && r.Pending == null) yield return Act("Take his price", () => Frame.Do(Frame.League.AcceptCounter(id), () => Frame.Say($"{r.Player.Name} stays.")), $"{ManSheet.Terms(r.Counter)}. {r.Said}", main: true);
            yield return Act(r.Pending != null ? "Revise" : "Offer", () => Under(id), "Offer him a new deal", why: !r.CanOffer ? "He can't be offered a new deal now" : r.Terms.AttemptsLeft <= 0 ? "He isn't talking to you any more" : null);
            if (r.Pending != null) yield return Act("Withdraw", () => Frame.Do(Frame.League.WithdrawExtension(id), Offer.Forget), "Take the offer back", harsh: true);
            if (!o.Deciding) yield break;
            if (r.Status == "RFA") yield return Act("Qualify", () => Frame.Do(Frame.League.Qualify(id, !r.Qualified)), r.Qualified ? "Take the qualifying offer back" : $"Offer him {Words.Money(r.MustOffer ?? 0)} for a year, and keep the right to match", on: r.Qualified);
            yield return r.LettingGo ? Act("Undo", () => Frame.Do(Frame.League.LetGo(id, false)), "Don't let him go", on: true) : Act("Let go", () => Frame.Do(Frame.League.LetGo(id, true)), "He's free to go. You can undo it until free agency opens", harsh: true);
        }

        private void Renew(OwnDealRow r, VisualElement into)
        {
            var (o, id) = (Data.Own!, r.Player.Id);
            if (r.Said != "") into.Text(r.Said, "ask-answer said-back");
            if (r.MustOffer != null)
                into.Text($"Qualifying offer: {Qualifying(r)}.{(r.CanArbitrate ? "" : " He can't go to arbitration yet.")} Without one he's free to sign anywhere.", "who-text soft");
            Offer.For(id, r.Terms, r.Counter ?? r.Pending);
            Offer.Under(into, new OfferTo
            {
                Terms = r.Terms, Room = o.Next.Room + r.CapHit, Season = o.Next.Season, Act = f => Extend(id, f), Close = () => Under(id),
                Says = f => $"{(o.NextDay ? "He answers tomorrow. " : "")}{Words.Season(o.Next.Season)} cap room after: {Words.Money(o.Next.Room + r.CapHit - f.Salary)}.",
            });
        }
    }
}
