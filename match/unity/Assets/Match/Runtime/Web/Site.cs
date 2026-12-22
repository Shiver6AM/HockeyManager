#nullable enable
using System;
using System.IO;
#if UNITY_WEBGL && !UNITY_EDITOR
using System.Runtime.InteropServices;
#endif
using UnityEngine;

namespace HockeyGM.Game
{
    /// <summary>
    /// The website around the match when it runs in a browser: which league it was opened from, and the few things
    /// only the page can do (Plugins/Site.jslib, and packages/web/public/ice). On the desktop there's no site and none of
    /// this does anything.
    /// </summary>
    public sealed class Site
    {
        /// <summary>The website's address, without a path.</summary>
        public string Origin = "";
        /// <summary>The league it was opened from, or empty: then it opens at the menu.</summary>
        public string LeagueId = "";
        /// <summary>Open at the menu all the same: to practise, or for a game that doesn't count.</summary>
        public bool Menu;

        /// <summary>The site this is running in, or null outside a browser.</summary>
        public static Site? Here { get; private set; }

        /// <summary>
        /// Read a page's address, like https://site/ice/index.html?league=lg_1. What doesn't make sense is left out; the
        /// server decides what you may play in any case.
        /// </summary>
        public static Site? Read(string url)
        {
            if (!Uri.TryCreate(url, UriKind.Absolute, out var u) || (u.Scheme != "https" && u.Scheme != "http")) return null;
            var s = new Site { Origin = u.GetLeftPart(UriPartial.Authority) };
            foreach (var part in u.Query.TrimStart('?').Split('&'))
            {
                var at = part.IndexOf('=');
                if (at < 1) continue;
                if (part.Substring(0, at) == "menu") s.Menu = true;
                if (part.Substring(0, at) != "league") continue;
                var value = Uri.UnescapeDataString(part.Substring(at + 1));
                if (value.Length <= 64) s.LeagueId = value;
            }
            return s;
        }

        /// <summary>Where files that should last are kept. In a browser that's a folder it saves for the site, whatever the page's address.</summary>
        public static string Lasting => Here == null ? Application.persistentDataPath : "/idbfs/hockeygm";
        /// <summary>Where recordings go. A browser keeps them only while the page is open: they'd fill its storage.</summary>
        public static string Recordings => Path.Combine(Here == null ? Application.persistentDataPath : Application.temporaryCachePath, "games");

#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")] private static extern void HgmSave();
        [DllImport("__Internal")] private static extern void HgmLeave();
        [DllImport("__Internal")] private static extern void HgmBusy(int busy);

        public static void Arrive() => Here = Read(Application.absoluteURL);
        /// <summary>Have the browser keep the files written so far.</summary>
        public static void Save() => HgmSave();
        /// <summary>Back to the league's page.</summary>
        public static void Leave() => HgmLeave();
        /// <summary>While a game that counts is on, the page asks before it closes.</summary>
        public static void Busy(bool busy) => HgmBusy(busy ? 1 : 0);
#else
        public static void Arrive()
        {
        }

        public static void Save()
        {
        }

        public static void Leave()
        {
        }

        public static void Busy(bool busy)
        {
        }
#endif
    }
}
