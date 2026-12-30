#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HockeyGM.Match;
using HockeyGM.Match.AI;
using HockeyGM.Match.Career;
using HockeyGM.Match.Contract;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Online;
using HockeyGM.Match.Recording;
using HockeyGM.Match.Rink;
using HockeyGM.Match.Scripted;
using HockeyGM.Match.Sim;
using HockeyGM.Match.Physics;
using HockeyGM.Match.Sound;
using HockeyGM.Match.View;
using HockeyGM.Season;
using UnityEngine;
using UnityEngine.InputSystem;
using CoreMatch = HockeyGM.Match.Sim.Match;

namespace HockeyGM.Game
{
    /// <summary>
    /// The match app: a rink, the match drawn from the core, the cameras, the debug overlay, and what's going on:
    /// the menu (an AI game plays behind it), a live game or practice, or a replay. What you read and press on
    /// screen is <see cref="GameUi"/>'s; this runs without it.
    /// </summary>
    public sealed partial class MatchApp : MonoBehaviour
    {
        public enum Mode
        {
            Menu,
            Live,
            Replay,
            /// <summary>Clips from a career's own games.</summary>
            Film,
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
        public int Controlled => Current == Mode.Live && !Watching ? _person.Controlled : -1;
        /// <summary>Nobody plays in this game: the AI has both teams, and you watch.</summary>
        public bool Watching { get; private set; }
        public static readonly float[] WatchSpeeds = { 1, 2, 4, 8 };
        /// <summary>How fast a game you're watching goes.</summary>
        public float WatchSpeed { get; set; } = 1;
        /// <summary>The rest of a game you're watching goes by as fast as this computer can play it.</summary>
        public bool ToTheEnd { get; set; }
        /// <summary>The side you play in a live game.</summary>
        public Side You = Side.Home;
        /// <summary>The game to play next; without one, the file at <see cref="SetupPath"/>.</summary>
        public MatchSetup? NextSetup;
        /// <summary>A screen covers everything, so nothing behind it needs drawing.</summary>
        public bool Hidden
        {
            set
            {
                _hidden = value;
                _camera.cullingMask = value ? 0 : ~0;
            }
        }
        private bool _hidden;

        /// <summary>Nothing moves while a screen is up.</summary>
        public bool Paused
        {
            get => _held;
            set
            {
                _held = value;
                if (value) Rumble.Stop();
                _reader.Release(); // and what's held as a menu closes isn't a press
            }
        }
        /// <summary>A period has ended and the next one waits for <see cref="Continue"/>.</summary>
        public bool PeriodOver { get; private set; }
        public void Continue() => PeriodOver = false;
        /// <summary>The latest tick, as drawn.</summary>
        public MatchFrame Frame => _curr;
        /// <summary>Where the game is seen from, which is what turns the stick into rink directions.</summary>
        public Transform? ViewFrom => _camera != null ? _camera.transform : null;
        public PadReader Reader => _reader;
        public PersonControl Person => _person;

        public double ReplayTick => _replayTick;
        public int ReplayLength => _cursor?.TickCount ?? 0;
        public bool ReplayPaused { get => _paused; set => _paused = value; }
        public float ReplaySpeed { get => _speed; set => _speed = value; }
        public string Status { get; private set; } = "";

        /// <summary>How the game is filmed; remembered between runs.</summary>
        public GameView View
        {
            get => _broadcast.View;
            set
            {
                if (_broadcast.View == value) return;
                _broadcast.View = value;
                if (Application.isPlaying && Hands == null)
                {
                    PlayerPrefs.SetInt(Watching ? "view.watch" : "view", (int)value);
                    Prefs.Keep();
                }
                _broadcast.Snap(_view != null ? _view.Puck.position : Vector3.zero, Attack);
            }
        }

        public static readonly string[] ViewNames = { "Overhead", "Top-down", "Broadcast" };
        private float _contact = 1;

        /// <summary>
        /// How much it matters when sticks, arms and legs meet: 0 and they pass through each other, 1 is normal, 2 the most. For
        /// the games you set up, from the next one on; a league's games are the same for everybody.
        /// </summary>
        public float Contact
        {
            get => _contact;
            set
            {
                _contact = Mathf.Clamp(value, 0, 2);
                if (!Application.isPlaying || Hands != null || Prefs.ReadOnly) return;
                PlayerPrefs.SetFloat("contact", _contact);
                Prefs.Keep();
            }
        }

        /// <summary>One of the difficulty or physics sliders in Settings: where it's kept, what it says, and where it goes in a game's setup.</summary>
        public sealed class Tuning
        {
            public string Key = "", Name = "", Help = "";
            public float Least, Most = 2;
            /// <summary>It's about how hard the game is, not its physics.</summary>
            public bool Level;
            public Func<HockeyGM.Match.Contract.Sliders, double?> Of = null!;
            public Action<HockeyGM.Match.Contract.Sliders, double?> Into = null!;
            internal float Value = 1;
        }

        /// <summary>
        /// How your games play, beside <see cref="Contact"/>: 1 is normal for each. For the games you set up and those of a league of
        /// your own, from the next one on.
        /// </summary>
        public readonly Tuning[] Tunings =
        {
            new Tuning { Key = "tune.opponents", Name = "Other team", Least = 0.5f, Help = "How fast they react and think, on top of the difficulty.", Level = true, Of = s => s.Opponents, Into = (s, v) => s.Opponents = v },
            new Tuning { Key = "tune.goalie", Name = "Their goalie", Least = 0.5f, Help = "How well he reads the play.", Level = true, Of = s => s.OpponentGoalie, Into = (s, v) => s.OpponentGoalie = v },
            new Tuning { Key = "tune.teammates", Name = "Your teammates", Least = 0.5f, Help = "How fast they react and think, your goalie too.", Level = true, Of = s => s.Teammates, Into = (s, v) => s.Teammates = v },
            new Tuning { Key = "tune.aim", Name = "Aim help", Help = "How much your shots and hits are steered for you.", Level = true, Of = s => s.AimHelp, Into = (s, v) => s.AimHelp = v },
            new Tuning { Key = "tune.hits", Name = "Hitting power", Help = "How hard body checks land. More men go down.", Of = s => s.Hitting, Into = (s, v) => s.Hitting = v },
            new Tuning { Key = "tune.skating", Name = "Skating speed", Least = 0.5f, Most = 1.5f, Of = s => s.Skating, Into = (s, v) => s.Skating = v },
            new Tuning { Key = "tune.shots", Name = "Shot speed", Least = 0.5f, Most = 1.5f, Of = s => s.ShotPower, Into = (s, v) => s.ShotPower = v },
            new Tuning { Key = "tune.boards", Name = "Lively boards", Help = "How hard the puck comes off them.", Of = s => s.Bounce, Into = (s, v) => s.Bounce = v },
            new Tuning { Key = "tune.glide", Name = "Puck slide", Least = 0.3f, Help = "How far a loose puck slides on the ice.", Of = s => s.Glide, Into = (s, v) => s.Glide = v },
            new Tuning { Key = "tune.nets", Name = "Nets coming off", Most = 3, Help = "How easily a player knocks a net off its pegs. Off, never.", Of = s => s.Nets, Into = (s, v) => s.Nets = v },
        };

