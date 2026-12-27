using System;
using System.Collections.Generic;
using System.Linq;

namespace HockeyGM.Season
{
    /// <summary>What runs over years: the letter, the vote, the hit, the player drafted beside him, somebody at home, and what was lit long ago.</summary>
    internal static partial class SceneBook
    {
        private static IEnumerable<Scene> Stories()
        {
            // ------------------------------------------------------------------ the room decides
            yield return new Scene
            {
                Id = "vote-coach", Title = "A meeting without the coach", Kind = "room", Again = Year, Big = true, Fits = c => c.Years > 0 && c.Life.Vote == null && c.Life.Clocks.Find(x => x.Id == "coach") is { } clock && clock.At >= 4.5 && c.Star() ? 100 : 0,
                Where = _ => "The door's shut. Somebody has turned the music up so it can't be heard outside.",
                Lines = _ => Say(("{star}", "Either we go upstairs about him or we shut up about him. In three days we vote. I want to know who's where.")),
                Answers = new[]
                {
                    A("\"He has to go.\"", "Three days to bring the others round. If it fails, he'll know", c => So("Some of them nod. Some of them look at their skates, and you try to remember which.", () => Votes.Call(c.League, "coach", 1), () => c.Regard("star", 6)), nerve: 6, lean: ("open", 14)),
                    A("\"It isn't him. It's us.\"", "Three days to bring the others round", c => So("Nobody likes hearing it. It's very quiet, for a room with the music up.", () => Votes.Call(c.League, "coach", -1), () => c.Trust(2)), nerve: 4, lean: ("team", 10)),
                    A("Get your coat", "You won't have a say, and they'll have seen you go", c => So("You're home by seven. Your phone doesn't ring, which tells you something.", () => c.Room(-4), () => c.Nerve(4), () => c.Wind("coach", 0.8)), lean: ("open", -12)),
                },
            };
            yield return new Scene
            {
                Id = "letter", Title = "Nobody's wearing it", Kind = "room", Again = Year, Big = true,
                Fits = c => c.Life.Vote == null && c.Life.Captain == null && c.League.Phase == "regular-season" && c.C.Games.Count >= 60 && c.Games.Count is >= 8 and < 70 && People.Eldest(c.League, c.Team, null) is { } p && Put(c, "vet", p) ? 90 : 0,
                Where = _ => "There's a jersey on the table with nothing on the chest. The equipment man has a C in his hand and a needle in his mouth.",
                Lines = _ => Say(("{coach}", "I'm not choosing it. You are, all of you, in three days. All I'll say is it isn't a prize."), ("{vet}", "Well. Who wants to answer the questions after we lose nine?")),
                Answers = new[]
                {
                    A("\"I do.\"", "They'll vote on you. If you get it, you answer for all of it", c => So("There's a silence you'll remember either way. {vet} looks at you like he's checking a car.", () => Votes.Call(c.League, "letter", 1, c.C.PlayerId), () => c.Nerve(3)), nerve: 10, lean: ("open", 14), when: c => c.C.Trust >= 50),
                    A("\"It's {vet}'s.\"", "You'd be standing up for him", c => So("He shakes his head. He's very pleased.", () => Votes.Call(c.League, "letter", 1, c.Who["vet"]), () => c.Regard("vet", 18)), lean: ("team", 10)),
                    A("Say nothing", "It'll go to {vet}, probably", c => So("It goes to {vet}, with nobody arguing. He keeps the needle.", () => Votes.Wear(c.League, c.Who["vet"]), () => c.Nerve(3)), lean: ("open", -10)),
                },
            };
            yield return new Scene
            {
                Id = "questions", Title = "The questions are yours", Kind = "scrum", Again = 24, Fits = c => c.Life.Letter == "C" && c.Played && !c.Won && c.Lost(4) >= 3 && c.Star() ? 70 : 0,
                Where = _ => "Everybody else has found somewhere to be. There are nine microphones and you.",
                Lines = c => Say(("{press}", c.Rng.Chance(0.5) ? "Did {star} quit on that third goal?" : "Captain, has the coach lost the room?")),
                Answers = new[]
                {
                    A("\"That one's on me.\"", "It wasn't", c => So("It's a lie and everybody in the room knows it, and they'd go through a wall for you until about Thursday.", () => c.Room(4), () => c.Nerve(-6), () => c.Rate("DefIQ", 2, 5, "He took it for you", "star")), lean: ("team", 10)),
                    A("\"Ask me about the game.\"", "", c => So("They ask you about the game. It isn't any better.", () => c.Regard("press", -8), () => c.Trust(3), () => c.Nerve(-1)), lean: ("open", -8)),
                    A("\"Some of us have to look at ourselves.\"", "They'll all wonder which", c => So("They all wonder which. They play like it, too, for a few nights, with their teeth.", () => c.Room(-7), () => c.Regard("press", 10), () => c.Rate("Checking", 4, 5, "Look at yourself"), () => c.Rate("Checking", 4, 5, "Who did he mean?", "star")), nerve: 5, lean: ("open", 14)),
                },
            };
            yield return new Scene
            {
                Id = "cloth", Title = "What the C is for", Kind = "office", Again = 90, Fits = c => c.Life.Letter == "C" && c.Games.Count > 15 && c.Kid() ? 24 : 0,
                Where = _ => "{coach} shuts the door, which is never for you, until now.",
                Lines = _ => Say(("{coach}", "{kid}'s been out until three, twice this week. I can deal with it, or you can. If it's me he sits.")),
                Answers = new[]
                {
                    A("\"Give me a day.\"", "He's yours to answer for", c =>
                    {
                        if (c.Regard("kid") >= 5 || c.Rng.Chance(0.6)) return So("You drive him home yourself, at eleven, with the radio on. Neither of you says what it's about.", () => c.Regard("kid", 16), () => c.Trust(5), () => c.Rate("Endurance", 5, 15, "Home by eleven", "kid"));
                        return So("He says yes to everything and is out until four. {coach} doesn't say anything. He only looks at the letter.", () => c.Trust(-6), () => c.Regard("kid", 4), () => c.Rate("Endurance", -5, 6, "Out until four", "kid"));
                    }, lean: ("team", 12)),
                    A("\"Sit him.\"", "", c => So("He sits. He finds out you were asked.", () => c.Regard("kid", -20), () => c.Trust(3), () => c.Hurt("kid", "Sent home", 3)), lean: ("hot", 6)),
                    A("\"I was out with him.\"", "You weren't", c => So("{coach} looks at you for a good while. \"No, you weren't.\" But it's gone, whatever was going to happen to {kid}.", () => c.Regard("kid", 26), () => c.Room(3), () => c.Trust(-3)), nerve: 8, lean: ("reckless", 14)),
                },
            };

            // ------------------------------------------------------------------ the one beside him
            yield return new Scene
            {
                Id = "beside", Title = "The name next to yours", Kind = "scrum", Again = Year * 2, Fits = c => c.Games.Count >= 18 && c.Beside(false) ? 26 : 0,
                Where = _ => "Your name and {beside}'s have been on the same line of the same list since the day of the draft.",
                Lines = c => Say(("{press}", $"{{beside}} has {Js.Text(People.Points(c.League, c.Who["beside"]))} points in this league. You've got {Js.Text(People.Points(c.League, c.C.PlayerId))}. Do you look?")),
                Answers = new[]
                {
                    A("\"Every morning.\"", "", c => So("It's the first true thing anybody's said to {press} all month. It runs everywhere, and {beside} sends you a picture of it with nothing written under it.", () => c.Regard("press", 12), () => c.Learn(15, 15, "You look every morning"), () => c.Nerve(-4), () => c.Regard("beside", 6)), lean: ("open", 14)),
                    A("\"He's a good player.\"", "", c => So("He is. You go home and look.", () => c.Nerve(4), () => c.Regard("beside", 3)), lean: ("open", -8)),
                    A("\"Ask him about me.\"", "He'll be asked", c => So("They do. He says something funny. You get a stick on it for a fortnight.", () => c.Rate("Shooting", 4, 10, "He said something funny"), () => c.Regard("beside", -14), () => c.Nerve(3)), nerve: 4, lean: ("hot", 12)),
                },
            };
            yield return new Scene
            {
                Id = "beside-here", Title = "He's got the next stall", Kind = "room", Again = Year * 4, Fits = c => c.Beside(true) ? 100 : 0,
                Where = _ => "{beside} is hanging up his coat in your room.",
                Lines = _ => Say(("{beside}", "All those years. I had your numbers on my fridge, you know that? My girlfriend thought you were a cousin.")),
                Answers = new[]
                {
                    A("\"Play on my line.\"", "Then there's only one set of numbers", c => So("It's like playing with somebody who's read your post for ten years.", () => c.With("beside", 15), () => c.Regard("beside", 24), () => c.Rate("Passing", 3, 15, "He's read your post"), () => c.Rate("OffIQ", 3, 15, "All those years", "beside")), lean: ("team", 12)),
                    A("\"They only need one of us.\"", "", c => So("\"That's what I told them,\" he says.", () => c.Regard("beside", -10), () => c.Learn(25, 15, "They only need one"), () => c.Rate("Shooting", 3, 15, "They only need one")), lean: ("hot", 12)),
                    A("Show him your fridge", "", c => So("He stands in front of it for a long time. \"You had the year I was hurt up here,\" he says.", () => c.Regard("beside", 34), () => c.Nerve(12)), nerve: 4, lean: ("open", 14)),
                },
            };
            yield return new Scene
            {
                Id = "beside-call", Title = "He rings you", Kind = "phone", Again = Year * 3, Fits = c => c.C.Games.Count > 0 && c.Years >= 4 && c.Beside(false) && (c.Fact("dry") >= 5 || c.P("beside").Injury is { DaysLeft: > 25 }) ? 40 : 0,
                Where = _ => "{beside} has never rung you. You didn't know he had the number.",
                Lines = c => c.P("beside").Injury is { DaysLeft: > 25 } ? Say(("{beside}", "They say spring. They said that about the last one. There's nobody else I can ring who'd know what it is to be behind you.")) : Say(("{beside}", "You've stopped shooting. I've got you on in the other room. What are you waiting for?")),
                Answers = new[]
                {
                    A("Talk until it's light", "", c => So("There are about four people alive who know what this is like, and two of them were on the phone.", () => c.Regard("beside", 26), () => c.Nerve(16), () => c.Rate("Endurance", -3, 2, "Until it was light"), () => c.Fact("dry", 0))),
                    A("\"I'm fine.\"", "", c => So("\"Yeah,\" he says. \"Me too.\"", () => c.Nerve(-4), () => c.Rate("Shooting", 3, 8, "What are you waiting for?")), lean: ("open", -14)),
                    A("Ask him what he sees", "He'll tell you", c => So("He tells you. It takes ninety seconds and it's all about your feet.", () => c.Rate("Skating", 3, 20, "It's all about your feet"), () => c.Regard("beside", 12), () => c.Nerve(-3)), nerve: 3, lean: ("open", 8)),
                },
            };

            // ------------------------------------------------------------------ nothing goes in
            yield return new Scene
            {
                Id = "slump", Title = "Fourteen games", Kind = "room", Place = "any", Again = 80, Big = true, Fits = c => c.Played && c.Fact("dry") >= 13 ? 100 : 0,
                Where = _ => "Somebody has left a rabbit's foot in your stall. It isn't clear if it's a joke.",
                Lines = c => Say((null, $"{Js.Text(c.Fact("dry"))} games without a point. You've changed your tape, your breakfast and the way you drive to the rink."), ("{coach}", "What do you need?")),
                Answers = new[]
                {
                    A("\"Shoot. From everywhere.\"", "Two shots in {shoot:6} of the next 6 games", c => So("\"Then shoot.\" The first one hits a photographer.", () => c.Promise("coach", "shoot", 6, "shoot it"), () => c.Rate("Shooting", 3, 6, "From everywhere"), () => c.Rate("Passing", -3, 6, "From everywhere")), lean: ("reckless", 6)),
                    A("\"A night off.\"", "Nobody ever says that", c => So("He's so surprised that he gives it to you. You sit up in the seats with a coffee. It looks slow from there. It looks easy.", () => c.C.Resting = true, () => c.Fact("dry", 0), () => c.Nerve(14), () => c.Trust(-2), () => c.Rate("OffIQ", 4, 10, "It looked slow from up there")), nerve: 8, lean: ("open", 10)),
                    A("Try the new curve", "Your hands have to learn it", c => So("It goes where you aren't looking, and then, some time in the second week, where you are.", () => c.Rate("Shooting", 4, 25, "The new curve"), () => c.Rate("Passing", -4, 10, "The new curve"), () => c.Rate("Handling", -3, 6, "The new curve")), lean: ("reckless", 10)),
                    A("\"Nothing.\"", "", c => So("He puts you with the kids for a week. The kids are delighted.", () => c.Line(-5, 4, "With the kids"), () => c.Nerve(5), () => c.Learn(15, 6, "With the kids")), lean: ("open", -12)),
                },
            };

            // ------------------------------------------------------------------ the hit
            yield return new Scene
            {
                Id = "hit", Title = "He didn't get up", Kind = "bench", Again = Year * 2, Big = true, Fits = c => c.Played && c.Games.Count > 5 && c.Me.Skater!.Checking >= 50 && c.Beat() && c.P("foe").Injury == null ? 5 + Math.Max(0, c.Nature("reckless")) * 0.1 : 0,
                Where = _ => "You felt it in your own teeth. {foe} is on his side, and his trainer has a hand up for the stretcher.",
                Lines = _ => Say((null, "It was shoulder on shoulder. Mostly."), ("{press}", "Was it clean?")),
                Answers = new[]
                {
                    A("\"It was clean.\"", "His team will be reading it", c => So("It's on their wall by morning. They're back here in the spring, and they've all got pens.", () => Knocked(c, 30), () => c.Fact("feud", 1), () => c.Rate("Checking", 4, 15, "They've heard of you"), () => c.Regard("foe", -40), () => c.Light("f-hit", 2, 6, "{foe} didn't get up, and you said it was clean.", "foe")), lean: ("hot", 14)),
                    A("Ring him", "He may not pick up", c => So("He picks up. He can't have the light on, he says, so he's in the dark, and you sit in the dark too. You don't hit anybody for a while.", () => Knocked(c, 30), () => c.Regard("foe", 14), () => c.Nerve(-8), () => c.Rate("Checking", -5, 12, "You keep seeing it"), () => c.Light("f-hit-call", 2, 7, "You rang {foe}, and you both sat in the dark.", "foe")), nerve: 6, lean: ("open", 8)),
                    A("\"No comment.\"", "", c => So("The league looks at it for two days and lets it go. You look at it for longer.", () => Knocked(c, 30), () => c.Nerve(-10), () => c.Regard("press", -6)), lean: ("open", -12)),
                },
            };
            yield return new Scene
            {
                Id = "feud", Title = "They've all got pens", Kind = "bench", Again = Year, Fits = c => c.Fact("feud") == 1 && c.Life.Day - c.Life.Seen.Or("hit", 0) > 5 && c.Life.Seen.Or("hit", 0) > 0 && c.Foe() && c.Star() ? 34 : 0,
                Where = _ => "Warm-up. Their whole fourth line is standing on the red line, looking at you. One of them is chewing something.",
                Lines = _ => Say(("{star}", "They're going to be stupid tonight. You want that or not?")),
                Answers = new[]
                {
                    A("Get it over with. First shift", "Five minutes, and it's done", c => So("It's not much of a fight. It's long, and then it's finished, and somebody on the other side taps you with his stick.", () => c.Fact("feud", 0), () => c.Rate("Handling", -5, 3, "A split knuckle"), () => c.Room(5), () => c.Nerve(8)), lean: ("hot", 14)),
                    A("Let them be stupid", "They'll take penalties, and they'll take you", c => So("Four power plays. You're purple from here to here.", () => c.Fact("feud", 0), () => c.Trust(5), () => c.Rate("Skating", -3, 5, "Purple from here to here"), () => c.Line(2, 5, "Four power plays")), nerve: 4, lean: ("hot", -12)),
                    A("Ask {coach} to sit you", "", c => So("He does it, and doesn't say what he thinks. It's worse than that: he says he understands.", () => c.C.Resting = true, () => c.Fact("feud", 0), () => c.Trust(-6), () => c.Room(-4)), lean: ("reckless", -14)),
                },
            };

            // ------------------------------------------------------------------ somebody at home
            yield return new Scene
            {
                Id = "met", Title = "Somebody who doesn't watch", Kind = "home", Place = "any", Again = Year, Fits = c => c.Fact("home") == 0 && c.Games.Count > 12 && c.Years >= 1 ? 22 : 0,
                Where = _ => "A friend of a friend's kitchen. Everybody's very careful not to ask you about last night.",
                Lines = _ => Say(("{home}", "They said you do something with ice. Is it the big machine?")),
                Answers = new[]
                {
                    A("\"Yes. I drive the big machine.\"", "", c => So("You keep it up for three weeks. {home} finds out from a cereal box, and doesn't speak to you for a day, and can't stop laughing for the next one.", () => c.Fact("home", 1), () => c.Regard("home", 30), () => c.Nerve(16)), lean: ("open", -4)),
                    A("Tell the truth", "", c => So("\"And is that a whole job?\" You explain. It takes the evening, and you hear yourself, and it does sound strange.", () => c.Fact("home", 1), () => c.Regard("home", 22), () => c.Nerve(10), () => c.Learn(8, 8, "You had to explain it")), lean: ("open", 10)),
                    A("Go home early. There's a game tomorrow", "", c => So("There's a game tomorrow. There's one after it, too.", () => c.Trust(1.5), () => c.Rate("Endurance", 3, 5, "Early nights"), () => c.Nerve(-2)), lean: ("team", 4)),
                },
            };
            yield return new Scene
            {
                Id = "home-job", Title = "It's a real job", Kind = "home", Place = "any", Again = Year * 2, Big = true, Fits = c => c.Fact("home") == 1 && c.Regard("home") >= 20 && c.Games.Count > 20 ? 20 : 0,
                Where = _ => "{home} has a letter, and has put it under your plate so you'd find it.",
                Lines = _ => Say(("{home}", "It's the one I wanted. It's here. It's three years, and it's here. I know you can't promise me here.")),
                Answers = new[]
                {
                    A("\"I'll tell them I want to stay.\"", "You'd be asking {gm} for something", c => So("{gm} hears you out and writes down three years. It isn't a promise. It's in pen, though.", () => c.Regard("home", 24), () => c.Regard("gm", 6), () => c.Wind("trade", -4), () => c.Fact("home-stay", 1), () => c.Nerve(6)), nerve: 8, lean: ("open", 10)),
                    A("\"Take it. We'll work it out.\"", "", c => So("People say that. {home} takes it. You'll work it out.", () => c.Regard("home", 8), () => c.Nerve(3))),
                    A("\"It's only hockey for ten more years.\"", "", c => So("The letter goes in a drawer. You both know which drawer.", () => c.Regard("home", -24), () => c.Trust(2), () => c.Nerve(-6)), lean: ("team", -8)),
                },
            };
            yield return new Scene
            {
                Id = "home-moved", Title = "Boxes", Kind = "phone", Again = Year, Fits = c => c.Fact("home") == 1 && c.C.TeamId != "" && c.Life.Seen.Or("new-room", -99) >= c.Life.Day - 12 && c.Life.Seen.Has("new-room") ? 100 : 0,
                Where = _ => "A new city. The flat has a bed in it. {home} is on the phone, a time zone away.",
                Lines = c => Say(("{home}", c.Fact("home-stay") == 1 ? "He wrote it down, you said. In pen." : "So where is it? No, I know where it is. I mean, where is it.")),
                Answers = new[]
                {
                    A("\"Come.\"", "It's a lot to ask", c =>
                    {
                        if (c.Regard("home") >= 35 || c.Rng.Chance(0.4)) return So("{home} comes, with a plant and a cold, and paints one wall a color you'd never have chosen.", () => c.Regard("home", 14), () => c.Nerve(18));
                        return So("There's a long quiet. \"I've got a whole life here,\" says {home}. \"You've met it.\"", () => c.Fact("home", 0), () => c.Regard("home", -30), () => c.Nerve(-18), () => c.Learn(15, 20, "Nothing else to do"));
                    }, nerve: 5, lean: ("open", 10)),
                    A("\"Stay there. I'll fly.\"", "Every day off you get", c => So("You learn the names of the people at the gate.", () => c.Regard("home", 12), () => c.Rate("Endurance", -4, 20, "The six o'clock flight"), () => c.Nerve(8))),
                    A("\"Maybe this is it, then.\"", "", c => So("It is, then. You sleep on the plane side of the bed for a month.", () => c.Fact("home", 0), () => c.Nerve(-12), () => c.Trust(4), () => c.Rate("Shooting", 3, 15, "Nothing else to do")), lean: ("open", 6)),
                },
            };
            yield return new Scene
            {
                Id = "home-quiet", Title = "How was it?", Kind = "home", Place = "any", Again = 70, Fits = c => c.Fact("home") == 1 && c.Played && !c.Won && c.Last!.After < c.Last.Before - 1 ? 34 : 0,
                Where = _ => "You've been sitting in the car outside your own house for twenty minutes. A light goes on.",
                Lines = _ => Say(("{home}", "Do you want to talk about it, or do you want to be bad at cards?")),
                Answers = new[]
                {
                    A("Cards", "", c => So("You're bad at cards. It's past midnight before you think about the third goal, and by then it's only a goal.", () => c.Nerve(14), () => c.Regard("home", 8)), lean: ("open", -4)),
                    A("Talk about it", "", c => So("{home} listens, and then asks why you didn't simply pass it to the one in the middle. You open your mouth. You shut it again.", () => c.Rate("Passing", 3, 8, "The one in the middle"), () => c.Regard("home", 6), () => c.Nerve(3)), lean: ("open", 10)),
                    A("Watch it again, by yourself", "", c => So("You see something on the ninth time through. The light upstairs has gone off.", () => c.Rate("DefIQ", 3, 12, "The ninth time through"), () => c.Regard("home", -12), () => c.Nerve(-4))),
                },
            };
            yield return new Scene
            {
                Id = "home-ask", Title = "The question", Kind = "home", Place = "any", Again = Year * 2, Big = true, Fits = c => c.Fact("home") == 1 && c.Fact("married") == 0 && c.Regard("home") >= 55 && c.Games.Count > 10 ? 40 : 0,
                Where = _ => "You've carried it in your shaving bag for eleven road games.",
                Lines = _ => Say((null, "It's Tuesday. There's soup. It isn't how anybody would plan it."), ("{home}", "What? You've gone a color.")),
                Answers = new[]
                {
                    A("Ask. Now, with the soup", "", c => So("\"Yes,\" says {home}. \"Obviously. Eat your soup.\"", () => c.Fact("married", 1), () => c.Regard("home", 30), () => c.Nerve(40), () => c.Rate("OffIQ", 3, 20, "Obviously")), nerve: 10, lean: ("open", 12)),
                    A("Wait for the summer", "Do it properly", c => So("\"It's hot in here,\" you say. {home} looks at the shaving bag, and at you, and says nothing about it at all.", () => c.Regard("home", 4), () => c.Trust(2), () => c.Nerve(-3)), lean: ("reckless", -10)),
                },
            };
            yield return new Scene
            {
                Id = "lodger", Title = "A hotel by the highway", Kind = "home", Again = Year * 3, Fits = c => Ratings.Age(c.Me, c.League.Season) >= 27 && c.Games.Count > 3 && c.Kid() ? 26 : 0,
                Where = _ => "{kid} has been wearing the same jumper for a week. You know which hotel it is. You know about the key.",
                Lines = _ => Say(("{kid}", "It's fine! There's a waffle machine.")),
                Answers = new[]
                {
                    A("\"Get your bag.\"", "He'll be under your feet all year", c => So("He does the dishes without being told. Somebody taught him that, or somebody told him about you.", () => c.Regard("kid", 32), () => c.Fact("kid:" + c.Who["kid"], c.Overall(c.P("kid"))), () => c.Rate("DefIQ", 4, 30, "What you say over the dishes", "kid"), () => c.Learn(-8, 12, "He never stops asking"), () => c.Light("f-lodger", 4, 9, "You took {kid} in when he was living in a hotel by the highway.", "kid")), lean: ("team", 14)),
                    A("Find him a flat, and pay for it", "", c => So("He writes you a thank-you letter. An actual letter. He's spelled your name wrong.", () => c.Regard("kid", 14), () => c.C.Business!.Saved = Math.Max(0, c.C.Business.Saved - 20_000), () => c.Nerve(4))),
                    A("\"They're good waffles.\"", "", c => So("They're not. You think about it on the way home, and then there's a light on and you stop.", () => c.Nerve(-2), () => c.Learn(8, 10, "Your own evenings")), lean: ("team", -10)),
                },
            };
            yield return new Scene
            {
                Id = "boy", Title = "The last one in the car park", Kind = "road", Place = "any", Fits = c => c.Games.Count >= 8 && c.Years <= 1 ? 22 : 0,
                Where = _ => "A youth tournament shares your practice rink. It's dark, and one boy is still on the steps with his bag, in his skates.",
                Lines = _ => Say((null, "\"I'm not coming back,\" he says. He's about twelve. \"I'm no good and they all know. My mum thinks it finished at six.\"")),
                Answers = new[]
                {
                    A("Drive him home", "An hour the wrong way", c => So("He tells you every rule you broke on Saturday, by number. He's right about all of them.", () => c.Light("f-ref", 3, 8, "A boy was still on the steps in his skates, and you drove him home."), () => c.Nerve(8), () => c.Rate("Discipline", 3, 15, "Every rule you broke, by number"), () => c.Rate("Endurance", -2, 2, "An hour the wrong way"))),
                    A("Wait with him until she comes", "You'll be late for the video", c => So("It takes forty minutes. {coach} has started without you, and stops, and lets everybody watch you sit down.", () => c.Light("f-ref", 3, 8, "A boy was still on the steps in his skates, and you waited with him in the dark."), () => c.Trust(-3), () => c.Nerve(8)), lean: ("team", 4)),
                    A("Ask somebody at the desk to ring her", "", c => So("Somebody at the desk rings her. That's what they're for.", () => c.Nerve(-2), () => c.Trust(1)), lean: ("team", -4)),
                },
            };
            foreach (var s in Fuses()) yield return s;
        }

