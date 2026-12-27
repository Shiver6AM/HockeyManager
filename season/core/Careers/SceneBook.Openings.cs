using System;
using System.Collections.Generic;
using System.Linq;

namespace HockeyGM.Season
{
    /// <summary>Where he comes from: two people, something owed, and what's always held against him (Openings.cs). And how highly he was picked.</summary>
    internal static partial class SceneBook
    {
        /// <summary>Only for one who began that way.</summary>
        private static double From(Cast c, string opening, double weight) => c.C.Opening == opening ? weight : 0;

        private static IEnumerable<Scene> OpeningBook()
        {
            // ---- The rink rat: a small town, and his father runs the ice ----
            yield return new Scene
            {
                Id = "r-list", Title = "Eleven names", Kind = "room", Place = "any", Fits = c => From(c, "rink-rat", c.Games.Count >= 3 ? 40 : 0),
                Where = _ => "In the bottom of your bag, under the tape, there's a page out of a school notebook. Your father put it there and didn't say so.",
                Lines = _ => Say((null, "Eleven names, and what each of them gave. Forty dollars. Twenty. \"Gas.\" It's what it cost to send you to the last camp but three. The hat went round at the rink.")),
                Answers = new[]
                {
                    A("Pay them back, all eleven", "It isn't much money now", c => So("Nine of them send it straight back. One frames the check. The last one, the man who gave gas, asks if you'd come and see his boy skate some time.", () => Pay(c, 2000), () => c.Regard("family", 10), () => c.Light("f-list", 3, 7, "Eleven people had put money in a hat. The last asked for something else.")), lean: ("team", 8)),
                    A("Tape it inside your stall", "You'll see it every day", c => So("People ask. After a while they stop asking, and one of the young ones copies it: he's got nineteen names.", () => c.Rate("Endurance", 3, 30, "Eleven names"), () => c.Room(3), () => c.Light("f-list", 3, 7, "Eleven people had put money in a hat. Their names went up in a stall.")), lean: ("open", 8)),
                    A("Put it back under the tape", "", c => So("It's there if you need it. You know what it says.", () => c.Nerve(8), () => c.Learn(10, 10, "You know what it says")), lean: ("open", -8)),
                },
            };
            yield return new Scene
            {
                Id = "r-tommy", Title = "Tommy did the ice", Kind = "phone", Place = "any", Fits = c => From(c, "rink-rat", c.Games.Count >= 18 ? 26 : 0),
                Where = _ => "It's Tommy, who has never rung you in his life. He's whispering, because he's in your father's office.",
                Lines = _ => Say(("Tommy", "He fell off the machine. Tuesday. He says I'm not to tell you, so I'm not telling you. He's in here with his boot off doing the books. It's about this big. The ankle.")),
                Answers = new[]
                {
                    A("Ring him and don't say how you know", "", c => So("\"What's Tommy been saying?\" says your father, before you've said anything. Then he tells you about the ankle for forty minutes.", () => c.Regard("family", 14), () => c.Nerve(4)), lean: ("open", 4)),
                    A("Pay for a new machine", "It'll cost you, and he'll be furious", c => So("It arrives on a truck with a bow on it. He doesn't speak to you for nine days. Tommy sends a picture of him asleep on it.", () => Pay(c, 90_000), () => c.Regard("family", 26), () => c.Nerve(6)), lean: ("team", 8), when: c => c.C.Business?.Saved >= 120_000),
                    A("Go, on Sunday, and do the ice", "You'll play tired on Tuesday", c => So("Four in the morning, twice round, and the lights come on in one half and then the other. You'd forgotten how it smells. You'd forgotten it was yours.", () => c.Nerve(26), () => c.Regard("family", 18), () => c.Rate("Skating", -2, 2, "Up at four on Sunday"), () => c.Rate("Skating", 2, 25, "The ice at home")), lean: ("reckless", 5)),
                },
            };
            yield return Fuse("f-list", "The man who gave gas", "phone", false, _ => "A number from home. It's the man who gave gas. He's never asked anybody for anything, and you can hear him not wanting to.",
                _ => Say((null, "\"You remember my boy? He's sixteen. There's a camp in the city, and he's good, I think he's good, I don't know what good is. And it's a long way. And I thought, who'd know what it's like.\"")),
                A("\"He can stay with me.\"", "", c => So("He's good. He eats everything you own. In the evenings he asks what you did about the angry ones, and you find you know.", () => c.Nerve(28), () => c.Regard("family", 14), () => c.Learn(12, 20, "Telling a boy about the angry ones")), lean: ("team", 8)),
                A("Put the hat round", "Your room, this time", c => So("You take a helmet round the room. It takes four minutes and comes back with eleven thousand dollars and a sandwich in it.", () => c.Room(8), () => c.Nerve(20)), lean: ("open", 6)),
                A("Send gas", "He'll know what you mean", c => So("He does. He laughs until he has to put the phone down, and then he drives him there himself.", () => c.Nerve(16), () => c.Regard("family", 8))));

            // ---- The name: his father played nine hundred games ----
            yield return new Scene
            {
                Id = "n-nose", Title = "You've got his chin", Kind = "room", Place = "big", Fits = c => From(c, "name", c.Vet() && c.Games.Count >= 1 ? 90 : 0),
                Where = _ => "{vet} sits down opposite you and looks at your face for longer than is polite.",
                Lines = _ => Say(("{vet}", "Your father broke my nose in my first game. Then he bought me a drink and told me how to stop it happening again. So I don't know whether I like you. I thought you should know that.")),
                Answers = new[]
                {
                    A("\"How do you stop it happening again?\"", "", c => So("\"Chin down,\" he says, \"and don't be there.\" He moves your elbow with two fingers. He liked your father, it turns out.", () => c.Regard("vet", 18), () => c.Rate("Checking", 4, 20, "Chin down, and don't be there")), lean: ("team", 6)),
                    A("\"I'm not him.\"", "", c => So("\"No,\" he says. \"He was taller.\" But he uses your first name after that, and nobody else does yet.", () => c.Regard("vet", 10), () => c.Fact("not-him", 1), () => c.Nerve(6)), lean: ("open", 8)),
                    A("\"He says you walked into it.\"", "", c => So("There's a pause, and then the whole row's laughing, {vet} last. It'll be told again. It'll get better.", () => c.Room(6), () => c.Regard("vet", 4)), nerve: 6, lean: ("hot", 6)),
                },
            };
            yield return new Scene
            {
                Id = "n-stands", Title = "Row four", Kind = "bench", Place = "any", Again = Year, Fits = c => From(c, "name", c.Games.Count >= 6 && c.Last!.Home ? 32 : 0),
                Where = _ => "Your father's in row four. Every time the whistle goes, they put him on the big screen. They haven't put you on it yet.",
                Lines = _ => Say((null, "He's waving, the way he does, as if he were cleaning a window. Eighteen thousand people are on their feet for a man eating a pretzel.")),
                Answers = new[]
                {
                    A("Ask him to sit somewhere else", "He'll do it. He won't say anything about it", c => So("Next time he's behind a pillar at the top with his collar up. An usher asks for his ticket. He's never been so happy.", () => c.Regard("family", -4), () => c.Rate("OffIQ", 3, 12, "Nobody in row four"), () => c.Fact("not-him", 1)), nerve: 8, lean: ("open", 8)),
                    A("Give them something else to look at", "Two shots or more in {shoot:4} of the next 4", c => So("You go over the boards as if they owed you something.", () => c.Promise("coach", "shoot", 4, "give them something else to look at")), lean: ("hot", 8),
                        kept: c => So("They put you on the big screen on Saturday. Your father's in row four, pointing at it, telling people.", () => c.Nerve(16), () => c.Regard("family", 14), () => c.Regard("press", 6)), broken: c => So("They put him on the screen again. The sign behind him says WE WANT THE OLD ONE.", () => c.Nerve(-12))),
                    A("Wave back", "", c => So("You've not done that since you were nine. It gets a bigger cheer than he did.", () => c.Nerve(10), () => c.Regard("family", 12), () => c.Trust(-1)), lean: ("open", 6)),
                },
            };
            yield return new Scene
            {
                Id = "n-rings", Title = "He watched it twice", Kind = "phone", Place = "any", Again = 80, Fits = c => From(c, "name", c.Played && !c.Won && c.Last!.After < c.Last.Before ? 34 : 0),
                Where = _ => "Your father. It's eleven at night. He's got the game on in the background, and he's stopped it.",
                Lines = _ => Say(("Your father", "You're dropping your shoulder. Second period, I've got it here. I used to do that. It took me six years and a doctor.")),
                Answers = new[]
                {
                    A("\"Show me.\"", "", c => So("He talks you through it until one in the morning. He's right, which is the worst of it. {coach} notices in a week, and thinks it was the coaches.", () => c.Regard("family", 10), () => c.Rate("Shooting", 4, 15, "You're not dropping your shoulder"), () => c.Nerve(-5))),
                    A("\"Can you just be my dad tonight?\"", "", c => So("The game goes off in the background. There's a long silence with your mother's voice in it. \"Did you eat?\" he says.", () => c.Regard("family", 18), () => c.Nerve(18)), nerve: 6, lean: ("open", 12)),
                    A("Say you're asleep", "", c => So("\"All right,\" he says. \"It's the left one.\"", () => c.Regard("family", -6), () => c.Nerve(3), () => c.Rate("Shooting", 2, 6, "It's the left one")), lean: ("open", -10)),
                },
            };
            yield return new Scene
            {
                Id = "n-cut", Title = "The other name on the list", Kind = "phone", Place = "any", Fits = c => From(c, "name", c.Games.Count >= 14 ? 28 : 0),
                Where = _ => "A message, from somebody you haven't thought about since you were fifteen. That's what's wrong with it. You haven't thought about him.",
                Lines = _ => Say((null, "\"Saw you on TV. I was the other one, that spring. They had one spot and they told my mum it was close. My dad drove a bus. I'm not angry any more. I just wondered if you knew.\"")),
                Answers = new[]
                {
                    A("\"I knew.\"", "It's true", c => So("He doesn't answer for a week. Then: \"Thanks. Everybody else always said they didn't.\"", () => c.Nerve(-6), () => c.Light("f-cut", 4, 8, "There'd been one spot, and two boys, and one of them had your name.")), nerve: 6, lean: ("open", 14)),
                    A("Ask your father", "", c => So("He's quiet on the phone. \"I never made a call,\" he says. \"I didn't have to, did I.\" You send that, word for word.", () => c.Regard("family", -8), () => c.Nerve(4), () => c.Light("f-cut", 4, 8, "There'd been one spot, and two boys, and your father didn't have to call."))),
                    A("Leave it", "", c => So("It stays there with its little number on it. You play three very good games.", () => c.Rate("OffIQ", 3, 4, "Somebody else's spot"), () => c.Nerve(-4), () => c.Fact("cut-left", 1), () => c.Light("f-cut", 4, 8, "There'd been one spot, and two boys. One of them wrote to you once.")), lean: ("open", -12)),
                },
            };
            yield return new Scene
            {
                Id = "n-other", Title = "Somebody's father", Kind = "home", Place = "big", Big = false, Fits = c => From(c, "name", c.Years >= 2 && c.C.Trust >= 62 ? 60 : 0),
                Where = _ => "Your father rings from a hardware store. He's laughing so much that he has to go outside.",
                Lines = _ => Say(("Your father", "Fellow at the counter looks at my card. Looks at me. He says: any relation? I said, to who? And he said your name. Your name. Nine hundred games. He wanted to know what you were like.")),
                Answers = new[]
                {
                    A("\"What did you tell him?\"", "", c => So("\"I said you were taller,\" he says. You're not. You both know who's taller.", () => c.Nerve(40), () => c.Regard("family", 24), () => c.Fact("not-him", 1), () => c.Tell("Somebody asked your father if he was any relation."))),
                    A("Say nothing for a bit", "", c => So("Neither does he. There's a truck reversing. It's the best phone call you've ever had, and there's nothing in it.", () => c.Nerve(34), () => c.Regard("family", 20), () => c.Rate("OffIQ", 3, 40, "Any relation?"), () => c.Tell("Somebody asked your father if he was any relation.")), lean: ("open", -4)),
                },
            };
            yield return Fuse("f-cut", "The one who didn't get the spot", "office", false, _ => "A man in a good coat is waiting outside the room. He's with the other team: he finds players for them. He's got his father's hands. You know that because you once sat behind them on a bus.",
                _ => Say((null, "\"I was going to say I look for the other one,\" he says. \"That's my whole job. Whoever it's close with. I go and find him.\"")),
                A("\"How many have you found?\"", "", c => So("\"Nineteen,\" he says. \"Four of them are playing tonight.\" He tells you which. You can't stop watching them.", () => c.Nerve(c.Fact("cut-left") == 1 ? 6 : 22), () => c.Learn(12, 20, "Whoever it's close with"))),
                A("\"I'm sorry.\"", "", c => So("\"I know you are,\" he says. \"I've got a house. It was a hockey team.\" He shakes your hand, and means that as well.", () => c.Nerve(24)), lean: ("open", 10)));

            // ---- The late one: he started at eleven, and somebody paid for it ----
            yield return new Scene
            {
                Id = "l-drill", Title = "Everybody knows Horseshoe", Kind = "bench", Place = "any", Fits = c => From(c, "late-start", c.Games.Count >= 1 ? 90 : 0),
                Where = _ => "{coach} blows the whistle and says \"Horseshoe\", and nineteen men skate off to nineteen different places. You're still standing there.",
                Lines = _ => Say(("{coach}", "Horseshoe. You did it when you were eight. Everybody did it when they were eight.")),
                Answers = new[]
                {
                    A("\"I was playing the trumpet when I was eight.\"", "", c => So("He puts his hand over his eyes. Then he draws it for you, on the ice, in marker, all of it, and he draws you the next one too.", () => c.Trust(2), () => c.Room(4), () => c.Rate("OffIQ", 4, 20, "Horseshoe")), lean: ("open", 10)),
                    A("Go last and watch the others", "", c => So("You've done this in every rink you've ever been in. By the fourth man through you've got it. By the ninth you've seen what's wrong with it.", () => c.Learn(15, 12, "Going last")), lean: ("open", -6)),
                    A("Guess", "", c => So("You guess. There's a noise like a cupboard falling down stairs. The drill has a new name now, and it's yours.", () => c.Trust(-3), () => c.Room(7), () => c.Nerve(3)), lean: ("reckless", 8)),
                },
            };
            yield return new Scene
            {
                Id = "l-dray", Title = "Mrs. Dray next door", Kind = "phone", Place = "any", Fits = c => From(c, "late-start", c.Games.Count >= 5 ? 36 : 0),
                Where = _ => "Mrs. Dray, who lived next door. She used to have a little green car. When you were eleven she stopped having it, and you started having skates.",
                Lines = _ => Say(("Mrs. Dray", "I don't want anything, love. I only wanted to say I found the channel. Is it always that loud? And do they feed you?")),
                Answers = new[]
                {
                    A("\"Why did you do it?\"", "You've never asked", c => So("\"You were walking up and down outside that rink,\" she says, \"in your brother's shoes. And I thought, well, I only drive to the shops.\"", () => c.Nerve(18), () => c.Fact("dray", 1), () => c.Light("f-dray", 3, 6, "Mrs. Dray only drove to the shops.")), nerve: 5, lean: ("open", 10)),
                    A("Get her a green car", "The same one, if there's one left", c => So("There's one left, four hundred miles away. She walks round it twice. \"I've let my license go,\" she says, and sits in it all afternoon with the radio on.", () => Pay(c, 14_000), () => c.Nerve(24), () => c.Fact("dray", 2), () => c.Light("f-dray", 3, 6, "Mrs. Dray had her green car back.")), lean: ("team", 8), when: c => c.C.Business?.Saved >= 30_000),
                    A("Tell her they feed you", "", c => So("You tell her what, and when, and how much. She writes it down. She'll be checking.", () => c.Nerve(12), () => c.Light("f-dray", 3, 6, "Mrs. Dray had found the channel."))),
                },
            };
            yield return new Scene
            {
                Id = "l-eight", Title = "Tuesday, half past six", Kind = "home", Place = "any", Fits = c => From(c, "late-start", c.Games.Count >= 12 ? 30 : 0),
                Where = _ => "There's a class at the public rink for people who can't skate backwards properly. You can. Almost. There's a thing with the left foot.",
                Lines = _ => Say((null, "Everybody in it is eight. The teacher's about sixteen and has a clipboard. She looks at you, and she looks at the clipboard.")),
                Answers = new[]
                {
                    A("Pay the nine dollars", "For the whole winter", c => So("You're the second worst. By March you've got a certificate with a penguin on it, and nobody goes round your left side any more.", () => c.Rate("Skating", 3, 40, "Tuesday, half past six"), () => c.Rate("DefIQ", 3, 40, "Tuesday, half past six"), () => c.Nerve(8)), lean: ("open", 6)),
                    A("Ask the coaches here for it", "They'll know, then", c => So("{coach} doesn't laugh. He looks worried, which isn't better. You get twenty minutes a day with a man half your size.", () => c.Trust(-4), () => c.Rate("Skating", 5, 25, "Twenty minutes a day"))),
                    A("You've got this far", "", c => So("You have. You'll just have to keep them on the other side.", () => c.Rate("Shooting", 3, 15, "You've got this far"), () => c.Rate("DefIQ", -2, 15, "They've found your left side")), lean: ("hot", 6)),
                },
            };
            yield return new Scene
            {
                Id = "l-mother", Title = "She found out", Kind = "phone", Place = "any", Fits = c => From(c, "late-start", c.Games.Count >= 25 && c.Life.Seen.Has("l-dray") ? 28 : 0),
                Where = _ => "Your mother. She has been talking over the fence.",
                Lines = _ => Say(("Your mother", "The skates came from the church. That's what you said. Eleven years old, looking right at me. All this time I've been thanking the church.")),
                Answers = new[]
                {
                    A("\"You'd have sent them back.\"", "", c => So("\"I would,\" she says. She thinks about that. \"I would have, too.\" You hear her go out to the fence again.", () => c.Regard("family", 14), () => c.Nerve(8)), lean: ("open", 10)),
                    A("\"What did the church say?\"", "", c => So("\"They said I was welcome,\" says your mother. It's a while before either of you can speak.", () => c.Regard("family", 20), () => c.Nerve(14)), lean: ("hot", 4)),
                },
            };
            yield return Fuse("f-dray", "Only to the shops", "phone", false, _ => "It's not Mrs. Dray. It's her nephew, whom you've never met, and he's reading something out.",
                c => Say((null, c.Fact("dray") == 2 ? "\"She says you're to have the car back. She says she's put four thousand miles on it, and don't ask her how, with no license. And there's an envelope on the seat.\"" : "\"She's fine, she's fine. She's moving in with us. She was clearing out, and there's an envelope with your name on. It's got an old ticket in it. Under-twelves. She says you didn't touch the puck once.\"")),
                A("Go and carry the boxes", "Your one day off", c => So("She sits in a chair in the road and tells everybody which way up. You're the best man she has. In the envelope there's a receipt for a pair of skates, size four, and she wants it signed.", () => c.Nerve(34), () => c.Learn(10, 20, "Size four")), lean: ("team", 8)),
                A("Put a seat by the glass in her name", "For as long as you play here", c => So("She comes twice. The rest of the time it goes to whoever's outside, walking up and down.", () => c.Nerve(28), () => c.Regard("press", 6), () => Pay(c, 6000)), lean: ("team", 6)));

            // ---- The import: from abroad, with hardly any English ----
            yield return new Scene
            {
                Id = "i-low", Title = "Okay?", Kind = "bench", Place = "any", Fits = c => From(c, "import", 95),
                Where = _ => "{coach} is drawing on his board. He draws you, and then three arrows, and he looks up.",
                Lines = _ => Say(("{coach}", "Listen. When their winger goes low you switch with your center and take the slot, and never, never chase him behind the net. Okay?")),
                Answers = new[]
                {
                    A("\"Okay.\"", "You got some of it", c =>
                    {
                        if (c.Rng.Chance(0.4)) return So("You guess right. He slaps your helmet. You'll never know what it was that you agreed to.", () => c.Trust(4), () => Tongue.Learn(c.Life, 3));
                        return So("You chase him behind the net. It turns out that there was a \"never\" in it. There were two.", () => c.Trust(-4), () => Tongue.Learn(c.Life, 6));
                    }, lean: ("reckless", 6)),
                    A("Hold out your hand for the pen", "Everybody's looking", c => So("You draw it back to him, with a question mark. He takes the pen, crosses out one arrow, and gives you the board. You keep it for a year.", () => c.Trust(2), () => c.Rate("DefIQ", 4, 20, "He drew it for you"), () => Tongue.Learn(c.Life, 5)), nerve: 6, lean: ("open", 10)),
                    A("Nod", "", c => So("He nods. You nod. Everybody's nodding. You stay on the outside all night, where there's nothing to get wrong.", () => c.Rate("OffIQ", -2, 6, "On the outside"), () => c.Nerve(2), () => Tongue.Learn(c.Life, 2)), lean: ("open", -10)),
                },
            };
            yield return new Scene
            {
                Id = "i-voice", Title = "Somebody to tell you", Kind = "room", Place = "any", Fits = c => From(c, "import", c.Games.Count >= 2 && c.Linemate(p => p.Pos != "G") && Tongue.Knows(c.Life) < 80 ? 60 : 0),
                Where = _ => "{mate} has a grandmother from two hundred miles from your town. {mate} has about sixty words, and most of them are food.",
                Lines = _ => Say(("{mate}", "I can say you what he say. Every day. You buy the coffee.")),
                Answers = new[]
                {
                    A("Buy the coffee", "You'll be told everything. By him", c => So("He sits by you in every meeting and whispers. It's wonderful. {coach} is much nicer than you'd thought.", () => c.Regard("mate", 16), () => c.Fact("voice", 1), () => c.Rate("DefIQ", 3, 25, "He tells you what they say"), () => Hold(c, "mate")), lean: ("team", 6)),
                    A("\"No. Speak slow.\"", "It'll take longer, and it'll be yours", c => So("He speaks slow. He speaks so slow that the bus leaves. By Christmas you've got your own words, and one or two of them you can say in front of his grandmother.", () => c.Regard("mate", 8), () => c.Fact("lessons", 1), () => Tongue.Learn(c.Life, 12)), nerve: 4, lean: ("open", 8)),
                    A("Manage", "", c => So("You manage. You point at things. The puck's the same everywhere.", () => c.Rate("Handling", 3, 20, "The puck's the same everywhere"), () => c.Regard("mate", -4)), lean: ("open", -8)),
                },
            };
            yield return new Scene
            {
                Id = "i-menu", Title = "Number fourteen", Kind = "road", Place = "any", Fits = c => From(c, "import", c.Games.Count >= 6 && Tongue.Knows(c.Life) < 85 ? 26 : 0),
                Where = _ => "You've eaten chicken for thirty-one days. It's not that you like chicken. It's that you can say it.",
                Lines = _ => Say(("The waitress", "Honey, you want the chicken again, or do you want me to surprise you?")),
                Answers = new[]
                {
                    A("\"Surprise,\" whatever that is", "", c => So("It's a kind of pie with meat in it. You ask what it's called. She tells you what everything's called, and it takes until they close.", () => c.Nerve(14), () => Tongue.Learn(c.Life, 8)), lean: ("open", 10)),
                    A("\"Chicken.\"", "", c => So("It's good chicken. You ring your sister, who's getting up, and for ten minutes you're quick and funny again.", () => c.Nerve(10), () => c.Regard("family", 10)), lean: ("open", -6)),
                },
            };
            yield return new Scene
            {
                Id = "i-truth", Title = "What he really said", Kind = "room", Place = "any", Fits = c => From(c, "import", c.Fact("voice") == 1 && c.Fact("voice-out") == 0 && Tongue.Knows(c.Life) >= 60 && Held(c) ? 100 : 0),
                Where = _ => "{coach} has just talked for a minute, and for the first time you got nearly all of it. Then {mate} leans over, and tells you something else.",
                Lines = _ => Say(("{mate}", "He say you are good, you work, he's happy."), (null, "He'd said that if you turned away from one more check, you could turn all the way home.")),
                Answers = new[]
                {
                    A("\"How long have you been doing that?\"", "", c => So("\"Since October,\" he says. \"You looked so sad, man.\" You go and see {coach} by yourself. It isn't a long talk, and you say all of it.", () => c.Fact("voice-out", 1), () => c.Trust(8), () => c.Regard("mate", 6), () => c.Rate("Checking", 4, 20, "What he really said")), lean: ("open", 10)),
                    A("Let him go on doing it", "It's nice to hear", c => So("You hear both every day now: what's said, and what somebody who likes you would say. You find you can use the two of them.", () => c.Fact("voice-out", 1), () => c.Nerve(18), () => c.Regard("mate", 14)), lean: ("open", -8)),
                    A("\"I turned away because nobody told me.\"", "", c => So("He goes white. Then he goes to {coach}'s office and is in there for some time. It was brave, and it doesn't quite put it right.", () => c.Fact("voice-out", 1), () => c.Regard("mate", -14), () => c.Trust(5)), lean: ("hot", 10)),
                },
            };
            yield return new Scene
            {
                Id = "i-joke", Title = "You said something funny", Kind = "room", Place = "any", Fits = c => From(c, "import", Tongue.Knows(c.Life) >= 97 ? 100 : 0),
                Where = _ => "It's nothing. It's about {coach}'s hat. But you'd said it before you'd thought it, and it came out in the right order, and the whole room's laughing.",
                Lines = _ => Say((null, "They don't know what's happened. To them you've said something about a hat.")),
                Answers = new[]
                {
                    A("Say another one", "", c => So("It isn't as good. Nobody minds. You've been here the whole time, it seems, and they'd wondered what you were like.", () => c.Room(12), () => c.Nerve(26), () => c.Tell("You made the whole room laugh, in English.")), lean: ("open", 14)),
                    A("Go out and ring your sister", "", c => So("You tell her about the hat. It isn't funny at home. You try to explain it, and stop, and there's a small cold place there that wasn't there yesterday.", () => c.Regard("family", 16), () => c.Nerve(16), () => c.Learn(10, 20, "Thinking in it"), () => c.Tell("You made the whole room laugh, in English.")), lean: ("open", -4)),
                },
            };
            yield return new Scene
            {
                Id = "i-bus", Title = "The man who drove you", Kind = "phone", Place = "any", Fits = c => From(c, "import", c.Games.Count >= 16 ? 28 : 0),
                Where = _ => "Old Pavel, from home, on a very bad line. You don't have to fill in anything he says. He drove you to the airport, nine hours, with a spare tire on his knees.",
                Lines = _ => Say(("Pavel", "The club never got its money for you. They let you go on my word that you'd play for us one summer. I'm not asking. They asked me to ask. I'm not asking.")),
                Answers = new[]
                {
                    A("\"Tell them one summer.\"", "You've given your word on his", c => So("\"I'll tell them,\" he says. He sounds ten years younger. You've no idea when you'll do it, and now you have to.", () => c.Regard("family", 12), () => c.Fact("one-summer", 1), () => c.Light("f-pavel", 3, 6, "Pavel gave his word, and you gave yours.")), lean: ("team", 12)),
                    A("Send the club what it's owed", "", c => So("They mend the roof with it. There's a plaque. Pavel says the plaque's too small and that he's told them.", () => Pay(c, 40_000), () => c.Regard("family", 8), () => c.Nerve(6), () => c.Light("f-pavel", 3, 6, "You paid for a roof, where you're from.")), when: c => c.C.Business?.Saved >= 60_000),
                    A("\"You shouldn't have promised that.\"", "", c => So("The line's bad. \"No,\" he says, or it might be \"I know\".", () => c.Regard("family", -14), () => c.Nerve(-6), () => c.Light("f-pavel", 3, 6, "Pavel had given his word for you. You hadn't.")), lean: ("team", -12)),
                },
            };
            yield return Fuse("f-pavel", "Nine hours", "road", false, _ => "There's an old man at the players' entrance with a spare tire. Security has asked him about the tire. He's been telling them, for some time, in a language they haven't got.",
                c => Say(("Pavel", c.Fact("one-summer") == 1 ? "One summer, you said. I thought: he's busy. I'll come and remind him what it looks like. I brought pictures. The boys are this tall now." : "I came to see whether you still talk like us. They're saying at home that you don't.")),
                A("\"Come in. Come in.\"", "", c => So("He has the stall next to yours for a morning. {coach} shakes his hand for a long time. Nobody has to translate it.", () => c.Nerve(34), () => c.Regard("family", 20), () => c.Room(4)), lean: ("open", 8)),
                A("Go home this summer, and play", "A tournament, on a small rink, for nothing", c => So("You play four games in a building with a new roof. A boy of about nine never takes his eyes off your feet. You can't sleep for thinking of him.", () => c.Nerve(26), () => c.Regard("family", 26), () => c.Learn(14, 25, "A building with a new roof"), () => c.Fact("one-summer", 0)), lean: ("team", 10)));

            // ---- How highly he was picked ----
            yield return new Scene
            {
                Id = "go-back", Title = "One more year", Kind = "office", Fits = _ => 0,
                Where = _ => "The last day of camp. {gm} has two pieces of paper. One's a plane ticket.",
                Lines = c => Say(("{gm}", $"You could stay. You'd play eight minutes and learn to sit. Or you could go back to {JuniorTown(c)}, and be the best player they've ever seen on a team that isn't any good. I've sent better men back. I've kept worse.")),
                Answers = new[]
                {
                    A("Stay, and learn to sit", "You're on the team. Eight minutes, if that", c => So("\"All right,\" says {gm}, and tears up the ticket, and then sticks it back together because the club will want the money.", () => c.Tell("You stayed. In every photograph of that team you're the one who looks lost."), () => c.Trust(-2), () => c.Nerve(6)), lean: ("hot", 6)),
                    A("Go back", "A year of junior: first line, every night. Then camp again", c => So("The bus smells as it always did. They've kept your stall. They've put a little sign on it, and it's spelled wrong.", () => Back(c), () => c.Nerve(20), () => c.Regard("gm", 6)), lean: ("team", 6)),
                    A("\"What would you do?\"", "He'll remember that you asked", c => So("Nobody asks him that. He looks at both of the papers. \"I'd go back,\" he says. \"I didn't, and I'd go back.\" So you go back.", () => c.Regard("gm", 16), () => Back(c), () => c.Learn(10, 30, "He'd go back")), lean: ("open", 6)),
                },
            };
            yield return new Scene
            {
                Id = "w-top", Title = "What they passed on", Kind = "scrum", Fits = c => c.C.Way == "top" && c.Games.Count >= 2 && c.Years == 0 ? 60 : 0,
                Where = _ => "Eleven microphones. There were three for {star}, who scored twice.",
                Lines = c => Say(("{press}", "They passed on four other people for you. They're all playing. What would you say to somebody who paid for a season ticket?")),
                Answers = new[]
                {
                    A("\"Wait till Christmas.\"", "A point in {points:10} of the next 10 games", c => So("It's on the front page, with a calendar. Somebody has circled the twenty-fifth.", () => c.Promise("coach", "points", 10, "be worth it by Christmas"), () => c.Regard("press", 6)), nerve: 8, lean: ("hot", 12),
                        kept: c => So("They print the calendar again. This time you're standing in front of it.", () => c.Nerve(24), () => c.Trust(8), () => c.Regard("press", 12)), broken: c => So("They print the calendar again. It isn't Christmas they've circled.", () => c.Nerve(-14), () => c.Regard("press", -8))),
                    A("\"I'd say thank you.\"", "", c => So("There's nothing they can do with that. They go back to {star}. An old couple in section nine get a letter from you, though, and they keep it.", () => c.Nerve(6), () => c.Regard("press", -4), () => c.Room(4)), lean: ("team", 8)),
                    A("\"Ask the four of them.\"", "", c => So("They do. All four say very nice things about you, and one of them scores three on Tuesday.", () => c.Nerve(-4), () => c.Rate("Shooting", 4, 10, "Ask the four of them")), lean: ("hot", 8)),
                },
            };
            yield return new Scene
            {
                Id = "w-late", Title = "Round six", Kind = "office", Place = "any", Fits = c => c.C.Way == "late" && c.Games.Count >= 4 && c.Years == 0 ? 50 : 0,
                Where = _ => "The scout who found you is cleaning out his desk. He's sixty-eight, and they've got a computer for it now.",
                Lines = _ => Say((null, "\"You want to know what I wrote?\" he says. He finds the page. It says your name, and the number of a highway, and then: \"Bus was late. Watched him wait.\"")),
                Answers = new[]
                {
                    A("\"That's it?\"", "", c => So("\"That's it,\" he says. \"Everybody else was on the phone.\" He gives you the page. It's worth more than you'd get for it.", () => c.Nerve(16), () => c.Learn(12, 20, "Watched him wait"))),
                    A("Tell {gm} to keep him", "Nobody asked you", c => So("{gm} looks at you, a sixth-round pick, telling him his job. He keeps the man until June. In June the man finds another one, in round seven.", () => c.Regard("gm", -4), () => c.Nerve(10), () => c.Room(3), () => c.Fact("kept-scout", 1)), nerve: 10, lean: ("team", 10)),
                    A("Carry the boxes to his car", "", c => So("There are thirty-one years in four boxes. On the way back in you walk past the draft board, and find your name, and it's in his writing.", () => c.Nerve(12), () => c.Rate("Endurance", 3, 20, "Round six")), lean: ("team", 5)),
                },
            };
        }

        private static void Back(Cast c)
        {
            c.Fact("went-back", 1);
            Elsewhere.Down(c.League, "junior");
        }

        /// <summary>It comes out of what he has put away.</summary>
        private static void Pay(Cast c, double dollars)
        {
            if (c.C.Business != null) c.C.Business.Saved = Math.Max(0, c.C.Business.Saved - dollars);
        }

        /// <summary>The man who tells him what they say is a man he can be asked about later.</summary>
        private static void Hold(Cast c, string part) => c.Life.Names["voice"] = c.Who[part];

        private static bool Held(Cast c)
        {
            if (c.Life.Names.Or("voice", "") is not { Length: > 0 } id || !c.Mates.Any(p => p.Id == id)) return false;
            c.Who["mate"] = id;
            return true;
        }

        private static string JuniorTown(Cast c) => Elsewhere.Town(c.League, "junior", Elsewhere.Parent(c.C.TeamId));
    }
}
