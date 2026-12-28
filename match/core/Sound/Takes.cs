using System;
using System.Collections.Generic;
using System.Linq;

namespace HockeyGM.Match.Sound
{
    /// <summary>
    /// The takes there are of one sound, and which to play: lighter ones for a light touch, heavier for a heavy one, and never
    /// one that was heard a moment ago. "Pad Soft 2" is a light take and "Pad Hard 1" a heavy one; "Boards 3" is heavy if
    /// there are light ones beside it, and otherwise good for anything.
    /// </summary>
    public sealed class Takes
    {
        private readonly bool?[] _heavy;
        private readonly List<int> _heard = new List<int>();
        private readonly double _middle;

        public int Count => _heavy.Length;

        public Takes(Sfx sound, IReadOnlyList<string> names)
        {
            _middle = Middle(sound);
            var light = names.Any(n => Kind(n) == "Soft");
            _heavy = names.Select(n => Kind(n) == "Soft" ? false : Kind(n) == "Hard" || light ? true : (bool?)null).ToArray();
        }

        /// <summary>The sound a take is of: the first word of its name.</summary>
        public static bool TryName(string name, out Sfx sound) => Enum.TryParse(name.Split(' ')[0], out sound);

        private static string Kind(string name)
        {
            var words = name.Split(' ');
            return words.Length > 2 ? words[1] : "";
        }

        /// <summary>The level of a cue (<see cref="Cues"/>) that's neither light nor heavy for what it is.</summary>
        public static double Middle(Sfx sound) => sound switch
        {
            Sfx.Pad or Sfx.Glove => 0.72,
            Sfx.Block or Sfx.Net => 0.6,
            Sfx.Hit or Sfx.Crash => 0.55,
            Sfx.Boards or Sfx.Glass => 0.42,
            Sfx.Clash => 0.32,
            _ => 0.5,
        };

        /// <summary>Is this take for heavy contact? Null when it's for any.</summary>
        public bool? Heavy(int take) => _heavy[take];

        /// <param name="level">How hard, 0 to 1: the cue's level.</param>
        /// <param name="chance">The next random number, 0 to 1.</param>
        public int Next(double level, Func<double> chance)
        {
            // Near the middle it can be either.
            var heavy = level + (chance() - 0.5) * 0.16 >= _middle;
            var fit = Enumerable.Range(0, Count).Where(i => _heavy[i] == null || _heavy[i] == heavy).ToList();
            if (fit.Count == 0) fit = Enumerable.Range(0, Count).ToList();
            // Those heard lately wait their turn, for as long as there are others.
            var lately = Math.Min(_heard.Count, fit.Count - 1);
            var free = fit.Except(_heard.Where(fit.Contains).Take(Math.Min(lately, Math.Max(1, fit.Count / 2)))).ToList();
            var take = free[Math.Min(free.Count - 1, (int)(chance() * free.Count))];
            _heard.Remove(take);
            _heard.Insert(0, take);
            return take;
        }
    }
}
