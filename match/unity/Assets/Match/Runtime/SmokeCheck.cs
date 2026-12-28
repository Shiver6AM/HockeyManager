#nullable enable
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HockeyGM.Match;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Sim;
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
        private string _errors = "", _offStick = "no";
        private float _slowest;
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

        private static string? Argument(string name)
        {
            var args = Environment.GetCommandLineArgs();
            var i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }

        /// <summary>
        /// Play a league's game on a real website: -smoke dir -league address -code code. Signs in, plays the first
        /// game it's offered to the end, and sees the result taken.
        /// </summary>
        private IEnumerator League(string website, string code)
        {
            Directory.CreateDirectory(_dir);
            _app.RecordTo = _dir;
            yield return new WaitForSeconds(2);
            yield return Click("Friends' leagues");
            Expect(_ui.Screens.Open == Screens.Page.League, "the league screen");
            yield return Picture("league-sign-in");
            _ui.Root.Q<TextField>("website").value = website;
            _ui.Root.Q<TextField>("code").value = code;
            yield return Click("Sign in");
            for (var t = 0f; t < 60 && _ui.Root.Q<Button>("Play it") == null && _ui.Root.Q<Button>("Start over") == null && !Trouble(); t += Time.unscaledDeltaTime) yield return null;
            yield return Picture("league-games");
            if (!Trouble())
            {
                yield return Click(_ui.Root.Q<Button>("Play it") != null ? "Play it" : "Start over");
                for (var t = 0f; t < 60 && _app.League == null && !Trouble(); t += Time.unscaledDeltaTime) yield return null;
            }
            Expect(_app.League != null && _app.Current == MatchApp.Mode.Live, "the league's game");
            if (_app.League != null)
            {
                _app.Hands = Hands;
                yield return new WaitForSeconds(6);
                yield return Picture("league-live");
                for (var n = 0; n < 5000 && _app.Match is { IsOver: false }; n++)
                {
                    _app.Hurry(1500);
                    _app.Continue();
                    if (n % 4 == 0) yield return null;
                }
                yield return new WaitForSeconds(5);
                Expect(_ui.Screens.Open == Screens.Page.Final, "the final box score");
                for (var t = 0f; t < 30 && _ui.Account.Waiting().Count > 0 && !_ui.Account.Trouble; t += Time.unscaledDeltaTime) yield return null;
                yield return Picture("league-final");
            }
            var m = _app.Match;
            var note = _ui.Account.Note != "" ? _ui.Account.Note : _ui.Root.Q<Label>(className: "league-note")?.text;
            File.WriteAllText(Path.Combine(_dir, "result.txt"),
                $"{(m == null ? "" : $"{m.Setup.Away.Abbr} {m.Away.Score} at {m.Setup.Home.Abbr} {m.Home.Score}, on {m.Setup.Difficulty}")}\n{note}\nerrors: {(_errors == "" ? "none" : _errors)}\n");
            Application.Quit();

            bool Trouble() => _ui.Root.Q<Label>(className: "trouble") != null;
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
                if (type != LogType.Exception) return;
                // The check itself may have stopped: say so rather than wait for ever.
                File.WriteAllText(Path.Combine(_dir, "result.txt"), $"stopped by an exception\n{_errors}");
                Application.Quit(1);
            };
            StartCoroutine(Array.IndexOf(Environment.GetCommandLineArgs(), "-levels") >= 0 ? Levels() : Argument("-league") is { } website ? League(website, Argument("-code") ?? "") : Check());
        }

        /// <summary>Skates back and forth and across, so the pictures show cuts and stops.</summary>
        private PadState Hands()
        {
            // At a faceoff he pulls it back, going for it as the puck lands.
            if (_app.Match is { Phase: MatchPhase.Faceoff } m) return new PadState { Move = m.DrawStick(_app.You, DrawMove.Pull), Pass = m.Draw.Ticks + 1 >= m.Draw.LandTick };
            // His goalie stays home with it.
            if (_app.Match is { Puck: { Carrier: >= 0 } } on && on.Players[on.Puck.Carrier].IsGoalie) return default;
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

        private Mouse? _mouse;
        private int _away;

        /// <summary>A mouse of its own, with the real ones off and focus ignored: whoever is at the computer can carry on using it.</summary>
        private static Mouse PretendMouse()
        {
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            foreach (var d in InputSystem.devices.ToArray()) if (d is Mouse) InputSystem.DisableDevice(d);
            var mouse = InputSystem.AddDevice<Mouse>("Pretend mouse");
            mouse.MakeCurrent();
            return mouse;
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
            if (b.GetFirstAncestorOfType<ScrollView>() is { } scroll)
            {
                scroll.ScrollTo(b);
                yield return null;
                yield return null;
            }
            if (!Application.isFocused)
            {
                // Somebody is using another window, and the interface doesn't look at the mouse then: press it directly.
                _away++;
                using (var e = NavigationSubmitEvent.GetPooled())
                {
                    e.target = b;
                    b.SendEvent(e);
                }
                yield return new WaitForSecondsRealtime(0.15f);
                yield break;
            }
            // A screen that has only just opened isn't laid out yet: wait for the button to be somewhere, with nothing over it.
            VisualElement? Under() => b.worldBound.width > 0 ? b.panel?.Pick(b.worldBound.center) : null;
            bool Ready() => b.enabledInHierarchy && Under() is { } top && (top == b || b.Contains(top));
            for (var t = 0f; t < 2 && !Ready(); t += Time.unscaledDeltaTime)
            {
                yield return null;
                b = _ui.Root.Q<Button>(button) ?? b;
            }
            if (!Ready()) _errors += $"\"{button}\" can't be clicked: {(Under() is { } over ? $"{over.GetType().Name} {over.name} is over it" : "it isn't on the screen")}\n";
            var c = b.worldBound.center;
            var panel = _ui.Root.panel.visualTree.worldBound;
            var at = new Vector2(c.x / panel.width * Screen.width, (1 - c.y / panel.height) * Screen.height);
            var mouse = _mouse ??= PretendMouse();
            foreach (var down in new[] { false, true, false })
            {
                InputSystem.QueueStateEvent(mouse, new MouseState { position = at }.WithButton(UnityEngine.InputSystem.LowLevel.MouseButton.Left, down));
                // As long as a finger takes, not two frames: at 900 a second those can be over before the interface looks.
                yield return new WaitForSecondsRealtime(0.03f);
                yield return null;
            }
        }

        private Gamepad? _pad;
        private string Focused => (_ui.Root.focusController?.focusedElement as VisualElement)?.name ?? "";

        /// <summary>Push the pretend gamepad's sticks and buttons this way for a while, and let go.</summary>
        private IEnumerator Push(GamepadState state, float seconds = 0.08f)
        {
            InputSystem.QueueStateEvent(_pad!, state);
            yield return new WaitForSecondsRealtime(seconds);
            yield return null;
            InputSystem.QueueStateEvent(_pad!, new GamepadState());
            yield return new WaitForSecondsRealtime(0.08f);
            yield return null;
        }

        private IEnumerator Tap(GamepadButton button)
        {
            yield return Push(new GamepadState().WithButton(button));
            if (Application.isFocused) yield break;
            // Somebody is using another window: the interface doesn't look at the gamepad then, so tell it.
            var at = _ui.Root.focusController?.focusedElement as VisualElement;
            var way = button switch
            {
                GamepadButton.DpadUp => NavigationMoveEvent.Direction.Up,
                GamepadButton.DpadDown => NavigationMoveEvent.Direction.Down,
                GamepadButton.DpadLeft => NavigationMoveEvent.Direction.Left,
                GamepadButton.DpadRight => NavigationMoveEvent.Direction.Right,
                _ => NavigationMoveEvent.Direction.None,
            };
            if (at == null || (way == NavigationMoveEvent.Direction.None && button != GamepadButton.South)) yield break;
            _away++;
            using (EventBase e = way == NavigationMoveEvent.Direction.None ? NavigationSubmitEvent.GetPooled() : NavigationMoveEvent.GetPooled(way))
            {
                e.target = at;
                at.SendEvent(e);
            }
            yield return new WaitForSecondsRealtime(0.1f);
        }

        /// <summary>Step to a button with the d-pad, and press it with A.</summary>
        private IEnumerator Choose(string button, GamepadButton way = GamepadButton.DpadDown)
        {
            for (var n = 0; n < 16 && Focused != button; n++) yield return Tap(way);
            if (Focused == button) yield return Tap(GamepadButton.South);
            else _errors += $"the gamepad never got to \"{button}\" on {_ui.Screens.Open}: it's on \"{Focused}\"\n";
        }

        /// <summary>Into a game, through a faceoff and a few shifts, and out again without touching the mouse.</summary>
        private IEnumerator ByGamepad()
        {
            foreach (var d in InputSystem.devices.ToArray()) if (d is Gamepad) InputSystem.DisableDevice(d);
            _pad = InputSystem.AddDevice<Gamepad>("Pretend gamepad");
            _pad.MakeCurrent();
            yield return Tap(GamepadButton.DpadDown);
            Expect(Device.Pad, "the gamepad to be noticed");
            yield return Picture("pad-menu");
            yield return Choose("Controls");
            Expect(_ui.Screens.Open == Screens.Page.Controls, "the controls, by gamepad");
            yield return Picture("pad-controls");
            yield return Tap(GamepadButton.East);
            Expect(_ui.Screens.Open == Screens.Page.Main && Focused == "Controls", $"B to go back to where it was (it's on {Focused})");
            // The team editor: pick the logo's top layer up, move it, put it down, take it back, and leave.
            yield return Choose("Design a team", GamepadButton.DpadUp);
            var studio = _ui.Screens.Studio;
            Expect(studio != null, "the team editor, by gamepad");
            if (studio != null)
            {
                yield return Tap(GamepadButton.LeftShoulder);
                yield return Tap(GamepadButton.LeftShoulder);
                yield return Tap(GamepadButton.South);
                Expect(studio.Holding, "a layer to be picked up");
                var top = studio.Design.Logo[studio.Design.Logo.Count - 1];
                var x = top.X;
                InputSystem.QueueStateEvent(_pad, new GamepadState { leftStick = new Vector2(1, 0) });
                yield return new WaitForSeconds(0.4f);
                InputSystem.QueueStateEvent(_pad, new GamepadState());
                yield return null;
                yield return null;
                Expect(top.X > x + 3, $"the stick to move it (from {x} to {top.X})");
                yield return Picture("pad-design");
                yield return Tap(GamepadButton.East);
                Expect(!studio.Holding && _ui.Screens.Studio == studio, "B to put it down first");
                yield return Tap(GamepadButton.West);
                Expect(Math.Abs(studio.Design.Logo[studio.Design.Logo.Count - 1].X - x) < 0.01, "X to undo it");
                yield return Tap(GamepadButton.East);
                Expect(_ui.Screens.Open == Screens.Page.Main, "B to leave the team editor");
            }
            // The animation studio: looked at and stepped through, never changed, as what's done there is kept.
            yield return Choose("Animation studio");
            var shots = _ui.Screens.MoveStudio;
            Expect(shots != null, "the animation studio, by gamepad");
            if (shots != null)
            {
                yield return new WaitForSeconds(0.3f);
                var at = shots.Desk.At;
                yield return Tap(GamepadButton.RightShoulder);
                Expect(shots.Desk.At > at, "the bumper to go on a frame");
                yield return Picture("pad-shots");
                yield return Tap(GamepadButton.East);
                Expect(_ui.Screens.Open == Screens.Page.Main, "B to leave the animation studio");
            }
            yield return Choose("Play a game", GamepadButton.DpadUp);
            Expect(_ui.Screens.Open == Screens.Page.Matchup, "the matchup, by gamepad");
            for (var n = 0; n < 8 && !Focused.EndsWith(" min"); n++) yield return Tap(GamepadButton.DpadUp);
            var was = Focused;
            yield return Tap(GamepadButton.DpadRight);
            Expect(Focused != was && Focused.EndsWith(" min"), $"right to change the periods (from {was} to {Focused})");
            yield return Picture("pad-matchup");
            yield return Choose("Drop the puck");
            Expect(_app.Current == MatchApp.Mode.Live, "a live game, by gamepad");
            yield return new WaitForSeconds(0.6f);
            yield return Tap(GamepadButton.South);
            Expect(!_app.Opening, "A to skip the opening");
            yield return new WaitForSeconds(0.2f);
            ScreenCapture.CaptureScreenshot(Path.Combine(_dir, "pad-faceoff.png"));
            // The right stick, away from the net he attacks, as the puck lands: that's a pull back.
            for (var t = 0f; t < 5 && _app.Match is { } m && m.Phase == MatchPhase.Faceoff && m.Draw.Ticks < m.Draw.LandTick - 1; t += Time.deltaTime) yield return null;
            yield return Push(new GamepadState { rightStick = new Vector2(0, -1) }, 0.2f);
            Expect(_app.Match?.Draw.Home.Timing > 0.5 && _app.Match.Draw.Home.Pick == DrawMove.Pull, $"the right stick to take the draw (it was {_app.Match?.Draw.Home.Timing:0.00}, {_app.Match?.Draw.Home.Pick})");
            // Up the ice, a hit, a pass, a switch and a shot: back and up on the right stick, with the puck, is a slap shot.
            int carried = 0, slapped = 0;
            for (var k = 0; k < 8 && _app.Match is { IsOver: false }; k++)
            {
                yield return Push(new GamepadState { leftStick = new Vector2(k % 3 - 1, 1) }, 0.6f);
                yield return Push(new GamepadState { leftStick = new Vector2(0, 1), rightTrigger = 1 }, 0.15f);
                yield return Push(new GamepadState { leftStick = new Vector2(0, 1), rightStick = new Vector2(0, -1) }, 0.35f);
                var mine = Mine();
                yield return Push(new GamepadState { leftStick = new Vector2(0, 1), rightStick = new Vector2(0, 1) }, 0.1f);
                if (!mine) continue;
                carried++;
                if (_app.Match is { } now && _app.Controlled >= 0 && (now.Players[_app.Controlled].Action == ActionKind.SlapShot || !Mine())) slapped++;
            }
            yield return Picture("pad-live");
            Expect(slapped >= carried - 1, $"back and up on the right stick to shoot (it did {slapped} times of {carried})");
            _offStick = $"{slapped} of {carried}";
            yield return Tap(GamepadButton.Start);
            Expect(_ui.Screens.Open == Screens.Page.Pause, "the pause menu, by gamepad");
            yield return Picture("pad-pause");
            yield return Tap(GamepadButton.East);
            Expect(_ui.Screens.Open == Screens.Page.None && !_app.Paused, "B to go back to the game");
            InputSystem.RemoveDevice(_pad);
            yield return null;
            yield return null;
            Expect(_ui.Screens.Open == Screens.Page.Pause && !Device.Pad, "the game to stop when the gamepad is unplugged");
            yield return Click("Leave the game");
            Expect(_ui.Screens.Open == Screens.Page.Main, "the main menu after the gamepad's game");
        }

        /// <summary>A league of one's own: made, a team taken over, looked round, moved on, and thrown away again.</summary>
        private IEnumerator Manage()
        {
            IEnumerator Until(Func<bool> done, string what, float most = 60)
            {
                for (var t = 0f; t < most && !done(); t += Time.unscaledDeltaTime) yield return null;
                Expect(done(), what);
                yield return new WaitForSecondsRealtime(0.4f);
            }
            Gm.LeagueView? Season() => _ui.Screens.Season;
            yield return Click("Leagues");
            Expect(_ui.Screens.Open == Screens.Page.Leagues, "the leagues");
            yield return Click("New league");
            yield return Click("Make the league");
            yield return Until(() => _ui.Root.Q<Button>("pick HAL") != null, "a choice of team in the new league");
            yield return Picture("gm-choose");
            yield return Click("pick HAL");
            yield return Until(() => _ui.Root.Q<Button>("Manage this team") != null, "the team's page");
            yield return Click("Manage this team");
            yield return Until(() => Season()?.Overview?.MyTeam != null && Season()!.Page is Gm.HomeScreen, "the home page of a team of one's own");
            yield return Picture("gm-home");
            yield return Click("Sim 1 day");
            yield return Until(() => Season()!.Overview!.Day > 0 && Season()!.League.Progress is not { Running: true }, "a day to be played");
            yield return Click("My team");
            yield return Until(() => _ui.Root.Q<Button>("Contracts") != null, "the team's players");
            var size = Prefs.TextSize;
            for (var i = 0; i < Prefs.TextNames.Length; i++)
            {
                Prefs.TextSize = i;
                yield return Picture($"gm-team-{i}");
            }
            Prefs.TextSize = size;
            yield return new WaitForSecondsRealtime(0.4f); // (the tables fit themselves to it)
            var best = _ui.Root.Query<Button>(className: "opens").ToList().FirstOrDefault(b => b.ClassListContains("first"));
            Expect(best != null, "a player to press");
            if (best != null) yield return Click(best.name);
            yield return Until(() => Season()!.Page is Gm.PlayerScreen && _ui.Root.Q<Button>("player after") != null, "the player's page");
            yield return Picture("gm-player");
            _ui.Screens.Escape();
            yield return Click("Leave league");
            Expect(_ui.Screens.Open == Screens.Page.Leagues, "the leagues again");
            string Named(string start) => _ui.Root.Query<Button>().ToList().FirstOrDefault(b => b.name.StartsWith(start, StringComparison.Ordinal))?.name ?? start;
            yield return Until(() => Named("open ") != "open ", "the league to be kept");
            yield return Picture("gm-leagues");
            yield return Click(Named("ask to delete "));
            yield return Click(Named("delete "));
            yield return Until(() => Named("open ") == "open ", "the league to be gone");
            yield return Click("Back");
            Expect(_ui.Screens.Open == Screens.Page.Main, "the main menu after the leagues");
        }

        private bool Mine() => _app.Match is { Phase: MatchPhase.Play } m && _app.Controlled >= 0 && m.Puck.Carrier == _app.Controlled;

        private void Expect(bool ok, string what)
        {
            if (!ok) _errors += $"expected {what}, but {_ui.Screens.Open} is open and the app is in {_app.Current}\n";
        }

        /// <summary>Drag the pretend mouse over an element, from and to parts of its width and height.</summary>
        private IEnumerator Drag(VisualElement e, Vector2 from, Vector2 to)
        {
            var (r, panel) = (e.worldBound, _ui.Root.panel.visualTree.worldBound);
            Vector2 At(Vector2 p) => new Vector2((r.x + p.x * r.width) / panel.width * Screen.width, (1 - (r.y + p.y * r.height) / panel.height) * Screen.height);
            var mouse = _mouse ??= PretendMouse();
            for (var i = -1; i <= 7; i++)
            {
                var at = At(Vector2.Lerp(from, to, Mathf.Clamp01(i / 5f)));
                InputSystem.QueueStateEvent(mouse, new MouseState { position = at }.WithButton(UnityEngine.InputSystem.LowLevel.MouseButton.Left, i >= 0 && i < 7));
                yield return null;
                yield return null;
            }
        }

        /// <summary>Make a logo and a jersey the way a person would, and see that the team wears them.</summary>
        private IEnumerator Design()
        {
            yield return Click("Design a team");
            var studio = _ui.Screens.Studio;
            Expect(studio != null, "the team editor");
            if (studio == null) yield break;
            yield return Picture("design-kits");
            yield return Click("Logo");
            yield return Click("Clear all");
            yield return Click("Shape");
            yield return Picture("design-library");
            yield return Click("Heater shield");
            yield return Drag(_ui.Root.Q("canvas"), new Vector2(0.5f, 0.5f), new Vector2(0.505f, 0.62f));
            var l = studio.Design.Logo[0];
            Expect(l.X == 50 && Math.Abs(l.Y - 62) < 1.5, $"the shield to move down the middle (it's at {l.X}, {l.Y})");
            l.Bend = 70;
            yield return Click("Fill Fade");
            yield return Click("Shape");
            yield return Click("Wolf head");
            yield return Click("Letters");
            yield return Picture("design-logo");
            Expect(studio.Design.Logo.Count == 3, "three layers");
            yield return Click("Undo");
            Expect(studio.Design.Logo.Count == 2, "undo to take the letters away");
            yield return Click("Redo");
            yield return Click("Home");
            foreach (var part in Studio.PartNames)
            {
                yield return Click(part);
                if (part == "Jersey pattern") yield return Click("Diamonds");
                if (part == "Jersey art")
                {
                    yield return Click("Shape");
                    yield return Click("Lightning bolt");
                }
                if (part == "Mask art")
                {
                    Expect(_ui.Root.Q<Button>("Picture") != null, "a button to bring in a picture");
                    var svg = Path.Combine(_dir, "flames.svg");
                    File.WriteAllText(svg, "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 120 80\"><linearGradient id=\"g\" x2=\"0\" y2=\"1\"><stop stop-color=\"#ffe14d\"/><stop offset=\".5\" stop-color=\"#ff7a00\"/><stop offset=\"1\" stop-color=\"#c81e00\"/></linearGradient>"
                        + "<path fill=\"url(#g)\" stroke=\"#101820\" stroke-width=\"3\" d=\"M5 78C0 45 20 45 18 15 32 25 34 40 34 50 44 40 44 20 40 4 62 14 66 34 62 52 74 46 78 30 76 18 92 30 94 44 88 56 98 54 102 46 104 38 116 52 118 66 112 78Z\"/></svg>");
                    studio.Import(svg);
                    var png = Path.Combine(_dir, "ring.png");
                    var ring = new HockeyGM.Match.Design.Raster(300, 300);
                    ring.Draw(new HockeyGM.Match.Design.Artist(Designs.Parts, new[] { "#ffffff" }).Logo(new[] { new HockeyGM.Match.Contract.DesignLayer { Shape = "ring", X = 50, Y = 50, W = 90, H = 90, Fill = HockeyGM.Match.Contract.DesignFill.Solid("0") } }), 0, 0, 300, 300);
                    File.WriteAllBytes(png, Pictures.Encode(ring));
                    studio.Import(png);
                    var two = studio.Design.Home.Goalie.Mask.Layers!;
                    Expect(two.Count == 2 && two[0].W > two[0].H && two[1].W == two[1].H, "two pictures on the mask");
                    two[0].Mirror = true;
                    (two[0].X, two[0].Y, two[1].Y) = (22, 20, 14);
                    studio.Import(Path.Combine(_dir, "result.txt")); // not a picture: it says so, and nothing changes
                    Expect(two.Count == 2, "still two pictures");
                    yield return new WaitForSeconds(0.5f);
                }
                yield return Picture("design-" + part.ToLowerInvariant().Replace(",", "").Replace(' ', '-'));
            }
            yield return Click("palette 0");
            yield return Picture("design-mixer");
            // Drag a slider and look for the longest frame: painting must not hold the editor up.
            yield return Click("Jersey stripes");
            yield return Drag(_ui.Root.Q(className: "studio").Q<Dial>().Q(className: "dial-track"), new Vector2(0.1f, 0.5f), new Vector2(0.6f, 0.5f));
            for (var t = 0f; t < 1.2f; t += Time.unscaledDeltaTime)
            {
                yield return null;
                _slowest = Mathf.Max(_slowest, Time.unscaledDeltaTime * 1000);
            }
            // And one of the men who wear it.
            yield return Click("Players");
            var man = _ui.Root.Query<Button>(className: "man").ToList();
            Expect(man.Count > 15, "the team's players in the editor");
            if (man.Count > 1) yield return Click(man[1].name);
            var looks = _ui.Root.Q<LookEditor>();
            Expect(looks != null, "a player's looks");
            var chosen = "";
            if (looks != null)
            {
                foreach (LookEditor.Tab tab in Enum.GetValues(typeof(LookEditor.Tab)))
                {
                    looks.Show(tab);
                    yield return new WaitForSeconds(1.2f); // (the small pictures are taken one at a time)
                    yield return Picture("design-looks-" + tab.ToString().ToLowerInvariant());
                }
                yield return Click("Randomize");
                chosen = looks.Look.Write();
                yield return Picture("design-looks-random");
            }
            var team = studio.Team.Abbr; // (it opens on the team he plays as)
            yield return Click("Done");
            Expect(Teams.Load().All.Single(t => t.Abbr == team).Players.Any(p => p.Look == chosen), "the look to be kept");
            Expect(_ui.Screens.Open == Screens.Page.Main, "the main menu after the team editor");
            Expect(Designs.Saved(team)?.Logo.Count == 3, "the design to be kept");
        }

        /// <summary>How fast a game is drawn at each graphics level, and what it looks like: -smoke dir -levels. Under a minute.</summary>
        private IEnumerator Levels()
        {
            Directory.CreateDirectory(_dir);
            yield return new WaitForSeconds(4);
            _app.Hands = Hands;
            _ui.Screens.Play(practice: false);
            for (var t = 0f; t < 12 && _app.Opening; t += Time.deltaTime) yield return null;
            var said = $"{SystemInfo.graphicsDeviceName}, {Screen.width} by {Screen.height}\n";
            // (In short turns, in no order: a card with less to do slows its own clock, and its times are longer for it.)
            var (frames, card, timings) = (new int[3], new List<double>[] { new List<double>(), new List<double>(), new List<double>() }, new FrameTiming[1]);
            var (dice, spent) = (new System.Random(3), new float[3]);
            for (var n = 0; n < 93; n++)
            {
                var level = n < 3 ? n : dice.Next(3);
                Quality.Told = level;
                Quality.Apply();
                for (var k = 0; k < 8; k++) yield return null;
                for (var t = 0f; t < 0.25f; t += Time.unscaledDeltaTime, spent[level] += Time.unscaledDeltaTime, frames[level]++)
                {
                    FrameTimingManager.CaptureFrameTimings();
                    if (FrameTimingManager.GetLatestTimings(1, timings) > 0 && timings[0].gpuFrameTime > 0) card[level].Add(timings[0].gpuFrameTime);
                    yield return null;
                }
                if (n < 3) yield return Picture("level-" + Quality.Names[level].ToLowerInvariant());
            }
            for (var i = 0; i < 3; i++) said += $"{Quality.Names[i]}: {frames[i] / spent[i]:0} frames a second{(card[i].Count > 0 ? $", {card[i].OrderBy(x => x).ElementAt(card[i].Count / 2):0.00} ms on the graphics card" : "")}\n"; // (that only in a development build)
            File.WriteAllText(Path.Combine(_dir, "result.txt"), said + $"errors: {(_errors == "" ? "none" : _errors)}\n");
            Application.Quit();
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
            yield return ByGamepad();
            yield return Manage();
            yield return Design();
            yield return Click("Play a game");
            Expect(_ui.Screens.Open == Screens.Page.Matchup, "the matchup");
            yield return Picture("menu-matchup");
            _app.Hands = Hands;
            _app.EveningOf = 0;
            yield return Click("Drop the puck");
            Expect(_ui.Screens.Open == Screens.Page.None && _app.Current == MatchApp.Mode.Live, "a live game");
            Expect(_app.Evening is { Parts: > 5 }, "the whole of the pre-game show");
            // (A look at each part of it, then on to the next.)
            while (_app.Evening is { Over: false } show && show.Now != PreGame.Part.Faceoff)
            {
                var part = show.Now;
                yield return new WaitForSeconds(1.6f);
                yield return Picture($"evening-{(int)part}-{part}");
                if (_app.Evening == show && show.Now == part) show.Next();
            }
            _app.EveningOf = null;
            yield return null;
            Expect(_app.Opening && _ui.Hud.ShowsCard, "the game to open with its card");
            yield return new WaitForSeconds(1);
            yield return Picture("opening-0");
            yield return new WaitForSeconds(2.5f);
            yield return Picture("opening-1");
            for (var t = 0f; t < 5 && _app.Opening; t += Time.deltaTime) yield return null;
            Expect(!_app.Opening, "the opening to end");
            for (var t = 0f; t < 4 && _app.Match is { } first && first.Draw.Ticks < first.Draw.DropTick - 5; t += Time.deltaTime) yield return null;
            ScreenCapture.CaptureScreenshot(Path.Combine(_dir, "faceoff-0.png"));
            for (var t = 0f; t < 4 && _app.Match is { } first && first.Draw.Ticks < first.Draw.DropTick + 16; t += Time.deltaTime) yield return null;
            ScreenCapture.CaptureScreenshot(Path.Combine(_dir, "faceoff-1.png"));
            yield return Picture("faceoff-2");
            Expect(_app.Match?.Draw.Home.Timing > 0.8, "your draw to be on time");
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

            // Play on to a goal, and see it again.
            var seen = 0;
            for (var n = 0; n < 1500 && seen < 2; n++)
            {
                var over = _app.Match is not { IsOver: false };
                if (over && !_app.ReplayComing) break;
                // An overtime winner is shown too, a moment after the game has stopped.
                for (var t = 0f; over && t < 3 && !_app.Replaying; t += Time.deltaTime) yield return null;
                if (over ? _app.Replaying : _app.Hurry(300, forGoals: true))
                {
                    for (var k = 0; k < 6 && _app.Replaying; k++)
                    {
                        yield return new WaitForSeconds(0.7f);
                        yield return Picture($"goal-{seen}-{k}");
                    }
                    for (var t = 0f; t < 12 && _app.Replaying; t += Time.deltaTime) yield return null;
                    Expect(!_app.Replaying, "the goal's replay to end");
                    seen++;
                }
                if (_app.PeriodOver)
                {
                    _app.Continue();
                    _ui.Screens.Close();
                }
                if (n % 4 == 0) yield return null;
            }
            Expect(seen > 0 || _app.Match?.GoalEvents.Count == 0, "a goal shown again");
            Expect(_app.Booth is { Ready: > 20, Started: > 50 }, $"sounds ({_app.Booth?.Ready} ready, {_app.Booth?.Started} played)");
            for (var t = 0f; t < 2; t += Time.deltaTime)
            {
                if (_ui.Screens.Open == Screens.Page.Intermission) _app.Continue();
                yield return null;
            }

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
                $"core {CoreInfo.Version}, {ticks} live ticks, {score}, {fps:0} frames a second, {_offStick} slap shots off the right stick, {_app.Booth?.Started} sounds played, {_slowest:0} ms at most for a frame while a uniform is painted, {_away} buttons pressed with the window in the background\nerrors: {(_errors == "" ? "none" : _errors)}\n");
            Application.Quit();
        }
    }
}
