using System.Collections.Generic;

namespace HockeyGM.Season
{
    /// <summary>Two weeks for his country, and a year a long way from it.</summary>
    internal static partial class SceneBook
    {
        private static string Land(Cast c) => Elsewhere.Country(c.Me.Nationality);

        private static void Told(Cast c) => c.Fact("asked", c.League.Season);

        private static double Asked(Cast c, string kind) => Elsewhere.Asked(c.League) == kind ? 400 : 0;

        private static IEnumerable<Scene> AbroadBook()
        {
            yield return new Scene
            {
                Id = "jw-call", Title = "The week before Christmas", Kind = "phone", Again = 100, Place = "any", Fits = c => Asked(c, "juniors"),
                Where = c => $"A number you don't know. It's the man who picks the under-twenties for {Land(c)}. He sounds like he's reading a list, and you're on it.",
                Lines = c => Say(("The man with the list", $"Two weeks. Eight teams. The bus leaves on Boxing Day. Every person you've ever met will be watching, so I'd tell your mother before I do.")),
                Answers = new[]
                {
                    A("Go", "Two weeks for your country. Your team plays without you, and your legs will know about it after", c => So("Your mother has already heard. She was on the phone to your aunt when you rang.", () => Told(c), () => c.Nerve(14), () => c.Regard("family", 6), () => Elsewhere.ForCountry(c.League, "juniors"))),
                    A("Stay where you are", "You keep your place, and somebody else gets the sweater", c => So("You watch it with the sound down. The one they took in your place scores in the final, and you clap, by yourself, in a kitchen.", () => Told(c), () => c.Trust(6), () => c.Nerve(-8), () => c.Learn(10, 15, "The two weeks you stayed")), lean: ("team", 4)),
                },
            };
            yield return new Scene
            {
                Id = "jw-room", Title = "Four to a room", Kind = "home", Again = 100, Place = "juniors", Fits = c => c.C.Away!.Games == 0 ? 140 : 0,
                Where = _ => "Bunk beds. You've played against all three of them since you were nine, and hated two. One of them has brought his own pillow.",
                Lines = _ => Say((null, "\"You broke my stick in the under-twelves,\" says the one with the pillow. \"I've still got half of it.\"")),
                Answers = new[]
                {
                    A("\"I've still got the other half.\"", "You haven't", c => So("He believes you until the last day. By then he'd fight anybody who touched you, and on the last day somebody does.", () => c.Nerve(10), () => c.Rate("Passing", 4, 5, "The other half of the stick")), lean: ("open", 6)),
                    A("Take the top bunk and learn their numbers", "", c => So("You lie there and go through it: who shoots off which foot, who never comes back. In the morning you tell them, and they stare at you.", () => c.Rate("OffIQ", 4, 5, "The top bunk"), () => c.Rate("DefIQ", 3, 5, "The top bunk")), lean: ("team", 6)),
                    A("\"I'd break it again.\"", "", c => So("Nobody laughs, and then everybody does. At practice he comes for you, and it wakes the whole team up.", () => c.Rate("Checking", 5, 5, "The under-twelves"), () => c.Rate("Shooting", 3, 5, "The under-twelves"), () => c.Rate("Discipline", -4, 5, "The under-twelves")), lean: ("hot", 10)),
                },
            };
            yield return new Scene
            {
                Id = "jw-night", Title = "Ten million people", Kind = "room", Again = 100, Place = "juniors", Fits = c => c.C.Away!.Run is { Round: < 3 } ? 160 : 0,
                Where = c => $"The room before the game that matters. Somebody has written a number on the board. It's how many people in {Land(c)} are going to watch.",
                Lines = _ => Say(("{coach}", "I'll be honest with you, I don't know who wrote that, and I'd like to kill him. Does anybody want to say something? I had something, and it's gone.")),
                Answers = new[]
                {
                    A("Say something", "", c => So("You don't remember it afterwards. They do. Years later, in an airport, one of them says it to you word for word, and it was about soup.", () => c.Nerve(10), () => c.Rate("Shooting", 4, 2, "It was about soup"), () => c.Rate("OffIQ", 3, 2, "It was about soup"), () => c.Fact("soup", 1), () => c.Light("f-soup", 4, 9, "You were nineteen, and there was a number on the board, and you said something.")), nerve: 10, lean: ("open", 14)),
                    A("Get up and wipe the number off", "", c => So("With your sleeve. That's all. They bang their sticks on the floor until the plaster comes down.", () => c.Nerve(6), () => c.Rate("Skating", 3, 2, "The number on the board"), () => c.Rate("Handling", 3, 2, "The number on the board")), lean: ("open", -8)),
                    A("Look at it", "Be one of them", c => So("You look at it until it's only a number. When you go out, the noise is like walking into a wall, and you're the one who doesn't stop.", () => c.Rate("Endurance", 5, 2, "Only a number"), () => c.Rate("DefIQ", 3, 2, "Only a number"))),
                },
            };
            yield return Fuse("f-soup", "It was about soup", "road", false, _ => "An airport, at a gate that isn't yours. A big man with two small children stops in front of you, and puts the bags down, and starts to talk.",
                _ => Say((null, "\"It's hot when you want it cold,\" he says, \"and it's cold when you want it hot, and you eat it because she made it.\" He's got tears in his eyes. \"I say that to them. They don't know what it means either.\"")),
                A("\"What did I mean?\"", "", c => So("He thinks. \"I think you meant we should shoot more,\" he says. You both have planes. Neither of you goes for a while.", () => c.Nerve(28), () => c.Learn(10, 15, "It was about soup"))),
                A("Say it with him", "", c => So("You do. All of it's still there. The smaller of the two children looks at you both as if you were ill.", () => c.Nerve(32), () => c.Rate("Passing", 3, 15, "It was about soup")), lean: ("open", 6)));

            yield return new Scene
            {
                Id = "co-call", Title = "They want you for February", Kind = "office", Again = 100, Place = "any", Fits = c => Asked(c, "country"),
                Where = c => $"It comes once every four years, and it comes on paper, with a crest on it. {Said(Land(c))} want you. {{gm}} has seen it as well.",
                Lines = _ => Say(("{gm}", "I can't stop you, and I won't say I can. I'll tell you what I've seen, though. I've seen men come back from that with nothing in their legs, and I've seen where we were in April.")),
                Answers = new[]
                {
                    A("\"I'm going.\"", "Two weeks. You'll be tired in March, and he won't forget it either", c => So("\"Then win it,\" he says. He puts the paper in a drawer, carefully, and you see there are others in there.", () => Told(c), () => c.Regard("gm", -10), () => c.Regard("press", 8), () => c.Nerve(12), () => Elsewhere.ForCountry(c.League, "country")), lean: ("team", -4)),
                    A("\"Rest me one night when I'm back, and I'll go.\"", "It costs something to ask. He minds it less", c => So("He looks at the ceiling and does a sum. \"One,\" he says.", () => Told(c), () => c.Nerve(6), () => Elsewhere.ForCountry(c.League, "country"), () => c.Fact("one-rest", 1)), nerve: 10),
                    A("\"I'll stay.\"", "They mightn't ask again, and your own people won't understand it. You get twelve days off", c => So("He shakes your hand, which he never does. At home somebody has written something about you on the side of a bridge.", () => Told(c), () => c.Regard("gm", 22), () => c.Trust(8), () => c.Regard("press", -12), () => c.Regard("family", -6), () => c.Nerve(-10), () => c.Rate("Endurance", 5, 16, "Twelve days off"), () => c.Fact("bridge", 1)), lean: ("team", 10)),
                },
            };
            yield return new Scene
            {
                Id = "co-room", Title = "The man in the other bed", Kind = "home", Again = 100, Place = "country", Fits = c => c.C.Away!.Games <= 1 && c.Linemate(p => p.Pos != "G") ? 140 : 0,
                Where = c => $"The village: two beds, one lamp. The other bed is {{mate}}, who has been putting you into the boards for years, and is folding his socks.",
                Lines = _ => Say(("{mate}", "I want to say I don't mean it, the rest of the year. I do, though. You go wide every time. It's like you're posting a letter.")),
                Answers = new[]
                {
                    A("\"Show me.\"", "He'll know what you know, too", c => So("With socks, on the carpet, until two in the morning. You'll never go wide on anybody the same way again. He'll be waiting, back home, for whatever you do now.", () => c.Regard("mate", 26), () => c.Rate("Handling", 4, 40, "Socks on the carpet"), () => c.Learn(12, 20, "Socks on the carpet")), lean: ("open", 10)),
                    A("Turn the lamp off", "", c => So("\"Fine,\" he says, in the dark. On the second night he sets you up twice and skates away without looking round. In March he hits you harder than ever, and winks.", () => c.Regard("mate", 6), () => c.Rate("Checking", 3, 12, "The man in the other bed"), () => c.Nerve(3)), lean: ("open", -10)),
                    A("\"You drop your left shoulder.\"", "", c => So("He stops folding. \"Do I?\" He does it in the mirror, twice. The two of you kill every penalty for a fortnight, and nobody gets by on either side.", () => c.Regard("mate", 18), () => c.Rate("DefIQ", 5, 12, "The left shoulder")), lean: ("team", 6)),
                },
            };
            yield return new Scene
            {
                Id = "co-anthem", Title = "Whichever way it goes", Kind = "bench", Again = 100, Place = "country", Fits = c => c.C.Away!.Run is { Round: < 3 } ? 150 : 0,
                Where = c => "They've put a flag on the ice for you to stand on, and nobody wants to stand on it. The whole line's shuffling backwards.",
                Lines = _ => Say(("{coach}", "Listen to it or don't. Some do and some don't, and it's never made any difference. My father cried and he couldn't skate.")),
                Answers = new[]
                {
                    A("Sing", "Badly", c => So("Very badly. The man beside you starts laughing and can't stop, and it goes all the way down the line. You've never been so loose in your life.", () => c.Nerve(14), () => c.Rate("Shooting", 4, 2, "Badly sung")), lean: ("open", 10)),
                    A("Find somebody up there to play it for", "", c => So("It takes the whole anthem to find them. Section nine. They aren't looking at the flag either.", () => c.Nerve(8), () => c.Regard("family", 8), () => c.Rate("Endurance", 5, 2, "Section nine"))),
                    A("Watch the other line", "You can tell who's frightened", c => So("Number six. He's looking at his own skates. You go at him from the first shift, and by the second period he isn't on the ice any more.", () => c.Rate("OffIQ", 5, 2, "Number six"), () => c.Nerve(-2)), lean: ("hot", 8)),
                },
            };

            yield return new Scene
            {
                Id = "still-days", Title = "Twelve days", Kind = "home", Again = 100, Fits = c => Elsewhere.Stopped(c.League) && c.Fact("asked") != c.League.Season ? 130 : 0,
                Where = _ => "The league has stopped. Everybody good enough is on the other side of the world, playing for a flag, and you're in a supermarket on a Tuesday.",
                Lines = _ => Say(("{home}", "You've been standing in front of the yoghurt for ten minutes. You don't know what to do when nobody tells you where to be. What did you do before?")),
                Answers = new[]
                {
                    A("Go somewhere warm", "Your legs come back. Your hands take a few days", c => So("There's a man on the beach with your team's cap on. He tells you what's wrong with your power play, and buys you a coconut. He isn't wrong.", () => c.Nerve(16), () => c.Regard("family", 8), () => c.Rate("Endurance", 6, 18, "Somewhere warm"), () => c.Rate("Handling", -3, 4, "Somewhere warm")), lean: ("open", 6)),
                    A("Skate every morning, by yourself", "You'll be ahead of everybody. You won't have had a rest", c => So("The man who drives the machine leaves the lights on for you. By the second week he's put a chair where he wants you to shoot from. He's right about that, too.", () => c.Rate("Shooting", 4, 18, "The chair"), () => c.Rate("Handling", 3, 18, "The chair"), () => c.Learn(12, 16, "Every morning, by yourself"), () => c.Nerve(-4)), lean: ("team", 6)),
                    A("Watch all of it, at night, and write down what they do", "You meet every one of them again in March", c => So("It's on at four in the morning. You fill a notebook. When the league starts again you know what half of them do when they're tired, because you've seen them tired.", () => c.Rate("DefIQ", 5, 18, "The notebook"), () => c.Rate("OffIQ", 4, 18, "The notebook"), () => c.Rate("Endurance", -2, 5, "The notebook"), () => c.Regard("family", -4)), lean: ("open", -6)),
                },
            };

            yield return new Scene
            {
                Id = "farm-abroad", Title = "A man with a very good coat", Kind = "road", Again = Year, Place = "farm", Fits = c => c.League.Phase == "regular-season" && c.C.Trust >= 45 && c.League.Day < 110 ? There(c, 14, 26) : 0,
                Where = _ => "A diner, after the game. He has been in the corner for an hour with one coffee. He's come a long way to be here, and he's cold.",
                Lines = c => Say(("The man in the coat", $"In my league you would play twenty-five minutes. You would have a flat, with a view of a church. Here you're in {FarmTown(c)}, waiting for somebody's knee. I don't say it to be rude.")),
                Answers = new[]
                {
                    A("Go with him", "Your contract here is torn up. When you come back it's a tryout", c => So("It takes one signature and four stamps. {coach} drives you to the airport himself. \"Send me a picture of the church,\" he says.", () => c.Nerve(10), () => Elsewhere.ToEurope(c.League), () => c.Fact("church", 1)), nerve: 8, lean: ("reckless", 12)),
                    A("\"Not yet.\"", "", c => So("He writes a number on a napkin, and pays for your eggs. You keep it in your wallet, and it changes how you hear the word \"no\" for the rest of the winter.", () => c.Nerve(12), () => c.Rate("Shooting", 2, 15, "A number on a napkin"))),
                    A("Leave it where {gm} will hear about it", "He'll ask about you. He won't like how he found out", c => So("It takes a day and a half. Somebody upstairs wants to know what a church has to do with anything.", () => c.Regard("gm", -10), () => c.Fact("noticed", c.Life.Day), () => c.Trust(3)), lean: ("hot", 8)),
                },
            };
            yield return new Scene
            {
                Id = "e-first", Title = "The poster", Kind = "road", Again = 100, Place = "europe", Fits = c => c.C.Away!.Games == 0 ? 150 : 0,
                Where = c => $"{c.Team.City}. It's on the side of the bus stop outside the airport, four yards high. It's you. They've spelled it wrong, and given you somebody else's nose.",
                Lines = _ => Say(("{coach}", "You see? You are very big here. Now you must also be good. We have lost to these people from over the river for eleven years, and my wife is from over the river.")),
                Answers = new[]
                {
                    A("\"When do we play them?\"", "A point in {points:4} of the next 4", c => So("He takes both your hands. He's got a list of the dates in his wallet, where other people have their children.", () => c.Promise("coach", "points", 4, "beat the people from over the river"), () => c.Line(6, 12, "Very big here")), lean: ("hot", 6),
                        kept: c => So("A woman you've never seen brings you a whole cheese. \"From over the river,\" she says. \"They're so sad. Eat.\"", () => c.Nerve(18), () => c.Trust(6), () => c.Learn(10, 20, "The cheese"))),
                    A("Ask them to fix the nose", "", c => So("They don't fix it. They tell everybody you asked. By the weekend children are drawing it on you wherever there's a poster, and waving.", () => c.Nerve(14), () => c.Regard("press", 4)), lean: ("open", 8)),
                    A("Walk to the rink by yourself, and skate", "", c => So("It's a hundred yards wide, or it feels like it. There's nobody to hit you and nowhere to hide. You skate until the lights go out, and somebody lets you do it.", () => c.Rate("Skating", 4, 25, "All that ice"), () => c.Rate("Handling", 3, 25, "All that ice"), () => c.Rate("Checking", -3, 25, "All that ice")), lean: ("open", -6)),
                },
            };
            yield return new Scene
            {
                Id = "e-market", Title = "Saturday, at the market", Kind = "home", Again = 100, Place = "europe", Fits = c => There(c, 5, 40),
                Where = _ => "You've been to the same stall four Saturdays running. The woman puts things in your bag that you didn't ask for. You've no idea what one of them is.",
                Lines = _ => Say(("The woman at the stall", "You skate angry on Thursdays. Why on Thursdays? My husband says it is the food. I say somebody is calling you on Wednesday.")),
                Answers = new[]
                {
                    A("\"Nobody's calling me.\"", "It's the truth, and it's the trouble", c => So("She looks at you, and then takes your bag back and puts more in. On Wednesday your phone rings. It's her. She's got nothing to say, and neither have you, and it takes an hour.", () => c.Nerve(20), () => c.Fact("market", 1), () => c.Light("f-market", 2, 6, "There was a woman at a stall who rang you on Wednesdays.")), lean: ("open", 14)),
                    A("Ask what the thing in the bag is", "", c => So("It's a root. You boil it, she says, and then you throw it away and eat something else. That's when you start to like it there.", () => c.Nerve(14), () => c.Rate("Endurance", 3, 20, "The root")), lean: ("open", 4)),
                    A("Stop skating angry on Thursdays", "", c => So("You hadn't known. You watch a tape of a Thursday, and there it is: three penalties, all of them at people who hadn't done anything.", () => c.Rate("Discipline", 6, 30, "Thursdays"), () => c.Rate("DefIQ", 2, 30, "Thursdays"))),
                },
            };
            yield return new Scene
            {
                Id = "e-old", Title = "Somebody you had on your wall", Kind = "room", Again = 100, Place = "europe", Fits = c => There(c, 12, 36),
                Where = _ => "The other team's fourth-line center is forty-one, and has a gray beard. You had him on your bedroom wall. He's waiting for you by the bus, in slippers.",
                Lines = _ => Say(("The man off your wall", "I've been here nine years. I came for one. I'd like to tell you I couldn't get back, but nobody stopped me. I got to like the bread. Do you want to go back?")),
                Answers = new[]
                {
                    A("\"Yes.\"", "", c => So("\"Then don't learn where the good bread is,\" he says. He gives you an hour on the ice the next morning: how he won draws, up there, for eleven years. He hasn't shown anybody since.", () => c.Rate("Faceoffs", 6, 82, "The man off your wall"), () => c.Learn(15, 25, "Don't learn where the bread is"))),
                    A("\"I don't know.\"", "", c => So("\"No,\" he says. \"I didn't either.\" You sit on the step of a bus in the snow with somebody you had on your wall, and neither of you has to be anywhere.", () => c.Nerve(24)), lean: ("open", 10)),
                    A("Ask him to sign something", "", c => So("He signs your stick. That night he takes you off it at the blue line, clean, twice, and points at the signature.", () => c.Nerve(8), () => c.Rate("Handling", 3, 20, "Signed, and taken off it"))),
                },
            };
            yield return new Scene
            {
                Id = "e-songs", Title = "The stand behind the goal", Kind = "bench", Again = 100, Place = "europe", Fits = c => c.Played && c.Last!.Home ? There(c, 8, 34) : 0,
                Where = _ => "They've got a song for you. It's got four verses and a drum. You've asked what it's about, and three people have told you three things.",
                Lines = _ => Say((null, "They won't go home. The lights are half off, and there are nine hundred of them, and they're waiting for you to come and lead it.")),
                Answers = new[]
                {
                    A("Lead it", "You don't know the words", c => So("You get a drumstick and stand on a crate. You're half a line behind for four verses, and they love it so much that they make you do it again every time you win.", () => c.Nerve(22), () => c.Regard("press", 6), () => c.Rate("Shooting", 3, 20, "Four verses and a drum")), lean: ("open", 14)),
                    A("Send the goalie", "", c => So("He's been here six years and nobody has ever sung about him. They sing about him. He can't speak in the car.", () => c.Room(8), () => c.Trust(5), () => c.Nerve(10)), lean: ("team", 12)),
                    A("Wave, and go and lift", "", c => So("You can hear it through the wall, in time with the weights. You'll have it in your head for the rest of your life.", () => c.Rate("Checking", 3, 25, "Through the wall"), () => c.Rate("Endurance", 3, 25, "Through the wall")), lean: ("open", -8)),
                },
            };
            yield return new Scene
            {
                Id = "e-scout", Title = "The only one with a gum wrapper", Kind = "bench", Again = 100, Place = "europe", Fits = c => c.League.Phase == "regular-season" ? There(c, 24, 40) : 0,
                Where = _ => "There's somebody in the stand who's chewing gum and not singing. Nobody here chews gum at the hockey. That's one of yours.",
                Lines = _ => Say(("The man with the gum", "I'm not here for you. I'm here for a goalie. But I've got to write something about everybody, so. What do I write?")),
                Answers = new[]
                {
                    A("\"That I'm better than when I left.\"", "He'll look, then. A shot or two in {shoot:5} of the next 5", c => So("He writes it down as you said it, with your name after it, like a thing you could be held to.", () => c.Promise("coach", "shoot", 5, "be better than when you left")), nerve: 6, lean: ("hot", 8),
                        kept: c => So("It got read. Somebody rang somebody. There's nothing to sign yet, but your name's on a wall over there again, on a small magnet.", () => c.Fact("magnet", c.League.Season), () => c.Nerve(14), () => c.Regard("press", 8))),
                    A("\"That the bread's good.\"", "", c => So("He laughs. He writes that. It's the only line in the report that anybody remembers, and in the summer three people say it to you down the phone.", () => c.Nerve(12), () => c.Fact("magnet", c.League.Season)), lean: ("open", 10)),
                    A("Tell him about the goalie", "He's nineteen, and he's kept you in six games", c => So("You tell him for twenty minutes. The boy goes in the second round. He sends you his first mask, years later, with a church painted on it.", () => c.Room(8), () => c.Learn(10, 15, "The goalie"), () => c.Nerve(8)), lean: ("team", 14)),
                },
            };
            yield return Fuse("f-market", "Wednesday", "phone", false, _ => "Your phone rings on a Wednesday. It's an old number, a long one. You know before you pick it up that she's got nothing to say.",
                _ => Say(("The woman from the market", "I have you on the television. It's four in the morning. You look thin. My husband says it's the angle.")),
                A("Tell her everything", "", c => So("It takes until it's light where she is. She says \"yes\" and \"no\" and once \"idiot\". You sleep like somebody has turned you off.", () => c.Nerve(34)), lean: ("open", 8)),
                A("\"What was that root called?\"", "", c => So("There's a long silence, and then a shout, away from the phone, and then two people laughing. She sends you one. It doesn't get through customs.", () => c.Nerve(28), () => c.Rate("Endurance", 3, 20, "The root"))));
        }

        private static string Said(string land) => Elsewhere.Said(land);
    }
}