        public float Tuned(Tuning t) => t.Value;

        public void Tune(Tuning t, float value)
        {
            t.Value = Mathf.Clamp(value, t.Least, t.Most);
            if (!Application.isPlaying || Hands != null || Prefs.ReadOnly) return;
            PlayerPrefs.SetFloat(t.Key, t.Value);
            Prefs.Keep();
        }

        /// <summary>Put your physics into a game's setup, once, on top of what its league has set. What's normal is left out.</summary>
        public void TuneUp(HockeyGM.Match.Contract.Sliders into)
        {
            into.Contact = Math.Min(2, Math.Round((into.Contact ?? 1) * Contact, 2));
            foreach (var t in Tunings)
                if (!Mathf.Approximately(t.Value, 1)) t.Into(into, Math.Min(t.Most > 2 ? t.Most : 2, Math.Round((t.Of(into) ?? 1) * t.Value, 2)));
        }

        private static readonly string[] TiltKeys = { "tilt.overhead", "", "tilt.broadcast" };

        /// <summary>How far down the camera looks in this view, in degrees. Overhead and Broadcast each keep their own between runs.</summary>
        public float Tilt
        {
            get => _broadcast.Tilt(View);
            set
            {
                if (View == GameView.TopDown) return;
                _broadcast.Tilt(View, value);
                if (!Application.isPlaying || Hands != null || Prefs.ReadOnly) return;
                PlayerPrefs.SetFloat(TiltKeys[(int)View], _broadcast.Tilt(View));
                Prefs.Keep();
            }
        }

        /// <summary>The way your team attacks now, +1 or -1 along the rink.</summary>
        private int Attack => Match?.AttackSign(Current == Mode.Live ? You : Side.Home) ?? 1;

        /// <summary>Stands in for your hands when a build checks itself.</summary>
        public Func<PadState>? Hands;

        /// <summary>Films goals again and opens games with a card. On when it's really being played, off in tests.</summary>
        public bool Showtime;
        /// <summary>A goal is being shown again; the match waits.</summary>
        public bool Replaying => _replay.On && Current == Mode.Live;
        /// <summary>A goal is about to be shown again, or is.</summary>
        public bool ReplayComing => Replaying || (_goalTick >= 0 && Showtime && Prefs.Broadcast);
        /// <summary>The camera is coming down to the first faceoff; the match waits.</summary>
        public bool Opening => Evening is { Over: false } && Current == Mode.Live;
        /// <summary>What's shown before the puck drops, or null once it has.</summary>
        public PreGame? Evening { get; private set; }
        /// <summary>How much of it to show, whatever the setting is (tests, and a build checking itself).</summary>
        public int? EveningOf;
        /// <summary>The player's own songs, in the menus.</summary>
        private Jukebox? _jukebox;
        /// <summary>The sounds; none in tests.</summary>
        public SoundBooth? Booth { get; private set; }
        /// <summary>What the menu's page sounds like, if it's more than a menu.</summary>
        internal Func<(double Buzz, double Cheer)?>? Noise;
        public Cues Cues => _cues;
        public RinkTrim? Trim => _trim;

        private readonly GoalReplay _replay = new GoalReplay();
        private readonly Cues _cues = new Cues();
        private readonly List<Cue> _heard = new List<Cue>();
        private RinkTrim? _trim;
        private int _goalTick = -1;
        private float _afterGoal;
        private bool _hurrying, _forGoals;
        private MatchPhase _phaseHeard;

        private RinkView? _rink;
        private ArenaView? _arena;
        private Lens? _lens;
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
        private bool _held;

        /// <summary>The match as it's drawn: online, a moment ahead of the one the host has told us about.</summary>
        private CoreMatch? Seen => Online?.Match.Shown?.Match ?? Match;

        /// <summary>The teammate a pass would go to now (ringed on the ice), or -1.</summary>
        public int PassTarget
        {
            get
            {
                var m = Seen;
                if (m == null || Current != Mode.Live || Controlled < 0 || m.Puck.Carrier != Controlled) return -1;
                return PadControl.PassTarget(m, m.Players[Controlled], _lastPad.AimAt, _lastPad.Move);
            }
        }

