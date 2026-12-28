using System;
using System.Collections.Generic;
using System.Linq;

namespace HockeyGM.Season
{
    /// <summary>
    /// Every scene there is. To add one: when it fits, who's in it, what's said, and answers that each change something he'll notice within ten
    /// games. If one answer is best for everybody it isn't a choice. "{mate}" stands for whoever has that part (see <see cref="Cast"/>).
    /// </summary>
    internal static partial class SceneBook
    {
        public static readonly IReadOnlyList<Scene> All = Coach().Concat(Room()).Concat(Rival()).Concat(Hurt()).Concat(Press()).Concat(Upstairs()).Concat(Home()).Concat(Business()).Concat(Friends()).Concat(Stories()).Concat(FarmBook()).Concat(JuniorBook()).Concat(AbroadBook()).Concat(LongRun()).Concat(Before()).Concat(Tape()).Concat(ScrapBook()).Concat(OpeningBook()).ToList();
        public static readonly IReadOnlyDictionary<string, Scene> ById = All.ToDictionary(s => s.Id);

        private static SceneAnswer A(string text, string terms, Func<Cast, string> does, double nerve = 0, (string, double) lean = default, Func<Cast, bool>? when = null, Func<Cast, string>? kept = null, Func<Cast, string>? broken = null) =>
            new SceneAnswer { Text = text, Terms = terms, Do = does, Nerve = nerve, Lean = lean, If = when, Kept = kept, Broken = broken };

        private static (string? Who, string Text)[] Say(params (string?, string)[] lines) => lines;

        /// <summary>Do some things and say what came of them.</summary>
        private static string So(string text, params Action[] things)
        {
            foreach (var x in things) x();
            return text;
        }

        /// <summary>What there's video of: the puck he lost, or the goal he was behind. (Nobody argues about a long shift.)</summary>
        private static CareerNote? Clip(CareerGame g) => g.Notes?.Find(n => !n.Good && (n.Text.Contains("your stick") || n.Text.Contains("last one back") || n.Text.Contains(": you gave it away") || n.Text.Contains("metres behind")));

        private const double Year = 170; // (days of a season, more or less)

        // ------------------------------------------------------------------ the coach

