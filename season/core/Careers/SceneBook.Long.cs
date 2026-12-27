using System;
using System.Collections.Generic;
using System.Linq;

namespace HockeyGM.Season
{
    /// <summary>The long run: two contracts and room for one and a half, the team he grew up with, who talked, the kid at his position, and the last years.</summary>
    internal static partial class SceneBook
    {
        private static double Age(Cast c) => Ratings.Age(c.Me, c.League.Season);

        /// <summary>The team he grew up watching: always the same one, and never the one that had him first.</summary>
        internal static string Boyhood(League league)
        {
            var (c, life) = (league.Career!, Life.Of(league));
            if (life.Names.Has("boyhood")) return life.Names["boyhood"];
            var first = c.Games.Count > 0 && league.CareerStats != null && league.CareerStats.TryGet(c.PlayerId, out var x) && x.Count > 0 ? x[0].TeamId : null;
            return life.Names["boyhood"] = new Rng(Rng.DeriveSeed(league.Seed, "career-boyhood")).Pick(league.Teams.Keys().Where(id => !Elsewhere.Is(id) && id != c.TeamId && id != first).ToList());
        }

        /// <summary>Somebody on his line whose deal runs out when his does, and who's good enough for it to matter.</summary>
        private static bool BothUp(Cast c) => LastYear(c) && c.Linemate(p => p.Pos != "G" && p.Contract is { YearsLeft: <= 1 } && p.Extension == null && Ratings.Overall(p) >= 64) && c.Regard("mate") >= 8;

        /// <summary>A good young one who plays what he plays, on his team.</summary>
        private static bool Heir(Cast c)
        {
            var kid = c.Mates.Where(p => p.Injury == null && p.Pos != "G" && p.Pos == "D" == (c.Me.Pos == "D") && Ratings.Age(p, c.League.Season) <= 22 && Ratings.Overall(p) >= c.Overall(c.Me) - 12)
                .OrderByDescending(p => p.Hidden.Potential).ThenBy(p => p.Id, StringComparer.Ordinal).FirstOrDefault();
            return kid != null && Put(c, "kid", kid);
        }

        /// <summary>The one it was about last time, if he's still here.</summary>
        private static bool Same(Cast c, string name, string part) => c.Life.Names.Or(name, "") is { Length: > 0 } id && c.Mates.Find(p => p.Id == id) is { } p && Put(c, part, p);

        /// <summary>Three who might have talked, and which of them it was: that was settled before he asked.</summary>
        private static int Talked(Cast c) => new Rng(Rng.DeriveSeed(c.League.Seed, $"career-talked:{Js.Text(c.Fact("paper"))}")).Next() is var x && x < 0.4 ? 0 : x < 0.75 ? 1 : 2;