        /// <summary>The spot on the net the shot you're getting off is aimed at (marked there), if you're aiming one.</summary>
        public Vec3? ShotSpot => Match != null && Current == Mode.Live && Match.Phase is MatchPhase.Play or MatchPhase.Shootout && _person.Aim is { } spot
            ? spot.On(RinkGeometry.Net(Match.AttackSign(You))) : (Vec3?)null;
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
            _arena = ArenaView.Build(transform);
            _trim = RinkTrim.Build(transform);
            // The one that stands for the building's lamps. (Not just any light: the goal lights are here by now, and with one of those for
            // a sun every goal at its end burned the ice white.)
            var lamp = Array.Find(FindObjectsByType<Light>(FindObjectsSortMode.None), l => l.type == LightType.Directional);
            if (lamp == null)
            {
                lamp = new GameObject("Sun").AddComponent<Light>();
                lamp.type = LightType.Directional;
                lamp.transform.SetParent(transform, false);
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
            _camera.backgroundColor = new Color(0.03f, 0.04f, 0.065f);
            // Not `??`: a missing component is Unity's fake null in the editor.
            _broadcast = cam.TryGetComponent<GameCamera>(out var b) ? b : cam.gameObject.AddComponent<GameCamera>();
            _free = cam.TryGetComponent<FreeCamera>(out var fc) ? fc : cam.gameObject.AddComponent<FreeCamera>();
            _free.enabled = false;
            if (Application.isPlaying)
            {
                _broadcast.View = (GameView)Mathf.Clamp(PlayerPrefs.GetInt("view", 0), 0, ViewNames.Length - 1);
                _broadcast.Zoom = Mathf.Clamp(PlayerPrefs.GetFloat("zoom", 1), GameCamera.MinZoom, GameCamera.MaxZoom);
                _contact = Mathf.Clamp(PlayerPrefs.GetFloat("contact", 1), 0, 2);
                foreach (var t in Tunings) t.Value = Mathf.Clamp(PlayerPrefs.GetFloat(t.Key, 1), t.Least, t.Most);
                foreach (var v in new[] { GameView.Overhead, GameView.Broadcast })
                    _broadcast.Tilt(v, PlayerPrefs.GetFloat(TiltKeys[(int)v], _broadcast.Tilt(v)));
            }
            _lens = Lens.Build(transform, _camera, lamp);
            IceMirror.Build(transform, _camera);
            _broadcast.Snap(Vector3.zero);
            _overlay = new GameObject("Debug overlay").AddComponent<DebugOverlay>();
            _overlay.transform.SetParent(transform, false);
            if (!Application.isEditor) _overlay.Visible = false; // F1 shows it
            if (Application.isPlaying)
            {
                NewSeeds = true;
                QualitySettings.vSyncCount = 1; // no faster than the screen can show
                Site.Arrive();
                RecordTo = Site.Recordings;
                Quality.Apply();
            }
            if (!Application.isPlaying) return;
            Showtime = true;
            var ears = FindAnyObjectByType<AudioListener>();
            if (ears == null) ears = cam.gameObject.AddComponent<AudioListener>();
            if (!ears.TryGetComponent<Ceiling>(out _)) ears.gameObject.AddComponent<Ceiling>();
            Booth = SoundBooth.Build(transform);
            var checking = SmokeCheck.Asked(out var dir);
            Prefs.ReadOnly = checking;
            if (!checking && Application.isPlaying) _jukebox = Jukebox.Build(transform, Path.Combine(Site.Lasting, "Music"));
            OnlineRoom.Remembered = checking ? null : Path.Combine(Site.Lasting, "relay.txt");
            Designs.Folder = checking ? Path.Combine(dir, "designs") : Path.Combine(Site.Lasting, "designs");
            if (!checking && Updater.Tidy() is { Length: > 0 } words) Status = words; // (before the menu that says so)
            var ui = GameUi.Attach(this, new LeagueAccount(Path.Combine(checking ? dir : Site.Lasting, "league"), Site.Here?.Origin),
                Site.Here == null ? new SaveFolder(Path.Combine(checking ? dir : Site.Lasting, "leagues")) : null, Site.Here == null ? new SaveFolder(Path.Combine(checking ? dir : Site.Lasting, "careers")) : null);
            if (checking) gameObject.AddComponent<SmokeCheck>().Run(this, ui, dir);
            else UpdateCheck.Begin(gameObject);
        }

        // ------------------------------------------------------------------ files

        private MatchSetup LoadSetup() => ContractJson.ReadSetup(string.IsNullOrEmpty(SetupPath) ? Fixtures.Setup("game-243") : File.ReadAllText(SetupPath));

        // ------------------------------------------------------------------ modes

        /// <summary>
        /// Start a live game. Practice: empty nets, your team wins every draw, nobody changes, and
        /// everyone else stands still, so you can carry, pass and score. Otherwise the team AI plays everyone
        /// else: the other team at <see cref="Level"/>, your teammates always at pro.
        /// </summary>
        public void StartLive(bool practice)
        {
            Stop();
            var setup = NextSetup ?? LoadSetup();
            NextSetup = null; // a match owns its setup
            if (practice) You = Side.Home;
            setup.ControlledSide = You == Side.Home ? "home" : "away";
            setup.Difficulty = Level;
            TuneUp(setup.Rules.Sliders);
            setup.Rules.PeriodSeconds = PeriodMinutes * 60;
            if (NewSeeds) setup.Seed = unchecked((uint)DateTime.UtcNow.Ticks);
            var options = practice ? new MatchOptions { EmptyNets = true, NoShiftChanges = true, HomeWinsFaceoffs = true } : MatchOptions.Default;
            Begin(setup, options, practice);
        }

        /// <summary>The league game being played, or null for any other game.</summary>
        public LeagueGame? League { get; private set; }

        /// <summary>
        /// Play a league's game as the league set it up: its seed, level, side and periods, and the jerseys its teams wear there. In a
        /// league of your own it's played with your physics; in a friends' league everybody's games are the same.
        /// </summary>
        public void StartLeague(MatchSetup setup, LeagueGame game)
        {
            Stop();
            NextSetup = null;
            League = game;
            if (game.Solo) TuneUp(setup.Rules.Sliders);
            You = setup.ControlledSide == "away" ? Side.Away : Side.Home;
            (Level, PeriodMinutes) = (setup.Difficulty, setup.Rules.PeriodSeconds / 60);
            Begin(setup, MatchOptions.Default, false);
        }

        /// <summary>What a pro career's match keeps of its player: who he is, and what he does. Null for any other game.</summary>
        public Watcher? Career { get; private set; }
        private int _him = -1;
        /// <summary>What he calls the move he made up himself.</summary>
        public string OwnMove { get; private set; } = "";

        /// <summary>Play a pro career's game: one man, his own shifts. <paramref name="star"/> is who he's out there against, if anybody.</summary>
        public void StartCareer(MatchSetup setup, LeagueGame game, string? star, string? move = null)
        {
            OwnMove = string.IsNullOrEmpty(move) ? "Your move" : move!;
            StartLeague(setup, game);
            var id = (setup.People ?? new List<Person>()).Select(p => p.PlayerId).FirstOrDefault(p => p != null) ?? throw new InvalidOperationException("Whose career is it?");
            (_him, Career) = (Match!.IndexOf(id), new Watcher(Match, id, star));
            Cutting = new Reel(Match, Career, id, _replay.Tape);
            _person = new PersonControl(_ai, You, id);
        }

