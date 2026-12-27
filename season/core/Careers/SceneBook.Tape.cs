using System;
using System.Collections.Generic;
using System.Linq;

namespace HockeyGM.Season
{
    /// <summary>What he has written up in his stall, when somebody reads it, when it comes true and when it can't; and the bus that's late.</summary>
    internal static partial class SceneBook
    {
        private static IEnumerable<Scene> Tape()
        {
            yield return new Scene
            {
                Id = "tape-read", Title = "Somebody reads it out", Kind = "room", Again = Year * 2, Fits = c => c.Games.Count >= 6 && Wants.On(c.Life).Any() && c.Linemate() ? 30 : 0,
                Where = c => $"{{mate}} is standing in front of your stall with his gloves off, reading. \"{Wants.On(c.Life).FirstOrDefault()?.Text ?? "Captain"},\" he says, to everybody.",
                Lines = _ => Say(("{mate}", "Is this for us, or is it for you?")),
                Answers = new[]
                {
                    A("\"What's on yours?\"", "He'll have to say", c => So("He thinks about it for so long that somebody else answers, and then somebody else. It takes twenty minutes. You didn't know any of it.", () => c.Regard("mate", 12), () => c.Room(4), () => c.Nerve(2)), nerve: 3, lean: ("open", 10)),
                    A("Take it down, and put it inside the door", "", c => So("Nobody says anything about it again. You still know what's on it. So do they.", () => c.Nerve(-4), () => c.Room(-1), () => c.Rate("DefIQ", 2, 10, "It's on the inside of the door now")), lean: ("open", -12)),
                    A("\"It's so that I can't say later I never said it.\"", "They'll hold you to it", c => So("He nods, and goes and sits down. All month, when you come off slow, somebody reads it to you.", () => c.Rate("Endurance", 3, 14, "They read it to you"), () => c.Regard("mate", 5), () => c.Nerve(-3)), lean: ("hot", 5)),
                },
            };
            yield return new Scene
            {
                Id = "tape-done", Title = "One of them comes down", Kind = "room", Place = "any", Again = 1, Big = true, Fits = c => c.Fact("tape-done") > 0 && c.Life.Day - c.Fact("tape-done") <= 40 ? 101 : 0,
                Where = c => $"The tape says: {c.Life.Names.Or("tape", "")}. You've looked at it every day. It's a strange thing to be holding, now that it's true.",
                Lines = _ => Say(("{equip}", "That one's been up a while. Do you want it, or does it go in the bin with the rest?")),
                Answers = new[]
                {
                    A("Tell somebody", "They'll be glad. It won't be only yours any more", c => So("You say it, and it sounds smaller than it was. Then they hug you, and it's the right size again.", () => c.Fact("tape-done", 0), () => c.Room(3), () => c.Regard("home", 8), () => c.Nerve(3)), lean: ("open", 10)),
                    A("Tell nobody", "It's yours", c => So("You fold it up and put it in the wallet, behind the licence. You're forty-one when it falls out in a hardware store.", () => c.Fact("tape-done", 0), () => c.Nerve(9)), lean: ("open", -10)),
                    A("Write something bigger on the same tape", "There's no time to be pleased", c => So("You're at the rink at seven the next day. {coach} asks what's wrong.", () => c.Fact("tape-done", 0), () => c.Learn(18, 15, "Something bigger"), () => c.Nerve(-7), () => c.Trust(2)), lean: ("hot", 8)),
                },
            };
            yield return new Scene
            {
                Id = "tape-gone", Title = "It's still up there", Kind = "room", Place = "any", Again = 1, Big = true, Fits = c => c.Fact("tape-gone") > 0 && c.Life.Day - c.Fact("tape-gone") <= 40 ? 101 : 0,
                Where = c => $"{c.Life.Names.Or("tape", "")}. It can't be done now, by anybody, and it's in your own handwriting.",
                Lines = _ => Say(("{equip}", "I could take it down for you. Or I could not have seen it.")),
                Answers = new[]
                {
                    A("Leave it up", "So that you have to look at it", c => So("It's up all season. You stop seeing it, except on the days when you see nothing else.", () => c.Fact("tape-gone", 0), () => c.Nerve(-5), () => c.Rate("Checking", 4, 20, "It's still up there"), () => c.Rate("Shooting", 2, 20, "It's still up there")), lean: ("hot", 8)),
                    A("Take it down before anybody asks", "", c => So("It leaves a clean square. {equip} puts a photograph over it without saying a word: you, at nine, with no front teeth.", () => c.Fact("tape-gone", 0), () => c.Nerve(5), () => c.Regard("equip", 8)), lean: ("hot", -6)),
                    A("Ring the one person who'd laugh", "", c => So("There's a silence on the line, and then there's a laugh, and then there's you. It takes an hour. You sleep.", () => c.Fact("tape-gone", 0), () => c.Nerve(10), () => c.Regard("home", 5), () => c.Learn(-10, 6, "Up too late")), lean: ("open", 8)),
                },
            };
            yield return new Scene
            {
                Id = "late-bus", Title = "The bus is late", Kind = "bus", Place = "any", Again = 40, Fits = c => c.Fact("bus") > 0 && c.Life.Day - c.Fact("bus") <= 6 && c.Life.Routine is { Count: >= 3 } ? 70 : 0,
                Where = c => $"Forty minutes, for a tire. You've {Number(c.Life.Routine?.Count ?? 3)} things to do before you can play, and time for one of them.",
                Lines = _ => Say(("{coach}", "Dressed in ten. What are you looking at your watch for?")),
                Answers = new[]
                {
                    A("Do all of it. They can wait", "", c => So("They wait. You can hear them waiting, through a wall, while you find your left skate.", () => c.Fact("bus", 0), () => c.Trust(-4), () => c.Room(-2), () => c.Nerve(9)), lean: ("team", -12)),
                    A("Keep one, and leave the rest on the bus", "Your routine gets shorter", c => So("You do the first one, twice as slowly. It turns out that it was that one all along. Probably.", () => Routines.Shorten(c.Life, 2), () => c.Fact("bus", 0), () => c.Nerve(-3), () => c.Rate("OffIQ", 2, 8, "Only the one that counts"))),
                    A("Play without it", "Anything could happen", c =>
                    {
                        if (c.Rng.Chance(0.5)) return So("Nothing happens. The puck doesn't know. You're light all night, like a man who's lost his keys and found out he doesn't live there any more.", () => c.Fact("bus", 0), () => c.Nerve(6), () => c.Rate("Handling", 4, 6, "The puck doesn't know"), () => c.Rate("Shooting", 3, 6, "The puck doesn't know"));
                        return So("You think about your left skate for sixty minutes. Somebody goes round you while you're doing it.", () => c.Fact("bus", 0), () => c.Nerve(-10), () => c.Rate("Handling", -4, 5, "The left skate"));
                    }, nerve: 6, lean: ("reckless", 10)),
                },
            };
        }

        private static string Number(int n) => n switch { 3 => "three", 4 => "four", 5 => "five", 6 => "six", 7 => "seven", _ => "eight" };
    }
}
