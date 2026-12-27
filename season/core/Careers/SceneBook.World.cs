using System;
using System.Collections.Generic;
using System.Linq;

namespace HockeyGM.Season
{
    /// <summary>The man for his job, his body, the newspaper, the people upstairs, and home.</summary>
    internal static partial class SceneBook
    {
        private static IEnumerable<Scene> Rival()
        {
            yield return new Scene
            {
                Id = "rival", Title = "The man for your job", Kind = "room", Again = 20, Fits = c => c.Life.Day >= 8 && c.Rival() && c.Regard("rival") == 0 ? 45 : 0,
                Where = _ => "The gym. There's one squat rack, and {rival} is in it.",
                Lines = _ => Say(("{rival}", "There's one spot. You know it, I know it. I'm not going to act like we're friends."), (null, "He leaves the weight on for you. It's more than you lift.")),
                Answers = new[]
                {
                    A("\"May the best man win.\"", "", c => So("He shakes on it, properly. It'd be easier if he were an ass.", () => c.Regard("rival", 14), () => c.Learn(10, 12, "Somebody to beat")), lean: ("team", 6)),
                    A("Lift it", "It's more than you lift", c =>
                    {
                        if (c.Rng.Chance(0.5)) return So("It goes up. Slowly, and it goes up. {rival} nods like a man who's been told the time.", () => c.Nerve(12), () => c.Rate("Checking", 3, 12, "It went up"));
                        return So("It doesn't go up. He helps you get it off your chest, and doesn't tell anybody, which is worse.", () => c.Regard("rival", 6), () => c.Rate("Checking", -3, 6, "A pulled muscle"));
                    }, lean: ("reckless", 14)),
                    A("\"Show me how you do the thing off the wall.\"", "He'll want something back", c => So("He's so surprised he does. Now he knows how you do yours.", () => c.Regard("rival", 20), () => c.Rate("Handling", 3, 20, "The thing off the wall"), () => c.Rate("DefIQ", 3, 20, "He watched you too", "rival")), nerve: 6, lean: ("open", 10)),
                },
            };
            yield return new Scene
            {
                Id = "rival-ahead", Title = "He's gone past you", Kind = "bench", Again = 60, Fits = c => c.Games.Count >= 10 && c.Rival() && c.P("rival").Injury == null && c.Overall(c.P("rival")) > c.Overall(c.Me) && c.C.Trust < 60 ? 28 : 0,
                Where = _ => "The new lines are up. {rival} is where you were on Tuesday.",
                Lines = _ => Say(("{rival}", "Nothing personal.")),
                Answers = new[]
                {
                    A("Be the last one off, every day, until it changes", "Your legs, for a while", c => So("The rink man gives you a key.", () => c.Learn(35, 10, "A key to the rink"), () => c.Rate("Endurance", -4, 6, "Not enough sleep"), () => c.Trust(2)), nerve: 4, lean: ("team", 6)),
                    A("Go in and ask for it back", "A point in {points:6} of the next 6 games", c => So("{coach} thinks about it for as long as it takes to finish his coffee. \"Six games.\"", () => c.Promise("coach", "points", 6, "win your spot back"), () => c.Line(6, 6, "You asked for it back"), () => c.Regard("rival", -10)), nerve: 12, lean: ("open", 12), kept: c => So("It's yours again, and this time you took it.", () => c.Trust(9), () => c.Line(4, 12, "You took it back"))),
                    A("\"You earned it.\"", "", c => So("He did. He's not used to hearing it. He starts looking for you when you're out there together.", () => c.Regard("rival", 22), () => c.Nerve(3), () => c.Rate("OffIQ", 2, 8, "He looks for you")), lean: ("hot", -12)),
                },
            };
            yield return new Scene
            {
                Id = "rival-hurt", Title = "His stall is empty", Kind = "phone", Again = 80, Fits = c => c.Rival() && c.P("rival").Injury is { DaysLeft: > 8 } ? 70 : 0,
                Where = _ => "{rival} is hurt. His spot is on the board with nobody's name in it.",
                Lines = _ => Say(("{coach}", "It's yours until he's back. After that we'll see whose it is.")),
                Answers = new[]
                {
                    A("Ring him first", "", c => So("He picks up on the first ring. Nobody else has called. He tells you what their defenseman does with his feet.", () => c.Regard("rival", 30), () => c.Rate("Handling", 3, 8, "What he told you"), () => c.Line(3, 8, "His spot")), lean: ("team", 10)),
                    A("\"When he's back it'll still be mine.\"", "He'll hear about it", c => So("He hears about it in the trainer's room, face down, with nothing to do but think about it.", () => c.Line(7, 10, "His spot"), () => c.Regard("rival", -30), () => c.Trust(2)), nerve: 5, lean: ("team", -14)),
                },
            };
            yield return new Scene
            {
                Id = "rival-slash", Title = "Behind the play", Kind = "bench", Again = 90, Fits = c => c.Rival() && c.P("rival").Injury == null && c.Regard("rival") <= -12 ? 45 : 0,
                Where = _ => "Practice. {rival} gets you across the wrist, away from the puck, when nobody's looking.",
                Lines = _ => Say(("{rival}", "Whoops.")),
                Answers = new[]
                {
                    A("Drop your gloves", "At practice, in front of everybody", c => So("It takes four men to end it. {coach} lets it go on a second longer than he should. You both skate until dark.", () => c.Regard("rival", 12), () => c.Nerve(10), () => c.Trust(-3), () => c.Room(3), () => c.Rate("Handling", -3, 3, "A sore wrist")), lean: ("hot", 18)),
                    A("Smile at him", "", c => So("He doesn't know what to do with it. He's thinking about it on Thursday, when he should be thinking about something else.", () => c.Rate("OffIQ", -4, 6, "You're in his head", "rival"), () => c.Regard("rival", -8)), nerve: 6, lean: ("hot", -14)),
                    A("Tell {coach}", "", c => So("{coach} sits him for a night. By lunch everybody knows why.", () => c.Rate("OffIQ", -6, 3, "In the doghouse", "rival"), () => c.Room(-8), () => c.Regard("rival", -20), () => c.Line(3, 4, "He's in the doghouse")), lean: ("open", 8)),
                },
            };
            yield return new Scene
            {
                Id = "rival-tip", Title = "What he sees", Kind = "road", Again = Year, Fits = c => c.Rival() && c.Regard("rival") >= 25 ? 30 : 0,
                Where = _ => "The back of the plane. {rival} sits down without asking.",
                Lines = _ => Say(("{rival}", "You drop your shoulder before you shoot. Every time. I've known since camp. I wasn't going to tell you.")),
                Answers = new[]
                {
                    A("\"Why now?\"", "", c => So("\"Because we're going to need it.\" You spend three days not dropping your shoulder.", () => c.Rate("Shooting", 5, 15, "You don't drop your shoulder"), () => c.Rate("Handling", -2, 3, "Thinking about it"), () => c.Regard("rival", 10)), lean: ("open", 6)),
                    A("Tell him what he does", "He'll be better for it. So will you", c => So("He turns his feet out before he passes. You trade, one each, until the lights come on for landing.", () => c.Rate("Shooting", 5, 15, "You don't drop your shoulder"), () => c.Rate("Passing", 5, 15, "What you told him", "rival"), () => c.With("rival", 6), () => c.Regard("rival", 20)), lean: ("team", 14), when: c => c.P("rival").Pos != c.Me.Pos || c.Me.Pos == "D"),
                    A("\"I'll keep doing it. They all think they know.\"", "Clever, if it works", c => So("Now when you drop your shoulder, you pass.", () => c.Rate("Passing", 5, 12, "They think they know"), () => c.Rate("Shooting", -2, 12, "They think they know")), nerve: 5, lean: ("reckless", 8)),
                },
            };
        }