        /// <summary>In a career's game, he's on the bench or in the box, and time goes by.</summary>
        public bool Sitting => Career != null && Match is { IsOver: false } m && _him >= 0 && !m.Players[_him].OnIce && !m.InShootout && m.Phase != MatchPhase.Final;
        /// <summary>His own player in a career's game, or -1.</summary>
        public int Him => Career != null ? _him : -1;
        /// <summary>What he can call, if any of his skills needs calling.</summary>
        public CallMenu? Calls => Career != null && Match != null && _him >= 0 && CallMenu.Needs(Match.Players[_him]) ? _person.Calls : null;
        private Vec2 _coast;

        /// <summary>The D-pad (or I, J, K and L), for what he can call.</summary>
        public void LookAtCalls()
        {
            if (!(Calls is { } calls) || Online != null || Replaying || Opening || Paused || PeriodOver || Match!.IsOver) return;
            var keys = PadKeys.None;
            if (Device.Pad && Device.Current is { } pad) keys = Device.Keys(pad);
            else if (Keyboard.current is { } kb) keys = (kb.iKey.isPressed ? PadKeys.Up : 0) | (kb.kKey.isPressed ? PadKeys.Down : 0) | (kb.jKey.isPressed ? PadKeys.Left : 0) | (kb.lKey.isPressed ? PadKeys.Right : 0);
            calls.Look(Match, Match.Players[_him], (HeldKeys ?? keys) & (PadKeys.Up | PadKeys.Down | PadKeys.Left | PadKeys.Right), Device.Pad ? _reader.Points(_camera) : Vec2.Zero, Time.deltaTime, Device.Pad ? null : _reader.Spot);
        }

        /// <summary>For a check that has no hands: the D-pad as if it were held like this.</summary>
        public PadKeys? HeldKeys;

        /// <summary>
        /// Watch a league's game, the AI playing for both teams: from the opening faceoff, or from where its simcast has got to. It's filmed as
        /// on television unless you'd rather have another view, which is remembered apart from the one you play in.
        /// </summary>
        public void StartWatched(MatchSetup setup, LeagueGame game, Side? yours)
        {
            Stop();
            NextSetup = null;
            League = game;
            if (game.Solo) TuneUp(setup.Rules.Sliders);
            if (game.Solo) setup.Difficulty = Prefs.WatchLevel; // (in a friends' league everybody's games are the same)
            You = yours ?? Side.Home;
            (Watching, WatchSpeed) = (true, 1);
            if (Application.isPlaying) _broadcast.View = (GameView)Mathf.Clamp(PlayerPrefs.GetInt("view.watch", (int)GameView.Broadcast), 0, ViewNames.Length - 1);
            Begin(setup, MatchOptions.Default, false);
        }

        /// <summary>The room of the game being played online, or null for any other game.</summary>
        public OnlineRoom? Online { get; private set; }

        /// <summary>
        /// Play a match with somebody on another computer. It's never held up here by a goal shown again or an opening card: it goes on for the
        /// other one too.
        /// </summary>
        public void StartOnline(OnlineRoom room)
        {
            Stop();
            (NextSetup, RecordingPath) = (null, "");
            (Online, League) = (room, room.League);
            var game = room.Match.Game!;
            var setup = game.Match.Setup;
            (Match, _person) = (game.Match, game.People[room.Match.Person]);
            You = _person.Side;
            _period = Match.Period;
            // (Somebody who came late has missed the start of it, and a recording has to have it all.)
            if (game.Played == 0) StartRecording(setup);
            Show(Match);
            Current = Mode.Live;
            Status = "";
        }

        /// <summary>What to say over the ice about somebody else: the game waits for them, or the AI has their place.</summary>
        public string OnlineNote
        {
            get
            {
                if (Online is not { } room || Match is not { IsOver: false }) return "";
                var on = room.Match;
                if (on.CatchingUp) return "Catching up with the game...";
                if (on.Halt == Halt.Missing) return $"Waiting for {room.Name(on.Who)}: the connection has gone quiet";
                if (on.Halt == Halt.Paused && on.Who != on.Person) return $"{room.Name(on.Who)} has paused the game";
                for (var i = 0; i < on.Game!.People.Count; i++)
                    if (i != on.Person && room.Names[i] != "" && on.Game.People[i].Absent && room.Was(i)) return $"{room.Name(i)} has gone. The computer plays until they're back";
                return "";
            }
        }

        /// <summary>Everybody plays the same ticks, and who hosts says when. A menu here asks the others to wait.</summary>
        private float OnlineUpdate(float dt)
        {
            var on = Online!.Match;
            var away = Paused || PeriodOver;
            on.Pauses = away && !Match!.IsOver;
            on.Listen(dt, Missed);
            _accumulator += Math.Min(dt, 0.25);
            while (_accumulator >= CoreInfo.Dt)
            {
                _accumulator -= CoreInfo.Dt;
                var state = away || Controlled < 0 ? default : Hands?.Invoke() ?? _reader.Take(_camera);
                _lastPad = state;
                on.Tick(Pad.Of(state, !away && _reader.SwitchPressed), Played);
                _reader.SwitchPressed = false;
                _person = on.Shown!.People[on.Person];
                _prev.CopyFrom(_curr);
                on.Draw(_curr);
            }
            _view!.Others.Clear();
            for (var i = 0; i < on.Shown!.People.Count; i++)
                if (i != on.Person && on.Shown.People[i].Controlled is >= 0 and var man) _view.Others.Add((man, Online.Name(i)));
            if (Match!.IsOver && _recorder != null) EndRecording();
            return (float)(_accumulator / CoreInfo.Dt);
        }

        private void Played()
        {
            var game = Online!.Match.Game!;
            _recorder?.WriteTick(game.Input, game.Match.StateHash());
            Listen(game.Match);
            if (game.Match.Period > _period && !game.Match.IsOver) (_period, PeriodOver) = (game.Match.Period, true);
        }

        /// <summary>The connection was gone for a while, and this is a tick of what happened meanwhile: only the recording needs it.</summary>
        private void Missed()
        {
            var game = Online!.Match.Game!;
            _recorder?.WriteTick(game.Input, game.Match.StateHash());
            _period = Math.Max(_period, game.Match.Period);
        }

        /// <summary>A line for the main menu.</summary>
        public void Say(string status) => Status = status;

