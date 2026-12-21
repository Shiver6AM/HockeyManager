#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HockeyGM.Match;
using HockeyGM.Match.AI;
using HockeyGM.Match.Contract;
using HockeyGM.Match.Recording;
using HockeyGM.Match.Scripted;
using HockeyGM.Match.Sim;
using HockeyGM.Match.View;
using UnityEngine;
using UnityEngine.InputSystem;
using CoreMatch = HockeyGM.Match.Sim.Match;

namespace HockeyGM.Game
{
    /// <summary>Reads the gamepad (or keyboard) into a <see cref="PadState"/>, keeping presses that fall between ticks.</summary>
    public sealed class PadReader
    {
        private PadState _latched;

        /// <summary>Call every frame.</summary>
        public void Sample()
        {
            var now = Raw();
            _latched.Shoot |= now.Shoot;
            _latched.Pass |= now.Pass;
            _latched.Saucer |= now.Saucer;
            _latched.Check |= now.Check;
            _latched.Poke |= now.Poke;
            _latched.Lift |= now.Lift;
            _latched.Block |= now.Block;
            SwitchPressed |= now.Switch;
        }

        public bool SwitchPressed;

        /// <summary>The state for one tick: sticks as they are now, buttons held now or pressed since the last tick.</summary>
        public PadState Take(Transform camera)
        {
            var now = Raw();
            var s = new PadState
            {
                Move = Coords.StickToRink(now.Stick, camera),
                Backskate = now.Backskate,
                Shoot = now.Shoot || _latched.Shoot,
                Pass = now.Pass || _latched.Pass,
                Saucer = now.Saucer || _latched.Saucer,
                Check = now.Check || _latched.Check,
                Poke = now.Poke || _latched.Poke,
                Lift = now.Lift || _latched.Lift,
                Block = now.Block || _latched.Block,
            };
            _latched = default;
            return s;
        }

        private struct RawPad
        {
            public Vector2 Stick;
            public bool Shoot, Pass, Saucer, Check, Poke, Lift, Block, Backskate, Switch;
        }

