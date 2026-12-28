using System;
using System.Collections.Generic;

namespace HockeyGM.Season
{
    /// <summary>The morning after a fight, and the morning before the next one.</summary>
    internal static partial class SceneBook
    {
        private static IEnumerable<Scene> ScrapBook()
        {
            yield return new Scene
            {
                Id = "scrap-won", Title = "A bucket of ice", Kind = "room", Again = 25, Fits = c => c.Fact("scrap") == c.Life.Day && c.Fact("scrap-how") > 0 && c.Fought() ? 101 : 0,
                Where = _ => "Your right hand is in a bucket. Everybody who comes past looks into it, as if there might be a fish.",
                Lines = _ => Say(("{equip}", "Two of your knuckles are where I'd want them. {foe} went down like a wardrobe, by the way.")),
                Answers = new[]
                {
                    A("Let the room have it", "They'll want another", c => So("Somebody has drawn it on the board, with arrows. You've got bigger arms in the drawing.", () => c.Room(5), () => c.Nerve(4), () => c.Rate("Checking", 3, 8, "They're going round you")), lean: ("hot", 8)),
                    A("Find out how {foe} is", "It'll be over, then", c => So("\"Fine,\" he writes back, with one thumb, you suppose. And then: \"Good one.\" That's the end of it.", () => c.Fact("scrap-on", -1), () => c.Regard("foe", 15), () => c.Nerve(3)), lean: ("open", 8)),
                    A("\"I'd rather score.\"", "", c => So("{coach} is in the doorway. \"I'd rather you did too,\" {coach} says, and looks happier than you've seen since October.", () => c.Trust(2), () => c.Room(-2), () => c.Rate("Shooting", 2, 6, "You'd rather score")), lean: ("hot", -8)),
                },
            };
            yield return new Scene
            {
                Id = "scrap-lost", Title = "One eye", Kind = "room", Again = 25, Fits = c => c.Fact("scrap") == c.Life.Day && c.Fact("scrap-how") < 0 && c.Fought() && c.Vet() ? 101 : 0,
                Where = _ => "You can see most of the room. The rest of it is behind your eyebrow.",
                Lines = _ => Say(("{vet}", "You let go of him. You can't let go of him. What did you think was going to happen?")),
                Answers = new[]
                {
                    A("\"Show me.\"", "After practice, on the mats", c => So("He takes a handful of your sweater and you can't do anything at all. Then he shows you why.", () => c.Rate("Checking", 4, 12, "You don't let go of him"), () => c.Rate("Handling", -3, 3, "Sore knuckles"), () => c.Regard("vet", 10)), lean: ("team", 6)),
                    A("\"I thought I'd win.\"", "", c => So("He laughs so hard that he has to sit down, and then the whole row does. Nobody mentions it again, except every day.", () => c.Room(4), () => c.Nerve(3)), lean: ("open", 6)),
                    A("\"There's a next time.\"", "{foe} will hear about it", c => So("He hears about it. He's got it circled as well.", () => c.Fact("scrap-on", 1), () => c.Nerve(5), () => c.Regard("foe", -12)), lean: ("hot", 12)),
                },
            };
            yield return new Scene
            {
                Id = "scrap-no", Title = "You said no", Kind = "bench", Again = 40, Fits = c => c.Fact("scrap-no") == c.Life.Day && c.Linemate() ? 101 : 0,
                Where = _ => "He came over last night, about the hit, and you skated away from him. It's allowed. It's very quiet.",
                Lines = _ => Say(("{mate}", "I'm only asking. If they come after one of us for it, instead of you?")),
                Answers = new[]
                {
                    A("\"It was a clean hit. I don't owe anybody five minutes.\"", "", c => So("Nobody can say it's wrong. {coach} says it's right, out loud, which doesn't help.", () => c.Trust(3), () => c.Room(-4), () => c.Regard("mate", -5)), lean: ("hot", -10)),
                    A("\"They won't. I'll see to it.\"", "They'll hold you to it", c => So("He taps your shin with his stick. That's how contracts are signed in here.", () => c.Room(4), () => c.Regard("mate", 10), () => c.Rate("Checking", 2, 10, "You'll see to it"), () => c.Nerve(-3)), lean: ("team", 10)),
                    A("\"I didn't want to. That's all.\"", "It's the truth", c => So("He thinks about it. \"Me neither,\" he says. \"Ever. In eleven years.\" You both look at the ice for a while.", () => c.Regard("mate", 12), () => c.Nerve(4)), nerve: 4, lean: ("open", 14)),
                },
            };
            yield return new Scene
            {
                Id = "scrap-again", Title = "The other end", Kind = "road", Again = 12, Fits = c => c.Fact("scrap-on") == 0 && c.Meets() ? 102 : 0,
                Where = _ => "The board has tonight's names on it, theirs too. Somebody has put a small pair of gloves next to {foe}'s.",
                Lines = _ => Say(("The equipment man", "He's asked for you. Their guy told our guy. I'm not supposed to tell you, so I'm telling you.")),
                Answers = new[]
                {
                    A("\"Tell him yes.\"", "He'll come over at the first whistle", c => So("It goes back the way it came. By noon both dressing rooms know, and one of the bus drivers.", () => c.Fact("scrap-on", 1), () => c.Nerve(-4), () => c.Room(4)), lean: ("hot", 12)),
                    A("\"Tell him I'm busy.\"", "", c => So("He takes it well, considering. You sleep all afternoon.", () => c.Fact("scrap-on", -1), () => c.Nerve(2), () => c.Room(-1)), lean: ("hot", -10)),
                    A("Don't say anything", "He might, and he might not", c => So("You'll find out at the first whistle, like everybody else.", () => c.Nerve(-2)), lean: ("reckless", 5)),
                },
            };
        }
    }
}