        private void Begin(MatchSetup setup, MatchOptions options, bool practice)
        {
            Match = new CoreMatch(setup, options);
            _ai = practice ? null : new TeamAI(Match);
            _person = new PersonControl(_ai, You);
            _period = practice ? int.MaxValue : Match.Period;
            if (!practice) StartRecording(setup);
            Show(Match);
            _overlay.Source = _ai;
            Current = Mode.Live;
            Status = "";
            CloseEvening();
            // (A game that's taken up in the middle has had its evening.)
            if (Showtime && Prefs.Broadcast && !practice) Evening = new PreGame(setup.Start != null ? 2 : EveningOf ?? Prefs.Evening, Match, _view!, You, transform, _lens, _arena, Booth, _trim);
        }

        private int _period = 1;

        /// <summary>Two AI teams playing behind the menu.</summary>
        public void StartDemo()
        {
            Stop();
            var setup = LoadSetup();
            Designs.Wear(setup.Home);
            Designs.Wear(setup.Away);
            setup.Difficulty = "pro";
            setup.Seed = unchecked((uint)DateTime.UtcNow.Ticks);
            Match = new CoreMatch(setup);
            _ai = new TeamAI(Match);
            Show(Match);
        }

        /// <summary>The levels in the contract's words, and as shown.</summary>
        public static readonly string[] Levels = Difficulty.All.Select(d => d.Name).ToArray();
        public static readonly string[] LevelNames = { "Rookie", "Pro", "All-Star", "Superstar" };
        public static readonly int[] PeriodChoices = { 3, 5, 10, 20 };

        /// <summary>Keep the game as a recording: inputs only, a few megabytes. A disk problem never stops the game.</summary>
        private void StartRecording(MatchSetup setup)
        {
            if (string.IsNullOrEmpty(RecordTo)) return;
            try
            {
                Directory.CreateDirectory(RecordTo);
                _recordingFile = Path.Combine(RecordTo, $"{DateTime.Now:yyyy-MM-dd HH.mm.ss} {setup.Away.Abbr} at {setup.Home.Abbr}, {setup.Difficulty}.hgmr");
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
            Status = "";
            _speed = 1;
        }

        public void Stop()
        {
            EndRecording();
            if (Watching && Application.isPlaying) _broadcast.View = (GameView)Mathf.Clamp(PlayerPrefs.GetInt("view", 0), 0, ViewNames.Length - 1);
            Watching = ToTheEnd = false;
            CloseEvening();
            CloseFilm(); // (while the men in it are still there to be dressed again)
            if (_view != null)
            {
                if (Application.isPlaying) Destroy(_view.gameObject);
                else DestroyImmediate(_view.gameObject); // editor tests
            }
            _view = null;
            Match = null;
            Cutting = null;
            _replay.Clear();
            _goalTick = -1;
            Booth?.Cut();
            _cursor = null;
            _ai = null;
            _overlay.Source = null;
            (League, Online, Career, _him) = (null, null, null, -1);
            PeriodOver = false;
            _held = false;
            Current = Mode.Menu;
        }

        /// <summary>The building this game is in: a farm team's is a small one. Only one of them is ever standing.</summary>
        private void Building(bool small)
        {
            if (_arena != null && _arena.Small == small) return;
            if (_arena != null)
            {
                _arena.gameObject.SetActive(false);
                if (Application.isPlaying) Destroy(_arena.gameObject);
                else DestroyImmediate(_arena.gameObject);
            }
            _arena = ArenaView.Build(transform, small);
            if (_trim != null) _trim.Small = small;
        }

        private void Show(CoreMatch m)
        {
            _view = MatchView.Build(m, transform);
            Building(m.Setup.Game.Venue == "small");
            _rink?.Dress(_view.Home.Design);
            _trim?.Dress(m, _view.Home, _view.Away);
            _arena?.Dress(_view.Home.Cloth, _view.Home.Second, _view.Away.Cloth, _view.Home.Design, _trim?.Named, _view.Away.Design);
            _lens?.Again();
            _curr.Capture(m);
            _prev.CopyFrom(_curr);
            _accumulator = 0;
            _overlay.Show(m, _camera);
            _broadcast.Snap(Coords.ToUnity(m.Puck.Position), Attack);
        }

        // ------------------------------------------------------------------ the loop

        private void Update()
        {
            Work.Tick();
            var kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.f1Key.wasPressedThisFrame) _overlay.Visible = !_overlay.Visible;
                if (kb.f2Key.wasPressedThisFrame) _free.enabled = !_free.enabled;
                if (kb.vKey.wasPressedThisFrame && Current != Mode.Menu && !Paused) View = (GameView)(((int)View + 1) % ViewNames.Length);
            }
            Device.Tick();
            Rumble.Tick(Time.unscaledDeltaTime);
            if (Device.Pad && Device.Current is { } held && Current != Mode.Menu && !Paused) FromThePad(held);
            var wheel = Mouse.current?.scroll.ReadValue().y ?? 0;
            if (wheel != 0 && Current != Mode.Menu && !Paused)
            {
                _broadcast.Zoom = Mathf.Clamp(_broadcast.Zoom * (wheel > 0 ? 0.92f : 1.08f), GameCamera.MinZoom, GameCamera.MaxZoom);
                PlayerPrefs.SetFloat("zoom", _broadcast.Zoom);
            }
            _reader.StickPixels = Prefs.StickTravel;
            if (Current == Mode.Live && !Paused)
            {
                _reader.Puck = Seen is { } seen && (seen.Phase == MatchPhase.Faceoff || (Controlled >= 0 && seen.Puck.Carrier == Controlled));
                _reader.Receiving = _person.Receiving;
                _reader.Fighting = Seen is { } fought && fought.Fight.Dropped && fought.Fight.Has(Controlled);
                _reader.Sample(_camera);
            }
            if (Current == Mode.Film)
            {
                FilmUpdate(Time.deltaTime);
                Sounds(Time.deltaTime);
                return;
            }
            var alpha = 1f;
            var moving = Current == Mode.Replay ? !_paused : !PeriodOver && (Online == null || Online.Match.Halt == Halt.None);
            if (Opening && !Paused && Evening!.Age > 0.35f)
            {
                if (EnoughPressed()) EndShow();
                else if (NextPressed())
                {
                    Evening.Next();
                    if (Evening.Over) EndShow();
                }
            }
            else if (Replaying && !Paused && _replay.Age > 0.35f && SkipPressed()) EndShow();
            switch (Current)
            {
                case Mode.Menu when Match != null && !_hidden:
                    alpha = DemoUpdate(Time.deltaTime);
                    break;
                case Mode.Live when Online != null:
                    alpha = OnlineUpdate(Time.deltaTime);
                    break;
                case Mode.Live or Mode.Replay when Paused:
                    moving = false;
                    alpha = _alpha;
                    break;
                case Mode.Live when Replaying:
                    alpha = _alpha;
                    break;
                case Mode.Live when Opening:
                    Evening!.Step(_camera, Time.deltaTime, !_free.enabled);
                    if (Evening.Over) EndShow();
                    break;
                case Mode.Live:
                    LookAtCalls();
                    alpha = LiveUpdate(Time.deltaTime);
                    break;
                case Mode.Replay:
                    alpha = ReplayUpdate(Time.deltaTime);
                    break;
            }
            _alpha = alpha;
            if (_view != null && Match != null)
            {
                var show = Replaying || Opening;
                _view.Named = Current == Mode.Menu || show || _curr.Fight >= FightStage.Squaring ? Names.Off : Prefs.Names;
                _view.You = You;
                if (Replaying)
                {
                    _replay.Step(_view, _camera, Paused ? 0 : Time.deltaTime, !_free.enabled);
                    if (!_replay.On) EndShow();
                }
                else if (!Opening) _view.Apply(_prev, _curr, alpha, Controlled, _camera, PassTarget, moving ? Time.deltaTime * (Current == Mode.Replay ? _speed : Watching ? WatchSpeed : 1) : 0, ShotSpot);
                _view.Marks.Show(Current == Mode.Live && !show && Career != null ? Match : null, _him, Calls, i => _view.Player(i).position, _view.PuckAt, Time.deltaTime);
                if (show)
                {
                    // (Evening.Step has done all of it.)
                }
                else if (!_free.enabled)
                {
                    var skaters = Match.Players.Where(p => p.OnIce && !p.IsGoalie).Select(p => Coords.ToUnity(p.Position));
                    // Follow the puck, leaning toward the skater you control so he stays in the picture.
                    var focus = _view.Puck.position;
                    if (Controlled >= 0 && Current == Mode.Live) focus = Vector3.Lerp(focus, _view.Player(Controlled).position, Career != null ? 0.5f : GameCamera.ControlledPull); // (a career is about him)
                    var fought = _curr.Fight >= FightStage.Squaring;
                    _broadcast.Near = fought ? 1 : 0;
                    if (fought)
                    {
                        var (one, other) = (_view.Player(_curr.FightA.Man).position, _view.Player(_curr.FightB.Man).position);
                        focus = (one + other) / 2;
                        if (_curr.Fight < FightStage.Over) _broadcast.Line = other - one;
                    }
                    _broadcast.Track(focus, GameCamera.Spread(focus, skaters), Time.deltaTime, Attack);
                }
                _rink?.Nets(_replay.Frame ?? _curr, Time.deltaTime);
                _trim?.Show(_replay.Frame ?? _curr, Match, Time.deltaTime);
                if (Opening) _lens?.Focus(Evening!.Sharp is { } sharp && !_free.enabled ? Vector3.Distance(_camera.transform.position, sharp) : 0, 3, 16);
                else _lens?.Focus(Replaying && !_free.enabled ? Vector3.Distance(_camera.transform.position, _view.Puck.position) : 0);
            }
            Sounds(Time.deltaTime);
        }