        // ------------------------------------------------------------------ his body

        private static readonly string[] Weak = { "Skating", "Shooting" };

        private static IEnumerable<Scene> Hurt()
        {
            yield return new Scene
            {
                Id = "play-hurt", Title = "Can you go?", Kind = "room", Place = "any", Again = 25, Fits = c => c.Me.Injury is { DaysLeft: >= 4 and <= 24 } i && !i.Type.Contains("oncussion") && i.Type is not ("Hip" or "Not signed" or "Getting over the operation") ? 100 : 0,
                Where = _ => "The trainer's table. The paper crackles whenever you breathe.",
                Lines = c => Say(("{trainer}", $"{c.Me.Injury!.Type}. About {Js.Text(c.Me.Injury.DaysLeft)} days, if you're sensible. I can tape it. I'm not saying I should.")),
                Answers = new[]
                {
                    A("\"Tape it.\"", "You're in tomorrow. It won't be right, and it may never be", c =>
                    {
                        var games = (int)Math.Max(4, Math.Min(12, Math.Round(c.Me.Injury!.DaysLeft * 0.7)));
                        var where = c.Me.Injury.Type.ToLowerInvariant();
                        var hand = where.Contains("hand") || where.Contains("finger") || where.Contains("wrist") || where.Contains("upper") || where.Contains("shoulder");
                        c.Me.Injury = null;
                        if (hand) c.Fact("wrist", 1);
                        return So("It's a lot of tape. In the room they see it and don't say anything, which is how they say it.", () => c.Rate(hand ? "Shooting" : "Skating", -6, games, "Playing on it"), () => c.Rate(hand ? "Handling" : "Endurance", -4, games, "Playing on it"), () => c.Trouble("hip", "It isn't healing", "It goes for good. A month out, and it never quite comes back.", 1, 6), () => c.Room(4), () => c.Trust(5));
                    }, lean: ("reckless", 14)),
                    A("Get up and say it's nothing", "{coach} won't know why you can't do what you did last week", c =>
                    {
                        var games = (int)Math.Max(4, Math.Min(12, Math.Round(c.Me.Injury!.DaysLeft * 0.7)));
                        var part = Season.Body.PartOf(c.Me.Injury.Type);
                        c.Me.Injury = null;
                        if (part is "hands" or "frame") c.Fact("wrist", 1);
                        return So("{trainer} lets you. {trainer} writes something down, and turns the paper over.", () => c.Rate(part is "hands" or "frame" ? "Shooting" : "Skating", -6, games, "Nobody knows"), () => c.Trust(-4), () => c.Regard("trainer", -10), () => c.Trouble("hip", "It isn't healing", "It goes for good. A month out, and it never quite comes back.", 1, 6));
                    }, nerve: 3, lean: ("open", -14)),
                    A("\"I'll be sensible.\"", "Somebody else plays in your place", c => So("You learn every spot on the trainer's ceiling. {trainer} says you're healing like a kid.", () => c.Me.Injury!.DaysLeft = Math.Max(1, Js.Round(c.Me.Injury.DaysLeft * 0.75)), () => c.Regard("trainer", 10), () => c.Line(-3, 4, "Somebody took your place"), () => c.Wind("hip", -2)), lean: ("reckless", -12)),
                },
            };
            yield return new Scene
            {
                Id = "needle", Title = "The needle", Kind = "room", Again = 60, Fits = c => c.Playoffs && (c.Clock("hip") || c.Life.Effects.Any(e => e.Text == "Playing on it")) ? 100 : 0,
                Where = _ => "A small room with no window. The doctor has already washed his hands.",
                Lines = _ => Say(("The doctor", "You won't feel it. I want you to understand that you won't feel it. It'll still be happening.")),
                Answers = new[]
                {
                    A("Look at the wall", "Perfect, for as long as this lasts. And then the bill", c => So("You go out for warm-up and it's August and you're nineteen.", () => c.Life.Effects.RemoveAll(e => e.Text == "Playing on it"), () => c.Rate("Skating", 3, 7, "You can't feel it"), () => c.Rate("Endurance", 4, 7, "You can't feel it"), () => c.Trouble("hip", "What you can't feel", "It goes for good. A month out, and it never quite comes back.", 2.5, 6)), lean: ("reckless", 18)),
                    A("\"No. I'd sooner know.\"", "", c => So("You know. Every stride of it.", () => c.Regard("trainer", 12), () => c.Wind("hip", -1.5), () => c.Nerve(6)), lean: ("reckless", -14)),
                },
            };
            yield return new Scene
            {
                Id = "tired", Title = "Gray in the face", Kind = "room", Place = "any", Again = 40, Fits = c => c.Life.Nerve <= 22 && c.Me.Injury == null ? 60 : 0,
                Where = _ => "{trainer} has shut the door, and sat on the table instead of you.",
                Lines = _ => Say(("{trainer}", "When did you last sleep? I don't mean lie down.")),
                Answers = new[]
                {
                    A("Take two days", "The coach will be told it's a sore back", c => So("You sleep for eleven hours, and then again. {coach} asks how the back is, in a certain voice.", () => c.Nerve(28), () => c.Trust(-3), () => c.Line(-2, 3, "A sore back")), lean: ("reckless", -10)),
                    A("\"I'm fine.\"", "", c => So("\"All right,\" says {trainer}, and writes nothing down, and lets you see it.", () => c.Regard("trainer", -4), () => c.Rate("Handling", -2, 5, "No sleep"), () => c.Trust(1)), lean: ("open", -10)),
                    A("Tell somebody what it's like", "You'd have to say it", c => So("It takes most of an hour. Nothing's different afterwards except all of it.", () => c.Nerve(20), () => c.Regard("trainer", 16), () => c.Rate("OffIQ", 2, 6, "Lighter")), nerve: 6, lean: ("open", 16)),
                },
            };
        }

