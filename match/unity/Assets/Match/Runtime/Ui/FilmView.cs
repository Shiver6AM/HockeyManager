#nullable enable
using HockeyGM.Match.Career;
using UnityEngine;
using UnityEngine.UIElements;
using HockeyGM.Match.View;

namespace HockeyGM.Game
{
    /// <summary>Over a clip from his own games: black above and below, what it is and when, and how to be done with it.</summary>
    public sealed class FilmView
    {
        public readonly VisualElement Root;
        private readonly Label _title, _when, _count;
        private readonly VisualElement _words, _black, _skip;
        private ClipFilm? _of;
        private bool _pad;

        /// <summary>When and where a clip was, in the career's words. Given by whoever has the league open.</summary>
        public System.Func<ClipInfo, string>? When;

        public FilmView(VisualElement parent)
        {
            Root = parent.Box("film");
            Root.pickingMode = PickingMode.Ignore;
            _black = Root.Box("film-black");
            Root.Box("film-bar top");
            var foot = Root.Box("film-bar bottom");
            _words = foot.Box("film-words");
            _title = _words.Text("", "film-title");
            _when = _words.Text("", "film-when");
            _count = foot.Text("", "film-count");
            _skip = foot.Box("film-skip");
            foreach (var e in Root.Query<VisualElement>().ToList()) e.pickingMode = PickingMode.Ignore;
            Root.Show(false);
        }

        /// <summary>What it says under the picture (tests read this).</summary>
        public string Words => _title.text;

        public void Update(MatchApp app)
        {
            var on = app.Current == MatchApp.Mode.Film;
            Root.Show(on);
            if (!on)
            {
                _of = null;
                return;
            }
            var film = app.Film;
            _black.style.opacity = film?.Black ?? 1;
            if (film == null || film == _of && _pad == Device.Pad) return;
            (_of, _pad) = (film, Device.Pad);
            var info = film.Clip.Info;
            _title.text = info.Title;
            _when.text = When?.Invoke(info) ?? "";
            var (at, of) = app.FilmAt;
            _count.text = of > 1 ? $"{at} of {of}" : "";
            Root.EnableInClassList("coachs", film.TheCoachs);
            _skip.Clear();
            _skip.Hint(PadKeys.A, of > at ? "Next" : "Skip");
            if (of > at) _skip.Hint(PadKeys.B, "Enough");
        }
    }
}
