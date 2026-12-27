#nullable enable
using System;
using System.Collections;
using System.Globalization;
using HockeyGM.Match;
using UnityEngine;
using UnityEngine.Networking;

namespace HockeyGM.Game
{
    /// <summary>
    /// Asks GitHub, at most once a day, if there's a newer version of the game; the main menu says so. It never downloads anything,
    /// and says nothing if there's no answer. Only the Windows build does this.
    /// </summary>
    public sealed class UpdateCheck : MonoBehaviour
    {
        private const string Latest = "https://api.github.com/repos/Shiver6AM/HockeyManager/releases/latest";
        private const int TimeoutSeconds = 8;

        private static Release? _found;

        /// <summary>A version newer than this one, or null. (Settable for tests.)</summary>
        public static Release? Newer
        {
            get => Prefs.Updates ? _found : null;
            set => _found = value;
        }

        public static void Begin(GameObject on)
        {
            if (Application.platform == RuntimePlatform.WindowsPlayer && !Application.isBatchMode && Prefs.Updates) on.AddComponent<UpdateCheck>();
        }

        private IEnumerator Start()
        {
            Offer(Release.Remembered(Prefs.UpdateFound));
            var today = DateTime.UtcNow.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            if (Prefs.UpdateDay == today) yield break;
            Prefs.UpdateDay = today;
            using var web = UnityWebRequest.Get(Latest);
            web.timeout = TimeoutSeconds;
            web.redirectLimit = 0;
            web.SetRequestHeader("Accept", "application/vnd.github+json");
            yield return web.SendWebRequest();
            if (web.responseCode != 200 && web.responseCode != 404) yield break; // (404: nothing has been released)
            var latest = web.responseCode == 200 ? Release.Read(web.downloadHandler.text ?? "") : null;
            Prefs.UpdateFound = latest?.ToString() ?? "";
            Offer(latest);
        }

        private static void Offer(Release? latest) => _found = latest?.NewerThan(CoreInfo.Version) == true ? latest : null;
    }
}
