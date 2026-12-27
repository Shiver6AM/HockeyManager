#nullable enable
using System.Collections.Generic;
using System.Linq;
using HockeyGM.Game.Gm;
using HockeyGM.Season;
using UnityEngine;
using UnityEngine.UIElements;

namespace HockeyGM.Game.Pro
{
    /// <summary>What he's paid, what he could be, and what it costs him: his contract talks, his money and his body.</summary>
    public sealed partial class CareerView
    {
        /// <summary>The deal he has said yes to once: there's no going back on the second.</summary>
        private int _signing = -1;
        private bool _staying;

        /// <summary>His contract is up. Every deal has what he can ask of it in its own row.</summary>
        private void DrawOffers(CareerPage d)
        {
            var c = Sheet(1, "talks");
            Who(_head, d);
            var talks = d.Business.Talks;
            c[0].Text(talks?.Stage switch { "open" => "Anybody can call", "restricted" => talks.Filed == true ? "Waiting for the hearing" : "They have the last word", _ => "Your contract is up" }, "home-big");
            if (talks != null)
            {
                var top = c[0].Box("talks-top");
                top.Text(Quotes(talks.Said), "talks-said");
                top.Text($"Day {Words.N(talks.Day)} of {Words.N(talks.Days)}", "talks-day");
            }
            var pay = d.Me.Contract?.Salary;
            c[0].Text($"{(talks?.Stage == "week" && pay is { } was ? $"You made {Words.Money(was)} this year. " : "")}{Speaks(d)}", "home-words");
            var offers = d.Career.Offers ?? new List<CareerOffer>();
            if (_signing >= offers.Count) _signing = -1;
            for (var i = 0; i < offers.Count; i++) Deal(c[0], d, i);
            if (offers.Count == 0) c[0].Text("There's nothing on the table.", "home-big");

            var rest = c[0].Box("talks-rest");
            void Act(string words, string id, System.Action act) => rest.Press(words, act, "solid quiet" + (offers.Count == 0 && id == "sleep" ? " first" : "")).name = id;
            var last = talks != null && talks.Day >= talks.Days;
            Act(!last ? "Sleep on it" : talks!.Stage == "week" ? "Let the week run out" : "Let it run out", "sleep", () => { _signing = -1; Do(League.SleepOnIt()); });
            if (d.CanFile) Act("Let a stranger decide", "file", () => Do(League.FileForArbitration()));
            if (d.CanHoldOut) Act(_staying ? "Press again to stay home" : "Stay home until they pay", "hold out", () =>
            {
                if (_staying = !_staying) Draw();
                else Do(League.HoldOut());
            });
            Summer(c[0], d);
            if (d.CanFile) c[0].Text("Arbitration: on the last day somebody from outside sets your pay for a year or two. You have to sit there while your own team says why it should be less.", "career-clock");
            if (d.CanHoldOut) c[0].Text($"Staying home costs {Words.Money((pay ?? 0) * 0.15)} and the start of the season. Mostly they pay. Not always.", "career-clock");
        }

        private static string Speaks(CareerPage d) => d.Business.Agent switch
        {
            "firm" => "The firm is on the other phone. They take 6%.",
            "self" => "You do your own talking. Asking for more takes nerve.",
            _ => $"{d.Career.Life?.Names.Or("agent", "Your agent") ?? "Your agent"} tells you how far each of them will go.",
        };

