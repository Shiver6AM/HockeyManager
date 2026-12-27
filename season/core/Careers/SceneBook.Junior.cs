using System.Collections.Generic;

namespace HockeyGM.Season
{
    /// <summary>A year back in junior: the best player on a team that isn't any good.</summary>
    internal static partial class SceneBook
    {
        private static IEnumerable<Scene> JuniorBook()
        {
            yield return new Scene
            {
                Id = "j-stall", Title = "Boys", Kind = "room", Place = "junior", Fits = c => c.C.Away!.Games == 0 ? 140 : 0,
                Where = _ => "You've been gone for five weeks. They've all grown. They're looking at you as if you'd come down a chimney.",
                Lines = _ => Say(("{coach}", "They won nine games last year. They know every one of them by heart. I don't need you to win it for them. I need them to see what it looks like.")),
                Answers = new[]
                {
                    A("Be first on the ice, every day", "Back on their rushes in {back:6} of the next 6", c => So("On Monday you're alone out there. On Thursday there are eleven of them, falling over.", () => c.Promise("coach", "back", 6, "let them see what it looks like"), () => c.Rate("DefIQ", 3, 30, "What it looks like")), lean: ("team", 10),
                        kept: c => So("{coach} doesn't say anything. He's had the sweater made already. There's a letter on it, and one of the boys has sewn it on, and it's crooked.", () => c.Nerve(18), () => c.Trust(8), () => c.Learn(12, 20, "What it looks like"))),
                    A("Try things", "Nobody here can stop you", c => So("You try things. Some of them are ridiculous. Two of them, by Christmas, are yours, and nobody in the big league has seen them.", () => c.Rate("Handling", 4, 40, "Trying things"), () => c.Rate("OffIQ", 3, 40, "Trying things"), () => c.Rate("DefIQ", -3, 40, "Trying things")), lean: ("reckless", 10)),
                    A("\"I want to win it for them.\"", "A point in {points:10} of the next 10 games", c => So("He looks tired, and then not so tired. \"Well,\" he says. \"I won't stop you.\"", () => c.Promise("coach", "points", 10, "win it for them"), () => c.Line(6, 20, "It's his team")), nerve: 6, lean: ("hot", 8),
                        kept: c => So("They're winning. The town's put a sheet up on the grain elevator with a number on it: how many. It's more than nine.", () => c.Nerve(20), () => c.Rate("Shooting", 4, 30, "The sheet on the elevator"))),
                },
            };
            yield return new Scene
            {
                Id = "j-billet", Title = "The room over the garage", Kind = "home", Place = "junior", Fits = c => There(c, 4, 40),
                Where = _ => "You live over a garage, with a couple whose own children have gone. There's a chart on the fridge. You're on it. Tuesday's the bins.",
                Lines = _ => Say(("Your landlady", "I know you've got a contract. I saw how many noughts. It's still Tuesday.")),
                Answers = new[]
                {
                    A("Do the bins", "", c => So("Every Tuesday until April. You'll have a house one day with somebody to do that, and on Tuesdays you'll go outside and stand there.", () => c.Nerve(14), () => c.Fact("bins", 1), () => c.Light("f-bins", 3, 9, "It was Tuesday, and you did the bins."))),
                    A("Buy them a car", "You haven't been paid much of it yet", c => So("They won't have it. You compromise on a dishwasher. She still washes everything first.", () => c.Nerve(8), () => Pay(c, 1500), () => c.Regard("family", 4)), lean: ("hot", 6)),
                    A("Swap Tuesday for Wednesday", "There's a practice you want", c => So("She rubs it out and writes it in again. That's the whole conversation. You're on the ice at six.", () => c.Learn(12, 15, "Tuesdays at six"), () => c.Trust(3))),
                },
            };
            yield return new Scene
            {
                Id = "j-school", Title = "Period four", Kind = "road", Place = "junior", Fits = c => There(c, 9, 32),
                Where = _ => "The back of a school bus, four hours from anywhere. The left wing has an exam in the morning. He's sixteen. He's got a book the size of a brick.",
                Lines = _ => Say((null, "\"I'm not going to be you,\" he says. He isn't sad about it. \"So I've got to know what a cell does. Do you know what a cell does?\"")),
                Answers = new[]
                {
                    A("Learn what a cell does", "", c => So("By the time there are streetlights you both know what a cell does. He gets a B. He'll be somebody's doctor.", () => c.Nerve(14), () => c.Room(6), () => c.Rate("OffIQ", 2, 20, "What a cell does")), lean: ("open", 8)),
                    A("\"You might be me.\"", "", c => So("He laughs. Then he goes quiet, and he isn't reading. You've put something in there, and you don't know if you should have.", () => c.Room(4), () => c.Nerve(-4), () => c.Rate("Passing", 4, 20, "He might be")), lean: ("hot", 4)),
                    A("Sleep", "", c => So("You sleep. You wake up with a coat on you that isn't yours.", () => c.Nerve(8), () => c.Rate("Endurance", 3, 12, "Somebody's coat"))),
                },
            };
            yield return new Scene
            {
                Id = "j-older", Title = "Twenty, and finished", Kind = "bench", Place = "junior", Fits = c => There(c, 20, 30),
                Where = _ => "The other team's captain is twenty. It's his last year, and nobody has called him, and nobody's going to. He's been hitting you since the anthem.",
                Lines = _ => Say((null, "\"I just want to be able to say it,\" he says, at the draw. \"That I got you once. You understand? It isn't about you.\"")),
                Answers = new[]
                {
                    A("Let him get you once", "It'll hurt", c => So("You turn a little, and he catches all of you, and the whole building comes off its seat. He helps you up. He's crying a bit. You've a rib you'll know about for a week.", () => c.Nerve(12), () => c.Rate("Checking", -4, 4, "He got you once"), () => c.Fact("got-once", 1)), lean: ("reckless", 6)),
                    A("Go round him", "", c => So("Four times. The fourth time he claps his stick on the ice, twice, for you. It's the last time he's on television.", () => c.Rate("Handling", 3, 10, "Four times"), () => c.Nerve(2)), lean: ("hot", 6)),
                    A("\"You'd have to catch me.\"", "", c => So("He grins. He chases you all night like a dog after a car. It's the best game either of you has had.", () => c.Nerve(10), () => c.Rate("Skating", 3, 8, "Like a dog after a car"), () => c.Learn(10, 5, "The best game either of you has had")), lean: ("open", 6)),
                },
            };
            yield return Fuse("f-bins", "It's Tuesday", "phone", false, _ => "A picture on your phone, from a number you'd forgotten you had. It's a fridge. There's a chart on it, and there's a new name on the chart.",
                _ => Say(("Your landlady", "He's seventeen. He says he can't do the bins because you never had to. I told him to ask you.")),
                A("\"Every Tuesday.\"", "", c => So("There's a pause while it's passed on. Then, from the back of the kitchen, somebody says a word she doesn't like, and then the door.", () => c.Nerve(26), () => c.Learn(8, 10, "Every Tuesday"))),
                A("Go and do them with him", "Your day off, and four hours in a car", c => So("He'd thought you'd be taller. You show him how to get the second one round the gate without lifting it. It's all in the wrist.", () => c.Nerve(32), () => c.Regard("press", 4), () => c.Room(2)), lean: ("team", 6)));
        }
    }
}
