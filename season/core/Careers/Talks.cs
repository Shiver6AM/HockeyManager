using System;
using System.Collections.Generic;
using System.Linq;

namespace HockeyGM.Season
{
    /// <summary>
    /// His next contract. For a week in the summer only his own team may talk to him; after that either anybody may, or, while he's
    /// restricted, his team holds his rights and there's an offer to sign, somebody outside to decide, or a rival's sheet. Every deal has a
    /// price his side can push, a limit he isn't told, and so much patience.
    /// </summary>
    public static class Talks
    {
        /// <summary>Who can speak for him: what they take, how much further a team goes for them, and how often they can ask.</summary>
        public static readonly (string Id, string Name, string Text, double Fee, double Pull, int Patience)[] Agents =
        {
            ("friend", "The one who drove you to practice", "Takes 3%. Tells you how far each team will go.", 0.03, 1, 3),
            ("firm", "A big firm", "Takes 6%. Gets more out of everybody, brings more teams to the table, and your general manager can't stand them.", 0.06, 1.07, 4),
            ("self", "Nobody", "Costs nothing. You ask for everything yourself, and it takes nerve.", 0, 0.97, 2),
        };
        public static (string Id, string Name, string Text, double Fee, double Pull, int Patience) Agent(Career c) => Agents.First(a => a.Id == (c.Business?.Agent ?? "friend"));

        private const double AskNerve = 5, NoTradeCosts = 0.06, BonusCosts = 0.08, BonusPays = 0.28;
        /// <summary>Not playing until they pay takes this much of a year's pay in the bank.</summary>
        public const double HoldOutNeeds = 0.25;

        private static string Money(double x) => $"${Js.Fixed(Math.Round(x / 1e4, MidpointRounding.AwayFromZero) / 100, 2)}M";
        private static InvalidOperationException Refuse(string why) => new InvalidOperationException(why);

        public static CareerBusiness Of(League league) => league.Career!.Business ??= new CareerBusiness { Agent = "friend", Wear = new JsMap<double>() };

        /// <summary>Does his team want him back?</summary>
        /// <summary>From 34, a man who isn't this good any more gets one call.</summary>
        private const double Finished = 64;

        internal static bool Wanted(League league)
        {
            var c = league.Career!;
            return c.Trust >= 35 || Ratings.Overall(Careers.Me(league)) >= 68 || c.Life != null && Life.Regard(c.Life, "gm") >= 25;
        }

        // ---- A deal ----

        /// <summary>A year's pay as the deal stands.</summary>
        public static double Price(CareerOffer o)
        {
            if (o.Base is not { } pay) return o.Salary;
            pay *= (1 - 0.015 * (o.Years - 1)) * (o.NoTrade == true ? 1 - NoTradeCosts : 1) * (o.Bonus != null ? 1 - BonusCosts : 1);
            return Math.Max(Contracts.MinSalary, Contracts.Round25K(pay - (o.Keeps == true ? o.Cut ?? 0 : 0)));
        }

        /// <summary>Where it stops, with the clauses it has now. None if there's no moving it.</summary>
        internal static double? Limit(CareerOffer o)
        {
            if (o.Kind != "deal" || o.Most is not { } most) return null;
            var to = o.Copy();
            to.Base = Math.Max(most, o.Base ?? 0);
            return Price(to);
        }

        private static CareerOffer Priced(CareerOffer o)
        {
            o.Salary = Price(o);
            if (o.Bonus != null) o.Bonus.Pays = Contracts.Round25K(o.Salary * BonusPays);
            return o;
        }

        private static string Role(League league, Team t)
        {
            var me = Careers.Me(league);
            var d = me.Pos == "D";
            var ahead = t.Roster.Select(id => league.Players[id]).Count(p => p.Id != me.Id && p.Farm != true && p.Pos != "G" && p.Pos == "D" == d && Ratings.Overall(p) > Ratings.Overall(me));
            var (each, lines) = d ? (2, 3) : (3, 4);
            return $"{(d ? "P" : "L")}{Math.Min(lines - 1, ahead / each) + 1}";
        }