        private static bool Put(Cast c, string part, Player p)
        {
            c.Who[part] = p.Id;
            return true;
        }

        private static void Knocked(Cast c, double days) => c.Hurt("foe", "Concussion", days);

        // ------------------------------------------------------------------ what was lit years ago

        private static Scene Fuse(string id, string title, string kind, bool man, Func<Cast, string> where, Func<Cast, (string?, string)[]> lines, params SceneAnswer[] answers) =>
            new Scene { Id = id, Title = title, Kind = kind, Fits = c => c.Fuse(id, man) ? 100 : 0, Where = where, Lines = lines, Answers = answers };

        private static IEnumerable<Scene> Fuses()
        {
            yield return Fuse("f-goalie", "High glove", "bench", true, _ => "Morning skate. {man} comes over the red line to stretch next to you, as if by accident.",
                _ => Say(("{man}", "Low, on the stick side. All of them, this team, it's how they're taught. I never told you. I never told anybody anything nice, remember?")),
                A("Shoot low, stick side", "", c => So("He's right for about ten days, which is how long anybody's right in this league.", () => c.Rate("Shooting", 6, 6, "Low, on the stick side"), () => c.Regard("man", 10))),
                A("\"Come and have dinner.\"", "", c => So("He comes. He eats like a goalie, everything in its own corner.", () => c.Nerve(16), () => c.Regard("man", 24)), lean: ("open", 6)));
            yield return Fuse("f-read", "Handwriting", "phone", false, _ => "An envelope, forwarded twice. The writing goes uphill.",
                _ => Say((null, "It's four pages. He's written every word of it himself, and some of them he's written twice to get them right. He works for the players' union now. He reads contracts.")),
                A("Write back", "", c => So("You haven't written a letter since school. Yours goes uphill as well.", () => c.Nerve(22), () => c.Learn(10, 15, "Four pages"))),
                A("Send him yours to look at", "Your own contract", c => So("It comes back with one line marked, and \"NO\" beside it, underlined. {gm} takes it out without asking how you knew.", () => c.C.Business!.Saved += 150_000, () => c.Regard("gm", -5), () => c.Nerve(8))));
            yield return Fuse("f-coach-friend", "He's running their forwards", "bench", false, _ => "He's behind the other bench, in a suit that doesn't fit yet, with a notebook you know.",
                _ => Say((null, "He catches your eye and turns the page over so you can't see it. Then he turns it back.")),
                A("Read it", "", c => So("It's their breakout. It's also a drawing of you, with enormous ears.", () => c.Rate("OffIQ", 6, 3, "You've seen their breakout"), () => c.Nerve(6)), lean: ("reckless", 8)),
                A("Look away", "", c => So("He nods. You did the thing he'd have done.", () => c.Nerve(14), () => c.Trust(2)), lean: ("team", 6)),
                A("Ask him what you're doing wrong", "After the game, in the corridor", c => So("He's been waiting years to be asked. He draws it on your arm.", () => c.Learn(30, 12, "He drew it on your arm"), () => c.Nerve(3)), nerve: 3, lean: ("open", 8)));
            yield return Fuse("f-homesick", "Plates", "home", false, _ => "A parcel the size of a dog. It's come by sea.",
                _ => Say((null, "It's from his mother. It's plates. There's a note, and somebody has translated it: \"So you can hear them.\"")),
                A("Eat off them tonight", "", c => So("You ring him while you do it. Nobody says much. You can hear the plates.", () => c.Nerve(26))),
                A("Put them away somewhere safe", "", c => So("You move house twice in this job every three years. They never break. You think of them in odd places, before faceoffs.", () => c.Rate("Discipline", 5, 40, "Plates"), () => c.Nerve(10))));
            yield return Fuse("f-stayed", "Two years somewhere else", "room", true, _ => "{man} has the old offer in his hand. He's kept it, folded very small.",
                _ => Say(("{man}", "They won it, that team. The year I'd have been there. I'm not saying anything. I only found it in a drawer.")),
                A("\"I'm sorry.\"", "", c => So("\"Don't be sorry,\" he says. \"Get me one.\"", () => c.Regard("man", 8), () => c.Rate("OffIQ", 3, 20, "Get me one"), () => c.Nerve(-6)), lean: ("open", 10)),
                A("\"You'd have hated it there.\"", "", c => So("He thinks about it. \"I would,\" he says. \"I'd have hated it, and I'd have a ring.\" He laughs, mostly.", () => c.Regard("man", -8), () => c.Nerve(8)), lean: ("open", -6)));
            yield return Fuse("f-baby", "She's five", "bench", false, _ => "A small girl is at the glass in a jersey down to her ankles. It has your number on it.",
                _ => Say((null, "Her father's behind her. He holds up his car keys, and points at you, and then at her.")),
                A("Give her your stick", "", c => So("It's twice as long as she is. She won't let him carry it.", () => c.Nerve(24), () => c.Mark("song"))),
                A("Score one for her", "A point in {points:5} of the next 5 games", c => So("You point at the net. She nods, very seriously, like {coach}.", () => c.Promise("coach", "points", 5, "score one for her"), () => c.Rate("Shooting", 4, 5, "She nodded"), () => c.Nerve(8)), lean: ("reckless", 6)));
            yield return Fuse("f-brother", "He's a scout", "phone", false, _ => "A voice you've met once, in section 112.",
                _ => Say((null, "\"I watch kids for a living now. One knee, good eyes. I saw your tape. You're dropping your shoulder as well, you know. It must be catching.\"")),
                A("Fix it", "", c => So("It takes three weeks to pick a shoulder up two inches.", () => c.Rate("Skating", 4, 30, "Two inches"), () => c.Learn(-10, 8, "Two inches"))),
                A("Ask how the two of them are", "", c => So("They live on the same street. They argue about a hedge.", () => c.Nerve(22)), lean: ("open", 6)));
            yield return Fuse("f-cup", "Ring me from the parade", "phone", false, _ => "It's two in the afternoon and he's ringing from somewhere very loud.",
                _ => Say((null, "\"I'm on the truck!\" he shouts. \"I'm on the bloody truck! I took the plant!\"")),
                A("Listen to all of it", "", c => So("You can't make out a word. You stay on until his battery goes.", () => c.Nerve(24), () => c.Learn(12, 20, "On the truck"))),
                A("\"Now tell me how.\"", "", c => So("He tells you on the Sunday, when he can speak. It's not what you'd have thought. It's mostly about sleeping.", () => c.Rate("Endurance", 5, 40, "Mostly about sleeping"), () => c.Nerve(6))));
            yield return Fuse("f-coach", "The man you voted out", "office", false, _ => "There's somebody in {gm}'s office. You know the back of his head.",
                _ => Say((null, "He's a consultant now. He's been asked to write a page on each of you. He's got as far as yours."), (null, "\"Sit down,\" he says. \"I'd like to get this one right.\"")),
                A("\"I'd vote the same way again.\"", "He's holding the pen", c => So("He writes for a while. \"Honest,\" he reads out. \"Wrong, but honest.\" {gm} underlines the first word.", () => c.Regard("gm", 10), () => c.Trust(3), () => c.Nerve(6)), nerve: 7, lean: ("open", 14)),
                A("\"I was twenty-something and we were losing.\"", "", c => So("\"I was fifty and we were losing,\" he says. You get a fair page. It's shorter than you'd like.", () => c.Regard("gm", 3), () => c.Nerve(12)), lean: ("hot", -8)),
                A("Say nothing", "", c => So("He writes that down too.", () => c.Regard("gm", -12), () => c.Trust(-2)), lean: ("open", -10)));
            yield return Fuse("f-hit", "Shoulder on shoulder", "bench", true, _ => "{man} has asked for you. That's what their bench is telling you. He's asked for you.",
                _ => Say(("{man}", "I lost four months and I still can't do crosswords. You said it was clean.")),
                A("\"It wasn't.\"", "", c => So("He looks as if he'd had something ready for the other answer. He skates off with it.", () => c.Regard("man", 40), () => c.Nerve(18), () => c.Room(2)), nerve: 9, lean: ("open", 16)),
                A("Drop the gloves", "", c => So("You let him have the first two. Nobody notices but him.", () => c.Regard("man", 20), () => c.Rate("Handling", -5, 4, "You let him have two"), () => c.Nerve(6)), lean: ("hot", 8)),
                A("\"It was clean.\"", "", c => So("He nods. He's going to come for you all night, every night, for as long as either of you does this.", () => c.Fact("feud", 1), () => c.Regard("man", -20), () => c.Rate("Skating", -2, 10, "He's coming for you"), () => c.Rate("Checking", 4, 10, "He's coming for you")), lean: ("hot", 12)));
            yield return Fuse("f-hit-call", "The lights are on", "phone", true, _ => "{man}, on a video call. It's bright where he is. He's made a point of that.",
                _ => Say(("{man}", "You were the only one on your side who rang. So: your center winks before he wins a draw back. Everybody knows but you lot.")),
                A("Tell the room", "", c => So("Your center is furious. Then he stops winking.", () => c.Room(4), () => c.Trust(3), () => c.Rate("OffIQ", 3, 15, "He stopped winking"))),
                A("Keep it, and use it", "On somebody else's center", c => So("They all do something. You start to see it, one after another: a wink, a thumb, a breath.", () => c.Rate("Faceoffs", 6, 40, "They all do something"), () => c.Rate("DefIQ", 2, 40, "They all do something"))));
            yield return Fuse("f-secret", "He can read to her", "phone", true, _ => "{man}'s name on your phone. It's been a long time since it was.",
                _ => Say(("{man}", "I was reading to my daughter tonight. A whole book. And I thought, there's a fellow I didn't speak to until February.")),
                A("\"You'd have done it for me.\"", "", c => So("\"I wouldn't have,\" says {man}. \"That's what I'm ringing to say.\"", () => c.Nerve(30), () => c.Regard("man", 60)), lean: ("open", 6)),
                A("\"What was the book?\"", "", c => So("It was about a bear. He tells you all of it.", () => c.Nerve(24), () => c.Regard("man", 45), () => c.Rate("OffIQ", 2, 20, "It was about a bear"))));
            yield return Fuse("f-kid", "The grocery bag", "bench", true, _ => "{man} is a big man now, with a big contract. He's waiting for you at the end of the tunnel.",
                _ => Say(("{man}", "First day I ever had in this league, I had my skates in a grocery bag. You remember what you did?")),
                A("\"I do.\"", "", c => So("\"I tell every kid that story,\" he says. He doesn't say which way he tells it.", () => c.Regard("man", 15), () => c.Nerve(c.Fact("kid-laughed") == 1 ? -10 : 18), () => c.Learn(10, 12, "He tells that story")), lean: ("open", 8)),
                A("\"No. What?\"", "", c => So("He looks at you. \"Nothing,\" he says. He plays the whole night as if you'd told him to.", () => c.Regard("man", -20), () => c.Rate("DefIQ", -3, 3, "He played like that all night"), () => c.Nerve(5)), lean: ("open", -10)));
            yield return Fuse("f-ref", "The man with the whistle", "bench", false, _ => "A new referee. He's got your jaw in his hand before you've thought who he is, looking at a cut that isn't there.",
                _ => Say((null, "\"Twelve-year-old kid,\" he says, \"told his mother he'd never do this again, and somebody drove him home. You'll get the same as everybody else. But I'll tell you what I see.\"")),
                A("\"What do you see?\"", "", c => So("\"Your stick, mostly, about here.\" You bring it down two inches. It's worth a power play a week.", () => c.Rate("Discipline", 10, 40, "Two inches lower"), () => c.Nerve(6))),
                A("\"Did you get any good?\"", "", c => So("\"No,\" he says, delighted. \"Terrible.\" He drops the puck himself.", () => c.Nerve(20), () => c.Rate("Discipline", 4, 20, "He's delighted with you")), lean: ("open", 6)));
            yield return Fuse("f-press", "The whole story", "scrum", false, _ => "{press} has a national column now, and a photograph with better hair.",
                _ => Say(("{press}", "I've been offered a lot of money for a long piece about you. I said I'd ask you first. You were decent to me when I had eleven readers.")),
                A("Tell it all", "Everybody will know you", c => So("It's nine thousand words, and your father buys sixty copies. People you've never met nod at you.", () => c.Regard("press", 24), () => c.Regard("gm", 8), () => c.Nerve(12), () => c.Room(-3)), lean: ("open", 16)),
                A("\"Write about my father.\"", "", c => So("It's the best thing anybody's ever written about ice. He has it on the wall at the rink, where he can say he never reads it.", () => c.Nerve(28), () => c.Regard("press", 10)), lean: ("team", 8), when: c => c.C.Opening == "rink-rat"),
                A("\"Not yet.\"", "", c => So("\"When?\" You both think about when. Neither of you says it.", () => c.Regard("press", 4), () => c.Rate("Endurance", 3, 20, "Not yet")), lean: ("open", -12)));
            yield return Fuse("f-lodger", "Somebody has to do the dishes", "home", true, _ => "{man}'s kitchen, which is bigger than your first flat. There's a nineteen-year-old at the sink.",
                _ => Say(("{man}", "He's from the hotel by the highway. I told him it's a tradition. Is it a tradition?")),
                A("\"It is now.\"", "", c => So("The boy asks you both four hundred questions. You take turns.", () => c.Nerve(26), () => c.Regard("man", 24), () => c.Learn(10, 15, "Four hundred questions"))),
                A("Dry", "", c => So("You dry, and he washes, and {man} doesn't lift a finger, and says that's a tradition as well.", () => c.Nerve(22), () => c.Regard("man", 18), () => c.Rate("DefIQ", 3, 20, "You took turns"))));
        }
    }
}
