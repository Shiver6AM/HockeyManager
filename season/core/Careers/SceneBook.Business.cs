using System;
using System.Collections.Generic;
using System.Linq;

namespace HockeyGM.Season
{
    /// <summary>Money, and what it's paid for: the agent, the hearing, deadline day, waivers, the head, and the summer.</summary>
    internal static partial class SceneBook
    {
        private static string Pay(double x) => $"${Js.Fixed(Math.Round(x / 1e4, MidpointRounding.AwayFromZero) / 100, 2)}M";
        private static bool LastYear(Cast c) => c.Me.Contract is { YearsLeft: <= 1 };
        private static CareerBusiness Biz(Cast c) => Talks.Of(c.League);

        /// <summary>A team that could use him, always the same one on the same day.</summary>
        private static Team Caller(Cast c, int n) => new Rng(Rng.DeriveSeed(c.League.Seed, $"career-callers:{Js.Text(c.League.Season)}")).Shuffle(c.League.Teams.Values().Where(t => t.Id != c.Team.Id).OrderBy(t => t.Id, StringComparer.Ordinal).ToList())[n];

        /// <summary>He's traded there and then, to these.</summary>
        private static string Gone(Cast c, Team to, string text)
        {
            Season.Life.Trade(c.League, c.Team, to);
            return So(text, () => c.Wind("trade", -20));
        }

