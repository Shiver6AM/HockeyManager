#nullable enable
using System;
using System.IO;
using HockeyGM.Match;
using UnityEngine;

namespace HockeyGM.Game
{
    /// <summary>Has <see cref="CrashLog"/> listen to the Windows build's log, from before the first scene. Nothing it writes is ever sent.</summary>
    public static class Crashes
    {
        private static CrashLog? _log;

        public static string Folder => Path.Combine(Application.persistentDataPath, "crashes");

        /// <summary>What's on screen, for the next report.</summary>
        public static string Where
        {
            set
            {
                if (_log != null) _log.Where = value;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Listen()
        {
            if (Application.platform != RuntimePlatform.WindowsPlayer || _log != null) return;
            // (All asked for now: the log is heard on other threads, where Unity won't say.)
            var about = $"Game: {CoreInfo.Version} (Unity {Application.unityVersion})\n" +
                $"Windows: {SystemInfo.operatingSystem}\n" +
                $"Graphics: {SystemInfo.graphicsDeviceName}, {SystemInfo.graphicsMemorySize} MB, {SystemInfo.graphicsDeviceVersion}\n" +
                $"Computer: {SystemInfo.processorType}, {SystemInfo.systemMemorySize} MB\n";
            // (A build checking itself keeps its own with its pictures.)
            _log = new CrashLog(SmokeCheck.Asked(out var dir) ? Path.Combine(dir, "crashes") : Folder, about);
            Application.logMessageReceivedThreaded += Hear;
        }

        private static void Hear(string message, string stack, LogType type) =>
            _log?.Hear(message, stack, type.ToString(), type is LogType.Exception or LogType.Error or LogType.Assert);

        /// <summary>Show the folder in Windows, empty or not.</summary>
        public static void Show()
        {
            try
            {
                Directory.CreateDirectory(Folder);
                Application.OpenURL(new Uri(Folder).AbsoluteUri); // (the path has a space in it)
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Debug.LogWarning($"Can't open the crash folder: {e.Message}");
            }
        }
    }
}
