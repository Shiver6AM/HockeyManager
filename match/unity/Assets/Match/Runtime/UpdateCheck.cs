#nullable enable
using System;
using System.Collections;
using HockeyGM.Match;
using UnityEngine;
using UnityEngine.Networking;

namespace HockeyGM.Game
{
    /// <summary>
    /// Asks GitHub if there's a newer version of the game when it starts, and again on the main menu if it's been a while; the menu says so.
    /// It downloads nothing (<see cref="Updater"/> does, once he presses that), and says nothing if there's no answer. Only the Windows build does this.
    /// </summary>
    public sealed class UpdateCheck : MonoBehaviour
    {
        private const string Releases = "https://api.github.com/repos/Shiver6AM/HockeyManager/releases/";
        private const int TimeoutSeconds = 8;
        /// <summary>No sooner than this again. (GitHub answers an address sixty times an hour.)</summary>
        private const float Again = 30 * 60;

        private static Release? _found;
        private static UpdateCheck? _here;
        private float _asked = float.NegativeInfinity;
        /// <summary>It was started to try an update (-update-to), so it's put in without being asked.</summary>
        public static bool AtOnce { get; private set; }

        /// <summary>A version newer than this one, or null. (Settable for tests.)</summary>
        public static Release? Newer
        {
            get => Prefs.Updates ? _found : null;
            set => _found = value;
        }

        public static void Begin(GameObject on)
        {
            if (Application.platform != RuntimePlatform.WindowsPlayer || Application.isBatchMode) return;
            _here = on.AddComponent<UpdateCheck>();
            AtMenu();
        }

        /// <summary>He's on the main menu, where it would be said.</summary>
        public static void AtMenu()
        {
            if (_here == null || !Prefs.Updates || _found != null || Time.realtimeSinceStartup - _here._asked < Again) return;
            _here._asked = Time.realtimeSinceStartup;
            _here.StartCoroutine(_here.Ask());
        }

        private IEnumerator Ask()
        {
            // (-update-to v1.2.3: a version that isn't out for everybody yet, to try updating to it.)
            var args = Environment.GetCommandLineArgs();
            var i = Array.IndexOf(args, "-update-to");
            var one = i >= 0 && i + 1 < args.Length && Release.Named(args[i + 1]) ? args[i + 1] : null;
            using var web = UnityWebRequest.Get(Releases + (one == null ? "latest" : "tags/" + one));
            web.timeout = TimeoutSeconds;
            web.redirectLimit = 0;
            web.SetRequestHeader("Accept", "application/vnd.github+json");
            yield return web.SendWebRequest();
            if (web.responseCode == 200 && Release.Read(web.downloadHandler.text ?? "", one != null) is { } latest && latest.NewerThan(CoreInfo.Version)) (_found, AtOnce) = (latest, one != null);
        }
    }
}
