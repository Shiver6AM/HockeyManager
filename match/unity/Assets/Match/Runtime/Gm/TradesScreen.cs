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
    public sealed class TradesData
    {
        public TradesPage Page = null!;
        /// <summary>Both teams' players and picks, for the deal.</summary>
        public DealTable? Table;
        public List<AssetRow>? Targets;
    }

    /// <summary>
    /// The website's trade center: the offers there are over everything, and under them a deal being built, a search of every other team's players, the
    /// trade blocks, or the standings with who's buying and who's selling.
    /// </summary>
    public sealed class TradesScreen : MovesPage<TradesData>
    {
        public static readonly string[] Views = { "Build a trade", "Search players", "Trade block", "Standings and goals" };
        private const int Build = 0, Looking = 1, OnBlock = 2, Goals = 3;
        private static int _view;
        private static ILeague? _of;

        // The deals on the table, one for each team: they stay there while other pages are looked at.
        private static string? _with;
        private static readonly Dictionary<string, (List<DealPart> Give, List<DealPart> Get)> Deals = new Dictionary<string, (List<DealPart>, List<DealPart>)>();
        /// <summary>What became of the last one sent, until the deal is changed.</summary>
        private static (string Words, string How) _told;
        private static TargetAsk _ask = new TargetAsk();
        private static PlayerFilters _assets = new PlayerFilters(), _blocks = new PlayerFilters();

        private DealCheck? _check;
        /// <summary>What more would make them say yes. Null if they haven't been asked.</summary>
        private List<AssetRow>? _more;
        private VisualElement? _middle;
        private readonly ScrollView?[] _lists = new ScrollView?[2];
        /// <summary>How far down each team's list is.</summary>
        private readonly Vector2[] _down = new Vector2[2];

        public override string Title => "Trades";
        public override string Tab => "Trades";
        public override bool Turns => true;
        public override void Turn(int by) => Show(Mathf.Clamp(_view + by, 0, Views.Length - 1));
        public override string Press => _view switch { Build => "Put in or take out", Goals => "Trade with them", _ => "His page" };
        public override string? Option => _view == Build && Data?.Table is { Theirs: { Way: not "" } } ? "What would they want?" : null;

        private static (List<DealPart> Give, List<DealPart> Get) Deal => Deals.TryGetValue(_with ?? "", out var d) ? d : Deals[_with ?? ""] = (new List<DealPart>(), new List<DealPart>());
        private static List<DealPart> Give => Deal.Give;
        private static List<DealPart> Get => Deal.Get;

        /// <summary>Start a deal with a team, for a pick of theirs, say.</summary>
        internal static TradesScreen With(ILeague league, string teamId)
        {
            Begin(league, teamId);
            return new TradesScreen();
        }

        /// <summary>Put one of another team's men in the deal with them.</summary>
        internal static TradesScreen For(ILeague league, string teamId, string playerId)
        {
            Begin(league, teamId);
            if (!In(playerId)) Get.Add(new DealPart(playerId));
            return new TradesScreen();
        }

        private static void Begin(ILeague league, string? teamId)
        {
            if (!ReferenceEquals(_of, league))
            {
                Deals.Clear();
                (_ask, _assets, _blocks) = (new TargetAsk(), new PlayerFilters(), new PlayerFilters());
            }
            (_of, _with, _view, _told) = (league, teamId, Build, ("", ""));
        }

        protected override async Task<TradesData> Read(ILeague league)
        {
            if (!ReferenceEquals(_of, league))
            {
                var at = _view;
                Begin(league, null);
                _view = at;
            }
            var (view, ask) = (_view, _ask.Copy());
            var d = new TradesData { Page = await league.TradeCenter().ConfigureAwait(false) };
            if (view == Build)
            {
                _with ??= d.Page.Teams.Where(t => !t.Mine).OrderBy(t => t.Record.Team.City, StringComparer.Ordinal).First().Record.Team.Id;
                d.Table = await league.DealTable(_with).ConfigureAwait(false);
            }
            if (view == Looking) d.Targets = await league.TradeTargets(ask).ConfigureAwait(false);
            return d;
        }

        public void Show(int view)
        {
            if (view == _view) return;
            (_view, At, Scroll) = (view, null, Vector2.zero);
            Frame.Again();
        }

        public override IEnumerable<(string Strong, string Soft, bool Warn)> Facts
        {
            get
            {
                var p = Data.Page;
                yield return (Words.Money(p.Room), CapWords.Label(p.Season), p.Room < 0);
                if (p.NextRoom is double next) yield return (Words.Money(next), $"in {Words.Season(p.Season + 1)}", next < 0);
                if (p.Closed != null) yield return (p.Closed, "", true);
                else if (p.DaysToDeadline is double d) yield return d == 0 ? ("Today", "is the deadline", true) : (Words.Some(d, "day"), "to the deadline", d <= 7);
                yield return ($"{p.Shared} of {Words.N(TradesPage.SharedMost)}", "salaries shared", false);
                if (p.Offers.Count > 0) yield return (Words.Some(p.Offers.Count, "offer"), "waiting", false);
            }
        }

        internal override void Draw(VisualElement into)
        {
            Fresh();
            var top = into.Box("roster moves-sheet");
            top.Views(Views, _view, Show);
            Offers(top);
            // (What this view needs is still being asked for.)
            if (_view == Build && Data.Table != null)
            {
                Building(into, top);
                Recent(into);
            }
            else if (_view == Looking && Data.Targets != null) Targets(top);
            else if (_view == OnBlock)
            {
                Block(into, top);
                Recent(into);
            }
            else if (_view == Goals)
            {
                Market(top);
                Recent(into);
            }
            Settle();
        }

        /// <summary>His name, which opens his page: for rows that do something else when they're pressed.</summary>
        private void Named(VisualElement cell, PlayerInfo p)
        {
            var box = cell.Box("row-name");
            box.Acts(new[] { Act("His page", () => Frame.OpenPlayer(p.Id)) });
            box.Q<Button>().text = p.Name;
        }

        // ------------------------------------------------------------------ offers

        /// <summary>What's in a deal, in a line: names, with how good they are in color.</summary>
        private static void Things(VisualElement into, string lead, List<AssetRow> xs, bool total = true)
        {
            var line = into.Box("things");
            if (lead != "") line.Text(lead, "strong things-lead");
            if (xs.Count == 0) line.Text("nothing");
            for (var i = 0; i < xs.Count; i++)
            {
                line.Text(xs[i].Player is { } p ? $"{p.Name}, {p.Pos}," : $"{xs[i].Label} ({xs[i].From})");
                if (xs[i].Player is { } q) line.Text(Words.N(q.Overall), "strong hot-text " + Heat.Of(q.Overall));
                if (xs[i].Kept > 0) line.Text($"({Words.N(xs[i].Kept * 100)}% of his salary kept)", "deal-soft");
                if (i < xs.Count - 1) line.Text("and", "deal-soft");
            }
            if (total) line.Text($"(value {Words.N(xs.Sum(x => x.Value))})", "deal-soft");
        }

        /// <summary>Trades between others that wait for the commissioner, each with his answers in the row.</summary>
        internal static void Approvals(LeagueView frame, VisualElement sheet, List<DealRow> waiting)
        {
            if (frame.Overview!.Friends is not { Commissioner: true } || waiting.Count == 0) return;
            sheet.Text($"For you to approve, as the commissioner ({waiting.Count})", "side-title in");
            foreach (var t in waiting)
            {
                var line = sheet.Box("offer-row waiting").Box("offer-line");
                var who = line.Box("offer-who");
                who.Logo(t.From, "crest-row");
                who.Logo(t.To, "crest-row");
                who.Text($"{t.From.City} and {t.To.City}", "strong");
                Things(line.Box("offer-half"), $"{t.From.City} get", t.Get);
                Things(line.Box("offer-half"), $"{t.To.City} get", t.Give);
                var acts = line.Box("offer-acts");
                acts.Acts(new[]
                {
                    Act("Approve", () => frame.Do(frame.League.ReviewDeal(t.Id, true), () => frame.Say($"{t.From.City} and {t.To.City} have their trade.")), main: true),
                    Act("Veto", () => frame.Sure("Veto this trade?", $"{t.From.City} and {t.To.City} agreed on it. Neither gets anything, and both are told.", "Veto it", () => frame.Do(frame.League.ReviewDeal(t.Id, false))), harsh: true),
                });
                var i = 0;
                foreach (var b in acts.Children()) b.name = $"review {t.Id} {i++}";
            }
        }

        /// <summary>Those for the player to answer and his own that are waiting, each with its answers in the row.</summary>
        private void Offers(VisualElement sheet)
        {
            void Offer(DealRow t, bool ours)
            {
                var them = ours ? t.To : t.From;
                var b = Lined(sheet, "offer " + t.Id, () => Counter(t, ours), "offer-row" + (ours ? "" : " waiting"));
                var line = b.Box("offer-line");
                var who = line.Box("offer-who");
                who.Logo(them, "crest-row");
                var words = who.Box("rail-words");
                words.Text($"{them.City} {them.Name}", "strong");
                words.Text(ours ? t.Status == "awaiting-approval" ? "Waiting for approval" : "Waiting for an answer" : t.DaysLeft is double d ? d <= 1 ? "Until the next day is played" : $"Stands for {Words.N(d)} more days" : "Stands until you answer", "deal-soft" + (!ours && t.DaysLeft <= 2 ? " hot-2" : ""));
                Things(line.Box("offer-half"), ours ? "They get" : "You get", t.Give);
                Things(line.Box("offer-half"), ours ? "You get" : "You give", t.Get);
                line.Box("offer-acts").Acts(ours ? new[] { Act("Withdraw", () => Frame.Do(Frame.League.WithdrawDeal(t.Id)), "Take your offer back", harsh: true) } : new[]
                {
                    Act("Accept", () => Reply(t, true), main: true), Act("Decline", () => Reply(t, false), harsh: true), Act("Counter", () => Counter(t, false), "Open it as a deal, to see what it's worth and change it"),
                });
                if (t.Pitch != "") b.Text($"“{t.Pitch}”", "deal-soft offer-pitch");
            }
            var p = Data.Page;
            Approvals(Frame, sheet, p.ToApprove);
            if (p.Offers.Count > 0) sheet.Text($"Offers for you ({p.Offers.Count})", "side-title in");
            foreach (var t in p.Offers) Offer(t, false);
            if (p.Sent.Count > 0) sheet.Text($"Your open proposals ({p.Sent.Count})", "side-title in");
            foreach (var t in p.Sent) Offer(t, true);
        }

        private void Reply(DealRow t, bool yes)
        {
            var asked = Frame.League.AnswerDeal(t.Id, yes);
            Frame.Do(asked, () => Frame.Say(yes ? asked.Result.Status switch { "completed" => $"It's a deal with {t.From.City}.", "awaiting-approval" => "Accepted. The commissioner has to approve it.", _ => asked.Result.Note == "" ? "That offer is no longer there." : asked.Result.Note } : $"You said no to {t.From.City}."));
        }

        /// <summary>Put an offer on the table as a deal, from the player's side of it.</summary>
        private void Counter(DealRow t, bool ours)
        {
            var (give, get) = ours ? (t.Give, t.Get) : (t.Get, t.Give);
            Begin(_of!, (ours ? t.To : t.From).Id);
            Give.Clear();
            Get.Clear();
            Give.AddRange(give.Select(a => new DealPart(a.Id, a.Kept)));
            Get.AddRange(get.Select(a => new DealPart(a.Id, a.Kept)));
            Turned();
        }

        /// <summary>To the deal, whatever is on the table now.</summary>
        private void Turned()
        {
            (_view, At, Scroll, _told, _more) = (Build, null, Vector2.zero, ("", ""), null);
            _down[1] = Vector2.zero;
            Frame.Again();
        }

        /// <summary>Deals done around the league, and what became of the player's own.</summary>
        private void Recent(VisualElement into)
        {
            var two = into.Box("two-sheets moves-recent");
            var league = two.Box("roster pad moves-half");
            league.Text("Recent trades around the league", "side-title");
            if (Data.Page.League.Count == 0) league.Text("No trades yet.", "who-text");
            foreach (var t in Data.Page.League.Take(15))
            {
                var row = league.Box("offer done");
                row.Text(Words.Date(t.Season, t.Day), "deal-soft");
                Things(row, $"{t.From.City} get", t.Get, false);
                Things(row, $"{t.To.City} get", t.Give, false);
            }
            var before = two.Box("roster pad moves-half last");
            before.Text("What became of your offers", "side-title");
            if (Data.Page.Before.Count == 0) before.Text("Nothing yet.", "who-text");
            foreach (var t in Data.Page.Before)
            {
                var ours = t.From.Id == Data.Page.Team.Id;
                var row = before.Box("offer done");
                var head = row.Box("offer-head");
                head.Text(ours ? t.To.City : t.From.City, "strong");
                head.Text(Words.Date(t.Season, t.Day), "deal-soft");
                head.Box("apart");
                head.Text(t.Status switch { "completed" => "Done", "rejected" => ours ? "They said no" : "You said no", "withdrawn" => ours ? "Taken back" : "They took it back", "expired" => "Ran out", "invalid" => "Fell through", "vetoed" => "Vetoed", _ => Words.First(t.Status) }, "strong " + (t.Status == "completed" ? "up" : ""));
                Things(row, "Get", ours ? t.Get : t.Give, false);
                Things(row, "Give", ours ? t.Give : t.Get, false);
            }
        }

        // ------------------------------------------------------------------ the deal

        private static bool In(string id) => Give.Concat(Get).Any(p => p.Id == id);
        private DealSide Side(bool mine) => mine ? Data.Table!.Mine : Data.Table!.Theirs;
        private AssetRow? Asset(string id) => Data.Table!.Mine.Assets.Concat(Data.Table.Theirs.Assets).FirstOrDefault(a => a.Id == id);
        private static string From(AssetRow a, DealSide side) => a.From == side.Record.Team.City ? a.Label : $"{a.Label}, {a.From}";

        private void Building(VisualElement into, VisualElement top)
        {
            var (mine, theirs) = (Side(true), Side(false));
            // (Somebody in it has been traded or let go since.)
            Give.RemoveAll(p => mine.Assets.All(a => a.Id != p.Id));
            Get.RemoveAll(p => theirs.Assets.All(a => a.Id != p.Id));

            var with = top.Box("deal-with");
            with.Text("Trade with", "moves-soft");
            var team = with.Press("", Choose, "deal-team");
            team.name = "other team";
            team.Logo(theirs.Record.Team, "crest-row");
            team.Text($"{theirs.Record.Team.City} {theirs.Record.Team.Name}", "strong");
            team.Text("Change", "deal-change");
            var about = Data.Page.Teams.First(t => t.Record.Team.Id == theirs.Record.Team.Id);
            var up = theirs.Assets.Count(a => a.OnBlock);
            with.Text($"{Words.Place((int)theirs.Record.Rank)}, {Words.Record(theirs.Record)}, {Words.N(theirs.Record.Pts)} points. {(about.Goal == "" ? "" : $"{about.Goal}. ")}{(theirs.Way is "Buying" or "Selling" ? $"{theirs.Way}. " : "")}"
                + $"Looking for {(theirs.Needs.Count == 0 ? "nothing in particular" : string.Join(", ", theirs.Needs.Select(n => n.ToLowerInvariant())))}. On their block: {(up == 0 ? "nothing" : up.ToString())}.{(about.Note == "" ? "" : $" “{about.Note}”")}", "deal-wants");

            _middle = top.Box("deal-preview");
            Weigh(); // (what they said was about the deal before)
            Middle();

            var lists = into.Box("roster moves-sheet deal-filters");
            lists.Add(_assets.Draw(Frame, mine.Assets.Concat(theirs.Assets), Filtered, "On a trade block", "Fits the other side's needs"));
            var two = into.Box("two-sheets deal-lists");
            // (Several tables, sorted as one.)
            var tables = Picker(two, mine, true).Concat(Picker(two, theirs, false)).ToList();
            DataTable<AssetRow>.Joined(tables);
            // (A gamepad starts in the lists, not on the button that makes the trade.)
            if (Device.Pad && At == null && tables.Count > 0) At = tables[0].Shown[0].Id;
        }

        /// <summary>Everything one team could put in: a row puts it in the deal, or takes it out.</summary>
        private List<DataTable<AssetRow>> Picker(VisualElement two, DealSide side, bool mine)
        {
            var k = mine ? 0 : 1;
            var sheet = two.Box("roster deal-side" + (mine ? "" : " last"));
            var head = sheet.Box("deal-club");
            head.Logo(side.Record.Team, "crest-row");
            head.Text($"You {(mine ? "give" : "get")} ({side.Record.Team.City})", "strong");
            head.Box("apart");
            head.Text($"{Words.Money(side.Room)} {CapWords.Label(Data.Page.Season)}", "deal-soft");
            var list = sheet.Add(new ScrollView(ScrollViewMode.Vertical) { horizontalScrollerVisibility = ScrollerVisibility.Hidden }, "deal-list");
            _lists[k] = list;
            // (It stays where it was when the page is drawn again.)
            var down = _down[k];
            list.schedule.Execute(() =>
            {
                list.scrollOffset = down;
                list.verticalScroller.valueChanged += v => _down[k] = new Vector2(0, v);
            }).StartingIn(50);
            // (With a gamepad the page comes along when a row in a list of its own is stepped onto.)
            list.RegisterCallback<FocusInEvent>(_ =>
            {
                if (Device.Pad) Frame.Scrolls?.ScrollTo(sheet);
            });
            var tables = new List<DataTable<AssetRow>>();
            foreach (var (title, all) in new[]
            {
                ("Roster", side.Assets.Where(a => a.Player != null && !a.Prospect).ToList()), ("Prospects", side.Assets.Where(a => a.Prospect).ToList()), ("Draft picks", side.Assets.Where(a => a.Player == null).ToList()),
            })
            {
                var rows = all.Where(_assets.Has).ToList();
                if (all.Count == 0) continue;
                var heading = $"{title} ({rows.Count}{(rows.Count == all.Count ? "" : $" of {all.Count}")})";
                if (rows.Count == 0) list.contentContainer.Text($"{heading}: none match.", "dim");
                else
                {
                    var table = Assets(rows, side, mine, heading);
                    if (tables.Count > 0) table.AddToClassList("after");
                    tables.Add(Listed(list.contentContainer, table, a => a.Id));
                }
            }
            return tables;
        }

        private DataTable<AssetRow> Assets(List<AssetRow> rows, DealSide side, bool mine, string heading)
        {
            Column<AssetRow> P(Column<AssetRow> c, int width, int spare = 0)
            {
                (c.Width, c.Spare) = (width, spare);
                return Cells.Over<AssetRow, AssetRow>(c, a => a.Player == null ? null : a);
            }
            var columns = new List<Column<AssetRow>>
            {
                new Column<AssetRow>
                {
                    Title = "Name", Heading = heading, Width = 236, Left = true, ByName = a => a.Player is { } p ? $"0{p.LastName}" : $"1{a.Id}", Draw = (cell, a) =>
                    {
                        cell.Add(new Heat.Tick { tooltip = "In the deal" }, "tick").Show(In(a.Id));
                        if (a.Player != null) Named(cell, a.Player);
                        else cell.Text(From(a, side), "cell-name");
                        if (a.Player?.Injury != null) cell.Add(new Label("+") { tooltip = $"{a.Player.Injury}. {Words.Out(a.Player)}." }, "cell-note");
                        if (a.OnBlock) cell.Add(new Label("Block") { tooltip = "On the trade block" }, "on-block");
                        if (a.Fits) cell.Add(new Label("•") { tooltip = $"{(mine ? "They want" : "You want")}: {string.Join(", ", TradesPage.AllNeeds.Where(n => a.FitsWhich.Contains(n.Tag)).Select(n => n.Label.ToLowerInvariant()))}" }, "fits-dot");
                    },
                },
                P(Cells.Pos<AssetRow>(a => a.Player!), 62), P(ManSheet.Style<AssetRow>(a => a.Player!), 104, 2), P(Cells.Age<AssetRow>(a => a.Player!), 40), P(Cells.Overall<AssetRow>(a => a.Player!), 82), P(Cells.Potential<AssetRow>(a => a.Player!), 46),
                Cells.Number<AssetRow>("Value", "What he's worth around the league. About 600 is a star to build a team on; each team weighs it by what it needs", a => a.Value, width: 54, style: "strong"),
                P(Cells.Salary<AssetRow>(a => a.Player!), 72), P(Cells.Number<AssetRow>("Yrs", "Seasons left on his contract, with this one", a => a.Player!.YearsLeft, a => a.Player!.Salary == null ? "–" : Words.N(a.Player.YearsLeft)), 34),
                P(Expiry(), 60),
            };
            if (mine) columns.Add(Rows.Acts<AssetRow>(66, a => new[] { Act("Block", () => Put(a.Id, !a.OnBlock), a.OnBlock ? "Take off your trade block" : "Put on your trade block", on: a.OnBlock) }));
            return new DataTable<AssetRow>("deal", columns, rows, a => a.Id, (a, _) => Toggle(a.Id, mine), marked: a => In(a.Id), by: "Value");
        }

        private static Column<AssetRow> Expiry() => Cells.Written<AssetRow>("Then", "What he is when his contract ends. E: he's on his entry-level deal", a => a.Player!.Salary == null ? "–" : (a.Player.EntryLevel ? "E, " : "") + a.Player.ExpiresAs, 60);

        /// <summary>In or out of the deal. Nothing is asked for or drawn again but what it changes, so the lists stay where they are.</summary>
        private void Toggle(string id, bool mine)
        {
            var half = mine ? Give : Get;
            if (half.RemoveAll(p => p.Id == id) == 0) half.Add(new DealPart(id));
            Changed();
        }

        private void Changed()
        {
            (_told, _more) = (("", ""), null);
            foreach (var row in _lists.Where(l => l != null).SelectMany(l => l!.Query<Button>(className: "data-row").ToList()))
            {
                row.EnableInClassList("marked", In(row.name));
                row.Q(className: "tick")?.Show(In(row.name));
            }
            Weigh();
            Middle();
        }

        private static string Key() => $"{_with}: {string.Join("|", Give.Concat(new[] { new DealPart("-") }).Concat(Get).Select(p => $"{p.Id} {p.Kept}"))}";

        /// <summary>Ask what they'd say to it as it stands.</summary>
        private void Weigh()
        {
            _check = null;
            if (Give.Count + Get.Count == 0) return;
            var key = Key();
            var asked = Frame.League.CheckDeal(_with!, Give.ToList(), Get.ToList());
            Ask(asked, () =>
            {
                if (_view != Build || Key() != key) return;
                _check = asked.Result;
                Middle();
            });
        }

        /// <summary>What's in it so far, what they think of it, and sending it.</summary>
        private void Middle()
        {
            var m = _middle!;
            var at = (Frame.Root.panel?.focusController?.focusedElement as Button) is { } f && m.Contains(f) ? f.name : null;
            m.Clear();
            var halves = m.Box("deal-halves");
            Half(halves.Box("deal-half"), true);
            Half(halves.Box("deal-half last"), false);

            var (mine, theirs) = (Side(true), Side(false));
            var foot = m.Box("deal-foot");
            var human = theirs.Way == "";
            var closed = _check?.Problem ?? Data.Page.Closed;
            if (_check is { } c)
            {
                var say = foot.Box("deal-says " + (closed != null ? "no" : c.Yes == true ? "yes" : ""));
                say.Text(closed ?? (c.Yes == null ? $"A manager runs {theirs.Record.Team.City}. They'll see your proposal, and can accept or decline." : $"{theirs.Record.Team.City}'s interest: {c.Reason}"), "deal-reason");
                if (closed == null && c.Yes != null) say.Box("bar").Box("bar-fill " + (c.Yes.Value ? "hot-5" : c.Near >= 0.85 ? "hot-3" : "hot-1")).style.width = Length.Percent((float)c.Near * 100);
            }
            else foot.Text(Give.Count + Get.Count == 0 ? "Choose players, prospects or picks from either list below. They collect here." : "", "deal-none");
            if (!human)
            {
                var ask = foot.Press("What would they want?", Opt, "solid");
                ask.name = "ask";
                ask.SetEnabled(Data.Page.Closed == null);
            }
            var clear = foot.Press("Start over", () =>
            {
                Give.Clear();
                Get.Clear();
                Changed();
            }, "solid");
            clear.name = "start over";
            clear.SetEnabled(Give.Count + Get.Count > 0);
            var send = foot.Press(human ? "Send proposal" : "Make the trade", Send, "solid go");
            // (Lit like a main button, but not where a gamepad lands by itself: one press makes the trade.)
            send.name = "send";
            send.SetEnabled(_check != null && closed == null);

            if (_more != null)
            {
                var more = m.Box("deal-more");
                more.Text(_more.Count == 0 ? "Nothing from your side gets this done. Try asking for less." : $"They'd do it if you add {string.Join(" and ", _more.Select(a => a.Player is { } p ? $"{p.Name} ({p.Pos}, {Words.N(p.Overall)})" : $"your {From(a, mine)}"))}.", "strong");
                if (_more.Count > 0)
                    more.Press(_more.Count == 1 ? "Add it" : "Add them", () =>
                    {
                        Give.AddRange(_more.Where(a => !In(a.Id)).Select(a => new DealPart(a.Id)));
                        Changed();
                    }, "solid go").name = "add";
            }
            if (_told.Words != "") m.Text(_told.Words, "deal-told " + _told.How);
            if (_check is { } x)
            {
                // Now, and after it.
                var line = m.Box("deal-after-line");
                void After(string what, (double Now, double After) v, Func<double, string> say, bool better = false)
                {
                    line.Text(what, "moves-soft");
                    line.Text(say(v.Now), "deal-was");
                    line.Text("to", "moves-soft");
                    line.Text(say(v.After), "strong deal-is " + (!better || Math.Abs(v.After - v.Now) < 0.05 ? "" : v.After > v.Now ? "up" : "down"));
                }
                static string One(double v) => v.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
                After($"Your {CapWords.Label(x.Season)}", x.Room, Words.Money);
                if (x.NextRoom is { } next) After($"In {Words.Season(x.Season + 1)}", next, Words.Money);
                After("Theirs", x.TheirRoom, Words.Money);
                After("Your forwards", x.Forwards, One, true);
                After("Your defense", x.Defense, One, true);
                After("Healthy players", x.Healthy, Words.N);
            }
            var kept = Give.Concat(Get).Where(p => p.Kept > 0 && Asset(p.Id)?.Player?.Salary != null).ToList();
            if (kept.Count > 0)
                m.Text($"Kept salary: {string.Join("; ", kept.Select(p => $"{(Give.Contains(p) ? "you keep" : $"{theirs.Record.Team.City} keep")} {Words.Money(Asset(p.Id)!.Player!.Salary!.Value * p.Kept)} a year of {Asset(p.Id)!.Player!.Name}'s for {Words.Some(Asset(p.Id)!.Player!.YearsLeft, "season")}"))}. "
                    + $"Shared already: you {mine.Shared} of {Words.N(TradesPage.SharedMost)}, them {theirs.Shared} of {Words.N(TradesPage.SharedMost)}.", "deal-kept-says");
            if (at != null) (m.Query<Button>().ToList().Find(b => b.name == at && b.enabledSelf) ?? m.Q<Button>(className: "deal-part") ?? m.parent.Query<Button>().ToList().Find(b => b.name == "other team"))?.Focus();
        }

        /// <summary>One side of it: the players, best first, then the picks.</summary>
        private void Half(VisualElement into, bool mine)
        {
            var (side, half) = (Side(mine), mine ? Give : Get);
            var parts = half.Select(p => (Part: p, Asset: Asset(p.Id))).Where(x => x.Asset != null).OrderBy(x => x.Asset!.Player == null).ThenByDescending(x => x.Asset!.Player?.Overall ?? 0).ThenBy(x => x.Asset!.Round).ThenBy(x => x.Asset!.Season).ToList();
            var head = into.Box("deal-head");
            head.Logo(side.Record.Team, "crest-row");
            head.Text($"You {(mine ? "give" : "get")}, {side.Record.Team.City}", "strong deal-title");
            if (parts.Count > 0)
            {
                head.Text($"{Words.Money(parts.Sum(x => (x.Asset!.Player?.Salary ?? 0) * (1 - x.Part.Kept)))} in salary, value", "deal-soft");
                head.Text(Words.N(parts.Sum(x => x.Asset!.Value)), "deal-total");
            }
            else into.Text("Nothing yet", "deal-none");
            foreach (var (part, asset) in parts)
            {
                var a = asset!;
                var row = Lined(into, "part " + a.Id, () =>
                {
                    if (a.Player != null) Frame.OpenPlayer(a.Id);
                    else Toggle(a.Id, mine);
                }, "deal-part");
                if (a.Player is { } p)
                {
                    row.Overall(p);
                    row.Text(p.Name, "cell-name");
                    row.Text($"{p.Positions}, {Words.N(p.Age)}{(a.Prospect ? ", prospect" : "")}", "deal-soft");
                    row.Box("apart");
                    if (p.Grade != "") row.Pot(p.Grade);
                    row.Text(p.Salary is not double s ? "Unsigned" : $"{(part.Kept > 0 ? $"{Words.Money(s * (1 - part.Kept))} (of {Words.Money(s)})" : Words.Money(s))}, {Words.Some(p.YearsLeft, "year")}", "deal-pay");
                }
                else
                {
                    row.Text(From(a, side), "cell-name");
                    row.Box("apart");
                }
                row.Text(Words.N(a.Value), "deal-value");
                var acts = new List<RowAct> { Act("Take out", () => Toggle(a.Id, mine)) };
                if (a.Player is { Salary: { }, YearsLeft: > 0 } && !a.Prospect)
                    acts.Add(Act(part.Kept > 0 ? $"{(mine ? "You" : "They")} keep {Words.N(part.Kept * 100)}%" : "Keep salary", () => Keep(a.Player!, half, mine), $"{(mine ? "You" : "They")} can go on paying part of his salary for the rest of his contract", on: part.Kept > 0));
                row.Box("deal-acts").Acts(acts);
                row.Query<Button>(className: "row-act").First().name = "in " + a.Id;
            }
        }

        /// <summary>The shares of his salary that can be kept, as on the website.</summary>
        private static readonly double[] Shares = { 0, 0.1, 0.15, 0.2, 0.25, 0.33, 0.4, 0.5 };

        private void Keep(PlayerInfo p, List<DealPart> half, bool mine)
        {
            var panel = Frame.OpenAsk($"How much of {p.Name}'s salary do {(mine ? "you" : "they")} keep paying?");
            panel.Text($"For the rest of his contract. A team can do this for {Words.N(TradesPage.SharedMost)} men at once.", "ask-words");
            var list = panel.Box("needs");
            var now = half.Find(x => x.Id == p.Id).Kept;
            foreach (var share in Shares.Where(s => s <= TradesPage.KeptMost + 0.001))
                list.Press(share == 0 ? "None" : $"{Words.N(share * 100)}%, {Words.Money((p.Salary ?? 0) * share)}", () =>
                {
                    Frame.Shut();
                    var i = half.FindIndex(x => x.Id == p.Id);
                    if (i < 0) return;
                    half[i] = new DealPart(p.Id, share);
                    Changed();
                }, "solid" + (Math.Abs(now - share) < 0.001 ? " first" : ""));
            Frame.LandOn("");
        }

        private void Send()
        {
            var them = Side(false).Record.Team.City;
            var asked = Frame.League.OfferDeal(_with!, Give.ToList(), Get.ToList());
            var deal = Deal;
            Frame.Do(asked, () =>
            {
                var t = asked.Result;
                _told = t.Status switch
                {
                    "completed" => ($"It's a deal with {them}.", "yes"), "rejected" => ($"{them} declined. {t.Note}", "no"), "pending" => ($"Sent to {them}.", ""), "awaiting-approval" => ("They said yes. The commissioner has to approve it.", ""), _ => (t.Note, "no"),
                };
                Frame.Say(_told.Words);
                if (t.Status is not ("completed" or "pending" or "awaiting-approval")) return;
                deal.Give.Clear();
                deal.Get.Clear();
            });
        }

        public override void Opt()
        {
            if (Data.Table == null || Option == null) return;
            if (Get.Count == 0 || _check?.Yes == true)
            {
                Frame.Say(Get.Count == 0 ? "Put in what you want from them first." : "They'd take it as it is.");
                return;
            }
            var key = Key();
            var asked = Frame.League.WhatWouldDoIt(_with!, Give.ToList(), Get.ToList());
            Ask(asked, () =>
            {
                if (_view != Build || Key() != key) return;
                _more = asked.Result;
                Middle();
                if (Device.Pad) Frame.Root.schedule.Execute(() => _middle!.Query<Button>().ToList().Find(b => b.name == "add")?.Focus());
            });
        }

        private void To(string teamId)
        {
            Begin(_of!, teamId);
            Turned();
        }

        private void Choose()
        {
            var panel = Frame.OpenAsk("Trade with");
            panel.AddToClassList("wide");
            var list = panel.Add(new ScrollView(ScrollViewMode.Vertical) { horizontalScrollerVisibility = ScrollerVisibility.Hidden }, "plan-list").contentContainer.Box("team-picks");
            foreach (var t in Data.Page.Teams.Where(t => !t.Mine))
            {
                var b = list.Press("", () =>
                {
                    Frame.Shut();
                    To(t.Record.Team.Id);
                }, "team-pick opens");
                b.name = "with " + t.Record.Team.Id;
                b.Logo(t.Record.Team, "crest-row");
                b.Text($"{Words.N(t.Record.Rank)}. {t.Record.Team.City}", "strong");
                b.Text($"{Words.Record(t.Record)}, {t.Way.ToLowerInvariant()}", "deal-soft");
            }
            Frame.LandOn("with " + _with);
        }

        // ------------------------------------------------------------------ the trade blocks

        /// <summary>Tell the league who and what is up, and what's wanted. (Kept here at once, so another press before the league has answered adds to it.)</summary>
        private void Tell()
        {
            var p = Data.Page;
            Frame.Do(Frame.League.SetTradeBlock(p.Block.Select(a => a.Id).ToList(), p.Needs.ToList(), p.Note));
        }

        private void Put(string id, bool up)
        {
            var block = Data.Page.Block;
            block.RemoveAll(a => a.Id == id);
            if (up) block.Add(Asset(id) ?? new AssetRow { Id = id });
            Tell();
        }

        private void Block(VisualElement into, VisualElement top)
        {
            var p = Data.Page;
            var two = top.Box("block-two");
            var (left, right) = (two.Box("block-half"), two.Box("block-half last"));
            left.Text("What you're looking for", "side-title");
            left.Text("Other teams see this. They value what fits their own needs a little higher.", "who-text soft");
            var wants = left.Box("needs block-needs");
            foreach (var (tag, label) in TradesPage.AllNeeds)
                wants.Press(label, () =>
                {
                    if (!p.Needs.Remove(tag)) p.Needs.Add(tag);
                    Tell();
                }, "solid" + (p.Needs.Contains(tag) ? " first" : "")).name = "need " + tag;
            var note = left.Box("filter-name");
            note.Text("Note", "moves-soft");
            var field = note.Add(new TextField { value = p.Note, maxLength = 200 }, "league-field");
            field.textEdition.placeholder = "Open to moving a winger for a top-four D";
            LetterBoard.Beside(field, "Note");
            note.Press("Save", () =>
            {
                p.Note = field.value.Trim();
                Tell();
            }, "solid").name = "save note";

            right.Text($"On your block ({p.Block.Count})", "side-title");
            if (p.Block.Count == 0) right.Text("Nothing listed. Put players and picks on it with Block, in their rows under Build a trade.", "who-text soft");
            foreach (var a in p.Block.ToList())
            {
                var row = Lined(right, "up " + a.Id, () =>
                {
                    if (a.Player != null) Frame.OpenPlayer(a.Id);
                }, "deal-part");
                if (a.Player is { } him)
                {
                    row.Overall(him);
                    row.Text(him.Name, "cell-name");
                    row.Text($"{him.Positions}, {Words.N(him.Age)}", "deal-soft");
                }
                else row.Text(a.From == p.Team.City ? a.Label : $"{a.Label}, {a.From}", "cell-name");
                row.Box("apart");
                row.Text(Words.N(a.Value), "deal-value");
                row.Box("deal-acts").Acts(new[] { Act("Remove", () => Put(a.Id, false), "Take off your trade block") });
            }

            var sheet = into.Box("roster moves-sheet");
            sheet.Text("Around the league", "side-title in");
            var all = p.Teams.Where(t => !t.Mine).SelectMany(t => t.Block.Where(a => a.Player != null).Select(a => (Team: t, Asset: a))).ToList();
            sheet.Add(_blocks.Draw(Frame, all.Select(x => x.Asset), Filtered, null, "Fits what you're looking for"));
            var rows = all.Where(x => _blocks.Has(x.Asset)).ToList();
            if (rows.Count == 0) sheet.Text("No players on the block match.", "dim");
            else
            {
                PlayerInfo Of((PartnerRow Team, AssetRow Asset) x) => x.Asset.Player!;
                Listed(sheet, new DataTable<(PartnerRow Team, AssetRow Asset)>("blocks", new List<Column<(PartnerRow Team, AssetRow Asset)>>
                {
                    Cells.Team<(PartnerRow Team, AssetRow Asset)>("Team", x => x.Team.Record.Team, 180), Cells.Name<(PartnerRow Team, AssetRow Asset)>(Of, 230), Cells.Pos<(PartnerRow Team, AssetRow Asset)>(Of), Cells.Written<(PartnerRow Team, AssetRow Asset)>("Type", "The kind of player he is", x => Words.Style(Of(x)), 140),
                    Cells.Age<(PartnerRow Team, AssetRow Asset)>(Of), Cells.Overall<(PartnerRow Team, AssetRow Asset)>(Of), Cells.Potential<(PartnerRow Team, AssetRow Asset)>(Of), Cells.Number<(PartnerRow Team, AssetRow Asset)>("Value", "What he's worth around the league", x => x.Asset.Value, width: 64, style: "strong"),
                    Cells.Salary<(PartnerRow Team, AssetRow Asset)>(Of), Cells.Years<(PartnerRow Team, AssetRow Asset)>(Of), Cells.Written<(PartnerRow Team, AssetRow Asset)>("Then", "What he is when his contract ends", x => Of(x).Salary == null ? "Unsigned" : Of(x).ExpiresAs, 90),
                    Cells.Written<(PartnerRow Team, AssetRow Asset)>("You want", "What he'd fill for you", x => Fills(x.Asset), 200, style: "up"), Rows.Acts<(PartnerRow Team, AssetRow Asset)>(110, x => new[] { For(x.Team.Record.Team.Id, x.Asset.Id) }),
                }, rows, x => x.Asset.Id, (x, _) => Frame.OpenPlayer(x.Asset.Id, Everybody), by: "OVR"), x => x.Asset.Id);
            }
            var teams = p.Teams.Where(t => !t.Mine && (t.Needs.Count > 0 || t.Note != "" || t.Block.Any(a => a.Player == null))).ToList();
            if (teams.Count == 0) return;
            sheet.Text("What they're looking for", "side-title in spaced");
            Listed(sheet, new DataTable<PartnerRow>("wanting", new List<Column<PartnerRow>>
            {
                Cells.Team<PartnerRow>("Team", t => t.Record.Team, 180), new Column<PartnerRow> { Title = "Looking for", Width = 560, Left = true, Text = t => t.Needs.Count == 0 ? "–" : string.Join(", ", t.Needs.Select(n => n.ToLowerInvariant())).Replace("draft picks", "picks") },
                Cells.Written<PartnerRow>("Shopping", "", t => t.Block.Count(a => a.Player == null) is var n && n > 0 ? Words.Some(n, "pick") : "", 110), new Column<PartnerRow> { Title = "Note", Width = 560, Left = true, Text = t => t.Note },
                Rows.Acts<PartnerRow>(110, t => new[] { Act("Trade with", () => To(t.Record.Team.Id)) }),
            }, teams, t => "wants " + t.Record.Team.Id, (t, _) => To(t.Record.Team.Id)), t => "wants " + t.Record.Team.Id);
        }

        private static string Fills(AssetRow a) => string.Join(", ", TradesPage.AllNeeds.Where(n => a.FitsWhich.Contains(n.Tag)).Select(n => n.Label));

        /// <summary>One press from anybody's row: he's in a deal with his team.</summary>
        private RowAct For(string teamId, string id) => Act("Trade for", () =>
        {
            Begin(_of!, teamId);
            if (!In(id)) Get.Add(new DealPart(id));
            Turned();
        }, "Put him in a deal with his team");

        // ------------------------------------------------------------------ the standings, and what each team is after

        private void Market(VisualElement sheet) => Listed(sheet, new DataTable<PartnerRow>("partners", new List<Column<PartnerRow>>
        {
            new Column<PartnerRow> { Title = "", Width = 40, By = t => -t.Record.Rank, Text = t => Words.N(t.Record.Rank), Class = _ => "small" }, Cells.Team<PartnerRow>("Team", t => t.Record.Team, 180),
            new Column<PartnerRow> { Title = "Record", Width = 90, Text = t => Words.Record(t.Record) }, Cells.Number<PartnerRow>("PTS", "", t => t.Record.Pts, width: 56, style: "strong"),
            new Column<PartnerRow> { Title = "Goals", Help = "Scored, less let in", Width = 66, By = t => t.Record.Gf - t.Record.Ga, Text = t => Words.Signed(t.Record.Gf - t.Record.Ga), Class = t => Heat.OfGain(t.Record.Gf - t.Record.Ga) },
            new Column<PartnerRow> { Title = "Goal", Help = "What the owner wants from the season", Width = 256, Left = true, ByName = t => t.Goal, Text = t => t.Goal }, new Column<PartnerRow> { Title = "Now", Help = "Whether they'd rather buy or sell", Width = 74, Left = true, ByName = t => t.Way, Text = t => t.Way, Class = _ => "strong" },
            new Column<PartnerRow> { Title = "Looking for", Width = 390, Left = true, Text = t => t.Needs.Count == 0 ? "–" : string.Join(", ", t.Needs.Select(n => n.ToLowerInvariant())) },
            new Column<PartnerRow>
            {
                Title = "On the block", Width = 400, Left = true, By = t => t.Block.Count, Draw = (cell, t) =>
                {
                    var players = t.Block.Where(a => a.Player != null).ToList();
                    if (t.Block.Count == 0) cell.Text("Nobody", "small");
                    foreach (var a in players.Take(2))
                    {
                        cell.Text($"{a.Player!.LastName} {a.Player.Pos}", "cell-plain");
                        cell.Text(Words.N(a.Player.Overall), "block-ovr hot-text " + Heat.Of(a.Player.Overall));
                    }
                    if (t.Block.Count > Math.Min(2, players.Count)) cell.Text(players.Count == 0 ? Words.Some(t.Block.Count, "pick") : $"and {t.Block.Count - Math.Min(2, players.Count)} more", "small");
                },
            },
            Rows.Acts<PartnerRow>(104, t => t.Mine ? new RowAct[0] : new[] { Act("Trade with", () => To(t.Record.Team.Id)) }),
        }, Data.Page.Teams, t => "deal " + t.Record.Team.Id, (t, _) =>
        {
            if (t.Mine) Show(OnBlock);
            else To(t.Record.Team.Id);
        }, marked: t => t.Mine), t => "deal " + t.Record.Team.Id);

        // ------------------------------------------------------------------ finding somebody

        protected override void Refilter()
        {
            if (_view == Looking) Frame.Again();
            else Frame.Redraw();
        }

        private static readonly Dictionary<string, (string Label, double Hi, double Step)> SkaterStats = new Dictionary<string, (string, double, double)>
        {
            ["gp"] = ("Games played", 84, 1), ["g"] = ("Goals", 70, 1), ["a"] = ("Assists", 100, 1), ["p"] = ("Points", 150, 1), ["ppg"] = ("Points a game", 2, 0.05), ["gpg"] = ("Goals a game", 1, 0.05), ["pm"] = ("Plus-minus", 60, 1), ["pim"] = ("Penalty minutes", 200, 2),
            ["sog"] = ("Shots", 400, 5), ["shPct"] = ("Shooting %", 30, 0.5), ["ppp"] = ("Power-play points", 60, 1), ["shp"] = ("Shorthanded goals", 10, 1), ["gwg"] = ("Game-winning goals", 15, 1), ["hits"] = ("Hits", 300, 5), ["blk"] = ("Blocked shots", 250, 5),
            ["toi"] = ("Minutes a game", 30, 0.5), ["foPct"] = ("Faceoff %", 70, 1),
        };
        private static readonly Dictionary<string, (string Label, double Lo, double Hi, double Step)> GoalieStats = new Dictionary<string, (string, double, double, double)>
        {
            ["gp"] = ("Games played", 0, 84, 1), ["gs"] = ("Starts", 0, 84, 1), ["w"] = ("Wins", 0, 60, 1), ["svPct"] = ("Save %", 0.85, 0.95, 0.001), ["gaa"] = ("Goals-against average", 1, 5, 0.05), ["so"] = ("Shutouts", 0, 15, 1),
        };

        private void Look(VisualElement sheet)
        {
            var (q, p) = (_ask, Data.Page);
            var only = q.Pos.Count > 0 && q.Pos.All(x => x == "G");
            var (skaters, goalies) = (!only, q.Pos.Count == 0 || q.Pos.Contains("G"));
            var bar = new FilterBar(Frame, Filtered);
            foreach (var pos in new[] { "C", "LW", "RW", "D", "G" })
                bar.Toggle(pos, q.Pos.Contains(pos), on =>
                {
                    if (on) q.Pos.Add(pos);
                    else q.Pos.Remove(pos);
                });
            bar.Toggle("Can play there", q.CanPlay, v => q.CanPlay = v, "Those who can play the position too, not only those listed at it");
            bar.Many("Type", p.Types.Where(t => q.Pos.Count == 0 || q.Pos.Any(x => (x is "G" or "D" ? x : "F") == t.Of)).GroupBy(t => t.Name).Select(g => (g.Key, g.Key, g.First().Of switch { "G" => "Goalies", "D" => "Defense", _ => "Forwards" })).ToList(), q.Types, "All");
            bar.One("Shoots", new[] { ("Either", ""), ("Left", "L"), ("Right", "R") }, q.Shoots, v => q.Shoots = v);
            bar.Name(q.Text, v => q.Text = v);
            bar.Toggle("Main roster", q.Main, v => q.Main = v, usual: true);
            bar.Toggle("Farm", q.Farm, v => q.Farm = v, usual: true);
            bar.Toggle("Unsigned prospects", q.Unsigned, v => q.Unsigned = v);
            bar.Range("Age", q.Age, 17, 45);
            bar.Range("Overall", q.Overall, 40, 95);
            bar.Range("Potential", q.Ceiling, 0, TargetAsk.Grades.Count - 1, 1, FilterBar.Grade, "Your scouts' grade for his ceiling.");
            bar.Range("Value", q.Value, 0, 800, 10, null, "What he's worth around the league. About 600 is a star to build a team on.");
            bar.Range("Salary", q.Salary, 0, 16_000_000, 250_000, Words.Money);
            bar.Range("Years left", q.Years, 1, 8);
            bar.Range("Overall change", q.Change, -10, 10, 1, Words.Signed, "Since the end of last season.");
            bar.One("Contract", new[] { ("Any", ""), ("Becomes unrestricted", "UFA"), ("Becomes restricted", "RFA"), ("On an entry-level deal", "ELC"), ("Unsigned", "unsigned") }, q.Contract, v => q.Contract = v);
            bar.One("Health", FilterBar.Healths, q.Health, v => q.Health = v);
            bar.Many("Teams", p.Teams.Where(t => !t.Mine).Select(t => t.Record.Team).OrderBy(t => t.City, StringComparer.Ordinal).Select(t => (t.Id, $"{t.City} {t.Name}", "")).ToList(), q.Teams, "All");
            bar.Many("Their plans", new[] { ("contend", "Contending", ""), ("balanced", "Balanced", ""), ("rebuild", "Rebuilding", "") }, q.Ways, "Any");
            bar.Many("Traits", TradesPage.AllTraits.Where(t => t.Goalie ? goalies : skaters).Select(t => (t.Id, t.Label, t.Goalie ? "Goalies" : "Skaters")).ToList(), q.Traits, "Any");
            bar.Toggle("On their block", q.OnBlock, v => q.OnBlock = v);
            bar.Toggle("Fits my needs", q.Fits, v => q.Fits = v, "Fills one of the needs on your trade block");
            bar.Toggle("Fits my cap room", q.Affordable, v => q.Affordable = v, $"At most {Words.Money(p.Room)} against the {Words.Season(p.Season)} cap");

            Span Stat(string key) => q.Stats.TryGetValue(key, out var s) ? s : q.Stats[key] = new Span();
            Span Rating(int key) => q.Ratings.TryGetValue(key, out var s) ? s : q.Ratings[key] = new Span();
            static string Fine(double v) => v.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
            var stats = new List<FilterBar.Scale>();
            if (skaters) stats.AddRange(SkaterStats.Select(s => new FilterBar.Scale { Label = s.Value.Label, Span = Stat(s.Key), Lo = s.Key == "pm" ? -60 : 0, Hi = s.Value.Hi, Step = s.Value.Step, Say = Fine }));
            if (only || q.Pos.Contains("G"))
                stats.AddRange(GoalieStats.Where(s => only || s.Key != "gp").Select(s => new FilterBar.Scale { Label = s.Value.Label, Span = Stat(s.Key), Lo = s.Value.Lo, Hi = s.Value.Hi, Step = s.Value.Step, Say = s.Key == "svPct" ? v => Words.Pct(v) : Fine }));
            bar.Ranges("Game stats", stats, panel => panel.Pick("From", new[] { "This season, or the last", "This season only", "Last season" }, q.Season == "current" ? 1 : q.Season == "last" ? 2 : 0, i =>
            {
                q.Season = i switch { 1 => "current", 2 => "last", _ => "recent" };
                Filtered();
            }));
            var ratings = new List<FilterBar.Scale>();
            if (skaters) ratings.AddRange(Words.SkaterLong.Select((label, i) => new FilterBar.Scale { Label = label, Span = Rating(i), Lo = 20, Hi = 99 }));
            if (goalies) ratings.AddRange(Words.GoalieLong.Select((label, i) => new FilterBar.Scale { Label = label, Span = Rating(10 + i), Lo = 20, Hi = 99 }));
            ratings.Add(new FilterBar.Scale { Label = "Height", Span = q.Height, Lo = 66, Hi = 82, Say = Words.Height });
            ratings.Add(new FilterBar.Scale { Label = "Weight, pounds", Span = q.Weight, Lo = 150, Hi = 260 });
            ratings.Add(new FilterBar.Scale { Label = "Coachability", Span = q.Coaching, Lo = 0, Hi = 100 });
            bar.Ranges("Ratings and size", ratings);
            bar.Clear(() => _ask = new TargetAsk());
            sheet.Add(bar);
        }

        private void Targets(VisualElement sheet)
        {
            Look(sheet);
            var found = Data.Targets!;
            sheet.Text($"{Words.Some(found.Count, "player")} found. Stats are from {_ask.Season switch { "current" => "this season", "last" => "last season", _ => "this season, or the last for those who haven't played yet" }}.", "deal-asked");
            if (found.Count == 0)
            {
                sheet.Text("Nobody like that. Widen a range, or clear a filter.", "dim");
                return;
            }
            var only = _ask.Pos.Count > 0 && _ask.Pos.All(x => x == "G");
            PlayerInfo Of(AssetRow a) => a.Player!;
            var columns = new List<Column<AssetRow>>
            {
                Cells.Team<AssetRow>("Team", a => Of(a).Team, 146), Cells.Name<AssetRow>(Of, 200),
                new Column<AssetRow>
                {
                    Title = "", Width = 120, Left = true, By = a => (a.OnBlock ? 2 : 0) + (a.Fits ? 1 : 0), Draw = (cell, a) =>
                    {
                        if (a.OnBlock) cell.Add(new Label("Block") { tooltip = "On their trade block" }, "on-block");
                        if (a.Fits) cell.Add(new Label("Fits") { tooltip = $"You want: {Fills(a).ToLowerInvariant()}" }, "on-block fits");
                        if (a.Prospect || Of(a).Farm) cell.Text(a.Prospect ? "Prospect" : "Farm", "deal-soft");
                    },
                },
                Cells.Pos<AssetRow>(Of), Cells.Written<AssetRow>("Type", "The kind of player he is", a => Words.Style(Of(a)), 112, 3),
                Cells.Written<AssetRow>("Shot", "The side he shoots or catches from", a => Of(a).Shoots, 44, 5), Cells.Number<AssetRow>("Ht", "Height", a => Of(a).Height, a => Words.Height(Of(a).Height), 52, 5), Cells.Number<AssetRow>("Wt", "Weight, in pounds", a => Of(a).Weight, width: 46, spare: 5),
                Cells.Traits<AssetRow>(Of, 4), Cells.Age<AssetRow>(Of), Cells.Overall<AssetRow>(Of), Cells.Potential<AssetRow>(Of), Cells.Number<AssetRow>("Value", "What he's worth around the league. About 600 is a star to build a team on", a => a.Value, width: 58, style: "strong"),
                Cells.Salary<AssetRow>(Of), Cells.Number<AssetRow>("Yrs", "Seasons left on his contract, with this one", a => Of(a).YearsLeft, a => Of(a).Salary == null ? "–" : Words.N(Of(a).YearsLeft), 38), Expiry(),
            };
            columns.Find(c => c.Title == "Pos")!.Width = 66;
            columns.Find(c => c.Title == "Salary")!.Width = 74;
            // (Goalies among skaters have their own numbers under the same headings, as each one's help says.)
            Column<AssetRow> S(string title, string help, Func<PlayerInfo, double?> by, Func<PlayerInfo, double, string> say, int width = 44, string style = "") => new Column<AssetRow>
            {
                Title = title, Help = help, Width = width, Class = _ => style, By = a => by(Of(a)) ?? Cells.None, Text = a => by(Of(a)) is double v ? say(Of(a), v) : "–",
            };
            static string Whole(PlayerInfo p, double v) => Words.N(v);
            columns.Add(S("GP", "Games", p => p.Skater?.Gp ?? p.GoalieStats?.Gp, Whole));
            if (only)
                columns.AddRange(new[]
                {
                    S("W", "Wins", p => p.GoalieStats?.W, Whole), S("SV%", "Save percentage", p => p.GoalieStats?.SavePct, (_, v) => Words.Pct(v), 56, "strong"), S("GAA", "Goals against a game", p => p.GoalieStats?.Average, (_, v) => Words.Average(v), 56), S("SO", "Shutouts", p => p.GoalieStats?.So, Whole),
                });
            else
                columns.AddRange(new[]
                {
                    S("G", "Goals. A goalie's wins", p => p.Goalie ? p.GoalieStats?.W : p.Skater?.G, (p, v) => p.Goalie ? $"{Words.N(v)}W" : Words.N(v)), S("A", "Assists. A goalie's save percentage", p => p.Goalie ? p.GoalieStats?.SavePct : p.Skater?.A, (p, v) => p.Goalie ? Words.Pct(v) : Words.N(v), 48),
                    S("P", "Points. A goalie's goals against a game", p => p.Goalie ? p.GoalieStats?.Average : p.Skater?.P, (p, v) => p.Goalie ? Words.Average(v) : Words.N(v), 48, "strong"),
                    S("P/GP", "Points a game", p => p.Skater is { Gp: > 0 } s ? s.P / s.Gp : (double?)null, (_, v) => Words.Average(v), 50), S("+/−", "Goals for less goals against at even strength", p => p.Skater?.Pm, (_, v) => Words.Signed(v), 46),
                    S("TOI", "Ice time a game", p => p.Skater?.PerGame, (_, v) => Words.Time(v), 56),
                });
            columns.Add(Rows.Acts<AssetRow>(92, a => new[] { For(Of(a).Team!.Id, a.Id) }));
            Listed(sheet, new DataTable<AssetRow>("targets", columns, found, a => a.Id, (a, _) => Frame.OpenPlayer(a.Id, Everybody), by: "Value"), a => a.Id);
        }
    }
}