        private static IEnumerable<Scene> LongRun()
        {
            // ------------------------------------------------------------------ two contracts
            yield return new Scene
            {
                Id = "both-up", Title = "One and a half", Kind = "road", Again = Year * 2, Big = true, Fits = c => c.League.Phase == "regular-season" && c.Games.Count >= 35 && BothUp(c) ? 60 : 0,
                Where = _ => "The back of the plane. {mate} has done the sums on a sick bag. He turns it round so you can read it.",
                Lines = _ => Say(("{mate}", "That's you. That's me. That's what they've got. It's one and a half of us, whichever way you hold it.")),
                Answers = new[]
                {
                    A("\"I'll leave you room.\"", "You ask for less in the summer, and he can stay", c => So("He folds the bag up and puts it in his wallet. He doesn't say thanks. He says, \"I'll hold you to it,\" which is better.", () => c.Fact("room-for", c.League.Season), () => c.Regard("mate", 22), () => c.Rate("Passing", 3, 14, "You and {mate}".Replace("{mate}", c.N("mate")))), lean: ("team", 14)),
                    A("\"You leave me room.\"", "He may. He won't forget that you asked", c =>
                    {
                        if (c.Regard("mate") >= 35 || c.Rng.Chance(0.4)) return So("He looks out of the window for a state and a half. \"Fine,\" he says. \"I've got a wife who works.\" He tells {gm} on Monday.", () => c.Fact("he-left-room", c.League.Season), () => c.Regard("mate", -12), () => c.Room(-2));
                        return So("\"No,\" he says, quite kindly. He takes the bag back.", () => c.Regard("mate", -20), () => c.Nerve(-4));
                    }, nerve: 6, lean: ("team", -14)),
                    A("\"Let the agents fight.\"", "Both of you get what you can. It won't be here", c => So("\"Yeah,\" he says, and plays cards with somebody else. You both play the best hockey of your lives until April, for other people to look at.", () => c.Regard("mate", -5), () => c.Rate("Shooting", 3, 20, "Everybody's watching the numbers"), () => c.Rate("Shooting", 3, 20, "Everybody's watching the numbers", "mate"), () => c.Fact("agents", c.League.Season))),
                },
            };

            // ------------------------------------------------------------------ the team he grew up with
            yield return new Scene
            {
                Id = "boyhood", Title = "You had the wallpaper", Kind = "bench", Fits = c => c.Games.Count >= 5 && Careers.Today(c.League) is { } g && (g.Home == Boyhood(c.League) || g.Away == Boyhood(c.League)) && c.C.TeamId != Boyhood(c.League) ? 100 : 0,
                Where = c => $"Warm-up against {c.League.Teams[Boyhood(c.League)].City}. That's the sweater. You had it on the wall, and on the bed, and one year on a cake.",
                Lines = _ => Say((null, "Your hands know it isn't real. They used to play as him, against the garage door, and he never missed.")),
                Answers = new[]
                {
                    A("Take one of their pucks home", "You're a grown man", c => So("It's in your glove the whole of the first period. It's on your mother's piano now.", () => c.Nerve(20), () => c.Rate("Handling", 3, 3, "Against the garage door"))),
                    A("Score on that crest", "All night, if that's what it takes", c => So("You shoot from everywhere. {coach} asks if you've got a bus to catch.", () => c.Rate("Shooting", 6, 1, "Against the garage door"), () => c.Rate("DefIQ", -5, 1, "Against the garage door"), () => c.Trust(-1)), lean: ("hot", 8)),
                    A("Don't look at it", "It's a game in a week with four of them", c => So("You look at the tape on your stick for sixteen minutes. By the second period it's only a team.", () => c.Trust(3), () => c.Rate("DefIQ", 3, 3, "It's only a team")), lean: ("hot", -8)),
                },
            };
            yield return new Scene
            {
                Id = "home-team", Title = "Everybody wants a ticket", Kind = "phone", Fits = c => c.C.TeamId == Boyhood(c.League) && c.Games.Count >= 1 ? 110 : 0,
                Where = c => $"You play for {c.Team.City}. You've said it out loud in the car. Your phone has two hundred and six messages, and one of them is from the man who failed you in chemistry.",
                Lines = _ => Say(("Your father", "I've told them all you're busy. Your aunt says she isn't all.")),
                Answers = new[]
                {
                    A("Buy forty seats", "Every home game this month, out of your own pocket", c => So("Row nine to row twelve, all with your name on. It's like playing in your own kitchen. You can hear your aunt from the far circle.", () => Pay(c, 120_000), () => c.Regard("father", 20), () => c.Nerve(14), () => c.Rate("Shooting", 3, 10, "Forty people in row nine"), () => c.Rate("Handling", -2, 10, "Forty people in row nine")), lean: ("open", 10)),
                    A("One seat, for your father", "The others will say something about it", c => So("He sits where he always sat, up by the clock, where the two of you could afford it. He won't move down. You've stopped asking.", () => c.Regard("father", 26), () => c.Nerve(20), () => c.Tell("The aunts have opinions."))),
                    A("\"I'm at work.\"", "Turn it off until Christmas", c => So("It's a job in a building, and you do it well. {coach} says he's never seen anybody come home like that. You're not sure it's praise.", () => c.Trust(8), () => c.Regard("father", -10), () => c.Rate("DefIQ", 3, 20, "It's a job in a building"), () => c.Nerve(-6)), lean: ("open", -12)),
                },
            };
            yield return new Scene
            {
                Id = "home-town", Title = "The man in the bread shop", Kind = "home", Fits = c => c.C.TeamId == Boyhood(c.League) && c.Life.Seen.Has("home-team") && c.Games.Count >= 25 && c.Lost(5) >= 3 ? 90 : 0,
                Where = _ => "He's sold you bread since you couldn't see over the counter. Today he's put the bread down and kept his hand on it.",
                Lines = _ => Say((null, "\"Your power play,\" he says. There are six people behind you. All of them went to school with you, or taught you.")),
                Answers = new[]
                {
                    A("Hear him out", "It'll take twenty minutes. There are six more", c => So("Seven opinions. One of them, from a woman with a dog, is right: you've been cheating up the wall. You tell nobody where you got it.", () => c.Rate("OffIQ", 4, 12, "The woman with the dog"), () => c.Nerve(-8)), lean: ("open", 8)),
                    A("\"Just the bread.\"", "", c => So("You get the bread. You get it in silence, which in that shop has never happened before. It's all over town by noon.", () => c.Nerve(-4), () => c.Regard("press", -6), () => c.Rate("Checking", 4, 10, "Just the bread")), lean: ("hot", 8)),
                    A("Have it delivered", "You were going to walk everywhere here", c => So("You drive everywhere now, with the window up. It's quieter. You could be in any town at all.", () => c.Nerve(8), () => c.Regard("father", -8), () => c.Learn(8, 20, "You could be anywhere")), lean: ("open", -10)),
                },
            };

            // ------------------------------------------------------------------ who talked?
            yield return new Scene
            {
                Id = "paper", Title = "It's in the paper", Kind = "room", Again = Year * 3, Big = true, Fits = c => c.Years >= 1 && c.Games.Count >= 12 && c.Star() && c.Linemate(p => p.Pos != "G" && p.Id != c.Who.Or("star", "")) && (c.Fact("told") == 1 || c.Clock("coach") || c.Lost(6) >= 3) ? 34 : 0,
                Where = _ => "Somebody has left it open on the table, under the oranges. It's all there: who shouted, what about, and what {star} threw.",
                Lines = _ => Say(("{star}", "There were twenty-three of us in here with the door shut. {mate}. You. The kid with the towels. Somebody rang somebody.")),
                Answers = new[]
                {
                    A("Tell three people three different things", "One of them gets printed, and then you know. You'll have lied to all three", c => So("You tell {mate} it's your knee. You tell {star} it's your shoulder. In the doorway, where {coach} can hear, you tell nobody in particular it's your back. Then you wait.", () => c.Fact("paper", c.Life.Day), () => Keep(c, "talk-mate", "mate"), () => Keep(c, "talk-star", "star"), () => c.Nerve(-6)), lean: ("open", -14)),
                    A("Stand up and ask", "In front of everybody", c => So("Nobody moves. You can hear the ice machine. Whoever it is doesn't do it again, and nobody tells you anything for a month, in case it's you.", () => c.Room(-5), () => c.Trust(4), () => c.Rate("Passing", -3, 8, "Nobody's telling anybody anything")), nerve: 8, lean: ("open", 14)),
                    A("Do the crossword on the back", "Somebody's going to ask why you didn't mind", c => So("Seven across is TRAITOR, which gets a laugh, and the laugh does more than a meeting would have. It'll be in the paper again, though.", () => c.Room(4), () => c.Nerve(6), () => c.Regard("press", 4), () => c.Wind("coach", 0.6)), lean: ("hot", -8)),
                },
            };
            yield return new Scene
            {
                Id = "trap", Title = "Your knee", Kind = "room", Again = 1, Fits = c => c.Fact("paper") > 0 && c.Life.Day - c.Fact("paper") >= 6 && Same(c, "talk-mate", "mate") && Same(c, "talk-star", "star") ? 130 : 0,
                Where = c => $"Page four. \"The club is worried about his {(Talked(c) == 0 ? "knee" : Talked(c) == 1 ? "shoulder" : "back")}.\" There's nothing wrong with your {(Talked(c) == 0 ? "knee" : Talked(c) == 1 ? "shoulder" : "back")}.",
                Lines = c => Say((null, Talked(c) switch { 0 => "You only told {mate}. He's across the room, taping his socks, asking somebody about their kid.", 1 => "You only told {star}. Of everybody. He's the one who left the paper on the table.", _ => "You only said it where {coach} could hear. He's writing the lines up. He's whistling." })),
                Answers = new[]
                {
                    A("Ask why, with nobody there", "He might tell you", c => So(Talked(c) switch
                    {
                        0 => "\"He got my brother a job,\" says {mate}. \"That's all. It was one phone call, and then it wasn't.\" He looks ten years older. He stops. You don't tell anybody.",
                        1 => "\"Because if I say it in here I'm complaining,\" says {star}. \"And if he prints it, it gets fixed.\" The terrible thing is that it did get fixed.",
                        _ => "\"Sit down,\" says {coach}. \"I tell him a small one every week, and he doesn't go looking for a big one. You think that room's stayed shut by itself?\"",
                    }, () => { if (Talked(c) == 2) c.Trust(8); else c.Regard(Talked(c) == 0 ? "mate" : "star", 14); }, () => c.Nerve(-4), () => c.Fact("paper", 0))),
                    A("Tell the room who", "They'll deal with it. It won't be nice", c => So(Talked(c) switch { 0 => "By the weekend {mate}'s stall is next to the door. By the month's end he's asked to go.", 1 => "Half of them don't believe you. {star} doesn't say it isn't true. It's never one room again, that year.", _ => "Nobody says a word. Then somebody starts laughing, and somebody else isn't. {coach} has the longest practice of the season waiting." },
                        () => { if (Talked(c) == 2) { c.Trust(-14); c.Wind("coach", 1.5); } else c.Regard(Talked(c) == 0 ? "mate" : "star", -40); }, () => c.Room(Talked(c) == 1 ? -6 : 4), () => c.Fact("paper", 0)), nerve: 6, lean: ("hot", 12)),
                    A("Feed him something useful", "It's a lie, and it'll be in their room by tonight", c => So("Page four, Thursday: you've gone off your backhand completely, it's the talk of the club. For about a week every goalie in the league cheats the other way.", () => c.Rate("Shooting", 7, 5, "You've gone off your backhand"), () => c.Fact("paper", 0), () => c.Nerve(-3)), lean: ("reckless", 10)),
                },
            };

            // ------------------------------------------------------------------ the kid at his position
            yield return new Scene
            {
                Id = "heir", Title = "They drafted your position", Kind = "room", Again = Year * 4, Big = true, Fits = c => Age(c) >= 28 && c.Games.Count is >= 3 and <= 30 && Heir(c) ? 70 : 0,
                Where = _ => "{kid} has your stick. Not one like it: he rang the factory and asked for yours. He's put his stall name up himself, one along from you.",
                Lines = _ => Say(("{kid}", "I've watched everything you've ever done. Is that weird? My mum says it's weird."), (null, "{gm} is in the doorway. He's looking at the two of you like a man looking at two cars.")),
                Answers = new[]
                {
                    A("Teach him all of it", "He'll have your job sooner", c => So("You start with the feet. He writes it on his hand. By February he's doing one or two of them better than you, and looking over to see if you saw.", () => Keep(c, "heir", "kid"), () => c.Fact("heir", 1), () => c.Regard("kid", 30), () => c.Regard("gm", 14), () => Grow(c, 2), () => c.Trust(5), () => c.Learn(15, 25, "You have to know why, to say why")), lean: ("team", 14)),
                    A("Tell him to stand and watch", "He'll learn it slowly. So will they", c => So("He stands and watches. He's good at it. It takes him twice as long, and he never once complains, and you hear yourself being asked about it in the car.", () => Keep(c, "heir", "kid"), () => c.Fact("heir", 2), () => c.Regard("kid", -20), () => c.Nerve(-5), () => c.Line(3, 25, "Nobody's pushing you yet")), lean: ("team", -14)),
                    A("\"You'll have to beat me.\"", "Every day, in every drill", c => So("You skate him into the ice until Christmas, and he gets up every time, and some mornings neither of you can lift a cup. You're both better than you've ever been.", () => Keep(c, "heir", "kid"), () => c.Fact("heir", 3), () => c.Regard("kid", 8), () => Grow(c, 1), () => c.Rate("Skating", 3, 25, "He'll have to beat you"), () => c.Rate("Endurance", -4, 25, "He'll have to beat you"), () => Body.Wear(c.League, "legs", 2)), lean: ("hot", 10)),
                },
            };
            yield return new Scene
            {
                Id = "heir-now", Title = "One along", Kind = "office", Again = 1, Fits = c => c.Fact("heir") > 0 && Same(c, "heir", "kid") && c.Overall(c.P("kid")) > c.Overall(c.Me) && c.Games.Count >= 6 ? 105 : 0,
                Where = _ => "{coach} has the board on his knee. He's rubbed your name out and not written it anywhere yet.",
                Lines = c => Say(("{coach}", "He's ready. You know he's ready. I wanted you to hear it from me and not off the wall."), (null, c.Fact("heir") == 1 ? "\"He told me no,\" says {coach}. \"I had to order him. He says it's yours.\"" : c.Fact("heir") == 2 ? "{kid} walks past the open door and doesn't look in. He's stopped using your stick." : "{kid} is outside, pretending to read a fire notice.")),
                Answers = new[]
                {
                    A("\"Put him there. Put me with him.\"", "You'd be the one who goes to the corners", c => So("It's a strange thing to be good at. He goes where you'd have gone, half a second sooner, and the puck's already on its way, because you know where that is.", () => c.With("kid", 30), () => c.Regard("kid", 18), () => c.Trust(8), () => c.Rate("Passing", 5, 30, "You know where he'll be"), () => c.Rate("Shooting", -3, 30, "You know where he'll be"), () => c.Fact("heir", 0)), lean: ("team", 14)),
                    A("\"Give me until New Year.\"", "If you're not better by then, it's his", c => So("He looks at the board. \"New Year,\" he says. He writes your name back in, lightly.", () => c.Line(4, 14, "Until New Year"), () => c.Rate("Shooting", 3, 14, "Until New Year"), () => c.Nerve(-8), () => c.Fact("heir", 0)), nerve: 8, lean: ("hot", 8)),
                    A("Shake the kid's hand in the hallway", "", c => So(c.Fact("heir") == 2 ? "He takes it. He holds on to it a bit too long. \"You could have just told me,\" he says. He's right, and you both have to go to practice." : "He can't look at you. Then he does, and says the thing about his mum again, and you both laugh until {coach} shuts the door.", () => c.Regard("kid", 25), () => c.Nerve(14), () => c.Line(-3, 25, "It's his now"), () => c.Fact("heir", 0)), lean: ("hot", -10)),
                },
            };

            // ------------------------------------------------------------------ the last years
            yield return new Scene
            {
                Id = "half-step", Title = "Half a step", Kind = "tape", Again = Year * 3, Fits = c => Age(c) >= 31 && c.Played && c.Games.Count >= 15 && c.Life.Seen.Has("tape") && (Body.Of(c.C, "legs") >= 35 || Age(c) >= 34) ? 40 : 0,
                Where = _ => "{coach} has two clips up, side by side. It's the same rush. It's the same end of the same rink. One of them is four years old.",
                Lines = _ => Say(("{coach}", "I'm not going to say anything. Just look at where you are when it leaves his stick.")),
                Answers = new[]
                {
                    A("\"Teach me to be somebody else.\"", "In the summer, for real. He'll be waiting for it", c => So("\"I had a center once who couldn't skate at all by the end,\" says {coach}. \"He never had to.\" He gives you eleven videos of a man standing in the right place.", () => c.Fact("asked-to-change", c.League.Season), () => c.Trust(6), () => c.Rate("DefIQ", 4, 25, "Standing in the right place")), lean: ("hot", -10)),
                    A("\"I'll get it back.\"", "Hills, and mornings", c => So("You do get it back, on Tuesdays. It costs you Wednesdays.", () => c.Rate("Skating", 4, 15, "You got it back"), () => Body.Wear(c.League, "legs", 3), () => c.Nerve(-6)), lean: ("reckless", 10)),
                    A("Watch the old one again", "", c => So("He lets you. It's a good goal. He lets you watch it four times, and then he turns it off and puts you on the ice for the last minute, every night, until you ask him to stop.", () => c.Nerve(10), () => c.Trust(3), () => c.Rate("OffIQ", 3, 12, "You were good at this")), lean: ("open", 6)),
                },
            };
            yield return new Scene
            {
                Id = "if-mine", Title = "If you were mine", Kind = "office", Again = 60, Place = "any", Big = true, Fits = c => c.Me.Injury is { } i && i.Type.Contains("oncussion") && Body.Of(c.C, "head") >= 45 && c.Fact("no-more") == 0 ? 120 : 0,
                Where = _ => "It isn't the club's doctor. {trainer} drove you here, two hours, and is sitting outside with a magazine upside down.",
                Lines = c => Say((null, "She turns the screen so you can see it. She doesn't point at anything."), ("The doctor", Body.Of(c.C, "head") >= 80 ? "I'm not going to sign it. You can find somebody who will, for a while. I'd like you to be able to do up your own coat when you're fifty." : "I can't tell you the next one is the one. I can tell you that if you were mine I'd have your skates in the river by tonight.")),
                Answers = new[]
                {
                    A("Stop", "It's over. The season ends without you, and then you do", c => So("You sit in the car for a while, the two of you. \"I'm hungry,\" you say. It's the truth. {trainer} finds somewhere that does pie.", () => c.Fact("no-more", 1), () => c.Me.Injury!.DaysLeft = 400, () => c.Nerve(20), () => c.Regard("trainer", 30), () => c.Tell("You won't play again. They've put it out as \"indefinitely\"."))),
                    A("Sit out until she says", "Months. It's the only thing that helps", c => So("A dark room, and then a less dark one. You learn all the sounds of the building. In the end she says \"Maybe,\" and it's the best word you've ever heard.", () => c.Me.Injury!.DaysLeft = Math.Max(90, c.Me.Injury.DaysLeft * 2), () => Body.Wear(c.League, "head", -22), () => c.Trust(-6), () => c.Line(-6, 12, "They'd got used to it without you")), lean: ("reckless", -18)),
                    A("\"It's my head.\"", "Back when the club says. Nobody will tell you it's fine", c => So("\"Yes,\" she says. \"That's what I'm worried about.\" She writes something down, and it isn't short.", () => Body.Wear(c.League, "head", 6), () => c.Regard("trainer", -12), () => c.Trouble("again", "One more knock", "The next one is much worse than this one.", 2, 4)), lean: ("reckless", 18), when: c => Body.Of(c.C, "head") < 80),
                },
            };
            yield return new Scene
            {
                Id = "tryout", Title = "Everybody's uncle", Kind = "room", Again = 1, Fits = c => c.Fact("tryout") == c.League.Season && c.Games.Count >= 1 ? 125 : 0,
                Where = _ => "You made it, on a fourth line, for the least there is. You've got a stall by the showers. Somebody has put a walking stick in it, with a bow on.",
                Lines = c => Say((null, c.Kid() ? "\"Is it true you played before helmets?\" says {kid}. He's serious. You were born in the same century, just about." : "They stand up when you come in. Then they sit down again and laugh for ten minutes.")),
                Answers = new[]
                {
                    A("Use the walking stick", "All day, on the bench as well", c => So("You bang it on the boards for a line change. {coach} pretends not to see. It goes on every road trip, and it's got its own seat.", () => c.Room(9), () => c.Nerve(16), () => c.Fact("tryout", 0)), lean: ("hot", -8)),
                    A("Be first on the ice, every day", "At your age that's four in the afternoon in bed", c => So("By the third week there are nine of them out there with you before the lights are on. You can't lift your arms by Sunday. {coach} never mentions it. He plays you more.", () => c.Trust(9), () => c.Line(3, 25, "First on the ice"), () => c.Rate("Endurance", -4, 25, "First on the ice"), () => c.Fact("tryout", 0)), lean: ("team", 10)),
                    A("Tell them why you're here", "You want it once, or once more, and there isn't much time", c => So("It goes quiet. It's the kind of quiet you've been trying to make in rooms for fifteen years. They'd skate through a door, the lot of them, for about six weeks.", () => c.Room(6), () => c.Rate("Checking", 3, 20, "They all want it for you"), () => c.Rate("OffIQ", 3, 20, "They all want it for you"), () => c.Nerve(-10), () => c.Fact("tryout", 0)), lean: ("open", 12)),
                },
            };
            yield return new Scene
            {
                Id = "tryout-cut", Title = "The empty rink", Kind = "bench", Again = 1, Fits = _ => 0,
                Where = c => $"{{gm}} says it in the corridor, so that it isn't an office. Two weeks. You were fine. Everybody here is better than fine. There's nobody on the ice now but the man who drives the machine.",
                Lines = _ => Say(("{gm}", "There's a place on the farm if you want it. I'd be proud to have you there. I'd also understand.")),
                Answers = new[]
                {
                    A("Take one more lap", "And then it's over", c => So("He sees you, and stops the machine, and turns the lights back up. He leans on the wheel and watches. You do it properly, all four corners. The ice is perfect. It's the best ice you've ever had.", () => { Elsewhere.Free(c.League); Ending.End(c.League, "cut"); })),
                    A("Go to the farm", "Buses, at your age", c => So("There are men there whose fathers you played against. They save you the front seat. The coach asks if you'd mind saying something to them, now and then, about anything.", () => Elsewhere.Down(c.League), () => c.Learn(20, 20, "The front seat"), () => c.Nerve(6), () => c.Regard("gm", 20), () => c.Fact("tryout", 0)), lean: ("team", 8)),
                },
            };
            yield return new Scene
            {
                Id = "last-time", Title = "They stand up", Kind = "bench", Again = 26, Fits = c => c.C.Last == c.League.Season && c.Played && c.Last is { Home: false } && c.Games.Count >= 6 && c.C.Games[^1].Season == c.C.Last ? 105 : 0,
                Where = c => $"{(c.Last is { } g && c.League.Teams.TryGet(g.Opponent, out var t) ? t.City : "Somebody else's rink")}, for the last time. With two minutes left it starts up in the corner, and by the time you've understood what it is, they're all on their feet.",
                Lines = _ => Say((null, "These people have hated you for years. One of them has a sign that says so, with a heart on it.")),
                Answers = new[]
                {
                    A("Tap your stick, and get on with it", "There's a faceoff", c => So("You win the draw. It's the right thing to have done, and you wish you'd looked up for longer.", () => c.Trust(3), () => c.Rate("Faceoffs", 4, 8, "There's a faceoff"), () => c.Nerve(5)), lean: ("open", -6)),
                    A("Skate out to the middle", "Somebody will have to hold the game up", c => So("The linesman holds the puck behind his back and looks at the roof. You turn all the way round once. {coach} says there was something in his eye as well.", () => c.Nerve(20), () => c.Regard("press", 8), () => c.Rate("Skating", -2, 2, "Your legs went")), lean: ("open", 10)),
                    A("Give the one with the sign your stick", "", c => So("He's about sixty. He can't speak. He's still standing there when the lights go off, holding it like a fish.", () => c.Nerve(14), () => c.Room(3), () => c.Rate("Handling", -2, 3, "Somebody else's stick"))),
                },
            };
            yield return new Scene
            {
                Id = "last-morning", Title = "The last skate", Kind = "room", Again = 100, Big = true, Fits = c => c.C.Last == c.League.Season && c.League.Phase == "regular-season" && Careers.Today(c.League) != null && c.Left() <= 1 ? 300 : 0,
                Where = _ => "You wake up at five. You're there before the man with the keys. Your stall's the same as it was yesterday, which seems wrong.",
                Lines = c => Say((null, "There's a line-up sheet. {coach} has put you where you started, all those years ago, for one shift. He says it's a mistake on the sheet."), ("{coach}", "What do you want? Tonight. Anything that's mine to give.")),
                Answers = new[]
                {
                    A("\"Every shift you've got.\"", "Until your legs go", c => So("\"Then you'll have to carry yourself home,\" he says, and writes it down.", () => c.Line(10, 1, "Every shift he's got"), () => c.Rate("Endurance", 8, 1, "The last one"), () => c.Rate("Shooting", 4, 1, "The last one")), lean: ("hot", 6)),
                    A("\"Put the kid next to me.\"", "Whoever has your stall next year", c => So("He can hardly do his skates up. You do them for him. \"Is it always like this?\" he says. \"No,\" you say. \"Almost never.\"", () => { if (c.Kid()) { c.With("kid", 1); c.Regard("kid", 30); } }, () => c.Rate("Passing", 6, 1, "The last one"), () => c.Nerve(20)), lean: ("team", 8)),
                    A("\"Nothing. The same as always.\"", "", c => So("Eggs at eleven. The nap you don't sleep in. Left skate first. It's the best day you've had in years, and nothing happens in it.", () => c.Nerve(40), () => c.Rate("OffIQ", 5, 1, "The same as always"), () => c.Rate("DefIQ", 5, 1, "The same as always")), lean: ("open", -6)),
                },
            };
        }

