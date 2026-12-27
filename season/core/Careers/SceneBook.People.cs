using System;
using System.Collections.Generic;

namespace HockeyGM.Season
{
    /// <summary>His five: what each of them wants, what they can teach him, and what happens to friends.</summary>
    internal static partial class SceneBook
    {
        /// <summary>One of his five says what he wants. The first of two.</summary>
        private static Func<Cast, double> Asks(string want) => c => c.Wants(want, 0) ? 55 : 0;
        private static Func<Cast, double> Comes(string want) => c => c.Wants(want, 1) ? 100 : 0;

        private static IEnumerable<Scene> Friends()
        {
            // ---- One start ----
            yield return new Scene
            {
                Id = "start-1", Title = "The other goalie", Kind = "road", Again = Year, Fits = Asks("start"),
                Where = _ => "The hotel gym, late. {friend} is on the bike with a towel over his head.",
                Lines = _ => Say(("{friend}", "The first team I had put me on waivers by text. They're on the schedule again next month. I don't want the job. I want that one night.")),
                Answers = new[]
                {
                    A("Ask {coach} for him", "It isn't your business, and {coach} will say so", c => So("\"Since when do you pick my goalies?\" But he writes something down.", () => c.Trust(-3), () => c.Regard("friend", 14), () => c.Fact("asked-start", 1), () => c.Step(14)), nerve: 7, lean: ("team", 8)),
                    A("\"Ask him yourself. I'll stand there.\"", "", c => So("He asks. His voice goes in the middle of it. You stand there.", () => c.Regard("friend", 8), () => c.Fact("asked-start", 0.5), () => c.Step(14), () => c.Nerve(3)), lean: ("open", 6)),
                    A("\"Shooting on you late at night is all I can offer.\"", "Your legs", c => So("So you do that. Forty pucks a night for a week, and he tells you which ones he never saw.", () => c.Regard("friend", 6), () => c.Rate("Shooting", 3, 12, "Forty pucks a night"), () => c.Rate("Endurance", -3, 5, "Forty pucks a night"), () => c.Step(14))),
                },
            };
            yield return new Scene
            {
                Id = "start-2", Title = "That one night", Kind = "bench", Again = Year, Fits = Comes("start"),
                Where = c => c.Fact("asked-start") >= 0.5 ? "Morning skate. {friend} leads them out, which means it's him." : "Morning skate. {friend} is at the far end again, with the kids shooting at him.",
                Lines = c => c.Fact("asked-start") >= 0.5 ? Say(("{friend}", "Don't say anything nice.")) : Say(("{friend}", "It's all right. It was a stupid thing to want.")),
                Answers = new[]
                {
                    A("\"I'm going to block everything for you.\"", "Block a shot in {blocks:4} of the next 4 games", c => So("\"Then I'll never get to see one.\" But he taps your shins when he goes by, both of them.", () => c.Promise("friend", "blocks", 4, "block shots for him"), () => c.Regard("friend", 8), () => c.End(c.Fact("asked-start") >= 0.5)), lean: ("team", 10),
                        kept: c => So("Whatever happens to him now, he had that night. He says you were in his way for most of it.", () => c.Regard("friend", 14), () => c.Nerve(6))),
                    A("\"High glove. He always goes high glove.\"", "On their best shooter", c => So("He knows. He's known for four years. But he laughs, and it's gone out of his shoulders.", () => c.Regard("friend", 10), () => c.Rate("Shooting", 2, 10, "You've been thinking like a goalie"), () => c.End(c.Fact("asked-start") >= 0.5), () => c.Light("f-goalie", 2, 6, "{friend} wanted one night, and you helped him laugh about it.", "friend"))),
                    A("Leave him alone", "Goalies like that", c => So("He nods at you across the ice, forty metres of it. That's a speech, from a goalie.", () => c.Nerve(6), () => c.Regard("friend", 3), () => c.End(c.Fact("asked-start") >= 0.5)), lean: ("open", -6)),
                },
            };

            // ---- He can't read it ----
            yield return new Scene
            {
                Id = "read-1", Title = "His glasses", Kind = "room", Again = Year, Fits = Asks("read"),
                Where = _ => "{friend} has been holding the same sheet of paper since the shower.",
                Lines = _ => Say(("{friend}", "Tell me what that says, would you? I left my glasses."), (null, "He doesn't wear glasses.")),
                Answers = new[]
                {
                    A("Read it to him, quietly", "", c => So("It's from his bank. You read it twice. He asks you what one of the words means, and looks at you to see what you'll do about it. You tell him what it means.", () => c.Regard("friend", 16), () => c.Step(20)), lean: ("open", -8)),
                    A("\"I could teach you. Nobody would know.\"", "Evenings, for weeks. Learn less from your games", c => So("He says he's got no idea what you mean. The next evening he knocks, with a children's book and a face like murder.", () => c.Regard("friend", 24), () => c.Learn(-15, 14, "Reading lessons"), () => c.Fact("teach-read", 1), () => c.Step(26)), nerve: 5, lean: ("team", 10)),
                    A("\"Where are your glasses?\"", "", c => So("He takes it back. \"Forget it.\" You could have done that better, and you'll have a while to think how.", () => c.Regard("friend", -14), () => c.Nerve(-3), () => c.Step(20)), lean: ("open", 8)),
                },
            };
            yield return new Scene
            {
                Id = "read-2", Title = "Clause nine", Kind = "phone", Again = Year, Fits = Comes("read"),
                Where = _ => "{friend} rings at eleven at night. There's paper moving.",
                Lines = c => c.Fact("teach-read") == 1 ? Say(("{friend}", "Clause nine. \"At the sole dis... discretion of the club.\" That's bad, isn't it? They told me it was nothing.")) : Say(("{friend}", "They want me to sign tonight. They say it's the same as the last one. Is it?")),
                Answers = new[]
                {
                    A("Go over there", "It'll be three in the morning", c => So("You read all of it. It isn't the same as the last one. He signs a different one on Friday, and somebody upstairs wonders who's been helping him.", () => c.Regard("friend", 20), () => c.Regard("gm", -7), () => c.Rate("Endurance", -4, 2, "Three in the morning"), () => c.End(true), () => c.Light("f-read", 3, 8, "You sat up until three with {friend} and read him his own contract.", "friend"))),
                    A("Give him {agent}'s number", "Then somebody else knows", c => So("{agent} sorts it out in an afternoon and never says a word about it. {friend} doesn't look at you for a week, and then he does.", () => c.Regard("friend", 4), () => c.Regard("agent", 8), () => c.End(true)), lean: ("open", 6)),
                    A("\"Sign it. It'll be fine.\"", "You want to go to sleep", c => So("It isn't fine. It's two years at half, and clause nine. He never says it was you.", () => c.Regard("friend", -25), () => c.Nerve(-8), () => c.Regard("gm", 5), () => c.End(false)), lean: ("team", -12)),
                },
            };

            // ---- After ----
            yield return new Scene
            {
                Id = "after-1", Title = "The notebook", Kind = "road", Again = Year, Fits = Asks("after"),
                Where = _ => "{friend} is drawing on the plane. Not faces. Arrows.",
                Lines = _ => Say(("{friend}", "I've got every practice we ever ran in here. When the knees stop I'd like it to have been for something. Want to be my first team?")),
                Answers = new[]
                {
                    A("\"Coach me.\"", "An hour after every practice. He's harder than {coach}", c => So("He is harder than {coach}. He's also right more often, and you'd never say so in either one's hearing.", () => c.Regard("friend", 14), () => c.Learn(20, 14, "{friend}'s first team".Replace("{friend}", c.N("friend"))), () => c.Nerve(-4), () => c.Step(22))),
                    A("Show the notebook to {coach}", "He didn't ask you to", c => So("{coach} keeps it for two days. It comes back with a drill circled, and on Thursday you run it.", () => c.Regard("friend", c.C.Trust >= 50 ? 18 : -6), () => c.Trust(3), () => c.Fact("notebook", 1), () => c.Step(22)), nerve: 5, lean: ("open", 12)),
                    A("\"You've got years.\"", "", c => So("He closes it. You both know how many. It isn't years.", () => c.Regard("friend", -4), () => c.Nerve(2), () => c.Step(22))),
                },
            };
            yield return new Scene
            {
                Id = "after-2", Title = "Somebody has to run the forwards", Kind = "office", Again = Year, Fits = Comes("after"),
                Where = _ => "One of the assistants is off sick. There's a whistle on {coach}'s desk.",
                Lines = _ => Say(("{coach}", "You know him. Can {friend} run a practice, or will they eat him?")),
                Answers = new[]
                {
                    A("\"He can.\"", "Your name's on it", c =>
                    {
                        if (c.Fact("notebook") == 1 || c.Rng.Chance(0.6)) return So("Forty minutes, no whistle after the first ten. {coach} watches from the seats with his arms folded, and then with them not folded.", () => c.Regard("friend", 22), () => c.Trust(6), () => c.Room(3), () => c.End(true), () => c.Light("f-coach-friend", 3, 7, "You told {coach} that {friend} could run a practice.", "friend"));
                        return So("They eat him. He blows the whistle eleven times and by the end nobody's stopping for it. He thanks you anyway.", () => c.Regard("friend", 6), () => c.Trust(-4), () => c.End(false));
                    }, nerve: 4),
                    A("\"Not yet.\"", "He'll hear you said it", c => So("He hears. He doesn't draw on the plane that week. Then he does, and it's better, and he shows you, to make a point.", () => c.Regard("friend", -16), () => c.Rate("OffIQ", 4, 20, "He made a point"), () => c.Trust(3), () => c.End(false)), lean: ("open", 8)),
                },
            };

            // ---- Homesick ----
            yield return new Scene
            {
                Id = "homesick-1", Title = "His phone's always on charge", Kind = "road", Again = Year, Fits = Asks("homesick"),
                Where = _ => "{friend} has the seat by the socket. He's been on the phone since the airport, and he isn't saying much.",
                Lines = _ => Say(("{friend}", "My mother puts it on the table while they eat. So I can hear the plates.")),
                Answers = new[]
                {
                    A("Have him over. Every Sunday", "Your Sundays", c => So("He eats like somebody is timing him. By the third week he's doing the washing up, and telling you how his mother does it.", () => c.Regard("friend", 20), () => c.Nerve(5), () => c.Learn(-8, 12, "Sundays"), () => c.Fact("sundays", 1), () => c.Step(24)), lean: ("team", 8)),
                    A("\"It stops. Took me a year.\"", "", c => So("\"A whole year?\" You should have said a month.", () => c.Regard("friend", 6), () => c.Nerve(3), () => c.Step(24)), lean: ("open", 8)),
                    A("Get him out on the ice early instead", "", c => So("He's first out and last off for two weeks. He's better. You're not sure he's better.", () => c.Regard("friend", 5), () => c.Rate("Skating", 3, 15, "Out early", "friend"), () => c.Rate("Skating", 2, 10, "Out early"), () => c.Step(24))),
                },
            };
            yield return new Scene
            {
                Id = "homesick-2", Title = "A bag in the hall", Kind = "home", Again = Year, Fits = Comes("homesick"),
                Where = _ => "It's one in the morning and {friend} is outside your door with everything he owns, which is one bag.",
                Lines = _ => Say(("{friend}", "There's a flight at six. Tell them for me?")),
                Answers = new[]
                {
                    A("\"Get in. We'll ring your mother.\"", "", c =>
                    {
                        if (c.Fact("sundays") == 1 || c.Rng.Chance(0.55)) return So("She tells him to stop being silly and put her on to you. She wants to know what you've been feeding him. He stays.", () => c.Regard("friend", 24), () => c.Nerve(6), () => c.End(true), () => c.Light("f-homesick", 3, 8, "You rang {friend}'s mother at one in the morning, and he didn't get on the plane.", "friend"));
                        return So("She cries. He cries. He misses the flight, and he's never quite here for the rest of the winter.", () => c.Regard("friend", 8), () => c.Rate("OffIQ", -4, 15, "Never quite here", "friend"), () => c.Nerve(-4), () => c.End(false));
                    }, lean: ("open", 6)),
                    A("Drive him to the airport", "{coach} will ask who did", c => So("He goes home for five days, and comes back brown and fat and himself. {coach} asks who drove him. You tell him.", () => c.Regard("friend", 28), () => c.Trust(-8), () => c.Hurt("friend", "Personal leave", 5), () => c.End(true)), nerve: 6, lean: ("reckless", 10)),
                    A("Ring {coach}", "It's his job", c => So("{coach} comes himself, in a coat over pyjamas. They sit in the car for an hour. {friend} stays, and he doesn't come to your door again.", () => c.Regard("friend", -18), () => c.Trust(7), () => c.End(true)), lean: ("team", 6)),
                },
            };

            // ---- One more contract ----
            yield return new Scene
            {
                Id = "contract-1", Title = "Eleven games", Kind = "bench", Again = Year, Fits = Asks("contract"),
                Where = _ => "{friend} has a number on the tape on his stick. It isn't his own.",
                Lines = _ => Say(("{friend}", "Fourteen more points and somebody has to give me two years. I've got a house I can't sell. So if you see me, you know. See me.")),
                Answers = new[]
                {
                    A("\"I'll see you.\"", "Set somebody up in {setup:8} of the next 8 games", c => So("He believes you, which is the trouble with it.", () => c.Promise("friend", "setup", 8, "set him up"), () => c.With("friend", 8), () => c.Step(22)), lean: ("team", 14),
                        kept: c => So("He got there. He shows you the piece of tape, folded very small.", () => c.Regard("friend", 24), () => c.Fact("fed", 1)), broken: c => So("He finished four short. He's cheerful about it, all day, at everybody.", () => c.Regard("friend", -18))),
                    A("\"I've got my own number.\"", "", c => So("\"Yeah.\" He tapes over his. \"Everybody does.\"", () => c.Regard("friend", -10), () => c.Rate("Shooting", 3, 10, "Your own number"), () => c.Step(22)), lean: ("team", -14)),
                    A("Tell {gm} what he does that isn't points", "Upstairs, on your own time", c => So("{gm} listens with a pen still in hand. \"You'd be surprised how few of you come up here about somebody else.\"", () => c.Regard("gm", 6), () => c.Regard("friend", 8), () => c.Fact("fed", 1), () => c.Step(22)), nerve: 7, lean: ("open", 8)),
                },
            };
            yield return new Scene
            {
                Id = "contract-2", Title = "Two years", Kind = "phone", Again = Year, Fits = Comes("contract"),
                Where = c => c.Fact("fed") == 1 ? "{friend} is in the car park, sitting on his own bonnet." : "{friend} is in the car park, in the car, with the engine off.",
                Lines = c => c.Fact("fed") == 1 ? Say(("{friend}", "Two years. From somebody else, though. They want it done before the summer.")) : Say(("{friend}", "They'll \"see where things are in September\". You know what that is?")),
                Answers = new[]
                {
                    A("\"Take the two years.\"", "", c => So("He nods for a while. Whatever he does in July, he'll have asked you first, and he'll remember what you said.", () => c.Regard("friend", 10), () => c.Nerve(-3), () => c.End(c.Fact("fed") == 1), () => c.Rate("Passing", -2, 8, "He's half gone already"))),
                    A("\"Stay, and we'll do it again.\"", "He's got a house he can't sell", c => So("He looks at you to see if you know what you're asking. \"All right,\" he says. He plays like a man of twenty-two for a month.", () => c.Regard("friend", 16), () => c.Rate("OffIQ", 4, 15, "Like he's twenty-two", "friend"), () => c.With("friend", 10), () => c.End(true), () => c.Light("f-stayed", 2, 5, "{friend} had two years somewhere else, and you asked him to stay.", "friend")), nerve: 6, lean: ("team", -4)),
                    A("Lend him what he needs for the house", "A quarter of a million, if you've got it", c => So("You do it on a handshake. He pays the first of it back in March, in an envelope, in cash, with the wrong date on it.", () => c.C.Business!.Saved -= 250_000, () => c.Regard("friend", 34), () => c.Nerve(4), () => c.End(true)), when: c => c.C.Business?.Saved >= 400_000, lean: ("reckless", 10)),
                },
            };

            // ---- The baby ----
            yield return new Scene
            {
                Id = "baby-1", Title = "Any day now", Kind = "room", Again = Year, Fits = Asks("baby"),
                Where = _ => "{friend} has packed the same bag three times this week.",
                Lines = _ => Say(("{friend}", "I missed the first one. Game in Phoenix. If it's a game night I'm going, I don't care, but somebody has to take my minutes, and he's going to ask who.")),
                Answers = new[]
                {
                    A("\"I'll take them.\"", "Your legs, whenever it comes", c => So("He puts his hand on the back of your neck and leaves it there a moment.", () => c.Regard("friend", 18), () => c.Rate("Endurance", -4, 6, "Two men's minutes"), () => c.Line(3, 6, "Two men's minutes"), () => c.Fact("minutes", 1), () => c.Step(12)), lean: ("team", 14)),
                    A("\"Tell {coach} now, not on the night.\"", "", c => So("He tells him. {coach} has four. He gives {friend} his own driver's number.", () => c.Regard("friend", 8), () => c.Trust(2), () => c.Step(12)), lean: ("open", 8)),
                    A("\"It's never a game night.\"", "", c => So("It's a game night.", () => c.Regard("friend", -6), () => c.Nerve(3), () => c.Step(12)), lean: ("reckless", 6)),
                },
            };
            yield return new Scene
            {
                Id = "baby-2", Title = "Second intermission", Kind = "bench", Again = Year, Fits = Comes("baby"),
                Where = _ => "{friend}'s phone is going in his boot. You both know who it is.",
                Lines = _ => Say(("{friend}", "It's 2-2. I can't leave at 2-2.")),
                Answers = new[]
                {
                    A("Throw him his car keys", "One man short, and everybody will see who did it", c => So("He goes in his skates. In his skates, across the car park. It's a girl. They lose the game and nobody has ever brought it up.", () => c.Regard("friend", 32), () => c.Trust(-5), () => c.Room(4), () => c.End(true), () => c.Light("f-baby", 5, 9, "At 2-2 you threw {friend} his car keys. It was a girl.", "friend")), nerve: 6, lean: ("reckless", 10)),
                    A("\"Twenty minutes. Then you fly.\"", "", c => So("He plays them like a man with a taxi waiting. He gets there with four minutes to spare, or eleven too late, depending on who's telling it.", () => c.Regard("friend", c.Rng.Chance(0.5) ? 10 : -12), () => c.Trust(4), () => c.End(true))),
                    A("Say nothing. It's his", "", c => So("He stays. He's named the first star, and he doesn't come out for it. He's never said you should have made him.", () => c.Regard("friend", -8), () => c.Nerve(-6), () => c.Rate("OffIQ", 3, 6, "Somewhere to put it", "friend"), () => c.End(false)), lean: ("open", -12)),
                },
            };

            // ---- His brother ----
            yield return new Scene
            {
                Id = "brother-1", Title = "It rings out", Kind = "road", Again = Year, Fits = Asks("brother"),
                Where = _ => "Every city, {friend} rings the same number from the corridor. It's never long.",
                Lines = _ => Say(("{friend}", "My brother. He was the good one. I was there when he did his knee, I was the one who... it was only a scrimmage.")),
                Answers = new[]
                {
                    A("Listen to all of it", "It takes until four", c => So("It takes until four. In the morning he's lighter, and you're the one who can't find his gloves.", () => c.Regard("friend", 20), () => c.Rate("Endurance", -3, 2, "Until four"), () => c.Step(20)), lean: ("open", -4)),
                    A("\"Stop ringing. Send him a ticket.\"", "", c => So("He hadn't thought of it. You can see him not wanting to have.", () => c.Regard("friend", 10), () => c.Fact("ticket", 1), () => c.Nerve(2), () => c.Step(20)), lean: ("open", 12)),
                    A("Ring the brother yourself", "He didn't ask you to", c => So("The brother has {friend}'s voice, and more in it. \"Does he know you're doing this?\" He asks what {friend} is like now. You tell him.", () => c.Fact("ticket", 2), () => c.Regard("friend", 4), () => c.Step(20)), nerve: 9, lean: ("reckless", 10)),
                },
            };
            yield return new Scene
            {
                Id = "brother-2", Title = "Section 112", Kind = "bench", Again = Year, Fits = Comes("brother"),
                Where = c => c.Fact("ticket") >= 1 ? "Warm-up. {friend} has stopped dead at the blue line, looking up." : "Warm-up. There's an empty seat {friend} keeps not looking at.",
                Lines = c => c.Fact("ticket") >= 1 ? Say(("{friend}", "He's wearing the jersey. He's wearing the bloody jersey.")) : Say(("{friend}", "I left him a ticket. I leave him one everywhere. It's a good seat.")),
                Answers = new[]
                {
                    A("Give him your shifts beside the brother's section", "{friend} goes out first, all night", c => So("He's awful for a period and then he isn't. Afterwards there are two of them in the corridor with the same walk, not saying anything.", () => c.Regard("friend", 24), () => c.Line(-2, 3, "He went out first"), () => c.Rate("OffIQ", 5, 6, "Somebody's watching", "friend"), () => c.End(c.Fact("ticket") >= 1)), lean: ("team", 14)),
                    A("Go up there after and sit down", "", c => So(c.Fact("ticket") >= 1 ? "You talk about skates for an hour. He says to tell {friend} he's still dropping his shoulder. You tell him. It's the best thing anybody's ever told him." : "You sit in it for a bit. It is a good seat. {friend} finds you there and laughs for the first time in a week.", () => c.Regard("friend", 16), () => c.Rate("Skating", 3, 12, "He's still dropping his shoulder", "friend"), () => c.Nerve(6), () => c.End(c.Fact("ticket") >= 1), () => c.Light("f-brother", 3, 7, "You sat down in section 112 beside {friend}'s brother.", "friend"))),
                    A("Leave them to it", "", c => So("It's theirs. You find out later how it went, the way everybody does.", () => c.Regard("friend", 4), () => c.Nerve(4), () => c.End(c.Fact("ticket") >= 1)), lean: ("open", -8)),
                },
            };

            // ---- Once ----
            yield return new Scene
            {
                Id = "cup-1", Title = "Fourteen years", Kind = "home", Again = Year, Fits = c => c.League.Phase == "regular-season" && Trades.WindowClosed(c.League) == null && c.Wants("cup", 0) ? 55 : 0,
                Where = _ => "{friend}'s kitchen. There's a shelf with nothing on it.",
                Lines = _ => Say(("{friend}", "My wife says put a plant there. I'm thirty-five. We're not winning it here, are we? You can say.")),
                Answers = new[]
                {
                    A("\"Ask them to send you somewhere that can.\"", "Then he goes", c => So("He goes up to see {gm} on Monday. \"I'll owe you for this,\" he says, \"or I'll never forgive you.\"", () => c.Regard("friend", 14), () => c.Fact("cup-ask", 1), () => c.Nerve(-4), () => c.Step(16)), lean: ("open", 8)),
                    A("\"We're winning it here.\"", "Points in {points:8} of the next 8 games", c => So("He looks at you for longer than the sentence took. \"Go on, then.\"", () => c.Promise("friend", "points", 8, "win it here"), () => c.Room(2), () => c.Step(16)), nerve: 6, lean: ("reckless", 10),
                        kept: c => So("\"All right,\" says {friend}. \"I'm watching.\" He's stopped looking at other teams' standings.", () => c.Regard("friend", 16), () => c.Rate("DefIQ", 4, 20, "Going on, then", "friend"))),
                    A("Buy him a plant", "", c => So("It's a fern. He names it after {coach}, and it does very well.", () => c.Regard("friend", 10), () => c.Nerve(6), () => c.Step(16)), lean: ("open", -6)),
                },
            };
            yield return new Scene
            {
                Id = "cup-2", Title = "The plant's gone", Kind = "phone", Again = Year, Fits = Comes("cup"),
                Where = _ => "{friend} rings from his garden. You can hear a dog.",
                Lines = c => c.Fact("cup-ask") == 1 ? Say(("{friend}", "{gm} says there's a team. It's a real one. They want to know by tonight, and I can't tell if I want it or if I only wanted to be asked.")) : Say(("{friend}", "I'm not going anywhere, am I? It's all right. I wanted to hear how it sounded.")),
                Answers = new[]
                {
                    A("\"Go. Ring me from the parade.\"", "You lose him", c =>
                    {
                        c.Regard("friend", 20);
                        c.Nerve(-6);
                        c.End(true);
                        c.Light("f-cup", 1, 3, "You told {friend} to go and win it somewhere else.", "friend");
                        Season.Life.Away(c.League, c.Team, c.P("friend"));
                        return "He's gone by the morning skate. His stall has a fern in it.";
                    }, when: c => c.Fact("cup-ask") == 1 && Trades.WindowClosed(c.League) == null, lean: ("team", 6)),
                    A("\"Stay. I need you here.\"", "", c => So("\"That'll do,\" he says. He plays the rest of the year with everything he's got, which isn't what it was, and is a lot.", () => c.Regard("friend", 18), () => c.Rate("Checking", 4, 25, "Everything he's got", "friend"), () => c.With("friend", 10), () => c.End(false), () => c.Fact("kept-him", 1)), nerve: 4, lean: ("open", 8)),
                    A("\"I can't tell you that.\"", "", c => So("\"No,\" he says. \"I suppose you can't.\" The dog barks at something. He stays, in the end, because staying is what happens if nobody says anything.", () => c.Regard("friend", -8), () => c.Nerve(3), () => c.End(false)), lean: ("open", -10)),
                },
            };

            // ---- Lessons ----
            yield return new Scene
            {
                Id = "lesson", Title = "The thing he does", Kind = "room", Again = 60, Fits = c => c.Teacher() ? 34 : 0,
                Where = _ => "Everybody else has gone. {friend} has a bucket of pucks and two sticks.",
                Lines = c => Say(("{friend}", $"You keep watching me do it. It's got a name, some of the boys call it {c.Teaches("friend")!.Name}. I'll show you once. Then I'll show you nine hundred times.")),
                Answers = new[]
                {
                    A("\"Show me.\"", "Twelve games of it. You learn a quarter less from everything else, and then it's yours for good", c => So("By Friday your hands hurt in places you didn't know were hands.", () => c.Fact("taught:" + c.Who["friend"], 1), () => People.Learn(c.League, c.P("friend"), 12), () => c.Learn(-25, 12, "Nine hundred times"), () => c.Regard("friend", 6)), nerve: 3),
                    A("\"I'll show you mine instead.\"", "He's the one who gets better", c => So("It's strange, saying out loud what your hands do. He has it in a week, and you understand it better than you did.", () => c.Fact("taught:" + c.Who["friend"], 1), () => c.Rate("Handling", 4, 25, "What you showed him", "friend"), () => c.Rate("OffIQ", 3, 25, "What you showed him", "friend"), () => c.Regard("friend", 14), () => c.Learn(10, 10, "You had to say it out loud")), lean: ("team", 12)),
                    A("\"Not tonight.\"", "", c => So("He shrugs and does it nine hundred times by himself.", () => c.Nerve(6), () => c.Regard("friend", -2))),
                },
            };
            yield return new Scene
            {
                Id = "burned", Title = "Eleven times", Kind = "tape", Again = Year, Fits = c => c.Played && !c.Won && c.Last!.Goals + c.Last.Assists == 0 && People.CanLearn(c.Life) && c.Beat() && c.Teaches("foe") != null ? 14 : 0,
                Where = _ => "Two in the morning, the laptop on your knees. {foe} goes round you again.",
                Lines = c => Say((null, "You've watched it eleven times. He looks one way, and you go. There isn't anything else to it."), (null, $"You could learn that. People call it {c.Teaches("foe")!.Name}. Nobody would thank you for it, and he'd know where you got it.")),
                Answers = new[]
                {
                    A("Learn it", "Fourteen games, by yourself, late. You learn a third less from everything else", c => So("You do it in the dark end of the rink where nobody can see. It looks stupid for ten days.", () => People.Learn(c.League, c.P("foe"), 14), () => c.Learn(-33, 14, "The dark end of the rink"), () => c.Nerve(-3)), nerve: 6),
                    A("Learn to stop it", "", c => So("You go to bed at four knowing exactly what he does with his left foot.", () => c.Rate("DefIQ", 4, 15, "His left foot"), () => c.Rate("Endurance", -3, 2, "Up until four"))),
                    A("Shut the laptop", "", c => So("It's one goal. There are eighty-two of these.", () => c.Nerve(8)), lean: ("hot", -8)),
                },
            };

            // ---- What happens to friends ----
            yield return new Scene
            {
                Id = "two-friends", Title = "Two of yours", Kind = "room", Again = Year, Fits = c => TwoOfHis(c) ? 22 : 0,
                Where = _ => "{friend} and {mate} aren't speaking. It started with a parking space.",
                Lines = _ => Say(("{friend}", "You're going to his thing on Saturday? No, go. I only want to know."), (null, "Across the room {mate} is taping a stick very slowly, so as to hear.")),
                Answers = new[]
                {
                    A("Go to {mate}'s", "", c => So("It's a good night. {friend} asks how it was, twice, on different days.", () => c.Regard("mate", 14), () => c.Regard("friend", -18), () => c.Nerve(4))),
                    A("Stay away from both", "", c => So("Now they've got something in common.", () => c.Regard("mate", -7), () => c.Regard("friend", -7), () => c.Rate("Handling", 2, 6, "A quiet Saturday"))),
                    A("Park in the space yourself. Every day", "", c => So("It takes them four days to work out it's you, and one more to work out it's funny.", () => c.Regard("mate", 7), () => c.Regard("friend", 7), () => c.Room(2)), nerve: 7, lean: ("reckless", 10)),
                },
            };
            yield return new Scene
            {
                Id = "other-bench", Title = "He's on their bench", Kind = "bench", Again = 120, Fits = c => OnTheirBench(c) ? 90 : 0,
                Where = _ => "{friend} is stretching on the other side of the red line, in the wrong colors.",
                Lines = _ => Say(("{friend}", "I told our goalie what you do when you're alone with him. Sorry. It's my job."), ("{friend}", "Ask me something. Go on. I owe you one now.")),
                Answers = new[]
                {
                    A("\"What's wrong with your defense?\"", "", c => So("He tells you, looking at the roof while he does it. He'll be off the team bus for a week if anybody saw.", () => c.Rate("OffIQ", 5, 2, "What he told you"), () => c.Rate("Shooting", -3, 2, "He told their goalie"), () => c.Regard("friend", -3))),
                    A("\"How's the house?\"", "", c => So("He talks about the house until they blow the horn at both of you.", () => c.Regard("friend", 12), () => c.Nerve(8), () => c.Rate("Shooting", -3, 2, "He told their goalie"))),
                    A("Change what you do", "It's worked for years", c => So("You go the other way all night. It feels like writing with your left hand, and it surprises everybody.", () => c.Rate("Handling", c.Rng.Chance(0.5) ? 4 : -3, 4, "The other way"), () => c.Learn(15, 4, "The other way")), nerve: 4, lean: ("reckless", 8)),
                },
            };
        }

        private static bool TwoOfHis(Cast c)
        {
            var two = (c.Life.Friends ?? new List<CareerFriend>()).FindAll(f => c.League.Players.TryGet(f.Id, out var p) && p.TeamId == c.Team.Id && p.Injury == null);
            if (two.Count < 2) return false;
            (c.Who["friend"], c.Who["mate"]) = (two[0].Id, two[^1].Id);
            return true;
        }

        private static bool OnTheirBench(Cast c)
        {
            if (Careers.Today(c.League) is not { } g || c.C.Stage == "camp") return false;
            var them = g.Home == c.Team.Id ? g.Away : g.Home;
            if ((c.Life.Friends ?? new List<CareerFriend>()).Find(f => c.League.Players.TryGet(f.Id, out var p) && p.TeamId == them && p.Injury == null && p.Farm != true) is not { } his) return false;
            c.Who["friend"] = his.Id;
            return true;
        }
    }
}
