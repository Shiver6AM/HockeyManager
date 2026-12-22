using System;
using System.Collections.Generic;

namespace HockeyGM.Season
{
    /// <summary>
    /// A JavaScript object used as a map, in JavaScript's order: keys that are whole numbers first, smallest first, then
    /// the rest in the order they were added. (The engine draws random numbers while walking these, so order matters.)
    /// A key that's removed and added again goes to the end.
    /// </summary>
    public sealed class JsMap<T>
    {
        private sealed class Entry
        {
            public readonly string Key;
            public readonly uint Number;
            public T Value;
            public bool Gone;

            public Entry(string key, uint number, T value)
            {
                Key = key;
                Number = number;
                Value = value;
            }
        }

        private readonly Dictionary<string, Entry> _byKey = new Dictionary<string, Entry>(StringComparer.Ordinal);
        private readonly List<Entry> _numbers = new List<Entry>();
        private readonly List<Entry> _names = new List<Entry>();
        private int _gone;

        public int Count => _byKey.Count;

        public bool Has(string key) => _byKey.ContainsKey(key);

        /// <summary>The value, which has to be there: see <see cref="TryGet"/> and <see cref="Or"/>.</summary>
        public T this[string key]
        {
            get => _byKey.TryGetValue(key, out var e) ? e.Value : throw new KeyNotFoundException($"No \"{key}\" here");
            set
            {
                if (_byKey.TryGetValue(key, out var e))
                {
                    e.Value = value;
                    return;
                }
                var isNumber = IsIndex(key, out var number);
                e = new Entry(key, number, value);
                _byKey.Add(key, e);
                if (!isNumber)
                {
                    _names.Add(e);
                    return;
                }
                var at = _numbers.Count;
                if (at > 0 && _numbers[at - 1].Number > number)
                {
                    int lo = 0, hi = at;
                    while (lo < hi)
                    {
                        var mid = (lo + hi) / 2;
                        if (_numbers[mid].Number < number) lo = mid + 1;
                        else hi = mid;
                    }
                    at = lo;
                }
                _numbers.Insert(at, e);
            }
        }

        public bool TryGet(string key, out T value)
        {
            var found = _byKey.TryGetValue(key, out var e);
            value = found ? e.Value : default!;
            return found;
        }

        /// <summary><c>map[key] ?? fallback</c>.</summary>
        public T Or(string key, T fallback) => _byKey.TryGetValue(key, out var e) ? e.Value : fallback;

        public bool Remove(string key)
        {
            if (!_byKey.TryGetValue(key, out var e)) return false;
            _byKey.Remove(key);
            e.Gone = true;
            if (IsIndex(key, out _)) _numbers.Remove(e);
            else if (++_gone > 16 && _gone > _names.Count / 2)
            {
                _names.RemoveAll(x => x.Gone);
                _gone = 0;
            }
            return true;
        }

        /// <summary>Object.keys: a list of its own, so the map can change while it's walked.</summary>
        public List<string> Keys() => Collect(e => e.Key);

        /// <summary>Object.values.</summary>
        public List<T> Values() => Collect(e => e.Value);

        /// <summary>Object.entries.</summary>
        public List<KeyValuePair<string, T>> Entries() => Collect(e => new KeyValuePair<string, T>(e.Key, e.Value));

        private List<TOut> Collect<TOut>(Func<Entry, TOut> pick)
        {
            var list = new List<TOut>(Count);
            foreach (var e in _numbers) list.Add(pick(e));
            foreach (var e in _names)
                if (!e.Gone) list.Add(pick(e));
            return list;
        }

        /// <summary>A key JavaScript treats as a place in an array: "0", "17", but not "017" or "4294967295".</summary>
        private static bool IsIndex(string key, out uint number)
        {
            number = 0;
            if (key.Length == 0 || key.Length > 10 || key[0] == '0' && key.Length > 1) return false;
            ulong n = 0;
            foreach (var c in key)
            {
                if (c < '0' || c > '9') return false;
                n = n * 10 + (ulong)(c - '0');
            }
            if (n >= uint.MaxValue) return false;
            number = (uint)n;
            return true;
        }
    }
}
