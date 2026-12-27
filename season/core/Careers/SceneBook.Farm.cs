using System;
using System.Collections.Generic;
using System.Linq;

namespace HockeyGM.Season
{
    /// <summary>Being sent down, being there, and the phone call.</summary>
    internal static partial class SceneBook
    {
        /// <summary>What he's sat of his team's last eight.</summary>
        private static int Sat(Cast c) => c.Games.Skip(Math.Max(0, c.Games.Count - 8)).Count(g => g.How == "scratched");

        /// <summary>He's there to stay for a while: no scene about the place twice in a week.</summary>
        private static double There(Cast c, int games, double weight) => c.C.Away is { } a && a.Games >= games ? weight : 0;

        private static string FarmTown(Cast c) => Farm.Affiliate(c.League, c.League.Teams[Elsewhere.Parent(c.C.TeamId)]).City;

        private static string BigTown(Cast c) => c.League.Teams[Elsewhere.Parent(c.C.TeamId)].City;

        private static IEnumerable<Scene> FarmBook()
        {
            yield return new Scene
            {
                Id = "last-cut", Title = "The last cut", Kind = "office", Fits = _ => 0,
                Where = _ => "Eleven in the morning. There were two of you left yesterday. There's one chair.",
                Lines = c => Say(("{gm}", $"You weren't bad. I want you to hear that. But you'd sit here, and in {FarmTown(c)} you'd play every night.")),
                Answers = new[]
                {
                    A("\"What does he need to see?\"", "You go down, and you know what for", c => So("\"Your own end,\" says {gm}. \"He says he never has to look for the good ones. They're just there.\" You write it on your tape.", () => Elsewhere.Down(c.League), () => c.Learn(20, 15, "You know what he's looking for"), () => c.Rate("DefIQ", 2, 15, "They're just there"))),
                    A("Shake his hand and go and pack", "You go down. They'll remember how you took it", c => So("It takes four minutes to empty a stall. {gm} walks you to the door, which he didn't have to do.", () => c.Regard("gm", 14), () => c.Nerve(5), () => Elsewhere.Down(c.League)), lean: ("team", 10)),
                    A("\"I'm better than the man you kept.\"", "You might talk your way in. Nobody will be glad", c =>
                    {
                        if (c.Rng.Chance(0.35)) return So("{gm} looks at you for a while. \"Then be better than him.\" You're on the team. You're the last name on it, and everybody knows how it got there.", () => c.Trust(-5), () => c.Regard("gm", -8), () => c.Room(-3), () => c.Tell("You talked your way onto the team."));
                        return So("{gm} looks at you for a while. \"I hope so,\" he says. \"Go and show somebody.\"", () => c.Regard("gm", -10), () => Elsewhere.Down(c.League), () => c.Rate("OffIQ", 3, 12, "Better than the man they kept"));
                    }, nerve: 12, lean: ("hot", 12)),
                },
            };
            yield return new Scene
            {
                Id = "sent-down", Title = "Somebody in a coat", Kind = "office", Again = 30,
                Fits = c => c.Games.Count >= 8 && c.C.Trust < 40 && Sat(c) >= 5 && Elsewhere.CanGo(c.League) ? 130 : 0,
                Where = _ => "{gm} is in the coach's room with his coat on. It's nine in the morning. He's been waiting for you.",
                Lines = c => Say(("{gm}", $"You've watched {Js.Text(Sat(c))} of the last eight. I don't pay people to watch. {FarmTown(c)} play tonight, and they've got a spot.")),
                Answers = new[]
                {
                    A("Go, and play", "You go down. You'll play every night", c => So("{coach} says you'll be back. He says it to the door.", () => c.Regard("gm", 6), () => Elsewhere.Down(c.League), () => c.Nerve(8)), lean: ("team", 6)),
                    A("\"Give me one more night.\"", "You're in the lineup for two games. After that he won't ask", c => So("{gm} takes his coat off, and hangs it up where you can see it.", () => c.Line(14, 2, "One more night"), () => c.Rate("Endurance", 3, 2, "One more night"), () => c.Fact("one-night", c.Life.Day)), nerve: 12, lean: ("reckless", 6), when: c => c.Fact("one-night") == 0 || c.Life.Day - c.Fact("one-night") > 100),
                    A("\"Then trade me.\"", "You stay, and you sit, and they start ringing people", c => So("\"I'll make some calls,\" says {gm}. It isn't a threat. It's just what he does all day.", () => c.Regard("gm", -16), () => c.Trust(-4), () => c.Trouble("trade", "They're listening", "You're traded, to whoever will have you.", 4, 8)), lean: ("hot", 10), when: c => Trades.WindowClosed(c.League) == null),
                },
            };
            yield return new Scene
            {
                Id = "farm-first", Title = "A strip of tape with your name on it", Kind = "room", Again = 60, Place = "farm", Fits = c => c.C.Away!.Games == 0 ? 140 : 0,
                Where = c => $"{FarmTown(c)}. The ceiling's low, and there's a bucket under one corner of it. Your name's on a strip of tape.",
                Lines = c => Say(("{coach}", $"I've had four hundred of you. Some of them are on television. The rest sell trucks, and they're good at it. What do you want to know?")),
                Answers = new[]
                {
                    A("\"What did the ones on television do?\"", "He'll tell you, and then he'll expect it", c => So("\"They stopped asking when they were going up.\" He shows you a drill. He shows you again at the end of the week, when you've stopped doing it.", () => c.Trust(5), () => c.Learn(20, 20, "What the others did"))),
                    A("\"I won't be here long.\"", "", c => So("\"No,\" he says. \"Nobody is.\" Behind you, somebody who has been here nine years laughs into his coffee.", () => c.Trust(-5), () => c.Room(-4), () => c.Rate("Shooting", 3, 10, "Not here long"), () => c.Rate("Handling", 3, 10, "Not here long")), lean: ("hot", 12)),
                    A("Sit down and tie your skates", "", c => So("The man on your left moves his bag over without being asked. That's all that happens, and it's plenty.", () => c.Room(7), () => c.Nerve(8)), lean: ("team", 8)),
                },
            };
            yield return new Scene
            {
                Id = "farm-bus", Title = "Six hours", Kind = "road", Again = 90, Place = "farm", Fits = c => c.Old() ? There(c, 3, 34) : 0,
                Where = _ => "Two in the morning, somewhere flat. Everybody's asleep but the driver, and {old}, who has done this for longer than you've been shaving.",
                Lines = c => Say(("{old}", $"I had eleven games up there, once. One assist. The goal got taken back the next day, so no assists. You want half this sandwich?")),
                Answers = new[]
                {
                    A("\"Why do you still do it?\"", "", c => So("He thinks about it for about ten miles. \"The first five minutes,\" he says. \"Every night. You'll see.\" You do see.", () => c.Regard("old", 22), () => c.Learn(12, 12, "The first five minutes"), () => c.Nerve(5))),
                    A("Take the half and say nothing", "It's a good sandwich", c => So("Egg. The two of you watch the road come at you. It's the best you've slept in weeks, once you do.", () => c.Regard("old", 12), () => c.Nerve(14)), lean: ("open", -4)),
                    A("Watch your shifts on the laptop", "You'll be gray tomorrow", c => So("He looks over once. \"Don't,\" he says. \"It's worse in the morning.\" It isn't. You've found something.", () => c.Nerve(-9), () => c.Trust(3), () => c.Rate("OffIQ", 4, 6, "Two in the morning, somewhere flat")), lean: ("open", -6)),
                },
            };
            yield return new Scene
            {
                Id = "farm-three", Title = "Three in three nights", Kind = "room", Again = 45, Place = "farm", Fits = c => c.Me.Injury == null ? There(c, 8, 30) : 0,
                Where = _ => "Sunday, three in the afternoon. The bus got in at five. There's a line at the coffee, and nobody in it is talking.",
                Lines = _ => Say(("{coach}", "I've got nine men who can skate and eleven who'll tell me they can. Which are you?")),
                Answers = new[]
                {
                    A("\"I can skate.\"", "More ice. Your legs pay for it, and they keep the receipt", c => So("You can, for two periods. In the third you find out what the other thing is that people run on.", () => c.Trust(7), () => c.Line(5, 4, "He can skate"), () => Body.Wear(c.League, "legs", 1.2), () => c.Rate("Endurance", -3, 3, "Three in three nights")), lean: ("reckless", 8)),
                    A("\"I'll tell you I can.\"", "", c => So("He laughs, and it surprises him. \"Third line. Don't die on me.\"", () => c.Trust(2), () => c.Nerve(3), () => c.Rate("Skating", -2, 2, "Three in three nights")), lean: ("open", 8)),
                    A("\"Ask me tomorrow.\"", "Short shifts today: {short:3} of the next 3", c => So("\"There isn't one tomorrow.\" But he keeps you short, and you're the only one with legs at the end.", () => c.Promise("coach", "short", 3, "keep them short"), () => c.Nerve(6))),
                },
            };
            yield return new Scene
            {
                Id = "farm-scout", Title = "The man with the notebook", Kind = "bench", Again = 50, Place = "farm", Fits = c => c.League.Phase == "regular-season" ? There(c, 5, 36) : 0,
                Where = c => $"Warm-up. There's a man in the ninth row with a notebook and a {BigTown(c)} pin, eating popcorn like it's evidence.",
                Lines = c => Say((null, "Everybody has seen him. Everybody's pretending they haven't. Four men have retaped their sticks.")),
                Answers = new[]
                {
                    A("Show him a goal scorer", "Two shots or more in {shoot:4} of the next 4", c => So("Shoot, then. From the car park, if you have to. He writes something down in the first minute.", () => c.Promise("coach", "shoot", 4, "show him a goal scorer"), () => c.Rate("Shooting", 3, 4, "The ninth row"), () => c.Rate("DefIQ", -2, 4, "The ninth row")),
                        kept: c => So("The man with the notebook has rung upstairs about you. You know because he told the bus driver.", () => c.Fact("noticed", c.Life.Day), () => c.Trust(3)), lean: ("hot", 8)),
                    A("Show him what they're short of", "Be back on their rushes in {back:5} of the next 5", c => So("They've got goal scorers. They've got four men who can't find their own net with a map. You go and stand where those men aren't.", () => c.Promise("coach", "back", 5, "show him what they're short of")),
                        kept: c => So("\"He asked me about you,\" says {coach}. \"He asked me if you're always like that. I lied and said yes.\"", () => c.Fact("noticed", c.Life.Day), () => c.Trust(5), () => c.Regard("gm", 6)), lean: ("team", 8)),
                    A("Wave to him", "", c => So("He waves back, and then remembers what he's for. You play as if nobody's there, which is how you should have played the last six.", () => c.Nerve(9), () => c.Rate("Handling", 2, 5, "As if nobody's there")), lean: ("open", 6)),
                },
            };
            yield return new Scene
            {
                Id = "farm-other", Title = "They took somebody else", Kind = "room", Again = Year, Place = "farm", Fits = c => c.League.Phase == "regular-season" && c.C.Trust >= 50 && c.Linemate(p => p.Pos != "G") ? There(c, 12, 26) : 0,
                Where = c => $"The stall next to yours is empty. {{mate}} is on a plane to {BigTown(c)}, for a night or two. He has left his good towel.",
                Lines = _ => Say(("{coach}", "They asked me for a man who can kill penalties. If they'd asked me for the best one I had, I'd have said something else.")),
                Answers = new[]
                {
                    A("Ring him before he plays", "", c => So("He's standing in a hallway somewhere, whispering. \"There's a man here who only does the bananas,\" he says. You laugh until he has to go.", () => c.Regard("mate", 20), () => c.Nerve(2)), lean: ("team", 10)),
                    A("Kill penalties", "It's a job. Learn it", c => So("You ask to. It hurts, mostly, and there's nobody up there who can do it and also do what you do.", () => c.Rate("DefIQ", 4, 15, "Killing penalties"), () => c.Rate("Checking", 2, 15, "Killing penalties"), () => c.Rate("Shooting", -2, 15, "Killing penalties"), () => c.Trust(5), () => c.Fact("noticed", c.Life.Day)), lean: ("team", 5)),
                    A("Use his good towel", "", c => So("It is a good towel.", () => c.Nerve(8), () => c.Regard("mate", -6)), lean: ("hot", 5)),
                },
            };
            yield return new Scene
            {
                Id = "farm-rent", Title = "The first of the month", Kind = "home", Again = Year, Place = "farm", Fits = c => c.Linemate(p => p.Pos != "G") ? There(c, 6, 22) : 0,
                Where = _ => "Four of you share a house. The sofa came with it. {mate} is standing in the kitchen with an envelope and no money in it.",
                Lines = _ => Say(("{mate}", "It's my mother's roof. I sent it before I'd counted. Two weeks. You know I'm good for it. I'm fairly sure I'm good for it.")),
                Answers = new[]
                {
                    A("Pay his share", "You won't get it back, and it won't be mentioned", c => So("You don't get it back. In March somebody goes for your head behind the net, and {mate} gets there before the linesman does.", () => c.Regard("mate", 26), () => { if (c.C.Business != null) c.C.Business.Saved = Math.Max(0, c.C.Business.Saved - 5000); }), lean: ("team", 10)),
                    A("Go to the landlord with him", "An evening, and some charm", c => So("The landlord has a son who plays. The landlord's son gets a stick, and lessons, and {mate} gets until the fifteenth.", () => c.Regard("mate", 13), () => c.Nerve(-4), () => c.Room(2)), lean: ("open", 8)),
                    A("\"I'm short as well.\"", "", c => So("He says no problem. He sells his television. It's very quiet on Tuesdays.", () => c.Regard("mate", -10), () => c.Nerve(-4)), lean: ("team", -10)),
                },
            };
            yield return new Scene
            {
                Id = "farm-lady", Title = "Section six", Kind = "bench", Again = Year, Place = "farm", Fits = c => c.Played && c.Last!.Home ? There(c, 10, 18) : 0,
                Where = _ => "She has had the same seat by the tunnel for thirty-one years. She has a bell. She rings it when somebody's lazy.",
                Lines = _ => Say(("The woman with the bell", "Number fourteen used to turn that way too. I told him. He's got a ring now, a real one, he came and showed me. Turn the other way.")),
                Answers = new[]
                {
                    A("Turn the other way", "It'll feel wrong for a week", c => So("It feels wrong for a week. She doesn't ring the bell. On Friday you go round a man as if he'd been painted there.", () => c.Rate("Skating", -2, 3, "Turning the other way"), () => c.Rate("Handling", 4, 18, "Turning the other way"), () => c.Learn(8, 12, "Section six"))),
                    A("Sign something for her", "", c => So("She doesn't want anything signed. She wants you to sit down for a minute. She has a flask. You sit down for a minute.", () => c.Nerve(14)), lean: ("open", 8)),
                    A("\"Thanks for coming out.\"", "", c => So("The bell goes twice, in the second period. {coach} looks round to see who it's for.", () => c.Trust(-2), () => c.Rate("Skating", 2, 6, "The bell")), lean: ("open", -8)),
                },
            };
            yield return new Scene
            {
                Id = "farm-run", Title = "Two rounds in", Kind = "phone", Again = Year, Place = "farm", Fits = c => c.C.Away!.Run is { Round: >= 2, Wins: <= 1 } && StillIn(c) && c.C.Trust >= 50 ? 110 : 0,
                Where = c => $"{BigTown(c)} are still playing as well. {{gm}} wants another body around, in case. In case means a suit.",
                Lines = c => Say(("{gm}", "You'd skate with us. You'd see what it's like in there. I can't tell you you'd play.")),
                Answers = new[]
                {
                    A("Go", "You're with the big team for the rest of theirs, and you'll mostly watch", c => So("{coach} here shakes your hand and doesn't say what he thinks, which is how you find out.", () => c.Regard("gm", 6), () => Elsewhere.Up(c.League, "called")), lean: ("team", -8)),
                    A("\"I'd like to finish this one.\"", "You stay, and the whole room hears about it", c => So("There's a silence on the line. \"That's the right answer,\" says {gm}. \"I didn't want to have to tell you.\" You walk into the room, and somebody has already told them.", () => c.Regard("gm", 12), () => c.Room(14), () => c.Trust(10), () => c.Rate("OffIQ", 3, 14, "Finishing this one"), () => c.Rate("DefIQ", 3, 14, "Finishing this one")), lean: ("team", 14)),
                },
            };
            yield return new Scene
            {
                Id = "the-call", Title = "Six in the morning", Kind = "phone", Again = 20, Place = "farm", Fits = c => c.Rng.Chance(Elsewhere.Wanted(c.League)) ? 150 : 0,
                Where = _ => "Your phone's on the floor, going round in circles. It's still dark.",
                Lines = c => Say(("{coach}", $"There's a flight at ten past eight. You're going to {BigTown(c)}. Bring a suit. If you haven't got one, bring somebody else's.")),
                Answers = new[]
                {
                    A("\"Thank you. For all of it.\"", "", c => So("\"Don't come back,\" he says. It's the nicest thing he has said to anybody all year.", () => c.Nerve(14), () => Elsewhere.Up(c.League, "called"), () => c.Room(4)), lean: ("team", 8)),
                    A("Ring home first", "They'll be asleep. They won't mind", c => So("Your father doesn't say anything for a while. You can hear him sitting down. Then he asks what time the game is there, and what time that is here, and then he asks again.", () => c.Regard("family", 22), () => c.Nerve(20), () => Elsewhere.Up(c.League, "called"))),
                    A("\"Who's hurt?\"", "Know whose job it is", c => So("He tells you. You spend the flight learning a man's job off a phone: where he stands, whom he covers, what he can't do.", () => Elsewhere.Up(c.League, "called"), () => c.Learn(15, 6, "Another man's job")), lean: ("hot", 5)),
                },
            };
            yield return new Scene
            {
                Id = "back-up", Title = "The same door", Kind = "office", Again = 20, Fits = c => c.Fact("called") >= 1 ? 135 : 0,
                Where = _ => "Your name's on the board. Somebody has spelled it right. There's a man in this room whose bag is gone.",
                Lines = c => Say(("{coach}", c.Fact("called") == 2 ? "Somebody's hurt, or you wouldn't be here. That's how everybody got here. What's different from last time?" : "He says you're ready. He's said that about two men in six years, so I'm listening. What's different?")),
                Answers = new[]
                {
                    A("\"You won't have to look for me.\"", "Back on their rushes in {back:5} of the next 5", c => So("He writes something next to your name. It's a number, and it's a line higher than you'd have guessed.", () => c.Fact("called", 0), () => c.Line(5, 5, "You won't have to look for him"), () => c.Promise("coach", "back", 5, "be where you should be")), lean: ("team", 8)),
                    A("\"I'm not afraid of it any more.\"", "", c => So("You hadn't known that until you said it. You're out for the first shift, and it's only hockey.", () => c.Fact("called", 0), () => c.Nerve(12), () => c.Line(3, 3, "Not afraid of it"), () => c.Rate("Handling", 3, 8, "It's only hockey")), lean: ("open", 8)),
                    A("\"Nothing. You just weren't watching.\"", "He'll be watching now", c => So("Somebody drops a roll of tape. {coach} nearly smiles. \"I'm watching,\" he says.", () => c.Fact("called", 0), () => c.Line(9, 3, "He's watching"), () => c.Trust(-4), () => c.Rate("Shooting", 3, 6, "He's watching")), nerve: 8, lean: ("hot", 12)),
                },
            };
        }

        /// <summary>The big team are still in it too.</summary>
        private static bool StillIn(Cast c) => c.League.Phase == "playoffs" && LeagueYear.Upcoming(c.League).Any(g => g.Home == Elsewhere.Parent(c.C.TeamId) || g.Away == Elsewhere.Parent(c.C.TeamId));
    }
}
