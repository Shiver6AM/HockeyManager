using System;
using System.Collections.Generic;

namespace HockeyGM.Season
{
    /// <summary>
    /// A short-lived cache for work that only reads the league. Some answers (how teams rank, where a pick is likely to land)
    /// are asked for hundreds of times while weighing one trade: inside <see cref="Within{T}"/> they're worked out once.
    /// Outside it nothing is kept, so a league that's changing is never given an old answer. The twin of sim-core's memo.ts.
    /// </summary>
    public static class Memo
    {
        [ThreadStatic] private static Dictionary<string, object>? _scope;

        public static T Within<T>(Func<T> work)
        {
            if (_scope != null) return work();
            _scope = new Dictionary<string, object>();
            try
            {
                return work();
            }
            finally
            {
                _scope = null;
            }
        }

        internal static T Get<T>(string key, Func<T> work) where T : notnull
        {
            if (_scope == null) return work();
            if (_scope.TryGetValue(key, out var found)) return (T)found;
            var value = work();
            _scope[key] = value;
            return value;
        }
    }
}