        /// <summary>What he's worth to a team. (He's paid for what he is, with only a little for what he may become.)</summary>
        private static double Worth(League league, Team t)
        {
            var me = Careers.Me(league);
            return Math.Max(Contracts.MinSalary, Math.Min(Negotiation.AiValuation(league, t, me), Contracts.SalaryScale(Ratings.Overall(me), league.Settings.SalaryCap) * 1.25));
        }

        private static CareerOffer Deal(League league, Team t, double from, double to, int years, int longest, string pitch, string kind = "deal")
        {
            var (c, worth) = (league.Career!, Worth(league, t));
            var agent = Agent(c);
            return Priced(new CareerOffer
            {
                TeamId = t.Id, Kind = kind, Base = worth * from, Most = worth * to * agent.Pull, Patience = agent.Patience, Years = Math.Min(years, longest), Longest = longest, Line = Role(league, t), Pitch = pitch,
            });
        }

        // ---- The summer ----

        /// <summary>After each step of the summer.</summary>
        internal static void Step(League league)
        {
            var (c, me, b, os) = (league.Career!, Careers.Me(league), Of(league), league.Offseason!);
            if (os.Stage == "draft") return;
            if (b.Talks == null)
            {
                if (os.Stage == "re-sign" && me.Extension == null && os.Expiring.Has(me.Id)) Begin(league);
                else if (os.Stage == "re-sign" && string.IsNullOrEmpty(me.TeamId))
                {
                    // (Back from Europe: he belongs to nobody, and nobody may ring yet.)
                    b.Talks = new CareerTalks { Stage = "week", Day = os.ResignDay ?? 1, Days = Offseason.ResignDays, Said = "You're home. You sleep for two days. When the week is over, anybody can call." };
                    c.Offers = new List<CareerOffer>();
                }
                return;
            }
            var talks = b.Talks;
            if (os.Stage == "re-sign")
            {
                talks.Day = os.ResignDay ?? Offseason.ResignDays;
                var own = c.Offers!.Find(o => o.TeamId == c.TeamId);
                talks.Said = own == null ? "Nobody called." : talks.Day >= talks.Days ? "It's the last day. Tomorrow it's a different conversation." : ((int)talks.Day % 3) switch
                {
                    1 => "A day goes by. The number hasn't moved. Neither have you.", 2 => "Nobody rings. You clean the garage, which wasn't dirty.", _ => "They rang to say that they'd ring.",
                };
                Friend(league);
                return;
            }
            if (os.Stage == "free-agency")
            {
                var first = talks.Stage == "week";
                talks.Day = FreeAgency.Today(os);
                talks.Days = FreeAgency.Days;
                if (first) Open(league);
                else if (talks.Stage == "open") OpenDay(league);
                else RestrictedDay(league);
                return;
            }
            // Camp opens, and he has signed nothing.
            if (string.IsNullOrEmpty(me.TeamId))
            {
                Careers.Tell(league, "Camp opened and you'd signed nothing. You're going somewhere on a tryout, for the least there is.");
                if (c.Life != null) c.Life.Facts["leaving"] = 1;
            }
            else Careers.Tell(league, $"You never signed anything else, so it's the one-year offer: {Money(me.Contract!.Salary)}.");
            Over(league);
        }

        internal static void Over(League league)
        {
            league.Career!.Offers = null;
            Of(league).Talks = null;
        }

        private static void Begin(League league)
        {
            var (c, me, b) = (league.Career!, Careers.Me(league), Of(league));
            var team = league.Teams[me.TeamId!];
            b.Talks = new CareerTalks { Stage = "week", Day = league.Offseason!.ResignDay ?? 1, Days = Offseason.ResignDays, Said = "For a week, only your own team may talk to you." };
            c.Offers = new List<CareerOffer>();
            if (!Wanted(league))
            {
                b.Talks.Said = $"{team.City} haven't called. When the week is over, anybody can.";
                return;
            }
            var age = Ratings.Age(me, league.Season) + 1;
            // (What the two of them agreed on a plane.)
            var said = c.Life == null ? 0 : c.Life.Facts.Or("he-left-room", 0) == league.Season ? 0.07 : c.Life.Facts.Or("room-for", 0) == league.Season ? -0.04 : 0;
            var liked = 0.9 + said + (c.Trust - 50) * 0.003 + (c.Life == null ? 0 : Life.Regard(c.Life, "gm") * 0.0015);
            var longest = age >= 35 ? 1 : age >= 33 ? 2 : c.Trust >= 70 ? 8 : c.Trust >= 50 ? 5 : 2;
            c.Offers.Add(Deal(league, team, liked - 0.02, liked + 0.15, c.Trust >= 50 ? 3 : 1, longest, c.Trust >= 70 ? "We see you here for a long time." : c.Trust >= 50 ? "We'd like this done quietly." : "One more year. Earn the next one."));
            Friend(league);
        }