        /// <summary>The camera, and a replay's bar, from a gamepad: up on the d-pad changes the view, left and right zoom, or jump about in a replay.</summary>
        private void FromThePad(Gamepad pad)
        {
            // With something to call, the D-pad is for that, but for down, which changes the camera.
            var calls = Calls is { } c && !c.Open;
            if (Calls == null && pad.dpad.up.wasPressedThisFrame || calls && pad.dpad.down.wasPressedThisFrame) View = (GameView)(((int)View + 1) % ViewNames.Length);
            if (Calls != null && Current == Mode.Live) return;
            var across = (pad.dpad.right.isPressed ? 1 : 0) - (pad.dpad.left.isPressed ? 1 : 0);
            if (Current == Mode.Live)
            {
                if (Watching && !ToTheEnd)
                {
                    var by = (pad.rightShoulder.wasPressedThisFrame ? 1 : 0) - (pad.leftShoulder.wasPressedThisFrame ? 1 : 0);
                    if (by != 0) WatchSpeed = WatchSpeeds[Mathf.Clamp(Array.IndexOf(WatchSpeeds, WatchSpeed) + by, 0, WatchSpeeds.Length - 1)];
                }
                if (across == 0) return;
                _broadcast.Zoom = Mathf.Clamp(_broadcast.Zoom * Mathf.Exp(-across * Time.unscaledDeltaTime), GameCamera.MinZoom, GameCamera.MaxZoom);
                PlayerPrefs.SetFloat("zoom", _broadcast.Zoom);
                return;
            }
            if (pad.buttonSouth.wasPressedThisFrame) ReplayPaused = !ReplayPaused;
            if (across != 0) ScrubTo(ReplayTick + across * Time.unscaledDeltaTime * 20 * CoreInfo.TickRate);
            var faster = (pad.rightShoulder.wasPressedThisFrame ? 1 : 0) - (pad.leftShoulder.wasPressedThisFrame ? 1 : 0);
            if (faster == 0) return;
            var at = Array.FindIndex(ReplaySpeeds, s => Mathf.Approximately(s, ReplaySpeed));
            ReplaySpeed = ReplaySpeeds[Mathf.Clamp((at < 0 ? 2 : at) + faster, 0, ReplaySpeeds.Length - 1)];
        }

        public static readonly float[] ReplaySpeeds = { 0.25f, 0.5f, 1, 2, 8 };