        // ------------------------------------------------------------------ whoever was here before

        private static IEnumerable<Scene> Before()
        {
            yield return new Scene
            {
                Id = "that-number", Title = "Somebody used to do that", Kind = "scrum", Place = "any", Fits = c => c.Fact("next-one") > 0 && c.Games.Count >= 2 ? 105 : 0,
                Where = c => $"They've got a photograph of {{last-one}}. They hold it up next to you. {(c.League.Before?.LastOrDefault()?.End.Raised == c.C.TeamId ? "The real one is over your head, forty feet up, with his number on it." : "He was in this league for a long time, and they've all got a story.")}",
                Lines = _ => Say(("{press}", "You stand like him. Has anybody told you that you stand like him?")),
                Answers = new[]
                {
                    A("\"He taught me to stand.\"", "It'll be in every story from now on", c => So("It's in every story from now on. He rings that night. He says you stand like a heron, and that he never did.", () => c.Regard("press", 14), () => c.Nerve(14), () => c.Learn(12, 30, "Like him")), lean: ("open", 8)),
                    A("\"I'm not him.\"", "They'll want you to prove it", c => So("It's a good headline, and it's a bad week. After the week people start using your name.", () => c.Regard("press", -8), () => c.Nerve(-6), () => c.Rate("Shooting", 4, 12, "You're not him"), () => c.Rate("Passing", -3, 12, "You're not him")), nerve: 4, lean: ("hot", 10)),
                    A("\"Who?\"", "", c => So("There's a silence. Then the oldest of them starts to laugh, and has to be helped to a chair. {last-one} rings that night to say it's the best thing anybody has ever said about him.", () => c.Room(4), () => c.Nerve(18), () => c.Trust(-1)), lean: ("hot", -8)),
                },
            };
            yield return new Scene
            {
                Id = "his-rink", Title = "He's in row four", Kind = "phone", Place = "any", Again = Year, Fits = c => c.Fact("next-one") > 0 && c.Games.Count >= 14 && c.Played && c.Last!.Goals + c.Last.Assists == 0 ? 34 : 0,
                Where = _ => "{last-one} was at the game. He didn't tell you. You saw him going up the stairs with a hot dog, one step at a time, holding the rail.",
                Lines = _ => Say(("{last-one}", "I'm not going to say anything about your hands. I'm going to say that you're looking at the puck, and it isn't going anywhere without you.")),
                Answers = new[]
                {
                    A("\"What do I look at?\"", "He'll be on the phone for an hour", c => So("\"The man who's about to be sorry,\" he says. He tells you eleven stories about it. Nine of them end with him being sorry.", () => c.Rate("OffIQ", 5, 14, "The man who's about to be sorry"), () => c.Nerve(-4), () => c.Learn(10, 14, "Eleven stories"))),
                    A("\"You could barely get up those stairs.\"", "", c => So("\"That's what it costs,\" he says, quite cheerfully. \"Block fewer than I did.\" You think about that rail for a long time.", () => c.Nerve(12), () => Body.Wear(c.League, "legs", -3), () => c.Rate("DefIQ", 3, 10, "What it costs"))),
                    A("\"Come tomorrow as well.\"", "He'll be watching. You'll know where", c => So("He comes. Row four, on the aisle, so that he can put his leg out. You don't look at him once, and you could draw the hat.", () => c.Rate("Handling", 4, 8, "Row four"), () => c.Rate("Shooting", 3, 8, "Row four"), () => c.Nerve(-8)), nerve: 3, lean: ("open", 8)),
                },
            };
        }

        /// <summary>Who it was about, for later.</summary>
        private static void Keep(Cast c, string name, string part) => c.Life.Names[name] = c.Who[part];

        /// <summary>What somebody learns from being taught stays with him.</summary>
        private static void Grow(Cast c, double by)
        {
            var p = c.P("kid");
            p.Hidden.Potential = Math.Min(99, p.Hidden.Potential + by);
            for (var k = SkaterRating.Skating; k <= SkaterRating.Endurance; k++) if (k is SkaterRating.OffIQ or SkaterRating.DefIQ or SkaterRating.Handling) p.Skater![k] = Math.Min(99, p.Skater[k] + by);
            Ending.Know(c.League, p.Id, "kid");
        }
    }
}
