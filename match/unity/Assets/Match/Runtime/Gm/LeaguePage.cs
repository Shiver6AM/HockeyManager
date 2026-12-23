#nullable enable
using System.Threading.Tasks;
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
        public virtual string Sub => "";
        /// <summary>Its place on the rail, if it has one.</summary>
        public virtual string Tab => "";
        internal abstract Task Ask(ILeague league);
        internal abstract void Take(Task asked);
        internal abstract void Draw(VisualElement into);
        /// <summary>It has several views, which the triggers go through.</summary>
        public virtual bool Turns => false;
        public virtual void Turn(int by) { }
    }

    public abstract class LeaguePage<T> : LeaguePage where T : class
    {
        protected T Data = null!;
        internal bool Asked => Data != null;
        protected abstract Task<T> Read(ILeague league);
        internal override Task Ask(ILeague league) => Read(league);
        internal override void Take(Task asked) => Data = ((Task<T>)asked).Result;
    }
}