        /// <summary>Somebody he cares about whose contract is up too, and what it would take. The cap is real: what he leaves is what they've got to spend.</summary>
        private static void Friend(League league)
        {
            var (c, me, os) = (league.Career!, Careers.Me(league), league.Offseason!);
            if (c.Offers!.Find(x => x.TeamId == me.TeamId) is not { } o || o.Keeps == true) return;
            var team = league.Teams[me.TeamId!];
            (o.Friend, o.Cut) = (null, null);
            if (c.Life == null) return;
            var unit = team.Lines.Forwards.Concat(team.Lines.Defense).FirstOrDefault(u => u.Contains(me.Id)) ?? new List<string>();
            var men = os.Expiring.Keys().Where(id => id != me.Id && league.Players.TryGet(id, out var p) && p.TeamId == team.Id && p.Extension == null && p.Contract?.ExpiresAs != "RFA" && Ratings.Overall(p) >= 62)
                .Where(id => unit.Contains(id) || Life.Regard(c.Life, id) >= 15).OrderByDescending(id => Life.Regard(c.Life, id) + (unit.Contains(id) ? 20 : 0)).ThenBy(id => id, StringComparer.Ordinal);
            foreach (var id in men)
            {
                var p = league.Players[id];
                var ask = Negotiation.AskFrom(league, p, team, os.Expiring[id]).Salary;
                double ending = 0;
                foreach (var x in os.Expiring.Keys())
                    if (league.Players.TryGet(x, out var e) && e.TeamId == team.Id && e.Extension == null) ending += e.Contract?.Salary ?? 0;
                var room = Contracts.CapRoom(league, team) + ending - o.Salary;
                // What they won't pay him, and what they can't.
                var cut = Contracts.Round25K(Math.Max(Math.Max(ask - Negotiation.AiValuation(league, team, p), ask - room), o.Salary * 0.05));
                if (cut > o.Salary * 0.3 || o.Salary - cut < Contracts.MinSalary) continue;
                (o.Friend, o.Cut) = (id, cut);
                return;
            }
        }

