using System.Collections.Generic;

namespace HockeyGM.Season
{
    /// <summary>A part of a league document. The classes are generated: see tools/season-types.ts.</summary>
    public abstract class JsObject
    {
        /// <summary>Fields this version doesn't know, as they were written, so that saving doesn't lose them.</summary>
        private List<KeyValuePair<string, string>>? _kept;

        public abstract void Write(JsWriter w);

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
}