        /// <summary>
        /// Gamepad: left stick skate, right trigger shoot (hold for a slap shot), A pass, Y saucer pass,
        /// B body check, X poke check, left bumper stick lift, d-pad down block, left trigger skate
        /// backward, right bumper switch player. Keyboard: WASD / arrows, Space, E, R, F, Q, C, B,
        /// Left Shift, Tab.
        /// </summary>
        private static RawPad Raw()
        {
            var r = new RawPad();
            var pad = Gamepad.current;
            if (pad != null)
            {
                r.Stick = pad.leftStick.ReadValue();
                r.Shoot = pad.rightTrigger.ReadValue() > 0.4f;
                r.Pass = pad.buttonSouth.isPressed;
                r.Saucer = pad.buttonNorth.isPressed;
                r.Check = pad.buttonEast.isPressed;
                r.Poke = pad.buttonWest.isPressed;
                r.Lift = pad.leftShoulder.isPressed;
                r.Block = pad.dpad.down.isPressed;
                r.Backskate = pad.leftTrigger.ReadValue() > 0.4f;
                r.Switch = pad.rightShoulder.wasPressedThisFrame;
            }
            var kb = Keyboard.current;
            if (kb != null)
            {
                var k = Vector2.zero;
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed) k.y += 1;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed) k.y -= 1;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) k.x += 1;
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) k.x -= 1;
                if (k.sqrMagnitude > 0) r.Stick = k.normalized;
                r.Shoot |= kb.spaceKey.isPressed;
                r.Pass |= kb.eKey.isPressed;
                r.Saucer |= kb.rKey.isPressed;
                r.Check |= kb.fKey.isPressed;
                r.Poke |= kb.qKey.isPressed;
                r.Lift |= kb.cKey.isPressed;
                r.Block |= kb.bKey.isPressed;
                r.Backskate |= kb.leftShiftKey.isPressed;
                r.Switch |= kb.tabKey.wasPressedThisFrame;
            }
            return r;
        }
    }

    /// <summary>
    /// The stage 4 gray-box app: a rink, the match drawn from the core, the broadcast and free
    /// cameras, the debug overlay, and three modes: live practice (you, your teammates standing
    /// still, empty nets), a live game (everyone else wanders), and the replay viewer for harness
    /// recordings.
    /// </summary>
    public sealed class MatchApp : MonoBehaviour
    {
        public enum Mode
        {
            Menu,
            Live,
            Replay,
        }

        [Tooltip("A MatchSetup JSON file; empty uses match/fixtures/game-243.setup.json.")]
        public string SetupPath = "";
        [Tooltip("A recording (.hgmr) from `npm run match -- play`, for the replay viewer.")]
        public string RecordingPath = "";

        public Mode Current { get; private set; } = Mode.Menu;
        public CoreMatch? Match { get; private set; }
        public int Controlled { get; private set; } = -1;
        private int _released = -1;
        public string Status { get; private set; } = "";

        private RinkView? _rink;
        private MatchView? _view;
        private Camera _camera = null!;
        private BroadcastCamera _broadcast = null!;
        private FreeCamera _free = null!;
        private DebugOverlay _overlay = null!;
        private readonly MatchFrame _prev = new MatchFrame();
        private readonly MatchFrame _curr = new MatchFrame();
        private double _accumulator;

        private readonly PadReader _reader = new PadReader();
        private PadControl _pad = new PadControl();
        private TeamAI? _ai;

        private ReplayCursor? _cursor;
        private double _replayTick;
        private bool _paused;
        private float _speed = 1f;

        private void Awake()
        {
            _rink = RinkView.Build(transform);
            if (FindAnyObjectByType<Light>() == null)
            {
                var sun = new GameObject("Sun").AddComponent<Light>();
                sun.type = LightType.Directional;
                sun.intensity = 1.1f;
                sun.transform.rotation = Quaternion.Euler(60, 30, 0);
                sun.transform.SetParent(transform, false);
            }
            var cam = Camera.main;
            if (cam == null)
            {
                cam = new GameObject("Main Camera").AddComponent<Camera>();
                cam.tag = "MainCamera";
            }
            _camera = cam;
            _camera.nearClipPlane = 0.1f;
            _camera.farClipPlane = 400f;
            _camera.clearFlags = CameraClearFlags.SolidColor;
            _camera.backgroundColor = new Color(0.12f, 0.13f, 0.16f);
            // Not `??`: a missing component is Unity's fake null in the editor.
            _broadcast = cam.TryGetComponent<BroadcastCamera>(out var b) ? b : cam.gameObject.AddComponent<BroadcastCamera>();
            _free = cam.TryGetComponent<FreeCamera>(out var fc) ? fc : cam.gameObject.AddComponent<FreeCamera>();
            _free.enabled = false;
            _broadcast.Snap(Vector3.zero);
            _overlay = new GameObject("Debug overlay").AddComponent<DebugOverlay>();
            _overlay.transform.SetParent(transform, false);
            if (string.IsNullOrEmpty(RecordingPath)) RecordingPath = Path.Combine(Path.GetTempPath(), "hgm", "game-243.hgmr");
        }

        // ------------------------------------------------------------------ files

        /// <summary>match/fixtures, found from the Unity project (match/unity) or from StreamingAssets in a build.</summary>
        public static string FixturesDir()
        {
            var fromProject = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "fixtures"));
            return Directory.Exists(fromProject) ? fromProject : Path.Combine(Application.streamingAssetsPath, "fixtures");
        }

        private MatchSetup LoadSetup()
        {
            var path = string.IsNullOrEmpty(SetupPath) ? Path.Combine(FixturesDir(), "game-243.setup.json") : SetupPath;
            return ContractJson.ReadSetup(File.ReadAllText(path));
        }

        // ------------------------------------------------------------------ modes

        /// <summary>
        /// Start a live game. Practice: empty nets, your team wins every draw, nobody changes, and
        /// everyone else stands still, so you can carry, pass and score. Otherwise the others wander.
        /// </summary>
        public void StartLive(bool practice)
        {
            Stop();
            var setup = LoadSetup();
            var options = practice ? new MatchOptions { EmptyNets = true, NoShiftChanges = true, HomeWinsFaceoffs = true } : MatchOptions.Default;
            Match = new CoreMatch(setup, options);
            _ai = practice ? null : new TeamAI(Match);
            _pad = new PadControl();
            Controlled = -1;
            Show(Match);
            _overlay.Source = _ai;
            Current = Mode.Live;
            Status = practice ? "Practice: carry the puck, pass, score on the empty net" : "Live game: the team AI plays everyone but you (F1 shows roles)";
        }

        public void StartReplay(string path)
        {
            Stop();
            try
            {
                using var f = File.OpenRead(path);
                var bytes = new MemoryStream();
                f.CopyTo(bytes);
                bytes.Position = 0;
                _cursor = new ReplayCursor(bytes);
            }
            catch (Exception e)
            {
                Status = $"Can't open {path}: {e.Message}";
                return;
            }
            Match = _cursor.Match;
            Controlled = -1;
            _replayTick = 0;
            _paused = false;
            Show(Match);
            Current = Mode.Replay;
            Status = $"Replay: {Path.GetFileName(path)} ({_cursor.TickCount / CoreInfo.TickRate / 60} min of ticks, core {_cursor.CoreVersion})";
        }

        public void Stop()
        {
            if (_view != null) Destroy(_view.gameObject);
            _view = null;
            Match = null;
            _cursor = null;
            _ai = null;
            _overlay.Source = null;
            Current = Mode.Menu;
        }

        private void Show(CoreMatch m)
        {
            _view = MatchView.Build(m, transform);
            _curr.Capture(m);
            _prev.CopyFrom(_curr);
            _accumulator = 0;
            _overlay.Show(m, _camera);
            _broadcast.Snap(Coords.ToUnity(m.Puck.Position));
        }

        // ------------------------------------------------------------------ the loop

        private void Update()
        {
            var kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.f1Key.wasPressedThisFrame) _overlay.Visible = !_overlay.Visible;
                if (kb.f2Key.wasPressedThisFrame) _free.enabled = !_free.enabled;
                if (kb.escapeKey.wasPressedThisFrame) Stop();
            }
            _reader.Sample();
            var alpha = 1f;
            switch (Current)
            {
                case Mode.Live:
                    alpha = LiveUpdate(Time.deltaTime);
                    break;
                case Mode.Replay:
                    alpha = ReplayUpdate(Time.deltaTime);
                    break;
            }
            if (_view != null && Match != null)
            {
                _view.Apply(_prev, _curr, alpha, Controlled, _camera);
                if (!_free.enabled)
                {
                    var skaters = Match.Players.Where(p => p.OnIce && !p.IsGoalie).Select(p => Coords.ToUnity(p.Position));
                    _broadcast.Track(_view.Puck.position, BroadcastCamera.Spread(_view.Puck.position, skaters), Time.deltaTime);
                }
            }
        }

        /// <summary>Run the core at its own 60 Hz, however fast Unity draws, and say how far into the next tick we are.</summary>
        private float LiveUpdate(float dt)
        {
            var m = Match!;
            _accumulator += Math.Min(dt, 0.25);
            while (_accumulator >= CoreInfo.Dt && !m.IsOver)
            {
                _accumulator -= CoreInfo.Dt;
                StepLive(m);
            }
            if (m.IsOver) Status = $"Final: {m.Setup.Home.Abbr} {m.Home.Score}, {m.Setup.Away.Abbr} {m.Away.Score}";
            return (float)(_accumulator / CoreInfo.Dt);
        }

        /// <summary>One live tick: the controlled skater from the pad, the others from the wander bot (or nothing).</summary>
        public void StepLive(CoreMatch m, PadState? forced = null)
        {
            PickControlled(m, _reader.SwitchPressed);
            _reader.SwitchPressed = false;
            var input = new TickInput();
            _ai?.SetHuman(Side.Home, Controlled);
            _ai?.Produce(m, input);
            if (_released >= 0 && _released != Controlled) input.SetIntent(_released, SkaterIntent.Idle);
            _released = -1;
            if (Controlled >= 0)
            {
                var state = forced ?? _reader.Take(_camera.transform);
                input.SetIntent(Controlled, _pad.Produce(m, Controlled, state));
            }
            _prev.CopyFrom(_curr);
            m.Step(input);
            _curr.Capture(m);
        }

        /// <summary>
        /// You play the home side. Control goes to whoever on your team gets the puck (so a pass hands
        /// you the receiver), or on a switch press to your skater nearest the puck.
        /// </summary>
        private void PickControlled(CoreMatch m, bool switchNow)
        {
            var carrier = m.Puck.Carrier >= 0 ? m.Players[m.Puck.Carrier] : null;
            if (carrier != null && carrier.Side == Side.Home && !carrier.IsGoalie && carrier.Index != Controlled)
            {
                SetControlled(carrier.Index);
                return;
            }
            var current = Controlled >= 0 ? m.Players[Controlled] : null;
            if (switchNow || current == null || !current.OnIce)
            {
                var near = m.Players.Where(p => p.OnIce && p.Side == Side.Home && !p.IsGoalie && (!switchNow || p.Index != Controlled))
                    .OrderBy(p => (p.Position - m.Puck.Position.XY).Length).FirstOrDefault();
                if (near != null) SetControlled(near.Index);
            }
        }

        private void SetControlled(int index)
        {
            if (index == Controlled) return;
            // The skater you leave stops: intents last until replaced, so he'd skate on otherwise.
            _released = Controlled;
            Controlled = index;
            _pad = new PadControl();
        }

        private float ReplayUpdate(float dt)
        {
            var c = _cursor!;
            if (!_paused) _replayTick = Math.Min(c.TickCount, _replayTick + dt * CoreInfo.TickRate * _speed);
            var whole = (int)Math.Floor(_replayTick);
            var next = Math.Min(c.TickCount, whole + 1);
            try
            {
                if (c.Tick != next)
                {
                    if (next - c.Tick > 0 && next - c.Tick <= 4)
                    {
                        // Playing forward: step and keep the last two frames.
                        while (c.Tick < next)
                        {
                            _prev.CopyFrom(_curr);
                            c.Step();
                            _curr.Capture(c.Match);
                        }
                    }
                    else
                    {
                        // A jump: seek, then capture the two ticks either side.
                        c.Seek(Math.Max(0, next - 1));
                        _prev.Capture(c.Match);
                        c.Seek(next);
                        _curr.Capture(c.Match);
                    }
                }
            }
            catch (ReplayMismatchException e)
            {
                Status = e.Message;
                _paused = true;
            }
            return next == whole ? 1f : (float)(_replayTick - whole);
        }

        /// <summary>Jump the replay to a tick (the scrub bar uses this).</summary>
        public void ScrubTo(double tick) => _replayTick = Math.Max(0, Math.Min(_cursor?.TickCount ?? 0, tick));

        // ------------------------------------------------------------------ on-screen

        private void OnGUI()
        {
            GUILayout.BeginArea(new Rect(10, 10, 520, Screen.height - 20));
            if (Match != null)
            {
                var f = _curr;
                GUILayout.Label($"{Match.Setup.Away.Abbr} {f.AwayScore}  @  {Match.Setup.Home.Abbr} {f.HomeScore}    P{f.Period}  {f.ClockLeft / 60}:{f.ClockLeft % 60:00}    {f.Phase}{(f.Stoppage != StoppageReason.None && f.Phase == MatchPhase.Stoppage ? $" ({f.Stoppage})" : "")}");
                if (Controlled >= 0) GUILayout.Label($"You: {MatchView.Label(Match.Players[Controlled].Setup)} ({Match.Players[Controlled].Setup.Pos})");
            }
            if (Status.Length > 0) GUILayout.Label(Status);
            switch (Current)
            {
                case Mode.Menu:
                    if (GUILayout.Button("Live: practice (empty nets)")) StartLive(true);
                    if (GUILayout.Button("Live: game against the team AI")) StartLive(false);
                    GUILayout.Label("Recording (.hgmr) from `npm run match -- play <setup> --out <dir>`:");
                    RecordingPath = GUILayout.TextField(RecordingPath);
#if UNITY_EDITOR
                    if (GUILayout.Button("Browse..."))
                    {
                        var picked = UnityEditor.EditorUtility.OpenFilePanel("Match recording", Path.GetDirectoryName(RecordingPath) ?? "", "hgmr");
                        if (!string.IsNullOrEmpty(picked)) RecordingPath = picked;
                    }
#endif
                    if (GUILayout.Button("Open replay")) StartReplay(RecordingPath);
                    break;
                case Mode.Live:
                    GUILayout.Label("Pad: stick skate, RT shoot (hold = slap), A pass, Y saucer, B check, X poke, LB lift, LT backward, RB switch");
                    GUILayout.Label("Keys: WASD, Space shoot, E pass, R saucer, F check, Q poke, C lift, Shift backward, Tab switch");
                    break;
                case Mode.Replay when _cursor != null:
                    GUILayout.BeginHorizontal();
                    if (GUILayout.Button(_paused ? "Play" : "Pause", GUILayout.Width(70))) _paused = !_paused;
                    foreach (var s in new[] { 0.25f, 1f, 4f, 16f })
                        if (GUILayout.Button($"{s}x", GUILayout.Width(50))) _speed = s;
                    GUILayout.EndHorizontal();
                    var t = GUILayout.HorizontalSlider((float)_replayTick, 0, _cursor.TickCount, GUILayout.Width(500));
                    if (Math.Abs(t - _replayTick) > 1) ScrubTo(t);
                    GUILayout.Label($"Tick {(int)_replayTick} / {_cursor.TickCount}");
                    break;
            }
            GUILayout.Label("F1 overlay, F2 free camera (WASD, Q/E, right mouse), Esc menu");
            GUILayout.EndArea();
        }
    }
}