        /// <summary>The week is over.</summary>
        private static void Open(League league)
        {
            var (c, me, b) = (league.Career!, Careers.Me(league), Of(league));
            var talks = b.Talks!;
            var rng = new Rng(Rng.DeriveSeed(league.Seed, $"career-market:{Js.Text(league.Season)}"));
            var own = c.Offers!.Find(o => o.TeamId == c.TeamId);
            if (own != null) (own.Friend, own.Cut, own.Keeps) = (null, null, null);
            if (!string.IsNullOrEmpty(me.TeamId))
            {
                talks.Stage = "restricted";
                talks.Said = "They've made you the smallest offer they're allowed to, and that keeps your rights. Nobody can have you without asking them.";
                var pay = me.Contract!.Salary;
                c.Offers!.Add(new CareerOffer { TeamId = me.TeamId!, Kind = "qualifying", Salary = pay, Years = 1, Line = Role(league, league.Teams[me.TeamId!]), Pitch = "It's what the rules say we have to offer." });
                if (own != null) Priced(own);
                FromAbroad(league);
                return;
            }
            talks.Stage = "open";
            talks.Said = "It's noon, and the phone starts.";
            if (own != null)
            {
                // They've other things to do with the money now.
                own.Base *= 0.94;
                own.Most *= 0.96;
                own.Pitch = "We'd still like you. We've also got other calls to make.";
                Priced(own);
            }
            var others = league.Teams.Values().Where(t => t.Id != c.TeamId).ToList();
            var winner = others.OrderByDescending(t => Negotiation.ContenderScore(league, t.Id) + rng.Next() * 0.3).First();
            var needy = others.Where(t => t != winner).OrderBy(t => Role(league, t), StringComparer.Ordinal).ThenBy(_ => rng.Next()).First();
            var age = Ratings.Age(me, league.Season) + 1;
            if (age >= 34 && Ratings.Overall(me) < Finished)
            {
                // One phone call, and it isn't about money.
                c.Offers!.RemoveAll(o => o.Kind == "deal");
                talks.Said = "It's noon, and the phone doesn't start. At four it rings once.";
                c.Offers.Add(new CareerOffer { TeamId = winner.Id, Kind = "tryout", Salary = Contracts.MinSalary, Years = 1, Line = me.Pos == "D" ? "P3" : "L4", Pitch = "Two weeks at camp, and no promises. We think we can win it, and we think you'd like to." });
                FromAbroad(league);
                return;
            }
            c.Offers!.Add(Deal(league, winner, 0.82, 0.97, 2, age >= 33 ? 1 : 3, "We think we can win. There's less money, and less ice."));
            c.Offers.Add(Deal(league, needy, 1.0, 1.18, 3, age >= 35 ? 1 : age >= 33 ? 2 : 7, "You'd play here. A lot."));
            for (var i = (b.Agent == "firm" ? 2 : 1) + (c.Life?.Facts.Or("magnet", 0) == league.Season ? 1 : 0); i > 0; i--) Caller(league, rng); // (somebody has his name on a magnet)
            FromAbroad(league);
        }

        /// <summary>There's always a team in Europe that would have him.</summary>
        private static void FromAbroad(League league)
        {
            var me = Careers.Me(league);
            league.Career!.Offers!.Add(new CareerOffer { TeamId = Elsewhere.Offer(league), Kind = "abroad", Salary = Elsewhere.Pays(me), Years = 1, Line = me.Pos == "D" ? "P1" : "L1", Pitch = "You would play very much. We have already made the poster." });
        }

        private static bool Caller(League league, Rng rng)
        {
            var (c, me) = (league.Career!, Careers.Me(league));
            var free = league.Teams.Values().Where(t => c.Offers!.All(o => o.TeamId != t.Id) && t.Id != c.TeamId).ToList();
            if (free.Count == 0) return false;
            var t = rng.Pick(free);
            var age = Ratings.Age(me, league.Season) + 1;
            var by = rng.Next() * 0.16;
            c.Offers!.Add(Deal(league, t, 0.86 + by, 1.0 + by, (int)rng.Int(1, 4), age >= 33 ? 2 : 6, rng.Pick(new[] { "We've watched you for a while.", "We need somebody who can start next week.", "Our coach asked for you.", "It isn't the prettiest town. It's a good room." })));
            return true;
        }

        /// <summary>A day of free agency: some sign somebody else, some want him more, and after a while there's less money about.</summary>
        private static void OpenDay(League league)
        {
            var (c, talks) = (league.Career!, Of(league).Talks!);
            var rng = new Rng(Rng.DeriveSeed(league.Seed, $"career-market:{Js.Text(league.Season)}:{Js.Text(talks.Day)}"));
            var said = new List<string>();
            foreach (var o in c.Offers!.Where(x => x.Kind is not ("abroad" or "tryout")).ToList()) // (they'll wait)
            {
                var city = league.Teams[o.TeamId].City;
                if (c.Offers!.Count > 1 && rng.Chance(0.08 + 0.02 * talks.Day))
                {
                    c.Offers.Remove(o);
                    said.Add($"{city} signed somebody else.");
                    continue;
                }
                if (talks.Day >= 6)
                {
                    o.Base *= 0.95;
                    o.Most *= 0.95;
                }
                else if (rng.Chance(0.25))
                {
                    o.Most *= 1.05;
                    o.Base = Math.Min(o.Most ?? 0, (o.Base ?? 0) * 1.05);
                    o.Patience = Math.Min(4, (o.Patience ?? 0) + 1);
                    said.Add($"{city} called again, with a better number.");
                }
                Priced(o);
            }
            if (talks.Day is > 1 and < 8 && c.Offers!.All(o => o.Kind != "tryout") && rng.Chance(0.3) && Caller(league, rng)) said.Add($"{league.Teams[c.Offers!.Last().TeamId].City} are in it now.");
            if (talks.Day == 6) said.Add("Most of the money is spent. From here it only goes down.");
            talks.Said = said.Count > 0 ? string.Join(" ", said) : "Nobody called today.";
        }

