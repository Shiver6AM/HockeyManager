#nullable enable
using System;
using System.Globalization;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace HockeyGM.Game
{
    /// <summary>A version of the game on its GitHub page. No Unity in here; <see cref="UpdateCheck"/> has that.</summary>
    public sealed class Release
    {
        /// <summary>The only place a release's page may be.</summary>
        public const string Home = "https://github.com/Shiver6AM/HockeyManager/";

        public readonly string Version, Page;

        private Release(string version, string page) => (Version, Page) = (version, page);

        /// <summary>A release by its tag ("v0.31.0") and its page's address, or null if either isn't what it should be.</summary>
        public static Release? Of(string? tag, string? page)
        {
            if (Numbers(tag) == null || !Uri.TryCreate(page, UriKind.Absolute, out var u)) return null;
            // (As the browser will read it, with any ".." worked out.)
            return u.AbsoluteUri.StartsWith(Home, StringComparison.Ordinal) ? new Release(tag!.Trim().TrimStart('v', 'V'), u.AbsoluteUri) : null;
        }

        /// <summary>GitHub's answer about the latest release, or null if it makes no sense or isn't out yet.</summary>
        public static Release? Read(string json)
        {
            try
            {
                var o = JObject.Parse(json);
                return True(o["draft"]) || True(o["prerelease"]) ? null : Of(Words(o["tag_name"]), Words(o["html_url"]));
            }
            catch (JsonException)
            {
                return null;
            }

            static bool True(JToken? t) => t?.Type == JTokenType.Boolean && (bool)t;
            static string? Words(JToken? t) => t?.Type == JTokenType.String ? (string?)t : null;
        }

        /// <summary>As it's remembered between runs, and back.</summary>
        public override string ToString() => $"{Version} {Page}";

        public static Release? Remembered(string kept)
        {
            var at = kept.IndexOf(' ');
            return at < 0 ? null : Of(kept.Substring(0, at), kept.Substring(at + 1));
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
