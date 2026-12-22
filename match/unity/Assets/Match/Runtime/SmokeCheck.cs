#nullable enable
using System;
using System.Collections;
using System.IO;
using HockeyGM.Match;
using UnityEngine;

namespace HockeyGM.Game
{
    /// <summary>
    /// Checks a standalone build by itself: `HockeyGM.exe -smoke &lt;dir&gt;` takes pictures of the menu, a
    /// live game and its replay, writes result.txt, and quits.
    /// </summary>
    public sealed class SmokeCheck : MonoBehaviour
    {
        private string _errors = "";

        public static bool Asked(out string dir)
        {
            var args = Environment.GetCommandLineArgs();
            var i = Array.IndexOf(args, "-smoke");
            dir = i >= 0 && i + 1 < args.Length ? args[i + 1] : "";
            return dir != "";
        }

        public void Run(MatchApp app, string dir)
        {
            Application.runInBackground = true;
            Application.logMessageReceived += (text, _, type) =>
            {
                if (type == LogType.Error || type == LogType.Exception) _errors += text + "\n";
            };
            StartCoroutine(Check(app, dir));
        }

        private IEnumerator Check(MatchApp app, string dir)
        {
            Directory.CreateDirectory(dir);
            app.RecordTo = dir;
            yield return new WaitForSeconds(1);
            ScreenCapture.CaptureScreenshot(Path.Combine(dir, "menu.png"));
            yield return new WaitForSeconds(1);
            app.StartLive(practice: false);
            var frames = Time.frameCount;
            yield return new WaitForSeconds(12);
            var fps = (Time.frameCount - frames) / 12f;
            ScreenCapture.CaptureScreenshot(Path.Combine(dir, "live.png"));
            yield return new WaitForSeconds(1);
            var ticks = app.Match?.Tick ?? 0;
            app.Stop();
            app.StartReplay(app.RecordingPath);
            app.ScrubTo(ticks * 0.6);
            yield return new WaitForSeconds(2);
            ScreenCapture.CaptureScreenshot(Path.Combine(dir, "replay.png"));
            yield return new WaitForSeconds(1);
            File.WriteAllText(Path.Combine(dir, "result.txt"),
                $"core {CoreInfo.Version}, {ticks} live ticks, {fps:0} frames a second, replay: {app.Status}\nerrors: {(_errors == "" ? "none" : _errors)}\n");
            Application.Quit();
        }
    }
}