        private static void RestrictedDay(League league)
        {
            var (c, me, b) = (league.Career!, Careers.Me(league), Of(league));
            var talks = b.Talks!;
            var rng = new Rng(Rng.DeriveSeed(league.Seed, $"career-sheet:{Js.Text(league.Season)}:{Js.Text(talks.Day)}"));
            talks.Said = talks.Filed == true ? "The hearing is on the calendar. Either side can still stop it." : ((int)talks.Day % 4) switch
            {
                1 => "It's quiet. They know where to find you, and you know where to find them.", 2 => "Somebody on the radio says you're asking for too much. He doesn't say how much it is.",
                3 => "A week with nothing in it. You go for a run, and take the phone.", _ => "They've signed two others this week. You read both numbers twice.",
            };
            if (c.Offers!.RemoveAll(o => o.Kind == "sheet") > 0) talks.Said = "The other team moved on. A sheet doesn't wait.";
            else if (talks.Sheet != true && talks.Filed != true && talks.Day is >= 2 and <= 8 && Ratings.Overall(me) >= 66 && rng.Chance(b.Agent == "firm" ? 0.35 : 0.2))
            {
                // A rival who has the room and the picks for it.
                var by = 1.1 + rng.Next() * 0.3;
                foreach (var t in rng.Shuffle(league.Teams.Values().Where(t => t.Id != me.TeamId).ToList()))
                {
                    var o = Deal(league, t, by, by, (int)rng.Int(3, 5), 5, "We're not asking them. We're asking you.", "sheet");
                    if (o.Salary > Contracts.CapRoom(league, t) || RestrictedFreeAgents.CompensationPicks(league, t.Id, o.Salary) == null) continue;
                    c.Offers.Add(o);
                    talks.Sheet = true;
                    talks.Said = $"{t.City} have sent something over. If you sign it, {league.Teams[me.TeamId!].City} can match it, or take the picks and let you go. It's good until tomorrow.";
                    break;
                }
            }
            if (talks.Filed == true && talks.Day >= talks.Days && c.Life != null && c.Life.Scene == null) c.Life.Scene = new CareerMoment { Id = "hearing", Who = new JsMap<string>() };
        }

        // ---- What he can do about it ----

