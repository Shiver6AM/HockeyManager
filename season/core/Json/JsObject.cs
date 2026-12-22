using System.Collections.Generic;

namespace HockeyGM.Season
{
    /// <summary>A part of a league document. The classes are generated: see tools/season-types.ts.</summary>
    public abstract class JsObject
    {
        /// <summary>Fields this version doesn't know, as they were written, so that saving doesn't lose them.</summary>
        private List<KeyValuePair<string, string>>? _kept;

        public abstract void Write(JsWriter w);

        /// <summary>A copy that shares its lists and objects, like <c>{...x}</c>.</summary>
        internal JsObject Clone() => (JsObject)MemberwiseClone();

        internal void Keep(string key, JsReader r)
        {
            r.Note($"unknown field \"{key}\" in {GetType().Name}");
            (_kept ??= new List<KeyValuePair<string, string>>()).Add(new KeyValuePair<string, string>(key, r.Raw()));
        }

        protected void WriteKept(JsWriter w)
        {
            if (_kept == null) return;
            foreach (var x in _kept)
            {
                w.Key(x.Key);
                w.Raw(x.Value);
            }
        }
    }

    internal static class JsObjects
    {
        /// <summary>A copy that shares its lists and objects, like <c>{...x}</c>.</summary>
        public static T Copy<T>(this T x) where T : JsObject => (T)x.Clone();
    }
}
