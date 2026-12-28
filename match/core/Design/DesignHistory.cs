using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using HockeyGM.Match.Contract;

namespace HockeyGM.Match.Design
{
    /// <summary>Undo and redo for a design. Changes that go on with the last one (a slider being dragged) are undone together.</summary>
    public sealed class DesignHistory
    {
        private const int Kept = 100;
        private readonly List<string> _before = new List<string>(), _after = new List<string>();
        private readonly string _first;
        private string _now, _what = "";

        public DesignHistory(TeamDesign d) => _first = _now = ContractJson.Write(d);

        public bool CanUndo => _before.Count > 0;
        public bool CanRedo => _after.Count > 0;
        public bool Changed => _now != _first;
        public string Now => _now;

        /// <summary>The design was changed. <paramref name="what"/> says what sort of change; the same again goes on with it.</summary>
        public void Note(TeamDesign d, string what)
        {
            var json = ContractJson.Write(d);
            if (json == _now) return;
            if (what != _what || what == "")
            {
                _before.Add(_now);
                if (_before.Count > Kept) _before.RemoveAt(0);
            }
            _after.Clear();
            (_now, _what) = (json, what);
        }

        /// <summary>Whatever comes next is a change of its own.</summary>
        public void Pause() => _what = "";

        public TeamDesign? Undo() => Step(_before, _after);
        public TeamDesign? Redo() => Step(_after, _before);

        private TeamDesign? Step(List<string> from, List<string> to)
        {
            if (from.Count == 0) return null;
            to.Add(_now);
            _now = from[from.Count - 1];
            from.RemoveAt(from.Count - 1);
            _what = "";
            return ContractJson.ReadDesign(_now);
        }
    }

    /// <summary>A design as a short code to send to a friend or paste into the web app: HGM1- and the JSON, squeezed.</summary>
    public static class DesignCode
    {
        private const string Mark = "HGM1-";

        public static string Write(TeamDesign d)
        {
            using var o = new MemoryStream();
            using (var z = new DeflateStream(o, CompressionLevel.Optimal, true))
            {
                var b = Encoding.UTF8.GetBytes(ContractJson.Write(d));
                z.Write(b, 0, b.Length);
            }
            return Mark + Convert.ToBase64String(o.ToArray());
        }

        /// <summary>The design without the pictures brought in to it, which are files on this computer; and how many there were.</summary>
        public static (TeamDesign Design, int Pictures) WithoutPictures(TeamDesign d)
        {
            var o = ContractJson.ReadDesign(ContractJson.Write(d));
            var n = 0;
            void Without(List<DesignLayer>? layers) => n += layers?.RemoveAll(l => Picture.Names(l.Shape)) ?? 0;
            Without(o.Logo);
            Without(o.Alt);
            foreach (var u in new[] { o.Home, o.Away, o.Third })
            {
                Without(u.Jersey.Art);
                Without(u.Goalie.Mask.Layers);
            }
            return (o, n);
        }

        /// <summary>The pictures a design shows, once each: their ids, as Picture.Names has them.</summary>
        public static List<string> PicturesIn(TeamDesign d)
        {
            var ids = new List<string>();
            void In(List<DesignLayer>? layers)
            {
                foreach (var l in layers ?? new List<DesignLayer>())
                    if (Picture.Names(l.Shape) && l.Shape.Substring(Picture.Prefix.Length) is var id && !ids.Contains(id)) ids.Add(id);
            }
            In(d.Logo);
            In(d.Alt);
            foreach (var u in new[] { d.Home, d.Away, d.Third })
            {
                In(u.Jersey.Art);
                In(u.Goalie.Mask.Layers);
            }
            return ids;
        }

        /// <summary>The JSON in a code, or the text itself when it's JSON already. Never more than a design may be.</summary>
        public static string Json(string text)
        {
            text = text.Trim();
            if (text.StartsWith("{", StringComparison.Ordinal)) return text;
            if (!text.StartsWith(Mark, StringComparison.Ordinal)) throw new FormatException("it isn't a design code");
            try
            {
                using var z = new DeflateStream(new MemoryStream(Convert.FromBase64String(text.Substring(Mark.Length))), CompressionMode.Decompress);
                var b = new byte[KitCheck.Bytes + 1];
                int n = 0, got;
                while (n < b.Length && (got = z.Read(b, n, b.Length - n)) > 0) n += got;
                if (n > KitCheck.Bytes) throw new FormatException("the design is too big");
                if (n == 0 || b[0] != '{') throw new FormatException("the code is damaged");
                return Encoding.UTF8.GetString(b, 0, n);
            }
            catch (Exception e) when (e is InvalidDataException || e is IOException)
            {
                throw new FormatException("the code is damaged");
            }
        }

        /// <summary>Take the last colour off the palette. What used it keeps the colour itself.</summary>
        public static TeamDesign DropColour(TeamDesign d)
        {
            if (d.Palette.Count <= 2) return d;
            var i = d.Palette.Count - 1;
            var json = Regex.Replace(ContractJson.Write(d), "\"(?!text\"|name\")(\\w+)\":\\s*\"" + i + "\"", "\"$1\":\"" + d.Palette[i] + "\"");
            var o = ContractJson.ReadDesign(json);
            o.Palette.RemoveAt(i);
            return o;
        }
    }
}
