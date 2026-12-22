#nullable enable
using System;
using System.Collections;
using System.IO;
using HockeyGM.Match;
using HockeyGM.Match.Maths;
using HockeyGM.Match.View;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UIElements;

namespace HockeyGM.Game
{
    /// <summary>
    /// Checks a standalone build by itself: `HockeyGM.exe -smoke &lt;dir&gt;` clicks through the menus with a pretend
    /// mouse, takes pictures of every screen, a live game and its replay, writes result.txt, and quits.
    /// </summary>
    public sealed class SmokeCheck : MonoBehaviour
    {
        private string _errors = "";
        private MatchApp _app = null!;
        private GameUi _ui = null!;
        private string _dir = "";

        public static bool Asked(out string dir)
        {
            var args = Environment.GetCommandLineArgs();
            var i = Array.IndexOf(args, "-smoke");
            dir = i >= 0 && i + 1 < args.Length ? args[i + 1] : "";
            return dir != "";
        }

        public void Run(MatchApp app, GameUi ui, string dir)
        {
            (_app, _ui, _dir) = (app, ui, dir);
            Application.runInBackground = true;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            QualitySettings.vSyncCount = 0; // measure the game, not the screen
            Application.logMessageReceived += (text, _, type) =>
            {
                if (type == LogType.Error || type == LogType.Exception) _errors += text + "\n";
            };
            StartCoroutine(Check());
        }

        /// <summary>Skates back and forth and across, so the pictures show cuts and stops.</summary>
        private static PadState Hands()
        {
            var way = new[] { new Vec2(1, 0), new Vec2(0, 1), new Vec2(0, -1), new Vec2(-1, 0) };
            return new PadState { Move = way[(int)(Time.time / 0.9f) % way.Length] };
        }

        private IEnumerator Picture(string name)
        {
            yield return new WaitForSeconds(0.4f);
            ScreenCapture.CaptureScreenshot(Path.Combine(_dir, name + ".png"));
            yield return null;
            yield return null;
        }

        /// <summary>Move the pretend mouse onto a button and click it, the way a person would.</summary>
        private IEnumerator Click(string button)
        {
            var b = _ui.Root.Q<Button>(button);
            if (b == null)
            {
                _errors += $"no \"{button}\" button on {_ui.Screens.Open}\n";
                yield break;
            }
            var c = b.worldBound.center;
            var panel = _ui.Root.panel.visualTree.worldBound;
            var at = new Vector2(c.x / panel.width * Screen.width, (1 - c.y / panel.height) * Screen.height);
            var mouse = Mouse.current ?? InputSystem.AddDevice<Mouse>();
            foreach (var down in new[] { false, true, false })
            {
                InputSystem.QueueStateEvent(mouse, new MouseState { position = at }.WithButton(UnityEngine.InputSystem.LowLevel.MouseButton.Left, down));
                yield return null;
                yield return null;
            }
        }

        private void Expect(bool ok, string what)
        {
            if (!ok) _errors += $"expected {what}, but {_ui.Screens.Open} is open and the app is in {_app.Current}\n";
        }

        private IEnumerator Check()
        {
            Directory.CreateDirectory(_dir);
            _app.RecordTo = _dir;
            yield return new WaitForSeconds(4);
            yield return Picture("menu");
            foreach (var page in new[] { "Settings", "Controls" })
            {
                yield return Click(page);
                Expect(_ui.Screens.Open.ToString() == page, page);
                yield return Picture("menu-" + page.ToLowerInvariant());
                yield return Click("Back");
                Expect(_ui.Screens.Open == Screens.Page.Main, "the main menu");
            }
            yield return Click("Play a game");
            Expect(_ui.Screens.Open == Screens.Page.Matchup, "the matchup");
            yield return Picture("menu-matchup");
            _app.Hands = Hands;
            yield return Click("Drop the puck");
            Expect(_ui.Screens.Open == Screens.Page.None && _app.Current == MatchApp.Mode.Live, "a live game");
            var frames = Time.frameCount;
            yield return new WaitForSeconds(12);
            var fps = (Time.frameCount - frames) / 12f;
            foreach (GameView view in Enum.GetValues(typeof(GameView)))
            {
                _app.View = view;
                for (var k = 0; k < 3; k++) yield return Picture($"live-{view}-{k}");
            }
            _app.View = GameView.Overhead;

            // Pause: the game holds still, the box score opens, and play goes on after.
            _ui.Screens.Escape();
            yield return null;
            var tick = _app.Match?.Tick ?? -1;
            yield return Picture("pause");
            Expect(_app.Match?.Tick == tick, "the game to hold still while paused");
            yield return Click("Box score");
            yield return Picture("box");
            yield return Click("Back");
            yield return Click("Resume");
            yield return new WaitForSeconds(0.5f);
            Expect(_app.Match?.Tick > tick, "play to go on after the pause");

            // Hurry to the end of the period, then the game's.
            Time.timeScale = 1;
            for (var periods = 0; periods < 12 && _app.Match != null && !_app.Match.IsOver; periods++)
            {
                for (var n = 0; !_app.PeriodOver && !_app.Match.IsOver; n++)
                {
                    _app.Hurry(1500);
                    if (n % 4 == 0) yield return null;
                }
                yield return new WaitForSeconds(0.3f);
                if (_app.PeriodOver && periods == 0) yield return Picture("intermission");
                if (_app.PeriodOver) yield return Click("Next period");
            }
            var ticks = _app.Match?.Tick ?? 0;
            var score = _app.Match == null ? "" : $"{_app.Match.Setup.Away.Abbr} {_app.Match.Away.Score} at {_app.Match.Setup.Home.Abbr} {_app.Match.Home.Score}";
            yield return new WaitForSeconds(4);
            Expect(_ui.Screens.Open == Screens.Page.Final, "the final box score");
            yield return Picture("final");
            yield return Click("Watch the replay");
            Expect(_app.Current == MatchApp.Mode.Replay, "the replay");
            _app.ScrubTo(ticks * 0.6);
            yield return new WaitForSeconds(2);
            yield return Picture("replay");
            yield return Click("Exit");
            Expect(_app.Current == MatchApp.Mode.Menu && _ui.Screens.Open == Screens.Page.Main, "the main menu after the replay");
            yield return new WaitForSeconds(0.5f);
            File.WriteAllText(Path.Combine(_dir, "result.txt"),
                $"core {CoreInfo.Version}, {ticks} live ticks, {score}, {fps:0} frames a second\nerrors: {(_errors == "" ? "none" : _errors)}\n");
            Application.Quit();
        }
    }
}
