#nullable enable
using System.Collections.Generic;
using System.Linq;
using HockeyGM.Game.Gm;
using HockeyGM.Season;
using UnityEngine.UIElements;

namespace HockeyGM.Game.Pro
{
    /// <summary>What's up in his stall: three strips of tape with what he wants, and what he does before every game.</summary>
    public sealed partial class CareerView
    {
        private static VisualElement Piece(VisualElement into, CareerWant w)
        {
            var strip = into.Box("tape" + (w.State == "open" ? "" : " " + w.State));
            strip.Text(w.Text, "tape-words");
            return strip;
        }

        /// <summary>On his own page: only what's up there, and what he did before a good night.</summary>
        private void Wanted(VisualElement into, CareerPage d)
        {
            if (d.Career.Life is not { } life || d.Career.Ended != null) return;
            var on = Wants.On(life).ToList();
            if (on.Count > 0 || d.CouldWant.Count > 0) Head(into, "What you want");
            foreach (var w in on) Piece(into, w);
            if (on.Count < Wants.Most && d.CouldWant.Count > 0) into.Press("Write something up in your stall", () => Go(Page.Life), "solid quiet career-play").name = "want";
            if (life.NextStep is { } step) into.Press($"Do it every time: {step}", () => Do(League.AddToRoutine()), "solid quiet career-play").name = "routine";
        }

        /// <summary>Off the ice: write them, take them down, and the routine.</summary>
        private void Tape(VisualElement into, CareerPage d)
        {
            if (d.Career.Life is not { } life) return;
            Head(into, "What you want", true);
            var on = Wants.On(life).ToList();
            foreach (var w in on)
            {
                var row = into.Box("tape-row");
                Piece(row, w);
                Sure(row, "Take it down", "Press again", "drop " + w.Id, () => Do(League.TakeDown(w.Id)), "view");
            }
            if (d.CouldWant.Count > 0)
            {
                into.Text(on.Count == 0 ? "There's room for three strips of tape in your stall. Each one you get gives you a skill point." : $"There's room for {Words.N(Wants.Most - on.Count)} more.", "career-clock");
                var list = into.Box("web-spots");
                foreach (var w in d.CouldWant) list.Press(w.Text, () => Do(League.WriteDown(w.Id)), "view").name = "want " + w.Id;
            }

            Head(into, "Before every game");
            var steps = life.Routine ?? new List<string>();
            foreach (var s in steps) into.Text(s, "career-owed");
            into.Text(steps.Count == 0 ? "Nothing yet. After a good night you can keep something you did before it." : "Each of these calms you before a game. The more there are, the more can go wrong.", "career-clock");
            if (life.NextStep is { } step) into.Press($"Add: {step}", () => Do(League.AddToRoutine()), "solid quiet career-play").name = "routine";
            if (steps.Count > 0) Sure(into, "Forget all of it", "Press again. It costs nerve", "forget", () => Do(League.ForgetRoutine()));
        }

        /// <summary>When it's over: what came of all of them.</summary>
        private static void Taped(VisualElement into, CareerPage d)
        {
            var all = (d.Career.Life?.Wants ?? new List<CareerWant>()).Where(w => w.State != "dropped").ToList();
            if (all.Count == 0) return;
            var got = all.Count(w => w.State == "done");
            Head(into, "What you wanted");
            into.Text(got == all.Count ? "All of it. You got all of it." : got == 0 ? "None of it, in the end." : $"{Words.N(got)} of {Words.N(all.Count)}.", "career-says");
            foreach (var w in all) Piece(into, w);
        }
    }
}