        private static IEnumerable<Scene> Business()
        {
            yield return new Scene
            {
                Id = "agent", Title = "Somebody to speak for you", Kind = "phone", Again = Year * 3,
                Fits = c => c.League.Phase == "regular-season" && c.Games.Count >= 20 && LastYear(c) ? 100 : 0,
                Where = _ => "Three missed calls: a firm with its own building, {agent}, and your mother, about {agent}.",
                Lines = _ => Say(("{agent}", "I drove you to six o'clock ice for nine years. I'd like to do this. I've never done this.")),
                Answers = new[]
                {
                    A("\"You drove. You talk.\"", "Takes 3%. Will always tell you how far a team would go", c => So("{agent} buys a jacket. The first thing {agent} does is ring you with what {gm} really thinks, which nobody else would have.", () => Biz(c).Agent = "friend", () => c.Nerve(8)), lean: ("team", 8)),
                    A("Sign with the firm", "Takes 6%. More money, more teams, more trouble upstairs", c => So("There's fruit in the lobby. They have forty clients. {gm} hears who it is and says a word you don't hear often upstairs.", () => Biz(c).Agent = "firm", () => c.Regard("gm", -8), () => c.Rate("Shooting", 1, 6, "Somebody important called")), lean: ("team", -8)),
                    A("\"I'll do my own talking.\"", "Takes nothing. Every time you ask for more, it takes nerve", c => So("{agent} is quiet, and then says good for you, and means about half of it. {gm} is delighted.", () => Biz(c).Agent = "self", () => c.Regard("gm", 8)), nerve: 4, lean: ("open", 8)),
                },
            };
            yield return new Scene
            {
                Id = "nineteen", Title = "Nineteen", Kind = "bench", Again = 60,
                Fits = c => Biz(c).Bonus is { } b && b.Got != c.League.Season && c.League.Phase == "regular-season" && c.Games.Count is >= 74 and < 82 && b.Need - Talks.Count(c.League, b) is >= 1 and <= 3 && c.Linemate() ? 100 : 0,
                Where = c => $"{Js.Text(Talks.Count(c.League, Biz(c).Bonus!))} {Biz(c).Bonus!.Of}. {Js.Text(Biz(c).Bonus!.Need)} is worth {Pay(Biz(c).Bonus!.Pays)}. {Js.Text(82 - c.Games.Count)} games to go. Everybody in the room can count.",
                Lines = _ => Say(("{mate}", "So do we do this, or do we not talk about it?")),
                Answers = new[]
                {
                    A("\"Get me the puck.\"", "You'll shoot when you should pass, and they'll all see it", c => So("They get you the puck. All of them, whatever else is there.", () => c.Rate("Shooting", 4, 8, "They're looking for you"), () => c.Rate("Passing", -8, 8, "You're not looking for them"), () => c.Regard("mate", -5), () => c.Room(-2)), lean: ("team", -14)),
                    A("\"We don't talk about it.\"", "", c => So("Nobody talks about it. {mate} finds you at the far post twice, and says nothing about that either.", () => c.Regard("mate", 9), () => c.Room(3), () => c.Trust(2), () => c.Rate("OffIQ", 2, 8, "Nobody talks about it")), lean: ("team", 12)),
                    A("Ask {coach} for the power play", "", c => So("\"For your bonus,\" says {coach}. \"For the team,\" you say. {coach} laughs so hard you get it.", () => c.Line(5, 8, "He laughed"), () => c.Trust(-3), () => c.Regard("mate", -2)), nerve: 8, lean: ("open", 10)),
                },
            };

            // ---- Leaving, or not ----

            yield return new Scene
            {
                Id = "waive", Title = "They want to move you", Kind = "phone", Again = 1, Fits = _ => 0,
                Where = _ => "Ten at night. {gm} never calls at ten at night.",
                Lines = c => Say(("{gm}", Biz(c).NoTrade == true ? $"I've got a deal with {Caller(c, 0).City}. You've got a piece of paper that says I have to ask. So I'm asking." : $"You're going to {Caller(c, 0).City}. I wanted you to hear it from me.")),
                Answers = new[]
                {
                    A("\"All right.\"", "You pack tonight", c => Gone(c, Caller(c, 0), "You pack. It's always less than you think."), lean: ("team", 6)),
                    A("\"No. I've got it in writing.\"", "That's what you paid for. They'll still have wanted to", c => So("A long breath. \"Then I'll see you at practice.\" You will. So will everybody who was nearly traded for you.", () => c.Wind("trade", -20), () => c.Regard("gm", -16), () => c.Trust(-4), () => c.Rate("Checking", 3, 10, "They tried to move you")), when: c => Biz(c).NoTrade == true, lean: ("open", 8)),
                    A("\"I'm not getting on the plane.\"", "It costs you a fifth of a year's pay, and you've got it to spend", c => So("They suspend you. It's in every paper. On the fourth day {gm} rings back, and the other team has found somebody who wants to come.", () => c.Wind("trade", -20), () => Biz(c).Saved -= Contracts.Round25K((c.Me.Contract?.Salary ?? 0) * 0.2), () => c.Regard("gm", -30), () => c.Trust(-10), () => c.Line(-6, 4, "Suspended"), () => c.Room(-3)), nerve: 12, when: c => Biz(c).NoTrade != true && Biz(c).Saved >= (c.Me.Contract?.Salary ?? 1e9), lean: ("reckless", 14)),
                },
            };
            yield return new Scene
            {
                Id = "noon", Title = "Deadline day: noon", Kind = "phone", Again = Year,
                Fits = c => Trades.DaysToDeadline(c.League) == 0 && (c.Clock("trade") || LastYear(c)) ? 130 : 0,
                Where = _ => "Three hours to go. The television in the players' lounge is on, and nobody's watching it, and everybody's watching it.",
                Lines = c => Say(("{agent}", $"Two teams have asked about you. {Caller(c, 1).City} and {Caller(c, 2).City}. That's all I know. I'd like to be able to tell them something.")),
                Answers = new[]
                {
                    A("\"Tell the first one I'd come.\"", "They'll hear it upstairs as well", c => So("{agent} hangs up without saying goodbye. That's how you know it's real.", () => c.Fact("deadline", 2), () => c.Regard("gm", -6), () => c.Then("three")), lean: ("team", -12)),
                    A("\"Tell them I'm staying.\"", "", c => So("\"I'll tell them that's what you want,\" says {agent}, carefully.", () => c.Fact("deadline", 0), () => c.Trust(2), () => c.Then("three")), lean: ("team", 10)),
                    A("Turn it off", "Whatever happens, happens without you", c => So("You go and tape sticks. You tape eleven sticks.", () => c.Fact("deadline", 1), () => c.Nerve(8), () => c.Then("three")), lean: ("open", -12)),
                },
            };
            yield return new Scene
            {
                Id = "three", Title = "Deadline day: two minutes to three", Kind = "room", Again = 1, Fits = _ => 0,
                Where = _ => "Practice gear still on. The door opens. It's the equipment man, and he's holding a bag, and he's looking for somebody.",
                Lines = c => Say((null, "Every man in the room has stopped moving."), ("{trainer}", Leaves(c) ? "He's looking at you." : "He goes past you. He stops two stalls down.")),
                Answers = new[]
                {
                    A("Get up", "", c => Leaves(c)
                        ? Gone(c, Caller(c, c.Fact("deadline") == 2 ? 1 : 2), "You shake every hand. It takes six minutes. Somebody has already taken your name off the stall, kindly, so you wouldn't see it done.")
                        : So("You walk him to his car. You carry the bag. He says he'll call. He'll call twice.", () => c.Room(6), () => c.Wind("trade", -4), () => c.Nerve(-3)), lean: ("team", 8)),
                    A("Stay where you are", "", c => Leaves(c)
                        ? Gone(c, Caller(c, c.Fact("deadline") == 2 ? 1 : 2), "He puts the bag down next to you and sits. He's been here for thirty years. \"It's a good rink,\" he says. \"The showers are good.\"")
                        : So("At one minute past three the whole room breathes out. Nobody mentions the empty stall until the next day.", () => c.Nerve(10), () => c.Wind("trade", -4), () => c.Room(-1)), lean: ("open", -8)),
                },
            };
            yield return new Scene
            {
                Id = "waivers", Title = "Waivers", Kind = "office", Again = 110,
                Fits = c => c.League.Phase == "regular-season" && c.C.Trust < 30 && c.Me.Injury == null && c.Games.Count > 12 && c.Games.Skip(Math.Max(0, c.Games.Count - 10)).Count(g => g.How == "scratched") >= 6 ? 100 : 0,
                Where = _ => "The door is shut before you've sat down.",
                Lines = c => Say(("{gm}", "You're on the wire at noon. By noon tomorrow anybody who wants you can have you, for nothing. I'm sorry. I mean that.")),
                Answers = new[]
                {
                    A("\"Somebody will.\"", "You find out tomorrow", c => Wire(c, false), nerve: 4, lean: ("open", 8)),
                    A("\"What would it take to come back from this?\"", "You find out tomorrow. If nobody does, you stay an hour late every day", c => Wire(c, true), lean: ("team", 10)),
                },
            };

            // ---- The body ----

            yield return new Scene
            {
                Id = "head", Title = "The months of the year", Kind = "room", Again = 1, Fits = c => c.Me.Injury is { } i && i.Type.Contains("oncussion") && i.DaysLeft >= 5 && c.Fact("knock") != Knock(c) ? 110 : 0,
                Where = _ => "The lights are off, and it's still too bright.",
                Lines = c => Say(("{trainer}", "Say the months backwards for me."), (null, "December. November. There's one after that."), ("{trainer}", Body.Of(c.C, "head") >= 40 ? "This isn't the first. You know what I'm going to say, and I'm going to say it anyway." : "Take your time.")),
                Answers = new[]
                {
                    A("Say you've got it", "You play this week. Nobody will tell you it's fine", c => So("You'd practised them. {trainer} looks at you for a long time, and signs.", () => c.Fact("knock", Knock(c)), () => c.Me.Injury = null, () => Body.Wear(c.League, "head", 14), () => c.Regard("trainer", -14), () => c.Rate("OffIQ", -5, 9, "It isn't fine"), () => c.Rate("DefIQ", -5, 9, "It isn't fine"), () => c.Trouble("again", "One more knock", "The next one is much worse than this one.", 1 + Math.Floor(Body.Of(c.C, "head") / 30), 6)), lean: ("reckless", 18)),
                    A("\"I don't know what comes after November.\"", "As long as the doctor says", c => So("\"Okay,\" says {trainer}. \"Okay. That's the right answer.\"", () => c.Fact("knock", Knock(c)), () => c.Regard("trainer", 14), () => c.Line(-3, 5, "Somebody took your place"), () => c.Nerve(-4)), lean: ("reckless", -14)),
                    A("Ask for longer than the doctor says", "Half as long again, and it heals", c => So("You sit in a dark room for a long time. It's the most boring thing you've ever done, and the smartest.", () => c.Fact("knock", Knock(c)), () => c.Me.Injury!.DaysLeft = Js.Round(c.Me.Injury.DaysLeft * 1.5), () => Body.Wear(c.League, "head", -8), () => c.Trust(-4), () => c.Regard("trainer", 18), () => c.Line(-5, 6, "Somebody took your place")), lean: ("reckless", -20)),
                },
            };

            // ---- The summer ----

            yield return new Scene
            {
                Id = "summer", Title = "The summer", Kind = "home", Again = 1, Fits = _ => 0,
                Where = _ => "Ten weeks. It looks like a lot, on the calendar in the kitchen.",
                Lines = c => Say(("{trainer}", Worst(c) is { } w && Body.Of(c.C, w.Id) >= 25 ? $"You could be stronger, or you could be faster. You can't be both by September. And those {w.Name.ToLowerInvariant()} of yours want looking at. If you do it, you won't be ready for camp." : "You could be stronger, or you could be faster. You can't be both by September.")),
                Answers = new[]
                {
                    A("Put on weight", "Harder to move. A step slower", c => So("Eggs. So many eggs. You come back eight pounds heavier and none of it's fat.", () => Body.Rate(c.Me, SkaterRating.Checking, 4), () => Body.Rate(c.Me, SkaterRating.Skating, -1), () => Body.Wear(c.League, "legs", 1.5)), lean: ("reckless", 4)),
                    A("Get faster", "Hills. It takes most of what you had left", c => So("There's a hill behind the school. You know every stone in it by August.", () => Body.Rate(c.Me, SkaterRating.Skating, 2), () => Body.Rate(c.Me, SkaterRating.Checking, -1), () => c.Nerve(-12)), lean: ("team", 4)),
                    A("Have the operation", "It mends most of what's worn. You miss camp and the start of the season, and somebody else doesn't", c =>
                    {
                        var w = Worst(c)!.Value;
                        return So($"You wake up and it's already done. \"There was a lot in there,\" says the surgeon, about your {w.Name.ToLowerInvariant()}.", () => Body.Wear(c.League, w.Id, -Body.Of(c.C, w.Id) * 0.6), () => c.Wind("hip", -20), () => c.Fact("operated", 1), () => c.Trust(-6));
                    }, nerve: 6, when: c => Worst(c) is { } w && (Body.Of(c.C, w.Id) >= 25 || c.Clock("hip")), lean: ("reckless", -10)),
                    A("Go home", "Nothing gets better, except you", c => So("You mow the lawn. You go to a wedding. One morning you wake up and want to skate.", () => c.Nerve(60), () => c.Regard("family", 20), () => { foreach (var p in Body.Parts) Body.Wear(c.League, p.Id, -4); }), lean: ("reckless", -6)),
                },
            };
            yield return new Scene
            {
                Id = "hearing", Title = "Arbitration", Kind = "office", Again = 1, Fits = _ => 0,
                Where = _ => "Your team's lawyer, {gm} beside her, not looking at you. A stranger with a pen at the end of the table.",
                Lines = c => Case(c),
                Answers = new[]
                {
                    A("Let the numbers answer", "You get what they're worth, for a year", c => So("The stranger writes for a while. It's a number. You'd thought you'd feel something.", () => c.Nerve(-10), () => c.Regard("gm", -8), () => Talks.Awarded(c.League, Talks.Award(c.League, 1), 1)), lean: ("open", -6)),
                    A("\"Ask {gm} who asked me to play through the wrist.\"", "It's true, and everybody in here will remember you said it", c => So("Nobody says anything. The stranger writes for longer this time.", () => c.Regard("gm", -28), () => c.Regard("trainer", -12), () => Talks.Awarded(c.League, Talks.Award(c.League, 1.12), 2)), nerve: 10, when: c => c.Fact("wrist") >= 1, lean: ("open", 14)),
                    A("\"I've sat through a year of him telling me I was important.\"", "Say what they told you, in front of them", c => So("{gm} looks at you then. The award's better than the numbers were. The handshake isn't.", () => c.Regard("gm", -18), () => Talks.Awarded(c.League, Talks.Award(c.League, 1.05), 1)), nerve: 12, when: c => c.Fact("wrist") < 1 && c.C.Trust >= 55, lean: ("open", 12)),
                    A("Take the offer they made in the hallway", "Less than you'd win, and nobody has to hear the rest", c =>
                    {
                        var pay = Contracts.Round25K((Talks.Award(c.League, 1) + (c.C.Offers?.Find(o => o.Kind == "deal")?.Salary ?? c.Me.Contract!.Salary)) / 2 * 0.95);
                        return So("{gm} shakes your hand, and means it. The lawyer's already closing the folder. You'll never know what was on the next page.", () => c.Regard("gm", 12), () => c.Trust(3), () => c.Nerve(4), () => Talks.Awarded(c.League, Math.Max(pay, c.Me.Contract!.Salary), 2));
                    }, lean: ("team", 10)),
                },
            };
        }