        /// <summary>
        /// Push on a deal: "more", "longer", "shorter", "stay" (a no-trade clause, or without it again), "bonus" or "keep" (leave money for his
        /// friend). What came of it is in the talks' <see cref="CareerTalks.Said"/>.
        /// </summary>
        public static void Ask(League league, int offer, string what)
        {
            var (c, me, b) = (league.Career!, Careers.Me(league), Of(league));
            if (b.Talks is not { } talks || c.Offers == null || offer < 0 || offer >= c.Offers.Count) throw Refuse("That offer isn't on the table");
            var o = c.Offers[offer];
            if (o.Kind != "deal") throw Refuse("There's nothing to talk about in that one: sign it or don't");
            var (own, city) = (o.TeamId == c.TeamId, league.Teams[o.TeamId].City);
            switch (what)
            {
                case "more":
                    More();
                    break;
                case "longer" when o.Years < (o.Longest ?? 1):
                    o.Years++;
                    talks.Said = "Another year. Security has a price, and it comes off every one of them.";
                    break;
                case "longer":
                    talks.Said = $"{city} won't go past {Js.Text(o.Longest ?? 1)}.";
                    break;
                case "shorter" when o.Years > 1:
                    o.Years--;
                    talks.Said = "A year less, and a little more in each. You'll be back here sooner.";
                    break;
                case "shorter":
                    break;
                case "stay" when o.NoTrade == true:
                    o.NoTrade = null;
                    talks.Said = "They can trade you again. They're paying for it.";
                    break;
                case "stay" when Ratings.Overall(me) < 72 && !(c.Trust >= 75 && Prospects.ProSeasons(league, me).Count >= 4):
                    talks.Said = "\"For a player like you?\" Ask again when they can't do without you.";
                    break;
                case "stay":
                    o.NoTrade = true;
                    talks.Said = "Nobody moves you without asking you first. It comes off the money.";
                    break;
                case "bonus" when o.Bonus != null:
                    o.Bonus = null;
                    talks.Said = "Straight money again.";
                    break;
                case "bonus":
                    o.Bonus = Bonus(league);
                    talks.Said = $"Less every year, and a good deal more in any season with {Js.Text(o.Bonus.Need)} {o.Bonus.Of}.";
                    break;
                case "keep" when o.Friend != null && league.Players.TryGet(o.Friend, out var friend):
                    o.Keeps = o.Keeps == true ? (bool?)null : true;
                    talks.Said = o.Keeps == true ? $"You leave {Money(o.Cut ?? 0)} a year on the table, and it goes to {friend.LastName}. It only counts if you sign." : $"{friend.LastName} can look after himself.";
                    break;
                default:
                    throw Refuse("Nobody asks for that");
            }
            Priced(o);

            void More()
            {
                if (b.Agent == "self" && c.Life != null)
                {
                    if (c.Life.Nerve < AskNerve) throw Refuse("You haven't the nerve to ask again");
                    Life.Nerve(league, -AskNerve);
                }
                if (own && b.Agent == "firm" && c.Life != null) Life.Regard(c.Life, "gm", -4);
                if ((o.Patience ?? 0) <= 0)
                {
                    if (!own)
                    {
                        c.Offers!.Remove(o);
                        talks.Said = $"You asked once too often. {city} have signed somebody else.";
                        return;
                    }
                    o.Base *= 0.95;
                    if (c.Life != null) Life.Regard(c.Life, "gm", -8);
                    talks.Said = "The number went down. \"That was the offer. This is the offer now.\"";
                    return;
                }
                o.Patience--;
                var (at, gap) = (o.Base ?? 0, (o.Most ?? 0) - (o.Base ?? 0));
                if (gap > at * 0.012)
                {
                    o.Base = at + gap * 0.55;
                    talks.Said = $"{city} came up.{(o.Patience == 0 ? " They're losing patience." : "")}";
                }
                else talks.Said = $"\"That's as far as it goes.\"{(o.Patience == 0 ? " They mean it." : "")}";
            }
        }

        /// <summary>A little more than he does now.</summary>
        private static CareerBonus Bonus(League league)
        {
            var me = Careers.Me(league);
            var s = league.SkaterStats.TryGet(me.Id, out var x) && x.Gp >= 10 ? x : null;
            var points = me.Pos == "D" || s != null && s.G * 82 / s.Gp < 12;
            var did = s == null ? points ? 20 : 12 : (points ? s.G + s.A : s.G) * 82 / s.Gp;
            return new CareerBonus { Of = points ? "points" : "goals", Need = Math.Max(points ? 20 : 12, Math.Ceiling(did * 1.12 / 5) * 5) };
        }

        /// <summary>He files for arbitration: somebody outside decides, on the last day, and his own team has to say why he isn't worth it.</summary>
        public static void File(League league)
        {
            var (c, me) = (league.Career!, Careers.Me(league));
            var talks = Of(league).Talks;
            if (talks?.Stage != "restricted" || talks.Filed == true) throw Refuse("There's nothing to file");
            if (!RestrictedFreeAgents.CanArbitrate(league, me)) throw Refuse("You haven't been in the league long enough for that");
            talks.Filed = true;
            c.Offers!.RemoveAll(o => o.Kind is "sheet" or "qualifying");
            // (It's a reason to settle.)
            foreach (var o in c.Offers) Priced(o).Patience = Math.Max(1, o.Patience ?? 0);
            if (c.Life != null) Life.Regard(c.Life, "gm", -6);
            talks.Said = "It's filed. On the last day a stranger decides, for one year or two. Until then you can still settle.";
        }

