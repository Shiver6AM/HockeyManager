using System;
using System.Collections.Generic;

namespace HockeyGM.Match.Online
{
    /// <summary>Copying what a game keeps into another, without making anything new if it can be helped (see Copies.g.cs).</summary>
    internal static class Copy
    {
        public static void Array<T>(T[] from, T[] to) => System.Array.Copy(from, to, from.Length);

        public static void Array<T>(T[] from, ref T[] to)
        {
            if (from == null)
            {
                to = null!;
                return;
            }
            if (to == null || to.Length != from.Length || ReferenceEquals(to, from)) to = new T[from.Length];
            System.Array.Copy(from, to, from.Length);
        }

        public static void List<T>(List<T> from, List<T> to)
        {
            to.Clear();
            for (var i = 0; i < from.Count; i++) to.Add(from[i]);
        }

        /// <summary>A list that's only ever added to: the end of it is all that can differ.</summary>
        public static void Told<T>(List<T> from, List<T> to) where T : class
        {
            var same = Math.Min(from.Count, to.Count);
            while (same > 0 && !ReferenceEquals(from[same - 1], to[same - 1])) same--;
            if (to.Count > same) to.RemoveRange(same, to.Count - same);
            for (var i = same; i < from.Count; i++) to.Add(from[i]);
        }

        public static void Each<T>(List<T> from, List<T> to, Action<T, T> copy) where T : class, new()
        {
            if (to.Count > from.Count) to.RemoveRange(from.Count, to.Count - from.Count);
            for (var i = 0; i < from.Count; i++)
            {
                if (i == to.Count) to.Add(new T());
                copy(from[i], to[i]);
            }
        }

        public static void Map<TKey, T>(Dictionary<TKey, T> from, Dictionary<TKey, T> to) where TKey : notnull
        {
            to.Clear();
            foreach (var x in from) to.Add(x.Key, x.Value);
        }
    }
}
