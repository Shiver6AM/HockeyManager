#nullable enable
using System;
using System.Globalization;
using Newtonsoft.Json;
using System.Linq;
using HockeyGM.Match.Upkeep;
using Newtonsoft.Json.Linq;

namespace HockeyGM.Game
{
    /// <summary>A version of the game on its GitHub page. No Unity in here; <see cref="UpdateCheck"/> has that.</summary>
    public sealed class Release
    {
        /// <summary>The only place a release's page may be.</summary>
        public const string Home = "https://github.com/Shiver6AM/HockeyManager/";

        public readonly string Version, Page;
        /// <summary>What's new in it, as its page says.</summary>
        public string Notes { get; private set; } = "";
        /// <summary>It has what the game needs to update itself (<see cref="File"/>).</summary>
        public bool Whole { get; private set; }
        private readonly string _tag;
        private const int MostNotes = 4000;

        private Release(string tag, string page) => (_tag, Version, Page) = (tag, tag.TrimStart('v', 'V'), page);

        /// <summary>Where a file of it is.</summary>
        public string File(string name) => $"{Home}releases/download/{_tag}/{name}";

        /// <summary>A tag that's a version's.</summary>
        public static bool Named(string tag) => Numbers(tag) != null;

        /// <summary>A release by its tag ("v0.31.0") and its page's address, or null if either isn't what it should be.</summary>
        public static Release? Of(string? tag, string? page)
        {
            if (Numbers(tag) == null || !Uri.TryCreate(page, UriKind.Absolute, out var u)) return null;
            // (As the browser will read it, with any ".." worked out.)
            return u.AbsoluteUri.StartsWith(Home, StringComparison.Ordinal) ? new Release(tag!.Trim(), u.AbsoluteUri) : null;
        }

        /// <summary>GitHub's answer about the latest release, or null if it makes no sense or isn't out yet.</summary>
        /// <param name="early">One that's only out to be tried will do.</param>
        public static Release? Read(string json, bool early = false)
        {
            try
            {
                var o = JObject.Parse(json);
                if (True(o["draft"]) || (True(o["prerelease"]) && !early) || Of(Words(o["tag_name"]), Words(o["html_url"])) is not { } r) return null;
                var notes = (Words(o["body"]) ?? "").Replace("\r", "").Trim();
                r.Notes = notes.Length > MostNotes ? notes.Substring(0, MostNotes) : notes;
                var files = (o["assets"] as JArray)?.OfType<JObject>().Select(a => Words(a["name"])).ToList();
                r.Whole = files != null && files.Contains(Manifest.ListName) && files.Contains(Manifest.PackName);
                return r;
            }
            catch (JsonException)
            {
                return null;
            }

            static bool True(JToken? t) => t?.Type == JTokenType.Boolean && (bool)t;
            static string? Words(JToken? t) => t?.Type == JTokenType.String ? (string?)t : null;
        }

        /// <summary>Newer than the version given: 0.10.0 is newer than 0.9.1, and 1.0 is the same as 1.0.0.</summary>
        public bool NewerThan(string version)
        {
            if (Numbers(Version) is not { } a || Numbers(version) is not { } b) return false;
            for (var i = 0; i < a.Length; i++)
                if (a[i] != b[i]) return a[i] > b[i];
            return false;
        }

        /// <summary>A version's numbers, always four; null if it isn't two to four numbers with dots between.</summary>
        private static int[]? Numbers(string? version)
        {
            var s = (version ?? "").Trim();
            if (s.StartsWith("v", StringComparison.OrdinalIgnoreCase)) s = s.Substring(1);
            var parts = s.Split('.');
            if (parts.Length < 2 || parts.Length > 4) return null;
            var n = new int[4];
            for (var i = 0; i < parts.Length; i++)
                if (!int.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out n[i])) return null;
            return n;
        }
    }
}
