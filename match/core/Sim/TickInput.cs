using System.Collections.Generic;

namespace HockeyGM.Match.Sim
{
    public enum Side : byte
    {
        Home = 0,
        Away = 1,
    }

    /// <summary>
    /// Everything from outside the sim for one tick: changed intents (an intent stays in force until
    /// it's replaced) and scripted events. These are what a recording stores.
    /// </summary>
    public sealed class TickInput
    {
        public readonly List<KeyValuePair<short, SkaterIntent>> Intents = new List<KeyValuePair<short, SkaterIntent>>();
        public readonly List<ScriptedEvent> Events = new List<ScriptedEvent>();

        public void SetIntent(int player, SkaterIntent intent) => Intents.Add(new KeyValuePair<short, SkaterIntent>((short)player, intent));

        public void Clear()
        {
            Intents.Clear();
            Events.Clear();
        }
    }

    /// <summary>Anything that feeds the match: a person's controller, a scripted bot, a recording.</summary>
    public interface IInputSource
    {
        /// <summary>Add this tick's input, reading (never changing) the match.</summary>
        void Produce(Match match, TickInput into);
    }
}