        // ------------------------------------------------------------------ the newspaper

        private static IEnumerable<Scene> Press()
        {
            yield return new Scene
            {
                Id = "whose-fault", Title = "Whose fault is it?", Kind = "scrum", Place = "any", Again = 60, Fits = c => c.Played && c.Lost(5) >= 4 ? 45 : 0,
                Where = _ => "Six microphones, and your shirt isn't on yet.",
                Lines = c => Say(("{press}", $"That's {Js.Text(c.Lost(5))} out of five. What's wrong with this team?")),
                Answers = new[]
                {
                    A("\"Look at me. I've been no use to anybody.\"", "They'll print it", c => So("They print it. {star} reads it out in the room, and stops half way, because it isn't funny.", () => c.Star(), () => c.Room(6), () => c.Nerve(-5), () => c.Trust(3), () => c.Regard("press", 6)), lean: ("team", 12), when: c => c.Star()),
                    A("\"We've no idea where we're supposed to be.\"", "It's about the coach, and he can read", c => So("{coach} asks you to show him, at the board, with everybody there, where you're supposed to be.", () => c.Trust(-8), () => c.Regard("press", 14), () => c.Wind("coach", 1.5), () => c.Room(3)), lean: ("open", 16)),
                    A("\"We've got to get pucks deep.\"", "It means nothing", c => So("Forty seconds of nothing. {press} switches off half way through.", () => c.Regard("press", -7), () => c.Nerve(3)), lean: ("open", -10)),
                },
            };
            yield return new Scene
            {
                Id = "favour", Title = "Sunday instead", Kind = "phone", Again = Year, Fits = c => c.Games.Count > 15 && c.Fact("owes") == 0 && (c.C.Sat > 0 || c.C.Trust < 45) ? 26 : 0,
                Where = _ => "Your phone, face up on the counter. It's {press}.",
                Lines = _ => Say(("{press}", "I've a story that says they'd take a sixth-round pick for you. It's good, it's from upstairs. I could run it tomorrow. Or I could lose it. You'd owe me one.")),
                Answers = new[]
                {
                    A("\"Lose it.\"", "You'll owe a favour, and you won't choose which", c => So("\"Lost,\" says {press}, cheerfully. That's the part that worries you.", () => c.Fact("owes", c.Life.Day), () => c.Regard("press", 8)), lean: ("open", -6)),
                    A("\"Run it.\"", "Everybody reads it", c => So("It runs. The building's a bit colder. Somebody in another city reads it too.", () => c.Nerve(-6), () => c.Rate("Shooting", 3, 6, "A sixth-round pick"), () => c.Trouble("trade", "Trade talk", "You're traded, and nobody asks you where.", 1.5, 6)), lean: ("reckless", 10)),
                    A("Ring {gm} and ask", "", c => So("There's a pause you could drive a bus through. \"No,\" says {gm}. \"But I'd like to know who told you that.\"", () => c.Regard("gm", 8), () => c.Regard("press", -20), () => c.Wind("trade", -2)), nerve: 9, lean: ("open", 12)),
                },
            };
            yield return new Scene
            {
                Id = "owed", Title = "You owe me one", Kind = "phone", Again = Year, Fits = c => c.Fact("owes") > 0 && c.Life.Day - c.Fact("owes") >= 18 && c.Star() ? 100 : 0,
                Where = _ => "The parking garage. The phone again.",
                Lines = _ => Say(("{press}", "Is {star} hurt? Just yes or no. Nobody will ever know it was you.")),
                Answers = new[]
                {
                    A("\"Yes.\"", "Somebody always knows", c => So("It's in the paper, and so is the shoulder, and on Saturday everybody they play goes for the shoulder.", () => c.Fact("owes", 0), () => c.Regard("press", 12), () => c.Rate("OffIQ", -4, 6, "They go for his shoulder", "star"), () => { if (c.Rng.Chance(0.5)) { c.Regard("star", -35); c.Room(-8); c.Tell($"{c.N("star")} worked out who told the paper."); } else c.Nerve(-8); }), lean: ("open", 6)),
                    A("\"Then you'd better run the story.\"", "The one from upstairs", c => So("It runs on a Sunday, with a picture. {star} never knows what it was instead of.", () => c.Fact("owes", 0), () => c.Regard("press", -12), () => c.Nerve(8), () => c.Trouble("trade", "Trade talk", "You're traded, and nobody asks you where.", 2, 6)), nerve: 5, lean: ("team", 14)),
                    A("Say something that isn't true", "", c => So("\"His back,\" you say. They print it. On Saturday they all go for his back, which is fine.", () => c.Fact("owes", 0), () => c.Regard("press", -25), () => c.Rate("OffIQ", 3, 4, "They went for the wrong thing", "star"), () => c.Regard("star", 6)), nerve: 10, lean: ("reckless", 10)),
                },
            };
            yield return new Scene
            {
                Id = "bulletin", Title = "Something true, or something safe", Kind = "scrum", Again = 70, Fits = c => c.Played && c.Won && c.Last!.Goals + c.Last.Assists >= 1 && c.Foe() ? 24 : 0,
                Where = _ => "You've played well, so there's a crowd round your stall.",
                Lines = _ => Say(("{press}", "{foe} next. What do you make of him?")),
                Answers = new[]
                {
                    A("\"He doesn't like being hit.\"", "It'll be on their wall", c => So("It's on their wall, in large type. He's been told, and so has everybody who looks after him.", () => c.Light("f-press", 4, 9, "{press} had eleven readers and one question, and you said something true."), () => c.Regard("press", 12), () => c.Rate("Checking", 4, 2, "You said it"), () => c.Rate("OffIQ", -2, 2, "They've read it"), () => c.Job("hits", 1, "You said it. Now hit him")), lean: ("hot", 14)),
                    A("\"He's the best I've played against.\"", "", c => So("{foe} reads that too. He's a little slower to finish on you.", () => c.Rate("OffIQ", 2, 2, "He read it"), () => c.Room(-2), () => c.Trust(1)), lean: ("hot", -10)),
                    A("\"They're a good team. We've got to be ready.\"", "", c => So("Nobody writes it down.", () => c.Regard("press", -5), () => c.Trust(1), () => c.Nerve(2)), lean: ("open", -8)),
                },
            };
        }

