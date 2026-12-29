#nullable enable
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using HockeyGM.Match.View;
using HockeyGM.Season;
using UnityEngine;
using UnityEngine.UIElements;

namespace HockeyGM.Game.Gm
{
    /// <summary>
    /// A page of a league, inside its frame (<see cref="LeagueView"/>). It asks the league for what it shows, and is drawn
    /// again whenever that changes.
    /// </summary>
    public abstract class LeaguePage
    {
        internal LeagueView Frame = null!;
        /// <summary>Where it was left, for coming back to it.</summary>
        internal Vector2 Scroll;
        internal string? At;

        public abstract string Title { get; }
        /// <summary>What's said beside the title: a number and what it is, and whether it needs seeing to.</summary>
        public virtual IEnumerable<(string Strong, string Soft, bool Warn)> Facts => Array.Empty<(string, string, bool)>();
        /// <summary>
        /// How it's laid out: "" is the whole width with a title over it, "aside" a column down the right with the room clear beside
        /// it, "centre" everything beside the rail with nothing over it.
        /// </summary>
        public virtual string Shape => "";
        /// <summary>There's a sheet beside it about whoever is chosen in its table.</summary>
        public virtual bool Side => false;
        /// <summary>The dressing room behind it, if there's one.</summary>
        public virtual RoomView? Room => null;
        /// <summary>What's behind it otherwise, under the rail too.</summary>
        internal virtual void Behind(VisualElement back) { }
        /// <summary>Its place on the rail, if it has one.</summary>
        public virtual string Tab => "";
        internal abstract Task Ask(ILeague league);
        internal abstract void Take(Task asked);
        /// <summary>The league has answered: before that there's nothing to draw.</summary>
        public abstract bool Has { get; }
        internal abstract void Draw(VisualElement into);
        /// <summary>It has several views, which the triggers go through.</summary>
        public virtual bool Turns => false;
        public virtual void Turn(int by) { }
        /// <summary>It has a table, which the right stick sorts: across by another column, or pressed, the other way up.</summary>
        public virtual bool Sorts => false;
        public virtual void Sort(int by) { }
        /// <summary>What that's called.</summary>
        public virtual string SortWords => "Sort by";
        /// <summary>The shoulder buttons go from one to the next of something on it, not from section to section: "Next player".</summary>
        public virtual string? Steps => null;
        public virtual void Step(int by) { }
        /// <summary>What X does on it, in place of the inbox: "Other conference". And doing it.</summary>
        public virtual string? Option => null;
        public virtual void Opt() { }
        /// <summary>What moving the league on does while there's a draft: "To your next pick". Null leaves it to go to the draft.</summary>
        public virtual (string Words, Action Act)? Moves => null;
        /// <summary>It moves by itself: once a frame, while nothing is being asked for.</summary>
        internal virtual void Tick(float dt) { }
        /// <summary>What a building sounds like on it: how full of talk it is, and how loud it's cheering. Null for the usual hush behind the menus.</summary>
        internal virtual (double Buzz, double Cheer)? Noise => null;
        /// <summary>What A does on it.</summary>
        public virtual string Press => "Select";
        /// <summary>What B does on it, if it isn't to leave it; and doing it.</summary>
        public virtual string? Within => null;
        public virtual void Out() { }
    }

    internal static class Bars
    {
        /// <summary>The views of a page along the top of its sheet, with the one that's open lit. What else goes up there is added to it, at the right.</summary>
        public static VisualElement Views(this VisualElement sheet, IReadOnlyList<string> views, int now, Action<int> show)
        {
            var bar = sheet.Box("roster-bar");
            if (Device.Pad) bar.Cap(PadKeys.LT);
            for (var i = 0; i < views.Count; i++)
            {
                var k = i;
                bar.Press(views[i], () => show(k), "view" + (i == now ? " on" : "")).focusable = !Device.Pad;
            }
            if (Device.Pad) bar.Cap(PadKeys.RT);
            bar.Box("apart");
            return bar;
        }

        /// <summary>What X does, on the bar: a button with a mouse.</summary>
        public static void Option(this VisualElement bar, string words, Action act)
        {
            if (Device.Pad)
            {
                bar.Cap(PadKeys.X);
                bar.Text(words, "bar-words");
            }
            else bar.Press(words, act, "solid").name = "option";
        }

        /// <summary>Going one way or the other through something, on the bar: the right stick does it.</summary>
        public static void Through(this VisualElement bar, string words, Action<int> go)
        {
            if (Device.Pad) bar.Text(Device.Sony ? "R" : "RS", "cap");
            else bar.Press("‹", () => go(-1), "solid step").name = "before";
            bar.Text(words, "bar-words strong");
            if (!Device.Pad) bar.Press("›", () => go(1), "solid step").name = "after";
        }
    }

    public abstract class LeaguePage<T> : LeaguePage where T : class
    {
        protected T Data = null!;
        public override bool Has => Data != null;
        protected abstract Task<T> Read(ILeague league);
        internal override Task Ask(ILeague league) => Read(league);
        internal override void Take(Task asked) => Data = ((Task<T>)asked).Result;
    }
}