        /// <summary>What just happened to your man, in the hands: hits by how hard they were, shots, the puck arriving, the iron, a goal.</summary>
        private void Feel(CoreMatch m)
        {
            if (Current != Mode.Live || Controlled < 0 || !Device.Pad) return;
            var me = m.Players[Controlled];
            foreach (var c in _heard)
            {
                var near = Vec2.Distance(c.At, me.Position) < 1.8;
                var hard = (float)c.Level;
                switch (c.Sound)
                {
                    case Sfx.Hit or Sfx.Crash when near: Rumble.Kick(0.35f + 0.65f * hard, 0.5f * hard, 0.12f + 0.25f * hard); break;
                    case Sfx.Bump when near && (me.Knock.Ticks < 3 || me.WallHit > 0): Rumble.Kick(0.15f + 0.6f * hard, 0.1f + 0.3f * hard, 0.07f + 0.1f * hard); break;
                    case Sfx.Clash when near && me.Jarred > 0.05: Rumble.Kick(0, 0.15f + 0.5f * hard, 0.06f); break;
                    case Sfx.Lift when near || Vec2.Distance(c.At, me.Blade) < 0.7: Rumble.Kick(0.1f, 0.55f, 0.1f); break;
                    case Sfx.Block when near: Rumble.Kick(0.4f, 0.3f, 0.14f); break;
                    case Sfx.SlapShot when near: Rumble.Kick(0.25f, 0.6f, 0.12f); break;
                    case Sfx.WristShot when near: Rumble.Kick(0, 0.4f, 0.08f); break;
                    case Sfx.Receive when near && m.Puck.Carrier == Controlled: Rumble.Kick(0, 0.25f, 0.05f); break;
                    case Sfx.Post or Sfx.Crossbar: Rumble.Kick(0.2f, 0.7f, 0.18f); break;
                    case Sfx.Horn: Rumble.Kick(0.6f, 0.6f, 0.8f); break;
                }
            }
        }

        private void OnApplicationFocus(bool focus)
        {
            if (!focus) Rumble.Stop();
        }

        private void OnDisable() => Rumble.Stop();

        /// <summary>Any of the buttons a person would try.</summary>
        private static bool SkipPressed()
        {
            var (kb, mouse, pad) = (Keyboard.current, Mouse.current, Device.Current);
            return kb != null && (kb.spaceKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame)
                || mouse != null && mouse.leftButton.wasPressedThisFrame
                || pad != null && (pad.buttonSouth.wasPressedThisFrame || pad.buttonEast.wasPressedThisFrame);
        }

        /// <summary>On to the next part of the pre-game show, or to the end of it.</summary>
        private static bool NextPressed() => Keyboard.current?.spaceKey.wasPressedThisFrame == true || Mouse.current?.leftButton.wasPressedThisFrame == true || Device.Current?.buttonSouth.wasPressedThisFrame == true;

        private static bool EnoughPressed() => Keyboard.current?.enterKey.wasPressedThisFrame == true || Device.Current?.buttonEast.wasPressedThisFrame == true;

        private void CloseEvening()
        {
            Evening?.Dispose();
            Evening = null;
        }

        /// <summary>Back to the game, with nothing pressed.</summary>
        public void EndShow()
        {
            _replay.Stop();
            if (Evening != null)
            {
                CloseEvening();
                Booth?.Quiet();
                _lens?.Focus(0);
            }
            _reader.Release();
            _broadcast.Snap(_view != null ? Coords.ToUnity(_curr.Puck) : Vector3.zero, Attack);
        }

        /// <summary>The mix: full in a game, low behind the menu and while a screen is up.</summary>
        private void Sounds(float dt)
        {
            var cheer = Current == Mode.Film ? _filmCheer : Opening ? Evening!.Cheer : _cues.Cheer;
            _arena?.Cheer((float)cheer, dt);
            if (_view != null) ArenaView.Watch(Stage?.Watched ?? (Opening ? Evening!.Watched : _view.Puck.position));
            var followed = Current == Mode.Menu ? Noise?.Invoke() : null;
            _jukebox?.Tick(Current == Mode.Menu && followed == null, Prefs.Volume(HockeyGM.Match.Sound.SoundGroup.Music), Time.unscaledDeltaTime);
            if (Booth == null) return;
            if (followed is { } on) // a game followed from the league's pages
            {
                Booth.Master = 0.7f;
                Booth.Tick(on.Buzz, on.Cheer, dt);
                return;
            }
            Booth.Master = Current == Mode.Menu ? 0.22f : Paused ? 0.3f : 1;
            // (Three thousand people don't sound like fifteen.)
            var few = _arena is { Small: true } ? 0.6 : 1;
            Booth.Tick(_alone || Current == Mode.Menu && _jukebox is { Playing: true } ? 0 : (Stage?.Buzz ?? (Opening ? Evening!.Buzz : _cues.Buzz)) * few, cheer * (few < 1 ? 0.8 : 1), dt);
        }

        /// <summary>Listen to the tick just played.</summary>
        private void Listen(CoreMatch m)
        {
            _cues.Read(m, _heard);
            Shaken(m);
            var was = _phaseHeard;
            _phaseHeard = m.Phase;
            if (!_hurrying) Feel(m);
            if (Booth == null || _hurrying) return;
            Booth.Hear(_heard, _camera.transform);
            if (m.Phase == was) return;
            // The puck drops and the music stops; now and then the organ plays before it does.
            if (m.Phase == MatchPhase.Play) Booth.Quiet();
            else if (m.Phase == MatchPhase.Stoppage && m.Stoppage != StoppageReason.InNet && UnityEngine.Random.value < 0.22f) Booth.Music(Sfx.OrganUp, 0.7f);
        }

        /// <summary>The boards and glass take what goes into them, and a knock your own man takes just reaches the camera.</summary>
        private void Shaken(CoreMatch m)
        {
            foreach (var p in m.Players)
            {
                if (!p.OnIce) continue;
                if (p.WallHit > 2.5) _rink?.Shake(Coords.ToUnity(p.Position), Mathf.Clamp01((float)p.WallHit / 9));
                if (p.Index == Controlled && Current == Mode.Live && p.Knock.Kind != KnockKind.None && p.Knock.Ticks == 0) _broadcast.Jolt(Coords.ToUnity(p.Knock.Push));
            }
            foreach (var c in _heard)
                if (c.Sound == Sfx.Glass || c.Sound == Sfx.Boards) _rink?.Shake(Coords.ToUnity(c.At), 0.35f * (float)c.Level);
                else if (c.Sound == Sfx.Crash) _rink?.Shake(Coords.ToUnity(c.At), 0.4f + 0.6f * (float)c.Level);
        }

        private float _alpha = 1;