        /// <summary>What a year is worth to a stranger.</summary>
        internal static double Award(League league, double by)
        {
            var (me, rng) = (Careers.Me(league), new Rng(Rng.DeriveSeed(league.Seed, $"career-award:{Js.Text(league.Season)}")));
            return Math.Max(me.Contract!.Salary, Contracts.Round25K(RestrictedFreeAgents.ExpectedAward(league, me) * by * rng.Normal(1, 0.05)));
        }

        /// <summary>The award is made, and he plays on it.</summary>
        internal static void Awarded(League league, double salary, int years)
        {
            var me = Careers.Me(league);
            var team = league.Teams[me.TeamId!];
            Signings.Apply(league, me, new ContractOffer { Salary = salary, Years = years, TwoWay = false });
            Settled(league);
            Clauses(league, null);
            Farm.Log(league, "arbitration", team, me, $"Arbitrator awards {Signings.Name(me)} {Js.Text(years)} yr × {Money(salary)}");
            Careers.Tell(league, $"The arbitrator gave you {Money(salary)}{(years > 1 ? $" a year, for {Js.Text(years)}" : " for one year")}.");
            Over(league);
        }

        private static void Settled(League league)
        {
            var id = league.Career!.PlayerId;
            if (league.Offseason?.Rfa != null && league.Offseason.Rfa.TryGet(id, out _)) RestrictedFreeAgents.Settle(league, league.Players[id]);
        }

        public static bool CanHoldOut(League league)
        {
            var b = Of(league);
            return b.Talks is { Stage: "restricted", Day: >= 7, Filed: not true } && league.Career!.Offers!.Any(o => o.Kind == "deal") && b.Saved >= Careers.Me(league).Contract!.Salary * HoldOutNeeds;
        }

        /// <summary>He stays at home when camp opens. Mostly they pay. He misses the start of the season, and its pay.</summary>
        public static void HoldOut(League league)
        {
            if (!CanHoldOut(league)) throw Refuse("You can't afford to stay at home");
            var (c, me, b) = (league.Career!, Careers.Me(league), Of(league));
            var o = c.Offers!.First(x => x.Kind == "deal");
            var paid = new Rng(Rng.DeriveSeed(league.Seed, $"career-holdout:{Js.Text(league.Season)}")).Chance(0.75);
            b.Saved -= Contracts.Round25K(me.Contract!.Salary * 0.15);
            Life.Trust(c, -10);
            if (c.Life != null)
            {
                Life.Regard(c.Life, "gm", -20);
                c.Life.Facts["held-out"] = 1;
            }
            if (paid)
            {
                o.Base = (o.Most ?? 0) * 1.08;
                Priced(o);
                Careers.Tell(league, "Camp opened without you. In the third week of October they paid.");
                Sign(league, o);
                return;
            }
            Careers.Tell(league, "Camp opened without you. They found they could wait longer than you could.");
            Settled(league);
            Over(league);
        }

        // ---- Signing ----

        public static void Accept(League league, int offer)
        {
            var c = league.Career!;
            if (c.Offers == null || offer < 0 || offer >= c.Offers.Count) throw Refuse("That offer isn't on the table");
            Sign(league, c.Offers[offer]);
        }