        /// <summary>Which knock this is: it's only talked about once.</summary>
        private static double Knock(Cast c) => c.League.Season * 1000 + (c.Me.Injury?.SinceDay ?? 0);

        private static bool Leaves(Cast c)
        {
            if (Biz(c).NoTrade == true && c.Fact("deadline") != 2) return false;
            // The door he left open, whether they want him, and how the season has gone.
            var chance = c.Fact("deadline") switch { 2 => 0.6, 1 => 0.25, _ => 0.1 } + (c.Clock("trade") ? 0.2 : 0) + (LastYear(c) ? 0.1 : 0) - (c.C.Trust - 50) * 0.004;
            return new Rng(Rng.DeriveSeed(c.League.Seed, $"career-deadline:{Js.Text(c.League.Season)}")).Chance(Math.Max(0.02, Math.Min(0.9, chance)));
        }

        /// <summary>A day on the wire: the worst team he'd play for takes him, or nobody does.</summary>
        private static string Wire(Cast c, bool works)
        {
            var mine = Ratings.Overall(c.Me);
            var (d, dress) = (c.Me.Pos == "D", c.Me.Pos == "D" ? 6 : 12);
            var points = Standings.Of(c.League).ToDictionary(r => r.TeamId, r => r.Pts);
            var to = c.League.Teams.Values().Where(t => t.Id != c.Team.Id && (c.Me.Contract?.Salary ?? 0) <= Contracts.CapRoom(c.League, t))
                .Where(t => Farm.NhlRoster(c.League, t).Count(p => p.Pos != "G" && p.Pos == "D" == d && p.Injury == null && Ratings.Overall(p) >= mine) < dress - 1).OrderBy(t => points.TryGetValue(t.Id, out var x) ? x : 0).FirstOrDefault();
            if (to != null && c.Rng.Chance(0.7))
            {
                c.Team.Roster = c.Team.Roster.Where(id => id != c.Me.Id).ToList();
                (c.Me.TeamId, c.Me.Farm) = (to.Id, null);
                to.Roster.Add(c.Me.Id);
                Farm.Log(c.League, "waiver-claim", to, c.Me, $"{to.City} claim {Signings.Name(c.Me)} off waivers from {c.Team.City}");
                Farm.Balance(c.League, c.Team);
                Farm.Balance(c.League, to);
                c.Fact("traded", 1);
                return So($"Eleven fifty-eight. {to.City} put in a claim. Somebody wanted you, and all it cost them was a phone call.", () => c.Nerve(12));
            }
            return works
                ? So("Noon comes. Thirty-one teams, and nobody. So you stay late, and the next day you stay late.", () => c.Nerve(-12), () => c.Learn(35, 12, "Staying late"), () => c.Trust(9), () => c.Line(6, 8, "He's seen you staying late"))
                : So("Noon comes. Thirty-one teams, and nobody. {gm} says that's good news. It's a strange kind of good news.", () => c.Nerve(-18), () => c.Line(4, 6, "They're stuck with you"), () => c.Rate("Checking", 3, 10, "Thirty-one teams"));
        }