        /// <summary>The game behind the menu. When it ends, another starts.</summary>
        private float DemoUpdate(float dt)
        {
            _accumulator += Math.Min(dt, 0.1);
            while (_accumulator >= CoreInfo.Dt && !Match!.IsOver)
            {
                _accumulator -= CoreInfo.Dt;
                var input = new TickInput();
                _ai!.Produce(Match, input);
                _prev.CopyFrom(_curr);
                Match.Step(input);
                _curr.Capture(Match);
                Listen(Match);
            }
            if (Match!.IsOver) StartDemo();
            return (float)(_accumulator / CoreInfo.Dt);
        }

        /// <summary>Run the core at its own 60 Hz, however fast Unity draws, and say how far into the next tick we are.</summary>
        private float LiveUpdate(float dt)
        {
            var m = Match!;
            if (ToTheEnd) return Rush(m);
            // (A goal is looked at first, wherever he was.)
            var sitting = Sitting && _goalTick < 0;
            // Before the puck's down, and from the bench, the game waits while he makes up his mind.
            if (Calls is { } calls && calls.Open && (sitting || m.Phase != MatchPhase.Play) && _goalTick < 0)
            {
                if (calls.Says) StepLive(m);
                return (float)(_accumulator / CoreInfo.Dt);
            }
            var runs = sitting && m.Players[_him].Can(HockeyGM.Match.Sim.Skill.NeverOffDuty); // somebody who runs the bench watches the others' shifts
            if (sitting && Prefs.Bench == 0 && !runs) return ToHisShift(m);
            _accumulator += Math.Min(dt, 0.25) * (Watching ? WatchSpeed : sitting && Prefs.Bench == 1 ? 6 : runs && Prefs.Bench == 0 ? 3 : 1);
            // A goal, some joy, and then a look at it again; the last goal of a game too, though its clock has stopped.
            if (_goalTick >= 0 && m.IsOver && (_afterGoal += dt) > GoalReplay.Wait * CoreInfo.Dt) Roll();
            var hurrying = _hurrying;
            _hurrying |= Watching && WatchSpeed > 2 || sitting && Prefs.Bench == 1; // (no sounds, and no goals shown again, when it goes by that fast)
            while (_accumulator >= CoreInfo.Dt && !m.IsOver && !PeriodOver && !Replaying)
            {
                _accumulator -= CoreInfo.Dt;
                StepLive(m, Hands?.Invoke());
                if (_goalTick >= 0 && m.Tick - _goalTick >= GoalReplay.Wait) Roll();
                if (m.Period > _period && !m.IsOver) (_period, PeriodOver) = (m.Period, true);
            }
            _hurrying = hurrying;
            if (PeriodOver || m.IsOver) _accumulator = Math.Min(_accumulator, CoreInfo.Dt);
            if (m.IsOver && _recorder != null) EndRecording();
            return (float)(_accumulator / CoreInfo.Dt);
        }

        /// <summary>The rest of his line's rest, as fast as it goes, until he's over the boards again, the period ends or somebody scores.</summary>
        private float ToHisShift(CoreMatch m)
        {
            var spent = System.Diagnostics.Stopwatch.StartNew();
            var hurrying = _hurrying;
            _hurrying = true;
            while (Sitting && !PeriodOver && _goalTick < 0 && spent.ElapsedMilliseconds < 18)
            {
                StepLive(m);
                if (m.Period > _period && !m.IsOver) (_period, PeriodOver) = (m.Period, true);
            }
            _hurrying = hurrying;
            _accumulator = 0;
            if (!Sitting)
            {
                _reader.Release(); // (what was held on the bench isn't a press)
                _broadcast.Snap(Coords.ToUnity(m.Players[_him].Position), Attack);
            }
            if (m.IsOver && _recorder != null) EndRecording();
            return 1;
        }

        /// <summary>As much of the game as fits in a frame, so it can still be seen going by.</summary>
        private float Rush(CoreMatch m)
        {
            var spent = System.Diagnostics.Stopwatch.StartNew();
            var hurrying = _hurrying;
            _hurrying = true;
            while (!m.IsOver && spent.ElapsedMilliseconds < 24) StepLive(m);
            _hurrying = hurrying;
            (_goalTick, _accumulator, _period, PeriodOver) = (-1, 0, m.Period, false);
            if (m.IsOver && _recorder != null) EndRecording();
            return 1;
        }

        private void Roll()
        {
            var goal = _goalTick;
            (_goalTick, _afterGoal) = (-1, 0);
            if (Showtime && (!_hurrying || _forGoals) && Prefs.Broadcast && _ai != null && _replay.Start(goal)) _accumulator = 0;
        }

        /// <summary>One live tick: the controlled skater from the pad, the others from the wander bot (or nothing).</summary>
        public void StepLive(CoreMatch m, PadState? forced = null)
        {
            if (!Watching) _person.Choose(m, _reader.SwitchPressed);
            _reader.SwitchPressed = false;
            var input = new TickInput();
            var state = Controlled >= 0 ? forced ?? _reader.Take(_camera) : default;
            if (Calls is { } calls && (calls.Open || calls.Pointing != null))
            {
                // His thumb is off the stick: he keeps going the way he was, and the other stick is pointing.
                if (state.Move.Length < 0.2) state.Move = _coast;
                if (calls.Pointing != null) (state.Stick, state.StickMode, state.AimAt) = (Vec2.Zero, false, null);
            }
            else _coast = state.Move;
            _lastPad = state;
            if (Watching) _ai!.Produce(m, input);
            else _person.Produce(m, state, input);
            _prev.CopyFrom(_curr);
            var goals = m.GoalEvents.Count;
            m.Step(input);
            Career?.Look(m);
            _recorder?.WriteTick(input, m.StateHash());
            _curr.Capture(m);
            _replay.Keep(_curr);
            Cutting?.Look(m);
            if (m.GoalEvents.Count > goals) (_goalTick, _afterGoal) = (m.Tick, 0);
            Listen(m);
        }

        /// <summary>
        /// Play this many ticks at once, up to the end of the period (a build checking itself). It says whether a goal is
        /// being shown again, which only happens when asked for.
        /// </summary>
        public bool Hurry(int ticks, bool forGoals = false)
        {
            if (Opening || Replaying) EndShow();
            (_hurrying, _forGoals) = (true, forGoals);
            for (var i = 0; i < ticks && Match is { IsOver: false } && !PeriodOver && !Replaying; i++) LiveUpdate((float)CoreInfo.Dt);
            _hurrying = false;
            if (!forGoals) _goalTick = -1;
            return Replaying;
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
                            Listen(c.Match);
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
    }
}
