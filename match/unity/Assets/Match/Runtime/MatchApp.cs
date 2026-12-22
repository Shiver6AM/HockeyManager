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
        [Tooltip("How well the other team thinks: rookie, pro, allstar or superstar.")]
        public string Level = "pro";
        [Tooltip("Minutes a period in a live game (a league game is 20).")]
        public int PeriodMinutes = 5;
        [Tooltip("A new seed for each live game, so no two are the same. Off for tests.")]
        public bool NewSeeds;
        [Tooltip("Where live games are recorded, for the replay viewer; empty for no recording.")]
        public string RecordTo = "";
        [Tooltip("A recording (.hgmr) from `npm run match -- play`, for the replay viewer.")]
        public string RecordingPath = "";

        public Mode Current { get; private set; } = Mode.Menu;
        public CoreMatch? Match { get; private set; }
        public int Controlled => Current == Mode.Live ? _person.Controlled : -1;
        public string Status { get; private set; } = "";

        /// <summary>How the game is filmed; remembered between runs.</summary>
        public GameView View
        {
            get => _broadcast.View;
            set
            {
                if (_broadcast.View == value) return;
                _broadcast.View = value;
                if (Application.isPlaying && Hands == null) PlayerPrefs.SetInt("view", (int)value);
                _broadcast.Snap(_view != null ? _view.Puck.position : Vector3.zero, Attack);
            }
        }

        private static readonly string[] ViewNames = { "Overhead", "Top-down", "Broadcast" };

        /// <summary>The way your team (the home side) attacks now, +1 or -1 along the rink.</summary>
        private int Attack => Match?.AttackSign(Side.Home) ?? 1;

        /// <summary>Stands in for your hands when a build checks itself.</summary>
        public Func<PadState>? Hands;

        private RinkView? _rink;
        private MatchView? _view;
        private Camera _camera = null!;
        private GameCamera _broadcast = null!;
        private FreeCamera _free = null!;
        private DebugOverlay _overlay = null!;
        private readonly MatchFrame _prev = new MatchFrame();
        private readonly MatchFrame _curr = new MatchFrame();
        private double _accumulator;

        private readonly PadReader _reader = new PadReader();
        private PadState _lastPad;
        private bool _help = true;

        /// <summary>The teammate a pass would go to now (ringed on the ice), or -1.</summary>
        public int PassTarget
        {
            get
            {
                if (Match == null || Current != Mode.Live || Controlled < 0 || Match.Puck.Carrier != Controlled) return -1;
                return PadControl.PassTarget(Match, Match.Players[Controlled], _lastPad.AimAt, _lastPad.Move);
            }
        }
        private PersonControl _person = new PersonControl(null, Side.Home);
        private TeamAI? _ai;
        private RecordingWriter? _recorder;
        private FileStream? _recordingStream;
        private string _recordingFile = "";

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
            _broadcast = cam.TryGetComponent<GameCamera>(out var b) ? b : cam.gameObject.AddComponent<GameCamera>();
            _free = cam.TryGetComponent<FreeCamera>(out var fc) ? fc : cam.gameObject.AddComponent<FreeCamera>();
            _free.enabled = false;
            if (Application.isPlaying)
            {
                _broadcast.View = (GameView)Mathf.Clamp(PlayerPrefs.GetInt("view", 0), 0, ViewNames.Length - 1);
                _broadcast.Zoom = Mathf.Clamp(PlayerPrefs.GetFloat("zoom", 1), GameCamera.MinZoom, GameCamera.MaxZoom);
            }
            _broadcast.Snap(Vector3.zero);
            _overlay = new GameObject("Debug overlay").AddComponent<DebugOverlay>();
            _overlay.transform.SetParent(transform, false);
            if (!Application.isEditor) _overlay.Visible = false; // F1 shows it
            if (Application.isPlaying)
            {
                NewSeeds = true;
                QualitySettings.vSyncCount = 1; // no faster than the screen can show
                RecordTo = Path.Combine(Application.persistentDataPath, "games");
            }
            if (Application.isPlaying && SmokeCheck.Asked(out var dir)) gameObject.AddComponent<SmokeCheck>().Run(this, dir);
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
        /// everyone else stands still, so you can carry, pass and score. Otherwise the team AI plays everyone
        /// else: the other team at <see cref="Level"/>, your teammates always at pro.
        /// </summary>
        public void StartLive(bool practice)
        {
            Stop();
            var setup = LoadSetup();
            setup.ControlledSide = "home";
            setup.Difficulty = Level;
            setup.Rules.PeriodSeconds = PeriodMinutes * 60;
            if (NewSeeds) setup.Seed = unchecked((uint)DateTime.UtcNow.Ticks);
            var options = practice ? new MatchOptions { EmptyNets = true, NoShiftChanges = true, HomeWinsFaceoffs = true } : MatchOptions.Default;
            Match = new CoreMatch(setup, options);
            _ai = practice ? null : new TeamAI(Match);
            _person = new PersonControl(_ai, Side.Home);
            if (!practice) StartRecording(setup);
            Show(Match);
            _overlay.Source = _ai;
            Current = Mode.Live;
            Status = practice ? "Practice: carry the puck, pass, score on the empty net" : $"Live game, {LevelNames[Math.Max(0, Array.IndexOf(Levels, Level))]}: the team AI plays everyone but you";
        }

        /// <summary>The levels in the contract's words, and as shown.</summary>
        public static readonly string[] Levels = Difficulty.All.Select(d => d.Name).ToArray();
        private static readonly string[] LevelNames = { "Rookie", "Pro", "All-Star", "Superstar" };
        private static readonly int[] PeriodChoices = { 3, 5, 10, 20 };

        /// <summary>Keep the game as a recording: inputs only, a few megabytes. A disk problem never stops the game.</summary>
        private void StartRecording(MatchSetup setup)
        {
            if (string.IsNullOrEmpty(RecordTo)) return;
            try
            {
                Directory.CreateDirectory(RecordTo);
                _recordingFile = Path.Combine(RecordTo, $"{DateTime.Now:yyyy-MM-dd HH.mm.ss} {setup.Difficulty}.hgmr");
                _recordingStream = File.Create(_recordingFile);
                _recorder = new RecordingWriter(_recordingStream, setup);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"Not recording this game: {e.Message}");
                _recorder = null;
            }
        }

        private void EndRecording()
        {
            if (_recorder == null) return;
            var r = _recorder;
            _recorder = null;
            try
            {
                if (Match != null) r.Finish(Match.StateHash());
                r.Dispose();
                _recordingStream?.Dispose();
                RecordingPath = _recordingFile;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"The recording wasn't finished: {e.Message}");
            }
        }

        private void OnDestroy() => EndRecording();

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
            _replayTick = 0;
            _paused = false;
            Show(Match);
            Current = Mode.Replay;
            Status = $"Replay: {Path.GetFileName(path)} ({_cursor.TickCount / CoreInfo.TickRate / 60} min of ticks, core {_cursor.CoreVersion})";
        }

        public void Stop()
        {
            EndRecording();
            if (_view != null)
            {
                if (Application.isPlaying) Destroy(_view.gameObject);
                else DestroyImmediate(_view.gameObject); // editor tests
            }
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
            _broadcast.Snap(Coords.ToUnity(m.Puck.Position), Attack);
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
                if (kb.hKey.wasPressedThisFrame) _help = !_help;
                if (kb.vKey.wasPressedThisFrame) View = (GameView)(((int)View + 1) % ViewNames.Length);
            }
            var wheel = Mouse.current?.scroll.ReadValue().y ?? 0;
            if (wheel != 0 && Current != Mode.Menu)
            {
                _broadcast.Zoom = Mathf.Clamp(_broadcast.Zoom * (wheel > 0 ? 0.92f : 1.08f), GameCamera.MinZoom, GameCamera.MaxZoom);
                PlayerPrefs.SetFloat("zoom", _broadcast.Zoom);
            }
            _reader.Sample(_camera);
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
                _view.Apply(_prev, _curr, alpha, Controlled, _camera, PassTarget, Current == Mode.Replay ? _paused ? 0 : Time.deltaTime * _speed : Time.deltaTime);
                if (!_free.enabled)
                {
                    var skaters = Match.Players.Where(p => p.OnIce && !p.IsGoalie).Select(p => Coords.ToUnity(p.Position));
                    // Follow the puck, leaning toward the skater you control so he stays in the picture.
                    var focus = _view.Puck.position;
                    if (Controlled >= 0 && Current == Mode.Live) focus = Vector3.Lerp(focus, _view.Player(Controlled).position, GameCamera.ControlledPull);
                    _broadcast.Track(focus, GameCamera.Spread(focus, skaters), Time.deltaTime, Attack);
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
                StepLive(m, Hands?.Invoke());
            }
            if (m.IsOver && _recorder != null) EndRecording();
            if (m.IsOver) Status = $"Final: {m.Setup.Home.Abbr} {m.Home.Score}, {m.Setup.Away.Abbr} {m.Away.Score}";
            return (float)(_accumulator / CoreInfo.Dt);
        }

        /// <summary>One live tick: the controlled skater from the pad, the others from the wander bot (or nothing).</summary>
        public void StepLive(CoreMatch m, PadState? forced = null)
        {
            _person.Choose(m, _reader.SwitchPressed);
            _reader.SwitchPressed = false;
            var input = new TickInput();
            var state = Controlled >= 0 ? forced ?? _reader.Take(_camera) : default;
            _lastPad = state;
            _person.Produce(m, state, input);
            _prev.CopyFrom(_curr);
            m.Step(input);
            _recorder?.WriteTick(input, m.StateHash());
            _curr.Capture(m);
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

        private GUIStyle? _big;

        /// <summary>The heads-up display: score, period and clock, strength, and who you are.</summary>
        private void Scoreboard(CoreMatch m)
        {
            var f = _curr;
            _big ??= new GUIStyle(GUI.skin.label) { fontSize = 20, fontStyle = FontStyle.Bold };
            var phase = f.Phase == MatchPhase.Stoppage && f.Stoppage != StoppageReason.None ? $"  ({f.Stoppage})" : f.Phase == MatchPhase.Play ? "" : $"  ({f.Phase})";
            GUILayout.Label($"{m.Setup.Away.Abbr} {f.AwayScore}  @  {m.Setup.Home.Abbr} {f.HomeScore}", _big);
            GUILayout.Label($"{Hud.Period(f.Period, m.InShootout)}  {Hud.Clock(f.ClockLeft)}{phase}", _big);
            GUILayout.Label(Hud.Strength(m, Side.Home));
            if (Controlled < 0 || Current != Mode.Live) return;
            var me = m.Players[Controlled];
            var line = $"You: {MatchView.Label(me.Setup)} ({me.Setup.Pos})";
            if (m.Puck.Carrier == Controlled)
            {
                line += "  with the puck";
                var to = PassTarget;
                line += to >= 0 ? $", pass to {MatchView.Label(m.Players[to].Setup)}" : _lastPad.AimAt != null ? ", pass into space" : "";
            }
            if (_person.Receiving) line += _person.OneTimerCalled ? "  ONE-TIMER" : "  pass coming (shoot: one-timer)";
            if (_reader.StickMode) line += "  [skill stick]";
            if (_person.Pad.ShootHeld > 0 && m.Puck.Carrier == Controlled)
                line += _person.Pad.ShootHeld >= PadControl.SlapHoldTicks ? "  SLAP SHOT ready" : $"  drawing back {_person.Pad.ShootHeld * 100 / PadControl.SlapHoldTicks}%";
            GUILayout.Label(line);
        }

        /// <summary>The skill stick, drawn bottom right: its circle and where the stick is in it.</summary>
        private void StickWidget(float width, float height)
        {
            if (Current != Mode.Live || !_reader.StickMode) return;
            const float size = 110f;
            var box = new Rect(width - size - 20, height - size - 20, size, size);
            GUI.Box(box, "");
            var c = box.center;
            var s = _reader.ScreenStick;
            var dot = new Rect(c.x + s.x * size / 2 - 6, c.y - s.y * size / 2 - 6, 12, 12);
            GUI.Box(new Rect(c.x - 2, c.y - 2, 4, 4), "");
            GUI.Box(dot, "");
            GUI.Label(new Rect(box.x, box.y - 20, size, 20), "stick");
        }

        private void OnGUI()
        {
            // Drawn for a 900-line window and scaled up from there, so it reads on a big screen.
            var scale = Math.Max(1f, Screen.height / 900f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1));
            StickWidget(Screen.width / scale, Screen.height / scale);
            // From above, the rink fills the middle of the screen: keep the words beside it.
            var beside = Current != Mode.Menu && View != GameView.Broadcast;
            GUILayout.BeginArea(new Rect(10, 10, beside ? Mathf.Clamp(Screen.width / scale / 2 - 530, 230, 520) : 520, Screen.height / scale - 20));
            if (Match != null) Scoreboard(Match);
            if (Status.Length > 0) GUILayout.Label(Status);
            switch (Current)
            {
                case Mode.Menu:
                    if (GUILayout.Button("Live: practice (empty nets)")) StartLive(true);
                    if (GUILayout.Button("Live: game against the team AI")) StartLive(false);
                    GUILayout.BeginHorizontal();
                    GUILayout.Label("Other team:", GUILayout.Width(90));
                    Level = Levels[GUILayout.Toolbar(Math.Max(0, Array.IndexOf(Levels, Level)), LevelNames)];
                    GUILayout.EndHorizontal();
                    GUILayout.BeginHorizontal();
                    GUILayout.Label("Periods:", GUILayout.Width(90));
                    PeriodMinutes = PeriodChoices[GUILayout.Toolbar(Math.Max(0, Array.IndexOf(PeriodChoices, PeriodMinutes)), PeriodChoices.Select(p => $"{p} min").ToArray())];
                    GUILayout.EndHorizontal();
                    GUILayout.BeginHorizontal();
                    GUILayout.Label("Camera:", GUILayout.Width(90));
                    View = (GameView)GUILayout.Toolbar((int)View, ViewNames);
                    GUILayout.EndHorizontal();
                    GUILayout.Label("Replay (your last live game, or a harness recording):");
                    RecordingPath = GUILayout.TextField(RecordingPath);
#if UNITY_EDITOR
                    if (GUILayout.Button("Browse..."))
                    {
                        var picked = UnityEditor.EditorUtility.OpenFilePanel("Match recording", Path.GetDirectoryName(RecordingPath) ?? "", "hgmr");
                        if (!string.IsNullOrEmpty(picked)) RecordingPath = picked;
                    }
#endif
                    if (GUILayout.Button("Open replay")) StartReplay(RecordingPath);
                    if (!Application.isEditor && GUILayout.Button("Quit")) Application.Quit();
                    break;
                case Mode.Live:
                    if (_help)
                    {
                        GUILayout.Label("Mouse: aim with the cursor. Left pass (hold: saucer; no puck: poke). Right shoot (hold: draw back, long hold slap; pass coming: one-timer).");
                        GUILayout.Label("Middle held: skill stick. Move the mouse to move the blade: sweep to deke, pull back then flick forward to shoot; no puck, a flick pokes.");
                        GUILayout.Label("Keys: WASD skate, Space check, Shift protect, Ctrl backward, Q call for it, E/Tab switch, C lift, B block, R saucer, F poke. H hides this.");
                        GUILayout.Label("Pad: left stick skate, right stick skill stick, RT shoot, A pass, B check, X poke, Y call, LB lift, L3 protect, LT backward, RB switch.");
                    }
                    break;
                case Mode.Replay when _cursor != null:
                    GUILayout.BeginHorizontal();
                    if (GUILayout.Button(_paused ? "Play" : "Pause", GUILayout.Width(70))) _paused = !_paused;
                    foreach (var s in new[] { 0.25f, 1f, 4f, 16f })
                        if (GUILayout.Button($"{s}x", GUILayout.Width(50))) _speed = s;
                    GUILayout.EndHorizontal();
                    var t = GUILayout.HorizontalSlider((float)_replayTick, 0, _cursor.TickCount, GUILayout.ExpandWidth(true));
                    if (Math.Abs(t - _replayTick) > 1) ScrubTo(t);
                    GUILayout.Label($"Tick {(int)_replayTick} / {_cursor.TickCount}");
                    break;
            }
            GUILayout.Label("V camera, wheel zoom, F1 overlay, F2 free camera (WASD, Q/E, right mouse), Esc menu");
            GUILayout.EndArea();
        }
    }
}
