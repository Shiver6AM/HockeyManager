#nullable enable
using System;
using System.Collections;
using System.IO;
using HockeyGM.Match;
using HockeyGM.Match.Maths;
using HockeyGM.Match.View;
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
            QualitySettings.vSyncCount = 0; // measure the game, not the screen
            Application.logMessageReceived += (text, _, type) =>
            {
                if (type == LogType.Error || type == LogType.Exception) _errors += text + "\n";
            };
            StartCoroutine(Check(app, dir));
        }

        /// <summary>Skates back and forth and across, so the pictures show cuts and stops.</summary>
        private static PadState Hands()
        {
            var way = new[] { new Vec2(1, 0), new Vec2(0, 1), new Vec2(0, -1), new Vec2(-1, 0) };
            return new PadState { Move = way[(int)(Time.time / 0.9f) % way.Length] };
        }

        private IEnumerator Check(MatchApp app, string dir)
        {
            Directory.CreateDirectory(dir);
            app.RecordTo = dir;
            yield return new WaitForSeconds(1);
            ScreenCapture.CaptureScreenshot(Path.Combine(dir, "menu.png"));
            yield return new WaitForSeconds(1);
            app.Hands = Hands;
            app.StartLive(practice: false);
            var frames = Time.frameCount;
            yield return new WaitForSeconds(12);
            var fps = (Time.frameCount - frames) / 12f;
            foreach (GameView view in Enum.GetValues(typeof(GameView)))
            {
                app.View = view;
                for (var k = 0; k < 4; k++)
                {
                    yield return new WaitForSeconds(0.45f);
                    ScreenCapture.CaptureScreenshot(Path.Combine(dir, $"live-{view}-{k}.png"));
                }
            }
            yield return new WaitForSeconds(1);
            app.View = GameView.Overhead;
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
