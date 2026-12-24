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

    /// <summary>Making a deal, the offers there are, who wants what, and finding somebody to trade for.</summary>
    public sealed class TradesScreen : LeaguePage<TradesData>
    {
        public static readonly string[] Views = { "The deal", "Offers", "Who wants what", "Find a player" };
        private static int _view;
        private static ILeague? _of;

        // The deal on the table. It stays there while other pages are looked at.
        private static string? _with;
        private static readonly List<DealPart> Give = new List<DealPart>(), Get = new List<DealPart>();
        private static readonly TargetAsk Ask_ = new TargetAsk();

        private DealCheck? _check;
        private VisualElement? _middle;
        private DataTable<AssetRow>? _mine, _theirs;
        private Action<int>? _sort;

        public override string Title => "Trades";
        public override string Tab => "Trades";
        public override bool Turns => true;
        public override void Turn(int by) => Show(Mathf.Clamp(_view + by, 0, Views.Length - 1));
        public override string Press => _view switch { 0 => "Put in or take out", 1 => "Open it", 2 => "Deal with them", _ => "Ask about him" };
        public override string? Option => _view switch { 0 => "What would do it?", 1 => "Your trade block", 3 => "Who to look for", _ => null };
        public override string? Steps => _view == 0 ? "Another team" : null;
        public override bool Sorts => _view != 1;
        public override void Sort(int by) => _sort?.Invoke(by);

        /// <summary>Start a deal with a team, for a pick of theirs, say.</summary>
        internal static TradesScreen With(ILeague league, string teamId)
        {
            Begin(league, teamId);
            _view = 0;
            return new TradesScreen();
        }

        /// <summary>Start a deal for one of another team's men.</summary>
        internal static TradesScreen For(ILeague league, string teamId, string playerId)
        {
            Begin(league, teamId);
            Get.Add(new DealPart(playerId));
            _view = 0;
            return new TradesScreen();
        }

        private static void Begin(ILeague league, string? teamId)
        {
            (_of, _with) = (league, teamId);
            Give.Clear();
            Get.Clear();
        }

        protected override async Task<TradesData> Read(ILeague league)
        {
            if (!ReferenceEquals(_of, league)) Begin(league, null);
            var (view, ask) = (_view, Ask_);
            var d = new TradesData { Page = await league.TradeCenter().ConfigureAwait(false) };
            if (view == 0)
            {
                _with ??= d.Page.Teams.Where(t => !t.Mine).OrderBy(t => t.Record.Team.City, StringComparer.Ordinal).First().Record.Team.Id;
                d.Table = await league.DealTable(_with).ConfigureAwait(false);
            }
            if (view == 3) d.Targets = await league.TradeTargets(ask).ConfigureAwait(false);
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
                yield return (Words.Money(p.Room), "cap room", p.Room < 0);
                if (p.Closed != null) yield return (p.Closed, "", true);
                else if (p.DaysToDeadline is double d) yield return d == 0 ? ("Today", "is the deadline", true) : (Words.Some(d, "day"), "to the deadline", d <= 7);
                if (_view == 0) yield return ($"{p.Shared} of {Words.N(TradesPage.SharedMost)}", "salaries shared", false);
                else if (p.Offers.Count > 0) yield return (Words.Some(p.Offers.Count, "offer"), "waiting", false);
            }
        }

        internal override void Draw(VisualElement into)
        {
            _sort = null;
            // (What this view needs is still being asked for.)
            var ready = _view switch { 0 => Data.Table != null, 3 => Data.Targets != null, _ => true };
            if (_view == 0)
            {
                Deal(into, ready);
                return;
            }
            var page = into.Box("two-sheets");
            var sheet = page.Box("roster");
            var bar = sheet.Views(Views, _view, Show);
            if (Option != null) bar.Option(Option, Opt);
            if (!ready) return;
            if (_view == 1) Offers(sheet, page.Box("roster side-sheet pad"));
            else if (_view == 2) Market(sheet);
            else Targets(sheet);
        }

        // ------------------------------------------------------------------ the deal

        private static List<DealPart> Half(bool mine) => mine ? Give : Get;
        private static bool In(string id) => Give.Concat(Get).Any(p => p.Id == id);
        private AssetRow? Row(string id) => Data.Table!.Mine.Assets.Concat(Data.Table.Theirs.Assets).FirstOrDefault(a => a.Id == id);

        private void Deal(VisualElement into, bool ready)
        {
            var top = into.Box("roster deal-top");
            top.Views(Views, 0, Show).Option(Option!, Opt);
            if (!ready) return;
            // (Somebody in it has been traded or let go since.)
            Give.RemoveAll(p => Data.Table!.Mine.Assets.All(a => a.Id != p.Id));
            Get.RemoveAll(p => Data.Table!.Theirs.Assets.All(a => a.Id != p.Id));
            var page = into.Box("two-sheets deal");
            _mine = Side(page.Box("roster deal-side"), Data.Table!.Mine, true);
            _middle = page.Box("roster deal-mid pad");
            _theirs = Side(page.Box("roster deal-side"), Data.Table.Theirs, false);
            _sort = by => (_theirs.Contains(Frame.Root.panel?.focusController?.focusedElement as VisualElement) ? _theirs : _mine).SortNext(by);
            Weigh(); // (what they said was about the deal before)
            Middle();
        }

        private DataTable<AssetRow> Side(VisualElement sheet, DealSide side, bool mine)
        {
            var head = mine ? sheet.Box("deal-club") : sheet.Press("", Choose, "deal-club opens");
            head.name = mine ? "" : "other team";
            head.Logo(side.Record.Team, "crest-game");
            var words = head.Box("rail-words");
            words.Text(mine ? side.Record.Team.City : $"{side.Record.Team.City} {side.Record.Team.Name}", "strong");
            var wants = side.Needs.Count == 0 ? "" : $" Want: {string.Join(", ", side.Needs.Select(n => n.ToLowerInvariant()))}.";
            words.Text(mine ? $"{Words.Some(side.Assets.Count(a => a.Player != null && !a.Prospect), "player")}, {Words.Some(side.Assets.Count(a => a.Prospect), "prospect")}, {Words.Some(side.Assets.Count(a => a.Player == null), "pick")}"
                : $"{Words.Record(side.Record)}. {side.Way switch { "Buying" => "Buying.", "Selling" => "Selling.", _ => "" }}{wants}", "deal-wants");
            if (!mine) head.Text("Change", "deal-change");
            Column<AssetRow> P(Column<AssetRow> c, int width)
            {
                c.Width = width;
                return Cells.Over<AssetRow, AssetRow>(c, a => a.Player == null ? null : a);
            }
            var table = new DataTable<AssetRow>("deal", new List<Column<AssetRow>>
            {
                new Column<AssetRow>
                {
                    Title = "Name", Width = 184, Left = true, ByName = a => a.Player is { } p ? $"0{p.LastName}" : $"1{a.Id}", Draw = (cell, a) =>
                    {
                        if (In(a.Id)) cell.Add(new Heat.Tick { tooltip = "In the deal" }, "tick");
                        cell.Text(a.Player != null ? a.Player.Name : a.From == side.Record.Team.City ? a.Label : $"{a.Label.Replace(" round", "")}, {a.From}", "cell-name");
                        if (a.Fits) cell.Add(new Label("•") { tooltip = mine ? "He'd fill something they need" : "He'd fill something you need" }, "fits-dot");
                    },
                },
                new Column<AssetRow> { Title = "Pos", Width = 62, Left = true, ByName = a => a.Player?.Pos ?? "~", Text = a => a.Player?.Positions ?? "Pick" },
                P(Cells.Age<AssetRow>(a => a.Player!), 38), P(Cells.Overall<AssetRow>(a => a.Player!), 82), P(Cells.Potential<AssetRow>(a => a.Player!), 46), P(Cells.Salary<AssetRow>(a => a.Player!), 72),
                P(Cells.Number<AssetRow>("Yrs", "Seasons left on his contract, with this one", a => a.Player!.YearsLeft, a => a.Player!.Salary == null ? "" : Words.N(a.Player.YearsLeft)), 32),
                Cells.Number<AssetRow>("Value", "What he's worth around the league", a => a.Value, width: 52, style: "strong"),
            }, side.Assets, a => a.Id, (a, _) => Toggle(a, mine), marked: a => In(a.Id), by: "Value");
            sheet.Add(new ScrollView(ScrollViewMode.Vertical) { horizontalScrollerVisibility = ScrollerVisibility.Hidden }, "deal-list").contentContainer.Add(table);
            if (side.Assets.Any(a => a.Fits)) sheet.Text($"• fills a need for {(mine ? "them" : "you")}", "dim deal-key");
            return table;
        }

        private void Toggle(AssetRow a, bool mine)
        {
            var half = Half(mine);
            if (half.RemoveAll(p => p.Id == a.Id) == 0) half.Add(new DealPart(a.Id));
            Changed(a.Id);
        }

        private void Changed(string? at = null)
        {
            if (at != null) At = at;
            Frame.Reframe();
        }

        /// <summary>Ask what they'd say to it as it stands.</summary>
        private void Weigh()
        {
            _check = null;
            if (Give.Count + Get.Count == 0) return;
            var (with, key) = (_with!, Key());
            var asked = Frame.League.CheckDeal(with, Give.ToList(), Get.ToList());
            Frame.Do(asked, () =>
            {
                if (Frame.Page != this || _with != with || Key() != key) return;
                _check = asked.Result;
                Middle();
            });
        }

        private static string Key() => string.Join("|", Give.Concat(new[] { new DealPart("-") }).Concat(Get).Select(p => $"{p.Id} {p.Kept}"));

        private void Middle()
        {
            var m = _middle!;
            var at = (Frame.Root.panel?.focusController?.focusedElement as Button) is { } f && m.Contains(f) ? f.name : null;
            m.Clear();
            double Part(string title, List<DealPart> half, bool mine)
            {
                var total = half.Sum(p => Row(p.Id)?.Value ?? 0);
                var head = m.Box("deal-head");
                head.Text(title, "strong");
                head.Text("Total value", "deal-soft");
                head.Text(Words.N(total), "deal-total");
                foreach (var p in half.ToList())
                {
                    if (Row(p.Id) is not { } a) continue;
                    var row = m.Press("", () => Toggle(a, mine), "deal-part opens");
                    row.name = "in " + a.Id;
                    row.tooltip = "Take it out";
                    if (a.Player is { } man) Frame.Portrait(row.Box("deal-face"), man);
                    var words = row.Box("deal-words");
                    words.Text(a.Player?.Name ?? a.Label, "strong");
                    words.Text(a.Player is { } q ? $"{q.Positions}, {Words.N(q.Age)}, {Words.N(q.Overall)} overall. {(q.Salary is double s ? $"{Words.Money(s)}, {Words.Some(q.YearsLeft, "year")}" : "Unsigned")}" : a.From == Side(mine).Record.Team.City ? "Their own pick" : $"{a.From}'s pick", "deal-soft");
                    row.Text(Words.N(a.Value), "deal-value");
                    if (a.Player is { Salary: { }, YearsLeft: > 0 } && !a.Prospect)
                    {
                        var kept = m.Press($"{(mine ? "You" : "They")} keep paying {Words.N(p.Kept * 100)}% of his salary", () =>
                        {
                            half[half.FindIndex(x => x.Id == p.Id)] = new DealPart(p.Id, p.Kept >= TradesPage.KeptMost - 0.01 ? 0 : p.Kept + 0.1);
                            At = null;
                            Weigh(); // (what they said was about the deal before)
                            Middle();
                        }, "deal-kept opens" + (p.Kept > 0 ? " on" : ""));
                        kept.name = "kept " + a.Id;
                    }
                }
                if (half.Count == 0) m.Text(mine ? "Add players, prospects or picks from your list" : "Add what you want from theirs", "deal-none");
                return total;
            }
            DealSide Side(bool mine) => mine ? Data.Table!.Mine : Data.Table!.Theirs;
            var give = Part("You give", Give, true);
            var get = Part("You get", Get, false);
            if (give + get > 0)
            {
                var bar = m.Box("deal-scale");
                bar.Box("deal-ours").style.flexGrow = (float)Math.Max(1, give);
                bar.Box("deal-others").style.flexGrow = (float)Math.Max(1, get);
                m.Text(Math.Abs(get - give) < 1 ? "Even" : $"{Words.N(Math.Abs(get - give))} in {(get > give ? "your" : "their")} favor", "deal-favor");
            }
            m.Box("apart");
            if (_check is { } c)
            {
                void Line(string what, (double Now, double After) x, Func<double, string> say, bool more = true)
                {
                    var line = m.Box("deal-line");
                    line.Text(what, "deal-what");
                    line.Text(say(x.Now), "deal-now");
                    line.Text(say(x.After), "deal-after " + (Math.Abs(x.After - x.Now) < 0.05 || !more ? "" : x.After > x.Now ? "up" : "down"));
                }
                var head = m.Box("deal-line deal-lines");
                head.Text("", "deal-what");
                head.Text("Now", "deal-now");
                head.Text("After", "deal-now");
                static string One(double v) => v.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
                Line("Your cap room", c.Room, Words.Money, false);
                Line("Theirs", c.TheirRoom, Words.Money, false);
                Line("Your forwards", c.Forwards, One);
                Line("Your defense", c.Defense, One);
                Line("Healthy players", c.Healthy, Words.N, false);
                var say = m.Box("deal-says " + (c.Problem != null ? "no" : c.Yes == true ? "yes" : ""));
                say.Text(c.Problem != null ? "It can't be done" : c.Yes == null ? "It's up to their manager" : c.Yes.Value ? "They'd say yes" : c.Near >= 0.85 ? "They'd say no, but it's close" : "They'd say no", "strong");
                say.Text(c.Problem ?? (c.Yes == null ? "He'll see it in his inbox." : c.Reason), "deal-soft wrap");
                if (c.Yes != null) say.Box("bar").Box("bar-fill " + (c.Yes.Value ? "hot-5" : c.Near >= 0.85 ? "hot-3" : "hot-1")).style.width = Length.Percent((float)c.Near * 100);
            }
            var foot = m.Box("side-foot deal-foot");
            var clear = foot.Press("Start over", () =>
            {
                Begin(_of!, _with);
                Changed();
            }, "solid");
            clear.name = "start over";
            clear.SetEnabled(Give.Count + Get.Count > 0);
            var send = foot.Press("Send the offer", Send, "solid" + (_check?.Yes == true ? " first" : ""));
            send.name = "send";
            send.SetEnabled(_check is { Problem: null });
            if (at != null) m.Query<Button>().ToList().Find(b => b.name == at)?.Focus();
        }

        private void Send()
        {
            string Names(List<DealPart> half) => half.Count == 0 ? "nothing" : string.Join(", ", half.Select(p => Row(p.Id)?.Player?.Name ?? Row(p.Id)?.Label ?? ""));
            var them = Data.Table!.Theirs.Record.Team.City;
            Frame.Sure($"Offer this to {them}?", $"You give {Names(Give)}. You get {Names(Get)}.", "Send it", () =>
            {
                var asked = Frame.League.OfferDeal(_with!, Give.ToList(), Get.ToList());
                Frame.Do(asked, () =>
                {
                    Told(asked.Result, them);
                    if (asked.Result.Status is "completed" or "pending" or "awaiting-approval") Begin(_of!, _with);
                });
            });
        }

        private void Told(DealRow t, string them) => Frame.Say(t.Status switch
        {
            "completed" => $"It's a deal with {them}.", "rejected" => $"{them} said no. {t.Note}", "pending" => $"Sent to {them}. They'll answer in their own time.", "awaiting-approval" => "They said yes. The commissioner has to approve it.", _ => t.Note,
        });

        public override void Step(int by)
        {
            var teams = Data.Page.Teams.Where(t => !t.Mine).Select(t => t.Record.Team).OrderBy(t => t.City, StringComparer.Ordinal).ToList();
            var i = teams.FindIndex(t => t.Id == _with);
            With(teams[(i + by + teams.Count) % teams.Count].Id);
        }

        private void With(string teamId)
        {
            // (What you'd give stays on the table.)
            _with = teamId;
            Get.Clear();
            (_view, At, Scroll) = (0, null, Vector2.zero);
            Frame.Again();
        }

        private void Choose()
        {
            var panel = Frame.OpenAsk("Who to deal with");
            var list = panel.Add(new ScrollView(ScrollViewMode.Vertical) { horizontalScrollerVisibility = ScrollerVisibility.Hidden }, "plan-list").contentContainer.Box("team-picks");
            foreach (var t in Data.Page.Teams.Where(t => !t.Mine).OrderBy(t => t.Record.Team.City, StringComparer.Ordinal))
            {
                var b = list.Press("", () =>
                {
                    Frame.Shut();
                    With(t.Record.Team.Id);
                }, "team-pick opens");
                b.name = "with " + t.Record.Team.Id;
                b.Logo(t.Record.Team, "crest-row");
                b.Text(t.Record.Team.City, "strong");
                b.Text(t.Way, "deal-soft");
            }
            Frame.LandOn("with " + _with);
        }

        public override void Opt()
        {
            if (_view == 1) Block();
            else if (_view == 3) Look();
            else if (_view == 0 && Data.Table != null)
            {
                if (Get.Count == 0)
                {
                    Frame.Say("Put in what you want from them first.");
                    return;
                }
                if (_check?.Yes == true)
                {
                    Frame.Say("They'd take it as it is.");
                    return;
                }
                var asked = Frame.League.WhatWouldDoIt(_with!, Give.ToList(), Get.ToList());
                Frame.Do(asked, () =>
                {
                    if (asked.Result.Count == 0) Frame.Say("Nothing small would do it. They'd want one of your best.");
                    else
                        Frame.Sure("What would do it", $"They'd say yes if you added {string.Join(" and ", asked.Result.Select(a => a.Player is { } p ? $"{p.Name} ({p.Pos}, {Words.N(p.Overall)})" : $"your {a.Label}{(a.From == Data.Page.Team.City ? "" : $" from {a.From}")}"))}.", "Put it in", () =>
                        {
                            Give.AddRange(asked.Result.Select(a => new DealPart(a.Id)));
                            Changed();
                        });
                });
            }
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
                if (i < xs.Count - 1) line.Text("and", "deal-soft");
            }
            if (total) line.Text($"(value {Words.N(xs.Sum(x => x.Value))})", "deal-soft");
        }

        private void Offers(VisualElement sheet, VisualElement side)
        {
            var body = sheet.Box("offers");
            void Offer(DealRow t, bool ours)
            {
                var them = ours ? t.To : t.From;
                var b = body.Press("", () => Answer(t, ours), "offer opens" + (ours ? "" : " first"));
                b.name = "offer " + t.Id;
                var head = b.Box("offer-head");
                head.Logo(them, "crest-row");
                head.Text($"{them.City} {them.Name}", "strong");
                head.Box("apart");
                if (t.DaysLeft is double d) head.Text(d <= 1 ? "Last day" : $"{Words.N(d)} days left", "strong");
                if (t.Pitch != "") b.Text($"“{t.Pitch}”", "deal-soft wrap");
                Things(b, "You'd get", ours ? t.Get : t.Give);
                Things(b, "You'd give", ours ? t.Give : t.Get);
            }
            body.Text("For you", "section");
            foreach (var t in Data.Page.Offers) Offer(t, false);
            if (Data.Page.Offers.Count == 0) body.Text(Data.Page.Closed ?? "None just now. Teams call when they see something they like.", "who-text");
            body.Text("Yours, waiting for an answer", "section spaced");
            foreach (var t in Data.Page.Sent) Offer(t, true);
            if (Data.Page.Sent.Count == 0) body.Text("None. Teams run by the computer answer at once.", "who-text");
            body.Text("Before", "section spaced");
            if (Data.Page.Before.Count == 0) body.Text("Nothing yet.", "who-text");
            foreach (var t in Data.Page.Before)
            {
                var ours = t.From.Id == Data.Page.Team.Id;
                var row = body.Box("offer done");
                var head = row.Box("offer-head");
                head.Text(ours ? t.To.City : t.From.City, "strong");
                head.Text(Words.Date(t.Season, t.Day), "deal-soft");
                head.Box("apart");
                head.Text(t.Status switch { "completed" => "Done", "rejected" => ours ? "They said no" : "You said no", "withdrawn" => ours ? "Taken back" : "They took it back", "expired" => "Ran out", "invalid" => "Fell through", "vetoed" => "Vetoed", _ => Words.First(t.Status) }, "strong " + (t.Status == "completed" ? "up" : ""));
                Things(row, "Get", ours ? t.Get : t.Give, false);
                Things(row, "Give", ours ? t.Give : t.Get, false);
            }

            side.Text("Your trade block", "side-title");
            side.Text(Data.Page.Block.Count == 0 && Data.Page.Needs.Count == 0 ? "Nobody's on it, and you're not asking for anything. Other teams look at it when they think of offers." : "Other teams look at it when they think of offers.", "who-text");
            if (Data.Page.Block.Count > 0) Things(side, "", Data.Page.Block, false);
            side.Said("What you need", Data.Page.Needs.Count == 0 ? "Not said" : string.Join(", ", Data.Page.Needs.Select(n => TradesPage.AllNeeds.First(x => x.Tag == n).Label)));
            if (Data.Page.Note != "") side.Text($"“{Data.Page.Note}”", "who-text");
            side.Text("Trades around the league", "side-title spaced");
            if (Data.Page.League.Count == 0) side.Text("None yet this season.", "who-text");
            foreach (var t in Data.Page.League.Take(12))
            {
                side.Text(Words.Date(t.Season, t.Day), "books-head");
                Things(side, $"{t.From.City} get", t.Get, false);
                Things(side, $"{t.To.City} get", t.Give, false);
            }
        }

        private void Answer(DealRow t, bool ours)
        {
            var them = ours ? t.To : t.From;
            var panel = Frame.OpenAsk(ours ? $"Your offer to {them.City}" : $"{them.City}'s offer");
            panel.AddToClassList("wide");
            if (t.Pitch != "") panel.Text($"“{t.Pitch}”", "ask-words");
            foreach (var (words, xs) in new[] { ("You'd get", ours ? t.Get : t.Give), ("You'd give", ours ? t.Give : t.Get) })
            {
                panel.Text($"{words}, value {Words.N(xs.Sum(x => x.Value))}", "section");
                var players = xs.Where(x => x.Player != null).ToList();
                if (players.Count > 0)
                    panel.Add(new DataTable<AssetRow>("offered", new List<Column<AssetRow>>
                    {
                        Cells.Name<AssetRow>(a => a.Player!, 230), Cells.Pos<AssetRow>(a => a.Player!), Cells.Age<AssetRow>(a => a.Player!), Cells.Overall<AssetRow>(a => a.Player!), Cells.Potential<AssetRow>(a => a.Player!),
                        Cells.Salary<AssetRow>(a => a.Player!), Cells.Years<AssetRow>(a => a.Player!), Cells.Number<AssetRow>("Value", "", a => a.Value, width: 70, style: "strong"),
                    }, players, a => "see " + a.Id, (a, _) => Frame.OpenPlayer(a.Id)));
                foreach (var a in xs.Where(x => x.Player == null)) panel.Said($"{a.Label} ({a.From})", Words.N(a.Value));
            }
            var foot = panel.Box("ask-foot");
            foot.Press("Close", () => Frame.Shut(), "solid").name = "close";
            if (ours)
                foot.Press("Take it back", () =>
                {
                    Frame.Shut();
                    Frame.Do(Frame.League.WithdrawDeal(t.Id));
                }, "solid").name = "withdraw";
            else
            {
                foot.Press("Say no", () => Reply(t, false), "solid").name = "no";
                foot.Press("Change it", () =>
                {
                    Frame.Shut();
                    Begin(_of!, them.Id);
                    Give.AddRange(t.Get.Select(a => new DealPart(a.Id)));
                    Get.AddRange(t.Give.Select(a => new DealPart(a.Id)));
                    Show(0);
                }, "solid").name = "change";
                foot.Press("Take it", () => Reply(t, true), "solid first").name = "take";
            }
            Frame.LandOn(ours ? "close" : "take");
        }

        private void Reply(DealRow t, bool yes)
        {
            Frame.Shut();
            At = null;
            var asked = Frame.League.AnswerDeal(t.Id, yes);
            Frame.Do(asked, () => Frame.Say(yes ? asked.Result.Status == "completed" ? $"It's a deal with {t.From.City}." : asked.Result.Note : $"You said no to {t.From.City}."));
        }

        /// <summary>Who and what is up, and what's wanted for it.</summary>
        private void Block()
        {
            var asked = Frame.League.DealTable(_with ?? Data.Page.Teams.First(t => !t.Mine).Record.Team.Id);
            Frame.Do(asked, () =>
            {
                var up = new HashSet<string>(Data.Page.Block.Select(a => a.Id));
                var needs = new HashSet<string>(Data.Page.Needs);
                var panel = Frame.OpenAsk("Your trade block");
                panel.AddToClassList("wide");
                panel.Text("What you need", "section");
                var wants = panel.Box("needs");
                foreach (var (tag, label) in TradesPage.AllNeeds)
                {
                    Button b = null!;
                    b = wants.Press(label, () =>
                    {
                        if (!needs.Remove(tag)) needs.Add(tag);
                        b.EnableInClassList("first", needs.Contains(tag));
                    }, "solid" + (needs.Contains(tag) ? " first" : ""));
                    b.name = "need " + tag;
                }
                panel.Text("Who and what is up for trade", "section");
                var list = panel.Add(new ScrollView(ScrollViewMode.Vertical) { horizontalScrollerVisibility = ScrollerVisibility.Hidden }, "block-list").contentContainer;
                foreach (var a in asked.Result.Mine.Assets.OrderByDescending(a => a.Value))
                {
                    Button b = null!;
                    b = list.Press("", () =>
                    {
                        if (!up.Remove(a.Id)) up.Add(a.Id);
                        b.EnableInClassList("chosen", up.Contains(a.Id));
                        b.Q<Label>(className: "block-up")!.text = up.Contains(a.Id) ? "On the block" : "";
                    }, "way opens" + (up.Contains(a.Id) ? " chosen" : ""));
                    b.name = "up " + a.Id;
                    b.Text(a.Player?.Name ?? $"{a.Label} ({a.From})", "way-name wide strong");
                    b.Text(up.Contains(a.Id) ? "On the block" : "", "block-up up");
                    var tag = b.Box("way-fit");
                    if (a.Player != null) tag.Tag(a.Player.Overall);
                    b.Text(Words.N(a.Value), "way-worth wide strong");
                }
                var foot = panel.Box("ask-foot");
                foot.Press("Cancel", () => Frame.Shut(), "solid");
                foot.Press("Tell the league", () =>
                {
                    Frame.Shut();
                    Frame.Do(Frame.League.SetTradeBlock(up.ToList(), needs.ToList(), Data.Page.Note));
                }, "solid first").name = "save";
                Frame.LandOn("need C");
            });
        }

        // ------------------------------------------------------------------ who wants what

        private void Market(VisualElement sheet)
        {
            var table = new DataTable<PartnerRow>("partners", new List<Column<PartnerRow>>
            {
                new Column<PartnerRow> { Title = "", Width = 40, By = t => -t.Record.Rank, Text = t => Words.N(t.Record.Rank), Class = _ => "small" }, Cells.Team<PartnerRow>("Team", t => t.Record.Team, 190),
                new Column<PartnerRow> { Title = "Record", Width = 90, Text = t => Words.Record(t.Record) }, Cells.Number<PartnerRow>("PTS", "", t => t.Record.Pts, width: 56, style: "strong"),
                new Column<PartnerRow> { Title = "Goals", Help = "Scored, less let in", Width = 66, By = t => t.Record.Gf - t.Record.Ga, Text = t => Words.Signed(t.Record.Gf - t.Record.Ga), Class = t => Heat.OfGain(t.Record.Gf - t.Record.Ga) },
                new Column<PartnerRow> { Title = "Wants", Help = "What the owner wants from the season", Width = 262, Left = true, ByName = t => t.Goal, Text = t => t.Goal }, new Column<PartnerRow> { Title = "Now", Help = "Whether they'd rather buy or sell", Width = 80, Left = true, ByName = t => t.Way, Text = t => t.Way, Class = _ => "strong" },
                new Column<PartnerRow> { Title = "Looking for", Width = 340, Left = true, Text = t => t.Needs.Count == 0 ? "–" : string.Join(", ", t.Needs.Select(n => n.ToLowerInvariant())) },
                new Column<PartnerRow>
                {
                    Title = "On the block", Width = 480, Left = true, By = t => t.Block.Count, Draw = (cell, t) =>
                    {
                        var players = t.Block.Where(a => a.Player != null).ToList();
                        if (t.Block.Count == 0) cell.Text("Nobody", "small");
                        foreach (var a in players.Take(3))
                        {
                            cell.Text($"{a.Player!.LastName} {a.Player.Pos}", "cell-plain");
                            cell.Text(Words.N(a.Player.Overall), "block-ovr hot-text " + Heat.Of(a.Player.Overall));
                        }
                        if (t.Block.Count > Math.Min(3, players.Count)) cell.Text(players.Count == 0 ? Words.Some(t.Block.Count, "pick") : $"and {t.Block.Count - Math.Min(3, players.Count)} more", "small");
                    },
                },
            }, Data.Page.Teams, t => "deal " + t.Record.Team.Id, (t, _) =>
            {
                if (!t.Mine) With(t.Record.Team.Id);
                else Show(1);
            }, marked: t => t.Mine);
            _sort = table.SortNext;
            sheet.Add(table);
        }

        // ------------------------------------------------------------------ finding somebody

        private void Targets(VisualElement sheet)
        {
            var said = new List<string>();
            if (Ask_.Pos != "") said.Add(Ask_.Pos switch { "C" => "centers", "W" => "wingers", "D" => "defensemen", _ => "goalies" });
            if (Ask_.LeastOverall > 0) said.Add($"{Words.N(Ask_.LeastOverall)} or better");
            if (Ask_.OldestAge < 99) said.Add($"{Words.N(Ask_.OldestAge)} or younger");
            if (Ask_.MostSalary < 1e9) said.Add($"at most {Words.Money(Ask_.MostSalary)}");
            if (Ask_.OnBlock) said.Add("on the block");
            if (Ask_.Fits) said.Add("fills a need");
            if (Ask_.Affordable) said.Add("fits your cap room");
            sheet.Text(said.Count == 0 ? "Everybody on the other teams, the most valuable first" : Words.First(string.Join(", ", said)), "deal-asked");
            var table = new DataTable<AssetRow>("targets", new List<Column<AssetRow>>
            {
                Cells.Name<AssetRow>(a => a.Player!, 260), Cells.Pos<AssetRow>(a => a.Player!), Cells.Age<AssetRow>(a => a.Player!), Cells.Overall<AssetRow>(a => a.Player!), Cells.Potential<AssetRow>(a => a.Player!), Cells.Team<AssetRow>("Team", a => a.Player!.Team, 200),
                new Column<AssetRow> { Title = "Type", Width = 150, Left = true, ByName = a => a.Player!.Archetype, Text = a => Words.First(Words.Style(a.Player!)) },
                new Column<AssetRow> { Title = "GP", Width = 50, By = a => a.Player!.Skater?.Gp ?? a.Player.GoalieStats?.Gp ?? 0, Text = a => Words.N(a.Player!.Skater?.Gp ?? a.Player.GoalieStats?.Gp ?? 0) },
                new Column<AssetRow> { Title = "Points", Help = "This season; a goalie's save percentage", Width = 72, By = a => a.Player!.Skater?.P ?? 0, Text = a => a.Player!.Goalie ? Words.Pct(a.Player.GoalieStats?.SavePct) : Words.N(a.Player.Skater?.P ?? 0) },
                Cells.Salary<AssetRow>(a => a.Player!), Cells.Years<AssetRow>(a => a.Player!), Cells.Number<AssetRow>("Value", "What he's worth around the league", a => a.Value, width: 70, style: "strong"),
                new Column<AssetRow> { Title = "", Width = 210, Left = true, Text = a => a.OnBlock && a.Fits ? "On the block, fits" : a.OnBlock ? "On the block" : a.Fits ? "Fills a need" : a.Prospect ? "Prospect" : "", Class = a => a.OnBlock ? "up" : "small" },
            }, Data.Targets!, a => a.Id, (a, _) =>
            {
                Begin(_of!, a.Player!.Team!.Id);
                Get.Add(new DealPart(a.Id));
                Show(0);
            }, by: "Value");
            _sort = table.SortNext;
            sheet.Add(table);
            if (Data.Targets!.Count == 0) sheet.Text("Nobody like that.", "dim");
        }

        private void Look()
        {
            var panel = Frame.OpenAsk("Who to look for");
            void Pick<TV>(string label, (string Words, TV To)[] options, TV now, Action<TV> set) => panel.Pick(label, options.Select(o => o.Words).ToArray(), Math.Max(0, Array.FindIndex(options, o => Equals(o.To, now))), i =>
            {
                set(options[i].To);
                (At, Scroll) = (null, Vector2.zero);
                Frame.Again();
            });
            Pick("Position", new[] { ("Any", ""), ("C", "C"), ("Wing", "W"), ("D", "D"), ("G", "G") }, Ask_.Pos, v => Ask_.Pos = v);
            Pick("Overall", new[] { ("Any", 0d), ("65 up", 65d), ("70 up", 70d), ("75 up", 75d), ("80 up", 80d) }, Ask_.LeastOverall, v => Ask_.LeastOverall = v);
            Pick("Age", new[] { ("Any", 99d), ("22 or less", 22d), ("25 or less", 25d), ("29 or less", 29d) }, Ask_.OldestAge, v => Ask_.OldestAge = v);
            Pick("Salary", new[] { ("Any", 1e9), ("$1M or less", 1e6), ("$3M or less", 3e6), ("$6M or less", 6e6) }, Ask_.MostSalary, v => Ask_.MostSalary = v);
            Pick("Only", new[] { ("Everybody", 0), ("On the block", 1), ("Who I need", 2), ("I can afford", 3) }, Ask_.OnBlock ? 1 : Ask_.Fits ? 2 : Ask_.Affordable ? 3 : 0, v => (Ask_.OnBlock, Ask_.Fits, Ask_.Affordable) = (v == 1, v == 2, v == 3));
            panel.Box("ask-foot").Press("Done", () => Frame.Shut(), "solid first");
            Frame.LandOn("");
        }
    }
}