        // ------------------------------------------------------------------ upstairs

        private static IEnumerable<Scene> Upstairs()
        {
            yield return new Scene
            {
                Id = "gm-coffee", Title = "Upstairs", Kind = "office", Again = Year, Fits = c => c.Games.Count > 25 && !c.Playoffs ? 18 : 0,
                Where = _ => "Carpet. {gm} pours the coffee personally, which means something.",
                Lines = _ => Say(("{gm}", "I don't ask players about coaches. So let's say I'm asking how you're sleeping.")),
                Answers = new[]
                {
                    A("\"Like a baby. He's good.\"", "It's his word you're spending, and yours", c => So("{gm} nods as if ticking a box. By evening {coach} has heard that somebody spoke up for him.", () => c.Trust(6), () => c.Regard("gm", 3), () => c.Wind("coach", -2)), lean: ("team", 8)),
                    A("\"We're better than he lets us be.\"", "Nothing said up here stays up here", c => So("{gm} writes that down on the back of something. The coffee's very good.", () => c.Regard("gm", 14), () => c.Trust(-5), () => { if (c.Clock("coach")) c.Wind("coach", 2); else c.Trouble("coach", "The coach's job", "He's fired, and somebody who has never seen you play takes over.", 2, 8); }), nerve: 6, lean: ("open", 12)),
                    A("\"Not enough. I'd like to be paid like I play.\"", "A point in {points:10} of the next 10 games, and then you can ask", c => So("{gm} laughs out loud. \"Then play till April and come and see me.\"", () => c.Regard("gm", 8), () => c.Promise("gm", "points", 10, "earn it before you ask"), () => c.Nerve(3)), nerve: 9, lean: ("team", -12), kept: c => So("{gm} has a folder with your name on it, and it isn't thin.", () => c.Regard("gm", 28))),
                },
            };
            yield return new Scene
            {
                Id = "ask-out", Title = "Ask to go", Kind = "phone", Again = 90, Fits = c => c.League.Phase == "regular-season" && Trades.WindowClosed(c.League) == null && !c.Clock("trade") && c.Games.Count > 15 && c.C.Trust < 38 && c.Games.Skip(Math.Max(0, c.Games.Count - 10)).Count(g => g.How == "scratched") >= 4 ? 45 : 0,
                Where = _ => "Your agent, on speaker, from a car.",
                Lines = _ => Say(("{agent}", "Say the word and I'll ring them. But once I've rung them, I've rung them.")),
                Answers = new[]
                {
                    A("\"Ring them.\"", "You don't pick where. Everybody will know you asked", c => So("It takes {agent} four minutes. It takes the rest of the league about an hour.", () => c.Fact("leaving", 1), () => c.Trouble("trade", "You asked to go", "You're traded, and nobody asks you where.", 3, 6), () => c.Regard("gm", -12), () => c.Room(-4), () => c.Trust(-3)), lean: ("team", -14)),
                    A("\"Not yet.\"", "", c => So("\"Okay,\" says {agent}. \"Then make them sorry.\"", () => c.Trust(3), () => c.Learn(20, 10, "Make them sorry"), () => c.Rate("Checking", 2, 10, "Make them sorry")), nerve: 5, lean: ("team", 10)),
                },
            };
            yield return new Scene
            {
                Id = "quiet-word", Title = "A quiet word", Kind = "phone", Again = Year, Fits = c => c.League.Phase == "regular-season" && Trades.WindowClosed(c.League) == null && !c.Clock("trade") && c.Games.Count > 20 && c.C.Trust >= 45 ? 16 : 0,
                Where = _ => "A number you don't know. A voice you do, from the other bench.",
                Lines = _ => Say(("A man from another team", "I'm not calling you. We've never spoken. But if you were ever unhappy, there's a line here with a hole in it.")),
                Answers = new[]
                {
                    A("\"How big a hole?\"", "If it gets back, you've one foot out of the door", c => So("Second line. Power play. You think about it at red lights.", () => c.Rate("Shooting", 3, 8, "Somebody wants you"), () => c.Nerve(8), () => c.Trouble("trade", "Trade talk", "You're traded, and nobody asks you where.", 2, 6)), lean: ("team", -12)),
                    A("\"We've never spoken.\"", "", c => So("\"Good man,\" says the voice, a bit sadly.", () => c.Trust(1), () => c.Nerve(2)), lean: ("open", -6)),
                    A("Tell {gm} about it", "You'd be giving up the other fellow", c => So("{gm} thanks you, and makes one call. Nobody will be ringing you quietly again.", () => c.Regard("gm", 20), () => c.Line(3, 6, "Upstairs likes you"), () => c.Room(-3)), nerve: 4, lean: ("team", 12)),
                },
            };
            yield return new Scene
            {
                Id = "deadline", Title = "Two days to the deadline", Kind = "phone", Again = Year, Fits = c => Trades.DaysToDeadline(c.League) is >= 0 and <= 3 ? 100 : 0,
                Where = _ => "Everybody's phone is out. Every time one buzzes, twenty men look up.",
                Lines = _ => Say(("{gm}", "I'm asking everybody the same thing. Do you want to be here?")),
                Answers = new[]
                {
                    A("\"Yes.\"", "Whatever they offer in the summer, you've said it", c => So("\"Good. Then stop looking at your phone.\"", () => c.Regard("gm", 14), () => c.Wind("trade", -6), () => c.Trust(3)), lean: ("team", 12)),
                    A("\"I want to play. Here, or wherever that is.\"", "They'll take you at your word", c =>
                    {
                        if (c.C.Trust >= 55) return So("\"You're playing.\" And then, after a moment: \"More, then.\"", () => c.Line(4, 12, "You asked for more"), () => c.Regard("gm", -4));
                        return So("\"That's honest,\" says {gm}, and picks up the phone before you've shut the door.", () => c.Trouble("trade", "Trade talk", "You're traded, and nobody asks you where.", 5.2, 6), () => c.Wind("trade", 5.2));
                    }, nerve: 8, lean: ("open", 12)),
                    A("\"Is {rival} staying?\"", "", c => So("{gm} looks at you with something like respect. \"I'll tell you Friday.\" On Friday he's still here, and he's heard what you asked.", () => c.Regard("rival", -20), () => c.Regard("gm", 3), () => c.Line(3, 6, "They're thinking about it")), nerve: 5, lean: ("team", -12), when: c => c.Rival()),
                },
            };
            yield return new Scene
            {
                Id = "new-room", Title = "A stall with somebody else's tape on it", Kind = "room", Again = 30, Fits = c => c.Fact("traded") == 1 && c.Star() ? 100 : 0,
                Where = c => $"{c.Team.City}. You know two of them, and you've fought one.",
                Lines = _ => Say(("{star}", "We gave up a friend of mine for you.")),
                Answers = new[]
                {
                    A("\"Then I'd better be good.\"", "A point in {points:7} of your first 7 games", c => So("\"Yeah,\" he says. \"You'd better.\" But he moves his bag.", () => c.Fact("traded", 0), () => c.Promise("star", "points", 7, "be worth it"), () => c.Rate("Shooting", 2, 7, "New building")), nerve: 5, lean: ("open", 8), kept: c => So("{star} says it in front of everybody: \"Good trade.\"", () => c.Regard("star", 28), () => c.Room(8), () => c.Trust(5))),
                    A("\"Tell me about him.\"", "", c => So("He does. It takes a while. By the end two others have sat down.", () => c.Fact("traded", 0), () => c.Regard("star", 16), () => c.Room(4), () => c.Rate("OffIQ", -2, 4, "Finding your feet")), lean: ("team", 10)),
                    A("Hang up your things", "", c => So("You hang up your things. You've got your own tape.", () => c.Fact("traded", 0), () => c.Nerve(6), () => c.Rate("DefIQ", 2, 6, "Head down")), lean: ("open", -10)),
                },
            };
            yield return new Scene
            {
                Id = "nothing-left", Title = "Nothing to play for", Kind = "bench", Again = Year, Fits = c => c.League.Phase == "regular-season" && c.Played && c.Games.Count >= 70 && c.Lost(12) >= 7 ? 40 : 0,
                Where = _ => "April, nearly. The standings are still on the wall because nobody's bothered to take them down.",
                Lines = _ => Say(("{coach}", "I've some kids I want to look at. You can sit, or you can play with them.")),
                Answers = new[]
                {
                    A("Play with the kids", "", c => So("It's the most fun anybody's had since November. You lose, 6 to 5.", () => c.Room(5), () => c.Learn(25, 8, "Playing with the kids"), () => c.Nerve(8)), lean: ("team", 10)),
                    A("\"I've got a contract to play for.\"", "A point in {points:5} of the last 5", c => So("\"At least you say so.\" You get the good line.", () => c.Promise("coach", "points", 5, "play for your contract"), () => c.Line(6, 6, "A contract to play for"), () => c.Room(-4)), nerve: 4, lean: ("team", -14), kept: c => So("It was for you, and it worked, and somebody upstairs has the tape.", () => c.Regard("gm", 18), () => c.Trust(3))),
                    A("Sit, and get it looked at", "", c => So("There's always something to look at. {trainer} finds three.", () => c.Wind("hip", -6), () => c.Nerve(18), () => c.Line(-6, 5, "Getting it looked at"), () => c.Regard("trainer", 8)), lean: ("reckless", -12)),
                },
            };
        }