        private void Deal(VisualElement into, CareerPage d, int k)
        {
            var o = d.Career.Offers![k];
            var told = k < d.Offers.Count ? d.Offers[k] : new OfferTold();
            if (!d.Teams.TryGetValue(o.TeamId, out var t)) return;
            var box = into.Box("deal");
            var row = box.Box("deal-row");
            row.Logo(t.Abbr, t.Colors, "crest-next");
            var words = row.Box("career-who");
            var stay = o.TeamId == d.Career.TeamId;
            words.Text(o.Kind == "qualifying" ? $"{t.City}'s smallest offer" : o.Kind == "sheet" ? $"{t.City}'s offer sheet" : stay ? $"Stay with {t.City}" : $"{t.City} {t.Name}", "career-offer-team");
            words.Text($"“{o.Pitch}”", "career-says");
            var deal = row.Box("career-deal");
            deal.Text($"{Words.Money(o.Salary)} a year", "career-offer-team deal-pay");
            deal.Text($"{Words.Some(o.Years, "year")}, {Spot(o.Line).ToLowerInvariant()}", "home-words");
            var clauses = new List<string>();
            if (o.NoTrade == true) clauses.Add("No trade without asking you");
            if (o.Bonus != null) clauses.Add($"{Words.Money(o.Bonus.Pays)} more with {Words.N(o.Bonus.Need)} {o.Bonus.Of}");
            if (o.Keeps == true && told.Friend != null) clauses.Add($"{Words.Money(o.Cut ?? 0)} a year goes to keeping {told.Friend.LastName}");
            if (clauses.Count > 0) box.Text(string.Join("  ·  ", clauses), "deal-clauses");
            foreach (var w in told.For) box.Text($"It says in your stall: “{w}”. This is how.", "deal-tape up");
            foreach (var w in told.Against) box.Text($"It says in your stall: “{w}”. Not if you sign this.", "deal-tape down");

            var acts = box.Box("deal-acts");
            Button Act(string words, string what, string more = "")
            {
                var b = acts.Press(words, () => { _signing = -1; Do(League.AskFor(k, what)); }, "view" + more);
                b.name = $"{what} {k}";
                return b;
            }
            var sign = acts.Press(_signing == k ? "Press again to sign" : "Sign", () =>
            {
                if (_signing != k)
                {
                    _signing = k;
                    Draw();
                    return;
                }
                _signing = -1;
                Do(League.AcceptOffer(k));
            }, "view deal-sign" + (_signing == k ? " sure" : "") + (k == 0 ? " first" : ""));
            sign.name = $"offer {k}";
            if (o.Kind == "abroad") box.Text("The European league: big minutes, small buildings, and nobody from here watching. When you come back you start with camp, like anybody.", "career-clock");
            if (o.Kind == "tryout") box.Text("A tryout: a sweater with no name on it, and three games at camp. If they don't like what they see there's nothing, and it's over.", "career-clock");
            if (o.Kind == "sheet") box.Text($"{d.Team.City} can match it. If they don't, you go, and it costs {t.City} draft picks.", "career-clock");
            if (o.Kind != "deal") return;
            Act("More money", "more");
            Act("+1 year", "longer").SetEnabled(o.Years < (o.Longest ?? 1));
            Act("−1 year", "shorter").SetEnabled(o.Years > 1);
            Act("No-trade clause", "stay", o.NoTrade == true ? " on" : "");
            Act("Bonus", "bonus", o.Bonus != null ? " on" : "");
            if (told.Friend != null && o.Cut is { } cut) Act($"Keep {told.Friend.LastName} (−{Words.Money(cut)})", "keep", o.Keeps == true ? " on" : "");
            var limit = acts.Box("deal-limit");
            if (told.UpTo is { } most) limit.Text(most > o.Salary * 1.012 ? $"They'd go to {Words.Money(most)}" : "That's all they have", "career-clock");
            Pips(limit, told.Patience, 4, told.Patience <= 0 ? "hot-1" : told.Patience <= 1 ? "hot-2" : "hot-4");
            limit.tooltip = "How often you can ask before they mind";
        }

        // ------------------------------------------------------------------ off the ice

        private static void Money(VisualElement into, CareerPage d)
        {
            var b = d.Business;
            Head(into, "Money");
            if (d.Me.Contract is { } deal)
            {
                into.Said("Your contract", $"{Words.Money(deal.Salary)}, {Words.Some(deal.YearsLeft, "year")} left");
                if (d.Me.Extension is { } next) into.Said("After that", $"{Words.Money(next.Salary)}, {Words.Some(next.Years, "year")}");
                into.Said("Trades", b.NoTrade == true ? "They have to ask you" : b.Saved >= deal.Salary ? "You could afford to say no" : "They don't have to ask you", b.NoTrade == true ? "up" : "");
                if (b.Bonus is { } x) into.Said($"{Words.N(x.Need)} {x.Of} pays {Words.Money(x.Pays)}", d.BonusAt >= x.Need ? "You got there" : $"{Words.N(d.BonusAt)} so far", d.BonusAt >= x.Need ? "up" : "");
            }
            if (b.Abroad is { } abroad) into.Said("Your year in Europe", Words.Money(abroad.Salary));
            into.Said("Put away", Words.Money(b.Saved));
            var agent = Talks.Agents.First(a => a.Id == b.Agent);
            into.Said("Speaks for you", b.Agent == "friend" ? d.Career.Life?.Names.Or("agent", agent.Name) ?? agent.Name : agent.Name);
        }

        /// <summary>Every part of him, and what it has been through.</summary>
        private static void Bones(VisualElement into, CareerPage d)
        {
            Head(into, "Your body");
            foreach (var (name, worn, takes, from) in d.Body)
            {
                var row = into.Box("owed-row");
                row.Text(name, "career-owed");
                row.Text(worn < 1 ? "As new" : worn < 15 ? "Hardly touched" : worn < 35 ? "Worn" : worn < 60 ? "Badly worn" : "Nearly through", "line-end hot-" + Fresh(worn));
                Bar(into, worn / 100, "hot-" + Fresh(worn));
                into.Text(takes >= 0.25 ? $"From {from}. Every summer now it takes about {takes.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)} off you." : $"From {from}.", "career-clock");
            }
        }

        private static int Fresh(double worn) => worn < 15 ? 5 : worn < 35 ? 4 : worn < 50 ? 3 : worn < 70 ? 2 : 1;
    }
}