        /// <summary>What's most worn.</summary>
        private static (string Id, string Name)? Worst(Cast c) => Body.Parts.Where(p => p.Id != "head").OrderByDescending(p => Body.Of(c.C, p.Id)).Select(p => ((string, string)?)(p.Id, p.Name)).First();

        /// <summary>Why he isn't worth it, from his own season.</summary>
        private static (string?, string)[] Case(Cast c)
        {
            var said = new List<(string?, string)>();
            if (c.League.SkaterStats.TryGet(c.Me.Id, out var s) && s.Gp > 0)
            {
                var (points, late) = (s.G + s.A, c.Games.Skip(Math.Max(0, c.Games.Count - 20)).Where(g => g.How is "played" or "simmed").ToList());
                if (late.Count >= 8) said.Add(("The lawyer", $"{Js.Text(points)} points in {Js.Text(s.Gp)} games. In the last {Js.Text(late.Count)} of them, when it mattered: {Js.Text(late.Sum(g => g.Goals + g.Assists))}."));
                else said.Add(("The lawyer", $"{Js.Text(points)} points in {Js.Text(s.Gp)} games."));
                if (82 - s.Gp >= 10) said.Add(("The lawyer", $"He missed {Js.Text(82 - s.Gp)}. We'd ask you to consider what a player is worth when he isn't there."));
                else if (s.Pm < 0) said.Add(("The lawyer", $"With him on the ice at even strength, the other team scored {Js.Text(-s.Pm)} more than we did."));
                else said.Add(("The lawyer", $"{Js.Text(Math.Round(s.Toi / s.Gp / 60))} minutes a night. That isn't what a coach gives a man he relies on."));
            }
            else said.Add(("The lawyer", "He didn't play for us last year. That's the whole of our case."));
            said.Add((null, "That's true, all of it. You sat in the next room to these people for a year."));
            return said.ToArray();
        }
    }
}