        private static IEnumerable<Scene> Coach()
        {
            yield return new Scene
            {
                Id = "first-word", Title = "The first word", Kind = "office", Fits = c => c.Life.Day <= 12 && c.Fact("traded") == 0 ? 100 : 0,
                Where = _ => "{coach}'s office. The door is open, and nobody sits down.",
                Lines = _ => Say(("{coach}", "I've got twenty-two men I know and you. So tell me what I've got.")),
                Answers = new[]
                {
                    A("\"The first man back. Every time.\"", "Get back on their rushes, in {back:8} of the next 8 games", c => So("He writes something down. \"Eight games. I can count.\"", () => c.Promise("coach", "back", 8, "be the first man back"), () => c.Job("back", 8, "Be the first man back")), lean: ("team", 8),
                        kept: c => So("Eight games, and {coach} counted. He's putting you higher.", () => c.Trust(9), () => c.Line(3, 12, "He believes you")), broken: c => So("{coach} counted, as he'd said he would. He doesn't bring it up. He doesn't have to.", () => c.Trust(-8))),
                    A("\"I score.\"", "A point in {points:8} of the next 8 games", c => So("\"Everybody says that.\" But you're in the drill with the good hands tomorrow.", () => c.Promise("coach", "points", 8, "put up points"), () => c.Line(2, 8, "Let's see it")), nerve: 6, lean: ("team", -10),
                        kept: c => So("You said it and you did it. {coach} has stopped smiling about it.", () => c.Trust(7), () => c.Line(4, 12, "He scores")), broken: c => So("You told him you score. You didn't, and it's the first thing he says about you.", () => c.Trust(-9))),
                    A("Say you'd rather show him", "Nothing promised", c => So("\"Fine.\" He looks at you a little longer than he needs to.", () => c.Nerve(4), () => c.Life.Facts["quiet"] = 1), lean: ("open", -10)),
                },
            };
            yield return new Scene
            {
                Id = "tape", Title = "He's got the clip", Kind = "tape", Place = "any", Again = 28,
                Fits = c => c.Last is { How: "played" } g && Clip(g) != null ? 45 : 0,
                Where = _ => "The video room. One chair is out.",
                Lines = c => Say(("{coach}", Clip(c.Last!)!.Text), (null, "He runs it again without saying anything.")),
                Answers = new[]
                {
                    A("\"That's on me.\"", "Clean games: {clean:4} of the next 4", c => So("\"I know. Now I know that you know.\"", () => c.Trust(3), () => c.Promise("coach", "clean", 4, "clean it up")), lean: ("team", 6)),
                    A("\"Run it from the start.\"", "The rest of your night is on there too", c =>
                    {
                        // What the match really saw decides it: a goal that began on his stick is his, and otherwise it's how the rest of his night looks.
                        var g = c.Last!;
                        if (Clip(g)!.Text.Contains("your stick") || g.Done != true && !g.Notes!.Any(n => n.Good)) return So("He runs it from the start. What happens before that is also you. There are three other men in the room by now.", () => c.Trust(-5), () => c.Nerve(-4));
                        return So("He runs it from the start, and then the rest of it. \"Huh.\" He turns to somebody else's clip. He'll believe you next time.", () => c.Trust(5), () => c.Nerve(5));
                    }, nerve: 5, lean: ("open", 10)),
                    A("Say nothing", "", c => So("He waits. You wait. \"All right,\" he says, and it isn't.", () => c.Trust(-1.5), () => c.Nerve(2)), lean: ("open", -8)),
                },
            };
            yield return new Scene
            {
                Id = "sat", Title = "Not on the board", Kind = "office", Place = "any", Again = 40, Fits = c => c.C.Sat >= 2 && c.Last?.How == "scratched" ? 80 : 0,
                Where = _ => "The lines are on the whiteboard. You read it twice.",
                Lines = _ => Say(("{coach}", "Something on your mind?")),
                Answers = new[]
                {
                    A("\"What do I have to do?\"", "Hit somebody: 2 or more in {hits:6} of your next 6", c => So("\"Be hard to play against. I've got enough men who are easy to play against.\" You're in tomorrow.", () => c.Promise("coach", "hits", 6, "be hard to play against"), () => c.Job("hits", 6, "Finish your checks"), () => c.Line(7, 6, "A real look")), nerve: 8, lean: ("open", 8),
                        kept: c => So("You've been hard to play against, and it's kept you in.", () => c.Trust(7), () => c.Line(3, 10, "Hard to play against"))),
                    A("\"No.\" And stay an hour late", "Your legs will feel it", c => So("The rink man turns off half the lights and leaves you the other half. {coach}'s car is still there when you go.", () => c.Trust(5), () => c.Learn(20, 6, "Extra hours"), () => c.Rate("Endurance", -3, 4, "Tired legs")), lean: ("team", 6)),
                    A("Tell {press} you don't know why either", "It'll be in the paper", c => So("It's a small story on a quiet day. He's read it by breakfast. So has the general manager.", () => c.Regard("press", 14), () => c.Trust(-7), () => c.Regard("gm", 5), () => c.Line(5, 4, "The paper asked")), lean: ("open", 14)),
                },
            };
            yield return new Scene
            {
                Id = "last-minute", Title = "A bargain", Kind = "bench", Again = 90, Fits = c => c.C.Trust >= 55 && c.Played ? 25 : 0,
                Where = _ => "The end of practice. He skates over, which he doesn't do.",
                Lines = _ => Say(("{coach}", "You can have the last minute. When we're up one, you're out there. But you're blocking shots with it.")),
                Answers = new[]
                {
                    A("\"I'll block them.\"", "A blocked shot in {blocks:7} of the next 7 games. It'll hurt", c => So("\"Good. Get the good pads.\"", () => c.Promise("coach", "blocks", 7, "block shots"), () => c.Line(4, 10, "The last minute is yours"), () => c.Rate("Skating", -2, 7, "Sore feet")), lean: ("reckless", 12),
                        kept: c => So("You've got welts nobody can see and the last minute of every close game.", () => c.Trust(8), () => c.Room(4))),
                    A("\"Give me the last minute when we're down one.\"", "A point in {points:6} of the next 6 games", c => So("He laughs, and then he stops. \"Six games.\"", () => c.Promise("coach", "points", 6, "score when it matters"), () => c.Rate("OffIQ", 2, 6, "Out there to score")), nerve: 10, lean: ("team", -12), kept: c => So("Down one, he looks for you now.", () => c.Trust(8), () => c.Line(5, 12, "Down one, he looks for you"))),
                    A("\"Find somebody else.\"", "", c => So("\"Okay.\" He finds somebody else before you've got your gloves off.", () => c.Trust(-3), () => c.Nerve(4)), lean: ("reckless", -8)),
                },
            };
            yield return new Scene
            {
                Id = "shadow", Title = "The checking job", Kind = "office", Again = 80, Fits = c => c.C.Trust >= 40 && c.Played && c.C.Line != "L1" && c.C.Line != "P1" ? 25 : 0,
                Where = _ => "He has a list of names. They're all on other teams.",
                Lines = _ => Say(("{coach}", "I need somebody to go out there against these and make sure nothing happens. Nobody's going to write about it.")),
                Answers = new[]
                {
                    A("\"I'll do it.\"", "Their best man, every night, for 8 games", c => So("He looks relieved, and hides it. Every night there's a name, and it's yours.", () => c.Job("star", 8, "Every night, their best man"), () => c.Line(5, 8, "The checking job"), () => c.Rate("DefIQ", 3, 8, "The checking job"), () => c.Rate("OffIQ", -3, 8, "The checking job"), () => c.Trust(3)), lean: ("team", 14)),
                    A("\"I'd be wasted on it.\"", "", c => So("\"Is that right.\" He gives the list to the man who sits next to you.", () => c.Trust(-4), () => c.Rate("OffIQ", 3, 6, "Something to prove")), nerve: 3, lean: ("team", -14)),
                },
            };
            yield return new Scene
            {
                Id = "split", Title = "He wants to split you up", Kind = "office", Again = 80, Fits = c => c.Played && c.Linemate(p => c.Me.Pos == "D" || p.Pos != c.Me.Pos) && c.Regard("mate") >= 10 && c.Lost(5) >= 2 ? 32 : 0,
                Where = _ => "Two magnets on his desk. One is yours.",
                Lines = _ => Say(("{coach}", "I'm moving {mate}. Tell me why I shouldn't."), (null, "{mate} is on the other side of the glass, pretending to tape a stick.")),
                Answers = new[]
                {
                    A("\"Because we're the only line that knows where each other is.\"", "Set each other up: a chance made in {setup:8} of 8 games", c => So("\"Eight games.\" The magnets stay together. {mate} hears about it before you tell him.", () => c.Promise("coach", "setup", 8, "make that line work"), () => c.With("mate", 8), () => c.Regard("mate", 18)), nerve: 10, lean: ("open", 10),
                        kept: c => So("You said that line knew where each other was. It does.", () => c.Trust(6), () => c.Line(3, 10, "The line works"), () => c.With("mate", 12))),
                    A("\"It's your team.\"", "", c => So("The magnet moves. So does {mate}, without looking at you.", () => c.Trust(3), () => c.Regard("mate", -12)), lean: ("open", -10)),
                    A("\"Move me instead. Up.\"", "", c => So("He moves you up. {mate} finds out the way everybody does, off the board.", () => c.Line(5, 6, "You asked for it"), () => c.Regard("mate", -22)), nerve: 14, lean: ("team", -16)),
                },
            };
            yield return new Scene
            {
                Id = "meeting", Title = "The meeting without him", Kind = "room", Again = 120, Fits = c => c.Years == 0 && c.Clock("coach") && c.Life.Clocks.Find(x => x.Id == "coach")!.At >= 3 && c.Vet() ? 90 : 0,
                Where = _ => "Players only. Somebody has put a towel over the camera.",
                Lines = _ => Say(("{vet}", "He's lost it. We all know he has. If ten of us say it upstairs, it's done by the weekend."), (null, "They go round the room. It gets to you.")),
                Answers = new[]
                {
                    A("\"He's not the one missing passes.\"", "You'll be the coach's man in here", c => So("Nobody says anything for a while. Somebody told {coach} by dinner, because he nods at you in the morning.", () => c.Trust(12), () => c.Room(-7), () => c.Wind("coach", -3)), nerve: 9, lean: ("open", 14)),
                    A("\"Go upstairs.\"", "The next coach will hear who did it", c => So("Ten of you go up. {gm} listens, and looks at each face for the same length of time.", () => c.Room(9), () => c.Trust(-10), () => c.Regard("gm", -10), () => c.Wind("coach", 4), () => c.Fact("mutiny", 1)), lean: ("open", 10)),
                    A("Look at the floor", "", c => So("It goes past you to the next man. {vet} has noticed.", () => c.Regard("vet", -10), () => c.Nerve(-4)), lean: ("open", -12)),
                },
            };
            yield return new Scene
            {
                Id = "new-coach", Title = "Somebody new", Kind = "office", Again = 60, Fits = c => c.Fact("newcoach") == 1 ? 100 : 0,
                Where = _ => "The same office. The pictures are gone, and the nails are still there.",
                Lines = c => Say(("{coach}", c.Fact("mutiny") == 1 ? "I hear this room picks its own coaches. So who am I talking to?" : "I haven't watched any film on you. I'd sooner you told me.")),
                Answers = new[]
                {
                    A("\"What do you need?\"", "Whatever he asks: short shifts, in {short:7} of the next 7 games", c => So("\"Short shifts and no stories.\" It's the most anybody's said all day.", () => c.Fact("newcoach", 0), () => c.Fact("mutiny", 0), () => c.Promise("coach", "short", 7, "keep your shifts short"), () => c.Job("short", 7, "Short shifts"), () => c.Trust(3)), lean: ("team", 10)),
                    A("\"I'm better than where he had me.\"", "A point in {points:7} of the next 7 games", c => So("\"Then you won't mind showing me.\" You're two lines up on Thursday.", () => c.Fact("newcoach", 0), () => c.Fact("mutiny", 0), () => c.Promise("coach", "points", 7, "show him you were wasted"), () => c.Line(7, 7, "A clean slate")), nerve: 8, lean: ("team", -8)),
                    A("Speak well of the last man", "", c => So("He puts his pen down. \"Good. I'd want that.\" Word of it gets round.", () => c.Fact("newcoach", 0), () => c.Fact("mutiny", 0), () => c.Room(4), () => c.Trust(2), () => c.Nerve(4)), when: c => c.Fact("mutiny") == 0, lean: ("open", 6)),
                },
            };
            yield return new Scene
            {
                Id = "your-word", Title = "Your word", Kind = "office", Again = 150, Fits = c => c.Life.Broken >= 2 && c.Life.Broken > c.Life.Kept ? 40 : 0,
                Where = _ => "He doesn't look up from the page.",
                Lines = c => Say(("{coach}", $"You've told me {Js.Text(c.Life.Broken)} things that didn't happen. I'd rather you told me nothing.")),
                Answers = new[]
                {
                    A("\"One more.\"", "Clean games: no penalties, nothing silly, in {clean:7} of the next 7. The last time he asks", c => So("\"One.\"", () => c.Promise("coach", "clean", 7, "one more chance")), nerve: 6, kept: c => So("\"One more,\" you said, and it was one more. He says your name differently.", () => c.Trust(14)), broken: c => So("That was the last time he'll ask you for anything.", () => c.Trust(-14), () => c.Line(-5, 10, "He's done asking"))),
                    A("\"All right. Nothing, then.\"", "He'll play you lower", c => So("He nods. It's nearly friendly. You're on the fourth line, and nobody expects anything.", () => c.Line(-4, 8, "Nothing expected"), () => c.Nerve(14)), lean: ("open", -10)),
                },
            };
            yield return new Scene
            {
                Id = "long-shifts", Title = "The stopwatch", Kind = "bench", Place = "any", Again = 60, Fits = c => c.C.Games.Skip(Math.Max(0, c.C.Games.Count - 4)).Count(g => g.Learned?.Any(l => l.Text.EndsWith("too long", StringComparison.Ordinal)) == true) >= 2 ? 50 : 0,
                Where = _ => "Practice. He's holding a stopwatch, and he's looking at you.",
                Lines = _ => Say(("{coach}", "You know what the other four do when you stay out? They wait for you. Tired.")),
                Answers = new[]
                {
                    A("\"Forty-five seconds. Time me.\"", "Short shifts in {short:6} of the next 6", c => So("He times you. In practice, in games, once in a hallway.", () => c.Promise("coach", "short", 6, "get off in forty-five"), () => c.Job("short", 6, "Forty-five seconds")), lean: ("team", 10), kept: c => So("Six games on a stopwatch. He's put it back in the drawer.", () => c.Trust(7), () => c.Rate("Endurance", 3, 12, "In shape"))),
                    A("\"I was in the middle of something.\"", "", c => So("\"You always are.\" You skate lines until the ice is wet.", () => c.Trust(-4), () => c.Rate("Endurance", 2, 8, "Skated into shape"), () => c.Rate("Skating", -2, 3, "Dead legs")), lean: ("team", -10)),
                },
            };
        }