        private static void Sign(League league, CareerOffer o)
        {
            var (c, me) = (league.Career!, Careers.Me(league));
            if (o.Kind == "abroad")
            {
                if (me.TeamId is { Length: > 0 } had) Careers.Tell(league, $"{league.Teams[had].City} let your rights go. It was one line, at the bottom of a page.");
                Elsewhere.Free(league);
                Of(league).Abroad = new CareerAbroad { Team = o.TeamId, Salary = o.Salary };
                Careers.Tell(league, $"You signed for a year in Europe, at {Money(o.Salary)}.");
                Clauses(league, null);
                Over(league);
                return;
            }
            if (o.Kind == "tryout" && c.Life != null) c.Life.Facts["tryout"] = league.Season;
            var team = league.Teams[o.TeamId];
            var deal = new ContractOffer { Salary = o.Salary, Years = o.Years, TwoWay = false };
            var terms = $"{Js.Text(o.Years)} year{(o.Years == 1 ? "" : "s")} at {Money(o.Salary)}";
            // (He turned them down, or they never asked: only one of those is a grudge.)
            if (c.Life != null) c.Life.Facts["leaving"] = c.Offers!.Any(x => x.TeamId == c.TeamId) || o.Kind == "sheet" ? 1 : 0;
            if (o.Kind == "sheet")
            {
                var from = me.TeamId!;
                var matched = RestrictedFreeAgents.SignSheet(league, me, team, deal);
                if (matched && c.Life != null) Life.Regard(c.Life, "gm", -18);
                Careers.Tell(league, matched ? $"{league.Teams[from].City} matched it: {terms}. They've paid what somebody else said you were worth, and they'll remember who made them." : $"{league.Teams[from].City} took the picks. You're with {team.City}: {terms}.");
                if (matched) c.Life?.Facts.Remove("leaving");
            }
            else
            {
                if (league.Offseason?.Stage == "re-sign" && o.TeamId == me.TeamId)
                {
                    me.Extension = deal;
                    if (o.Keeps == true && o.Friend != null && league.Players.TryGet(o.Friend, out var friend) && friend.TeamId == team.Id && friend.Extension == null)
                    {
                        friend.Extension = Negotiation.AskFrom(league, friend, team, league.Offseason.Expiring[friend.Id]);
                        (league.Offseason.AiDecided ??= new JsMap<bool>())[friend.Id] = true;
                        Farm.Log(league, "extension", team, friend, $"{Signings.Name(friend)} re-signs: {Signings.Terms(friend.Extension)}");
                        if (c.Life != null) Life.Regard(c.Life, friend.Id, 35);
                        Careers.Tell(league, $"{friend.LastName} signed an hour after you did, with your money. He knows.");
                    }
                }
                else if (o.TeamId == me.TeamId)
                {
                    if (o.Kind == "deal") Signings.Apply(league, me, deal);
                    Settled(league);
                }
                else Signings.SignFreeAgent(league, team, me, deal);
                Careers.Tell(league, $"You signed with {team.City}: {terms}.");
            }
            Clauses(league, o);
            Over(league);
        }

        private static void Clauses(League league, CareerOffer? o)
        {
            var b = Of(league);
            (b.NoTrade, b.Bonus) = (o?.NoTrade, o?.Bonus);
        }

        // ---- Money ----

        /// <summary>The season's over: what he was paid, and what's left of it.</summary>
        internal static void Paid(League league)
        {
            var (c, me, b) = (league.Career!, Careers.Me(league), Of(league));
            if (b.Paid == league.Season || me.Contract == null && b.Abroad == null) return;
            b.Paid = league.Season;
            var pay = b.Abroad?.Salary ?? me.Contract!.Salary;
            b.Abroad = null;
            if (b.Bonus != null && Count(league, b.Bonus) >= b.Bonus.Need)
            {
                pay += b.Bonus.Pays;
                b.Bonus.Got = league.Season;
            }
            b.Earned += pay;
            // Half of it is tax. Then the agent, and somewhere to live.
            b.Saved = Math.Max(0, b.Saved + Contracts.Round25K(pay * (0.5 - Agent(c).Fee) - 150_000));
        }

        /// <summary>How far he has got this season with what his contract pays for.</summary>
        public static double Count(League league, CareerBonus bonus) => league.SkaterStats.TryGet(league.Career!.PlayerId, out var s) ? bonus.Of == "goals" ? s.G : s.G + s.A : 0;

        /// <summary>After each game: did he get there tonight?</summary>
        internal static void AfterGame(League league)
        {
            if (league.Career!.Business?.Bonus is not { } b || b.Got == league.Season || league.Phase != "regular-season" || Count(league, b) < b.Need) return;
            b.Got = league.Season;
            Careers.Tell(league, $"{Js.Text(b.Need)} {b.Of}. That one was worth {Money(b.Pays)}.");
        }
    }
}