        // ------------------------------------------------------------------ home

        private static IEnumerable<Scene> Home()
        {
            yield return new Scene
            {
                Id = "father", Title = "He's booked a flight", Kind = "phone", Place = "any", Again = Year, Fits = c => From(c, "rink-rat", c.Games.Count >= 6 && c.C.Trust < 70 ? 24 : 0),
                Where = _ => "Your father, from the rink at home. You can hear the machine going round behind him.",
                Lines = _ => Say(("Your father", "Saturday. I've got Tommy doing the ice. It's a direct flight. Are you playing Saturday?")),
                Answers = new[]
                {
                    A("\"I'm playing.\" And then go and make it true", "You'll have to ask the coach", c => So("{coach} doesn't look up. \"Which seat's he in?\" You're on the board on Saturday.", () => c.Line(8, 3, "He's in the stands"), () => c.Trust(-2), () => c.Nerve(6), () => c.Regard("family", 20), () => c.Rate("OffIQ", 2, 2, "He's in the stands")), nerve: 10, lean: ("open", 8)),
                    A("\"I don't know, Dad.\"", "", c => So("\"Well,\" he says. \"I'll come and see the building.\" He does. He likes the ice.", () => c.Regard("family", 12), () => c.Nerve(5)), lean: ("open", 10)),
                    A("\"Come next month.\"", "", c => So("\"Sure,\" he says. The machine goes round. \"Tommy'll be disappointed.\"", () => c.Nerve(-6), () => c.Regard("family", -8), () => c.Learn(10, 6, "Next month, then")), lean: ("open", -10)),
                },
            };
            yield return new Scene
            {
                Id = "sister", Title = "An evening off", Kind = "home", Place = "any", Again = 60, Fits = c => c.Life.Nerve < 50 ? 24 : 0,
                Where = _ => "Your sister is in town for work. She has never once asked who won.",
                Lines = _ => Say(("Your sister", "There's a place that does dumplings and it shuts at nine. There's probably some hockey thing you have to do.")),
                Answers = new[]
                {
                    A("Dumplings", "There's an optional skate. Everybody knows what optional means", c => So("You laugh until something comes out of your nose. It's the first time in a month you've not known the time.", () => c.Nerve(20), () => c.Trust(-2), () => c.Regard("family", 12)), lean: ("team", -8)),
                    A("The hockey thing", "", c => So("Six of you turn up. {coach} counts.", () => c.Trust(4), () => c.Learn(10, 5, "The optional skate"), () => c.Nerve(-4), () => c.Regard("family", -8)), lean: ("team", 8)),
                },
            };
            yield return new Scene
            {
                Id = "dry", Title = "The same questions", Kind = "home", Place = "any", Again = 50, Fits = c => c.Played && c.Fact("dry") >= 8 ? 40 : 0,
                Where = c => $"{Js.Text(c.Fact("dry"))} games without a point. You've changed your tape, your breakfast, and the way you drive to the rink.",
                Lines = _ => Say((null, "It's three in the morning, and you're watching yourself miss.")),
                Answers = new[]
                {
                    A("Shoot everything", "Two shots on net, in {shoot:7} of the next 7 games", c => So("If you throw enough of them at it, one of them's got to be tired of you.", () => c.Promise("coach", "shoot", 7, "shoot everything"), () => c.Rate("Shooting", 3, 7, "Shoot everything"), () => c.Rate("Passing", -4, 7, "Shoot everything")), lean: ("reckless", 10)),
                    A("Do the other things", "Get back, hit, block. Let it come", c => So("Nobody notices for a week. Then {coach} does.", () => c.Rate("DefIQ", 4, 8, "The other things"), () => c.Rate("OffIQ", -2, 8, "The other things"), () => c.Trust(3)), lean: ("team", 12)),
                    A("Go to bed", "", c => So("You put it face down on the floor. You sleep.", () => c.Nerve(10)), lean: ("reckless", -8)),
                },
            };
            yield return new Scene
            {
                Id = "camp-kids", Title = "The man who drove you", Kind = "phone", Place = "any", Again = Year, Fits = c => c.Games.Count > 20 ? 12 : 0,
                Where = _ => "Your first coach. He's seventy, and he still shouts into the phone.",
                Lines = _ => Say(("Your first coach", "I've got forty kids and no ice. The town's shutting the old barn. If you came and stood there with your face, they might not.")),
                Answers = new[]
                {
                    A("Go, on your day off", "Six hours in a car", c => So("You stand there with your face. A councilman asks for a picture. They keep the barn until spring, and spring's a long way off.", () => c.Nerve(14), () => c.Rate("Skating", -2, 2, "Six hours in a car"), () => c.Regard("press", 10), () => c.Regard("family", 15), () => c.Fact("barn", 1)), lean: ("team", 10)),
                    A("Send a cheque", "It isn't what he asked for", c => So("He says thank you, and he means it, and he'd wanted your face.", () => c.Regard("family", 3), () => c.Learn(10, 4, "A day to yourself"))),
                    A("\"I can't. Not now.\"", "", c => So("\"No, no,\" he shouts. \"You play hockey!\" They shut it in a month.", () => c.Nerve(-9), () => c.Trust(2), () => c.Fact("barn", -1)), lean: ("team", -8)),
                },
            };
        }
    }
}