        // ------------------------------------------------------------------ the room

        private static IEnumerable<Scene> Room()
        {
            yield return new Scene
            {
                Id = "wants-puck", Title = "He wants the puck", Kind = "bench", Place = "any", Again = 85, Fits = c => c.Played && c.Linemate(p => p.Pos != "G" && p.Hidden.Personality.Ambition >= 0.5, cold: true) ? 30 : 0,
                Where = _ => "Between drills. {mate} bangs his stick once, hard.",
                Lines = _ => Say(("{mate}", "Three times. Three times last night I'm standing there alone. Am I invisible?")),
                Answers = new[]
                {
                    A("\"You'll get it.\"", "Set somebody up in {setup:6} of the next 6 games", c => So("\"I'll be there,\" he says. He will. That's the trouble, he's always there.", () => c.Promise("mate", "setup", 6, "get {mate} the puck".Replace("{mate}", c.N("mate"))), () => c.Rate("OffIQ", 3, 6, "He knows it's coming", "mate")), lean: ("team", 10),
                        kept: c => So("{mate} has the puck and a smile nobody's seen before.", () => c.Regard("mate", 24), () => c.With("mate", 10), () => c.Rate("OffIQ", 3, 10, "He's feeling it", "mate"))),
                    A("\"Get open, then.\"", "", c => So("He was open. Everybody knows he was open.", () => c.Regard("mate", -16), () => c.Rate("Shooting", 2, 5, "Keeping it")), lean: ("hot", 12)),
                    A("\"Show me where.\"", "Half an hour after practice, twice", c => So("He shows you. It's a better spot than you'd thought. Now you both know where it is.", () => c.Regard("mate", 12), () => c.Rate("Passing", 3, 8, "You know his spot")), nerve: 5, lean: ("hot", -8)),
                },
            };
            yield return new Scene
            {
                Id = "after-practice", Title = "One more time", Kind = "bench", Place = "any", Again = 75, Fits = c => c.Played && c.Linemate(p => p.Pos != "G") && c.Regard("mate") >= 5 ? 24 : 0,
                Where = _ => "Everybody's gone in. {mate} hasn't.",
                Lines = _ => Say(("{mate}", "That thing off the half wall. We nearly had it. Ten minutes.")),
                Answers = new[]
                {
                    A("Stay out", "An evening, and tomorrow's legs", c => So("It's forty minutes. By the end you're not looking at him, and it's there anyway.", () => c.Regard("mate", 12), () => c.Rate("Passing", 3, 10, "The thing off the half wall"), () => c.Rate("OffIQ", 2, 10, "The thing off the half wall", "mate"), () => c.Rate("Endurance", -3, 2, "Heavy legs")), nerve: 3, lean: ("team", 8)),
                    A("\"Tomorrow.\"", "", c => So("He takes a bag of pucks and does it by himself.", () => c.Regard("mate", -5), () => c.Nerve(6)), lean: ("team", -5)),
                },
            };
            yield return new Scene
            {
                Id = "secret", Title = "The bus, one in the morning", Kind = "road", Again = Year, Fits = c => c.Played && !c.Clock("secret") && c.Linemate(p => p.Pos != "G") && c.Regard("mate") >= 12 ? 14 : 0,
                Where = _ => "{mate} has his hood up and his hand over the reading light.",
                Lines = _ => Say(("{mate}", "Don't. It's a headache. You know what they do if you tell them it's a headache.")),
                Answers = new[]
                {
                    A("\"Okay.\"", "He plays tomorrow. You'll know why he shouldn't", c => So("He sleeps, or acts like it. You watch the road.", () => c.Regard("mate", 16), () => c.Trouble("secret", $"{c.N("mate")}'s headaches", $"{c.N("mate")} takes one more hit than he should.", 1, 5, "mate"), () => c.Fact("knew", 1)), lean: ("open", -16)),
                    A("\"You tell him or I do. By morning.\"", "He'll be out for weeks, and he'll know it was you", c => So("He tells them. Three weeks. He doesn't sit with you until February.", () => c.Light("f-secret", 3, 7, "You made {mate} tell them about the headaches.", "mate"), () => c.Hurt("mate", "Concussion", 21), () => c.Regard("mate", -30), () => c.Regard("trainer", 14), () => c.Nerve(5)), nerve: 8, lean: ("open", 14)),
                    A("Say nothing to him. Tell {trainer} at breakfast", "He'll be out for weeks. He won't know who", c => So("{trainer} finds a reason to look at him. Three weeks. {mate} goes round the room working out who.", () => c.Hurt("mate", "Concussion", 21), () => c.Regard("trainer", 10), () => c.Fact("told", 1), () => c.Fact("told-day", c.Life.Day)), lean: ("open", -6)),
                },
            };
            yield return new Scene
            {
                Id = "who-told", Title = "Who told?", Kind = "room", Again = Year, Fits = c => c.Fact("told") == 1 && c.Life.Day - c.Fact("told-day") >= 6 && c.Star() ? 100 : 0,
                Where = _ => "The room goes quiet when you come in, and then too loud.",
                Lines = _ => Say(("{star}", "Somebody went to the trainer about a teammate. I'd like to know who, so I know who I'm dressing next to.")),
                Answers = new[]
                {
                    A("\"I did. I'd do it again.\"", "They'll all know", c => So("Nobody speaks. In the shower one of the old men says, not to you, that his brother can't read any more.", () => c.Fact("told", 0), () => c.Room(-6), () => c.Regard("star", -10), () => c.Nerve(10), () => c.Trust(5)), nerve: 10, lean: ("open", 18)),
                    A("\"Wasn't me.\"", "It had better not come out", c =>
                    {
                        c.Fact("told", 0);
                        if (c.Rng.Chance(0.45)) return So("{trainer} says a kind thing about you in front of the wrong man that same afternoon. Now it's two things you did.", () => c.Room(-15), () => c.Nerve(-10));
                        return So("He looks at you a second longer than he looked at the others. Then he goes on to the next.", () => c.Nerve(-6));
                    }, lean: ("open", -14)),
                },
            };
            yield return new Scene
            {
                Id = "collapse", Title = "The hallway outside", Kind = "home", Again = Year, Fits = c => c.Fact("collapsed") == 1 ? 100 : 0,
                Where = _ => "A hospital, eleven at night. A vending machine, and his wife.",
                Lines = _ => Say(("His wife", "They're asking if he'd said anything. Before. Did he say anything to anybody?")),
                Answers = new[]
                {
                    A("\"He told me. I said okay.\"", "It'll be round the team by morning", c => So("She doesn't shout. It'd be easier. {coach} hears it, and the room hears it, and what they think of it is about half and half.", () => c.Fact("collapsed", 0), () => c.Mark("knew"), () => c.Nerve(12), () => c.Room(-5), () => c.Trust(-4), () => c.Regard("trainer", 8)), lean: ("open", 20)),
                    A("\"No.\"", "Only you will know", c => So("\"No,\" she says, as if she's checking how it sounds. You drive home the long way.", () => c.Fact("collapsed", 0), () => c.Mark("knew"), () => c.Nerve(-20), () => c.Rate("Handling", -3, 5, "The long way home"), () => c.Fact("lied", 1)), lean: ("open", -20)),
                },
            };
            yield return new Scene
            {
                Id = "basement", Title = "A place to live", Kind = "home", Fits = c => c.Life.Day <= 45 && c.Vet() ? 60 : 0,
                Where = _ => "A hotel by the highway. Your key has stopped working again.",
                Lines = c => Say(("{vet}", "My wife says you can't live there. We've a basement. There are two kids and a dog, and you'd do the dishes."), (null, $"He's {Js.Text(Ratings.Age(c.P("vet"), c.League.Season))}, and he's done this before.")),
                Answers = new[]
                {
                    A("Take the basement", "His hours, his rules, his bad days", c => So("He talks hockey over the sink. He never says he's teaching you anything.", () => c.Regard("vet", 30), () => c.Learn(20, 25, "The basement"), () => c.Rate("DefIQ", 2, 25, "What he says over the dishes"), () => c.Fact("lodger", 1)), lean: ("team", 8)),
                    A("\"I've found a place. Thanks.\"", "It's quiet, and it's yours", c => So("You find one that afternoon. Four walls and nobody asking how it went.", () => c.Nerve(15), () => c.Rate("Shooting", 2, 15, "A net in the empty living room")), lean: ("open", -8)),
                },
            };
            yield return new Scene
            {
                Id = "vet-slump", Title = "His bad month", Kind = "home", Again = Year, Fits = c => c.Fact("lodger") == 1 && c.Life.Day > 60 && c.Vet() && c.Regard("vet") >= 20 ? 30 : 0,
                Where = _ => "The kitchen. The dog is under the table, and {vet} is not washing a plate.",
                Lines = _ => Say(("{vet}", "Eleven games. You know what they do with a man my age after eleven games?")),
                Answers = new[]
                {
                    A("\"I'll talk to the coach.\"", "It uses up what you've got with him", c => So("{coach} hears you out. {vet} is on your side of the ice on Friday. It cost you, and he knows it did.", () => c.Trust(-4), () => c.Rate("OffIQ", 4, 10, "Another chance", "vet"), () => c.Rate("DefIQ", 3, 10, "Another chance", "vet"), () => c.Regard("vet", 20)), nerve: 9, lean: ("team", 12)),
                    A("Wash the plate", "", c => So("You dry, he washes. He tells you how he reads a two on one. He's never told anybody that.", () => c.Learn(25, 10, "How he reads it"), () => c.Rate("DefIQ", 3, 15, "How he reads a two on one"), () => c.Regard("vet", 6)), lean: ("open", -8)),
                    A("\"Maybe it's time.\"", "It may be true", c => So("He looks at the plate. \"Maybe.\" You're in an apartment by the end of the week.", () => c.Fact("lodger", 0), () => c.Regard("vet", -35), () => c.Nerve(4), () => c.Rate("Skating", 2, 6, "Clear head")), lean: ("open", 14)),
                },
            };
            yield return new Scene
            {
                Id = "kid", Title = "The kid with the suitcase", Kind = "room", Again = Year, Fits = c => c.Games.Count >= 15 && c.Kid() ? 16 : 0,
                Where = _ => "He's been called up on an hour's notice. He's holding his skates in a grocery bag.",
                Lines = _ => Say(("{kid}", "Is there, like, a place people sit?")),
                Answers = new[]
                {
                    A("\"Next to me.\"", "He'll be next to you for a while", c => So("He asks four hundred questions. On the third day you notice you know the answers.", () => c.Light("f-kid", 4, 8, "{kid} came in with his skates in a grocery bag, and you said: next to me.", "kid"), () => c.Regard("kid", 28), () => c.Fact("kid:" + c.Who["kid"], c.Overall(c.P("kid"))), () => c.Rate("OffIQ", 3, 15, "Somebody to ask", "kid"), () => c.Rate("DefIQ", 3, 15, "Somebody to ask", "kid"), () => c.Room(2)), nerve: 4, lean: ("team", 12)),
                    A("Point at the empty stall", "", c => So("He sits. Nobody's been unkind. You remember what that's like, exactly.", () => c.Nerve(3), () => c.Learn(10, 5, "Eyes on your own work")), lean: ("team", -8)),
                    A("Send him to sit in the captain's stall", "Everybody will laugh. Nearly everybody", c => So("It gets the biggest laugh since October. He laughs last, and longest, and not very well.", () => c.Fact("kid-laughed", 1), () => c.Light("f-kid", 4, 8, "{kid} came in with his skates in a grocery bag, and you sent him to sit in the captain's stall.", "kid"), () => c.Room(6), () => c.Regard("kid", -25), () => c.Nerve(5)), lean: ("hot", 8)),
                },
            };
            yield return new Scene
            {
                Id = "answer", Title = "Somebody has to", Kind = "bench", Again = 70, Fits = c => c.Played && c.Star() && c.Foe() ? 20 : 0,
                Where = _ => "Two minutes left. Their big man has just run {star} from behind, and he's smiling about it.",
                Lines = _ => Say((null, "The bench has gone quiet. It's gone quiet in your direction.")),
                Answers = new[]
                {
                    A("Go and find him", "Five minutes, and a hand that hurts for a week", c => So("You lose, sort of. Nobody asks who won. {star} leaves a stick in your stall the next day.", () => c.Room(7), () => c.Regard("star", 20), () => c.Rate("Handling", -5, 4, "A sore hand"), () => c.Trust(-1)), lean: ("hot", 16)),
                    A("\"Next shift. On the scoreboard.\"", "A point in {points:4} of the next 4 games", c => So("You said it out loud, so now it's a thing.", () => c.Promise("star", "points", 4, "answer it on the scoreboard"), () => c.Rate("Shooting", 3, 4, "Something to answer")), nerve: 6, lean: ("hot", -10), kept: c => So("You answered it on the scoreboard, and {star} told the reporters so.", () => c.Regard("star", 22), () => c.Room(4), () => c.Trust(3))),
                    A("Look at your skates", "", c => So("Somebody else goes over the boards. He's thirty-four and he has a bad shoulder.", () => c.Room(-7), () => c.Regard("star", -10), () => c.Nerve(-4)), lean: ("reckless", -12)),
                },
            };
            yield return new Scene
            {
                Id = "mate-dry", Title = "He can't buy one", Kind = "road", Again = 100, Fits = c => c.Played && c.Games.Count > 12 && c.Linemate(p => p.Pos != "G") ? 20 : 0,
                Where = _ => "A hotel corridor. {mate} is taping a stick on the carpet, his fourth this week.",
                Lines = _ => Say(("{mate}", "It's the stick. It has to be the stick.")),
                Answers = new[]
                {
                    A("\"It isn't the stick. You're not going to the net.\"", "He may not thank you", c =>
                    {
                        if (c.P("mate").Hidden.Personality.Ambition >= 0.5) return So("He's angry for a day. Then he goes to the net.", () => c.Regard("mate", 10), () => c.Rate("OffIQ", 5, 8, "Going to the net", "mate"), () => c.With("mate", 8));
                        return So("He goes on taping. It was true, and he didn't need it from you.", () => c.Regard("mate", -14));
                    }, lean: ("open", 12)),
                    A("Give him yours", "You'll play the next few with a strange one", c => So("He scores with it, and won't give it back. You've got to order more.", () => c.Regard("mate", 18), () => c.Rate("Shooting", 5, 6, "Your stick", "mate"), () => c.Rate("Shooting", -3, 3, "A strange stick")), lean: ("team", 10)),
                    A("Step over him", "", c => So("\"Night,\" you say. He's still there when you go for breakfast.", () => c.Regard("mate", -4), () => c.Nerve(4)), lean: ("open", -8)),
                },
            };
            yield return new Scene
            {
                Id = "stick", Title = "The man with the sticks", Kind = "room", Place = "any", Again = 120, Fits = c => c.Games.Count >= 6 ? 14 : 0,
                Where = _ => "The equipment room. It smells of glue, and there's always coffee.",
                Lines = _ => Say(("The equipment man", "I've watched you. Your stick's fighting you. I could have a dozen done by tomorrow, but you've got to pick which way.")),
                Answers = new[]
                {
                    A("Whippier, with more curve", "The puck goes up in a hurry. Your backhand goes with it", c => So("It feels like cheating for a week, and then it feels like yours.", () => c.Rate("Shooting", 4, 20, "The new curve"), () => c.Rate("Passing", -4, 20, "The new curve")), lean: ("reckless", 6)),
                    A("Stiffer, and nearly flat", "Passes stay down. So do shots", c => So("Pucks lie flat for you now. Goalies seem pleased about it, too.", () => c.Rate("Passing", 4, 20, "The flat blade"), () => c.Rate("Shooting", -4, 20, "The flat blade")), lean: ("team", 6)),
                    A("Two inches longer", "You'll reach everything, and handle it like a rake", c => So("You've started taking pucks off men who thought they'd got past.", () => c.Rate("DefIQ", 4, 20, "The long stick"), () => c.Rate("Handling", -4, 20, "The long stick")), lean: ("reckless", -6)),
                },
            };
            yield return new Scene
            {
                Id = "dinner", Title = "The rookies' dinner", Kind = "road", Fits = c => c.Games.Count is >= 8 and <= 40 && Ratings.Age(c.Me, c.League.Season) <= 21 && c.Star() ? 26 : 0,
                Where = _ => "A steakhouse. Twenty-three men, and a tradition. The bill comes, and it comes to you.",
                Lines = _ => Say(("{star}", "Welcome to the league.")),
                Answers = new[]
                {
                    A("Pay it", "It's most of what you've got", c => So("They sing. It's awful. You eat noodles until the first of the month, and somebody always saves you a seat.", () => c.Room(9), () => c.Rate("Endurance", -2, 6, "Noodles")), lean: ("team", 8)),
                    A("Order one more bottle, and split it evenly", "It'll be funny, or it won't", c =>
                    {
                        if (c.Rng.Chance(0.5 + c.Regard("star") / 200)) return So("There's a silence. Then {star} starts to laugh, and it goes down the table.", () => c.Room(6), () => c.Regard("star", 14), () => c.Nerve(8));
                        return So("There's a silence. It goes on being one.", () => c.Room(-7), () => c.Nerve(-6));
                    }, nerve: 7, lean: ("hot", 8)),
                    A("Go to the washroom and out through the kitchen", "", c => So("You walk back. It's a clear night, and you've got your rent. Your skates are in the shower in the morning, with the water on.", () => c.Room(-9), () => c.Nerve(5), () => c.Rate("Skating", -3, 2, "Wet skates")), lean: ("reckless", 6)),
                },
            };
            yield return new Scene
            {
                Id = "goalie", Title = "Nobody talks to him", Kind = "room", Place = "any", Again = Year, Fits = c => c.Lost(4) >= 3 && c.Goalie() ? 26 : 0,
                Where = _ => "{goalie} is sitting in full gear, two hours after practice. There's a rule about not speaking to him.",
                Lines = _ => Say((null, "He's looking at the wall. He's been looking at it for some time.")),
                Answers = new[]
                {
                    A("Sit down next to him and look at the wall", "", c => So("Twenty minutes. Then he says, \"High glove,\" and gets up. In practice he lets you shoot there until you can't miss it.", () => c.Regard("goalie", 25), () => c.Rate("Shooting", 4, 10, "High glove")), lean: ("open", -10)),
                    A("\"We need you tomorrow.\"", "It breaks the rule. And you'd owe him a blocked shot in {blocks:4} of the next 4", c => So("He turns his whole head, like an owl. \"Then block one.\"", () => c.Regard("goalie", 5), () => c.Promise("goalie", "blocks", 4, "block one for {goalie}".Replace("{goalie}", c.N("goalie"))), () => c.Nerve(3)), nerve: 4, lean: ("open", 8), kept: c => So("{goalie} taps your pads now, on his way past. He doesn't do that.", () => c.Regard("goalie", 30), () => c.Room(4), () => c.Trust(4))),
                    A("Leave him be", "", c => So("There's a rule. You've kept it.", () => c.Rate("DefIQ", 1, 3, "Head down"))),
                },
            };
            yield return new Scene
            {
                Id = "eve", Title = "The night before", Kind = "room", Again = 200, Fits = c => c.Playoffs && c.Vet() ? 100 : 0,
                Where = _ => "The first night of the playoffs is tomorrow. Nobody has gone home, and somebody ought to say something.",
                Lines = _ => Say(("{vet}", "I've said it all before. They've heard me. It might be better from somebody else.")),
                Answers = new[]
                {
                    A("Get up", "If the room's with you it helps them all. If it isn't, it's worse than silence", c =>
                    {
                        var with = c.Mates.Average(p => Life.Regard(c.Life, p.Id));
                        var on = c.Mates.OrderByDescending(p => Life.Regard(c.Life, p.Id)).Take(5).ToList();
                        if (with + c.Rng.Next() * 12 - 6 > 4)
                        {
                            foreach (var p in on) foreach (var k in new[] { "OffIQ", "DefIQ" }) Life.Effect(c.League, "rating", 3, 7, "What you said", p.Id, k);
                            return So("You don't remember afterwards what you said. They do.", () => c.Room(6), () => c.Nerve(10));
                        }
                        return So("You say it, and it's a good speech, and it falls on the carpet. They hardly know you.", () => c.Nerve(-10), () => c.Rate("OffIQ", -2, 3, "It fell on the carpet"));
                    }, nerve: 12, lean: ("open", 14)),
                    A("\"They'll hear you again.\"", "", c => So("He says it all again. It turns out there was one more in him.", () => c.Regard("vet", 14), () => c.Rate("OffIQ", 3, 7, "One more in him", "vet"), () => c.Rate("DefIQ", 3, 7, "One more in him", "vet")), lean: ("team", 8)),
                    A("Turn the music up", "", c => So("Somebody dances. It's a goalie. You all sleep better than you should.", () => c.Nerve(14), () => c.Room(2)), lean: ("hot", 6)),
                },
            };
        }
    }
}
