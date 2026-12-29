#nullable enable
using HockeyGM.Match.Sim;
using HockeyGM.Match.Sound;
using HockeyGM.Season;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;
using CoreMatch = HockeyGM.Match.Sim.Match;

namespace HockeyGM.Game
{
    /// <summary>
    /// Puts the interface on screen and keeps it going: the HUD and the <see cref="Screens"/>, on one panel laid out for
    /// 1920 by 1080 and scaled to the window. The app runs without it (tests, the harness).
    /// </summary>
    public sealed class GameUi : MonoBehaviour
    {
        /// <summary>After the last goal or the horn, this many seconds before the final box score.</summary>
        private const float FinalWait = 3f;

        private MatchApp _app = null!;
        private float _over, _again;
        private PanelSettings? _panel;
        private bool _busy;
        /// <summary>Seconds before a result that didn't get there is sent again.</summary>
        private const float Resend = 20;

        public HudView Hud { get; private set; } = null!;
        public Screens Screens { get; private set; } = null!;
        public FilmView Film { get; private set; } = null!;
        public LeagueAccount Account { get; private set; } = null!;
        private CoreMatch? _kept;
        public VisualElement Root { get; private set; } = null!;

        /// <summary>The interface on screen, opened at the main menu.</summary>
        public static GameUi Attach(MatchApp app, LeagueAccount? account = null, SaveFolder? saves = null, SaveFolder? careers = null)
        {
            var go = new GameObject("Interface");
            go.SetActive(false);
            go.transform.SetParent(app.transform, false);
            var doc = go.AddComponent<UIDocument>();
            doc.panelSettings = Instantiate(Resources.Load<PanelSettings>("UI/Panel")); // (its own: Fit changes it)
            var ui = go.AddComponent<GameUi>();
            ui._panel = doc.panelSettings;
            go.SetActive(true);
            ui.Build(app, doc.rootVisualElement, account, saves, careers);
            app.StartDemo();
            ui.Screens.Go(Screens.Page.Main);
            if (Site.Here is { Menu: false } site && site.LeagueId != "") ui.Screens.Go(Screens.Page.League); // opened from a league: straight to its game
            Ui.Pressed = () => app.Booth?.Say(Sfx.Click, 0.6f);
            Ui.Heard = (sound, level) => app.Booth?.Say(sound, level);
            app.Noise = () => ui.Screens.Noise;
            _ = ui.Account.Send(); // a result that couldn't be sent last time
            return ui;
        }

        /// <summary>Make everything under <paramref name="root"/> (a test gives its own, without a panel).</summary>
        public void Build(MatchApp app, VisualElement root, LeagueAccount? account = null, SaveFolder? saves = null, SaveFolder? careers = null)
        {
            Account = account ?? new LeagueAccount(null);
            _app = app;
            Root = root;
            root.styleSheets.Add(Resources.Load<StyleSheet>("UI/Match"));
            root.styleSheets.Add(Resources.Load<StyleSheet>("UI/League"));
            root.styleSheets.Add(Resources.Load<StyleSheet>("UI/Career"));
            root.AddToClassList("root");
            root.pickingMode = PickingMode.Ignore;
            Hud = new HudView(root);
            Film = new FilmView(root);
            Screens = new Screens(root, app, Teams.Load(), Account, saves, careers);
            Device.Changed += Redevice;
            Redevice();
        }

        private void OnDestroy()
        {
            Device.Changed -= Redevice;
            (Ui.Pressed, Ui.Heard) = (null, null); // (its sounds are gone too)
            Screens?.Quit();
        }

        /// <summary>A gamepad was picked up, or put down for the mouse: everything on screen says so.</summary>
        private void Redevice()
        {
            if (this == null)
            {
                Device.Changed -= Redevice; // (the editor's tests put it away without telling it)
                return;
            }
            Root.EnableInClassList("with-pad", Device.Pad);
            Hud.Redevice();
            Screens.Redevice();
        }

        private void Update()
        {
            if (_app == null) return;
            var kb = Keyboard.current;
            var pad = Device.Current;
            Device.Tick();
            if (Device.Lost)
            {
                Device.Lost = false;
                if (_app.Current == MatchApp.Mode.Live && Screens.Open == Screens.Page.None && _app.Match is { IsOver: false }) Screens.Go(Screens.Page.Pause);
            }
            var live = pad != null && Screens.PadIn(pad.rightStick.y.ReadValue(), Time.unscaledDeltaTime);
            if (kb?.escapeKey.wasPressedThisFrame == true || pad?.startButton.wasPressedThisFrame == true) Screens.Escape();
            else if (live && pad!.buttonEast.wasPressedThisFrame) Screens.Escape();
            else if (pad?.selectButton.wasPressedThisFrame == true && _app.Current == MatchApp.Mode.Live && !_app.Watching && Screens.Open is Screens.Page.None or Screens.Page.Controls)
            {
                if (Screens.Open == Screens.Page.None) Screens.Go(Screens.Page.Controls);
                else Screens.Back();
            }
            else if (kb?.hKey.wasPressedThisFrame == true && _app.Current == MatchApp.Mode.Live && !_app.Watching)
            {
                if (Screens.Open == Screens.Page.None) Screens.Go(Screens.Page.Controls);
                else if (Screens.Open == Screens.Page.Controls) Screens.Back();
            }
            Screens.Shortcuts(pad, kb);
            if (_panel != null)
            {
                _panel.match = Fit(Screen.width, Screen.height);
                if (_panel.scale != Screens.Scale) _panel.scale = Screens.Scale;
            }
            Tick(Time.unscaledDeltaTime);
        }

        /// <summary>
        /// Which way the interface is scaled: to the window's height (1), or in a window narrower than 16 by 9, which a
        /// browser's often is, to its width (0), so nothing is cut off at the sides.
        /// </summary>
        public static float Fit(int width, int height) => width * 9 < height * 16 ? 0 : 1;

        /// <summary>One frame: what the game is doing decides what shows.</summary>
        public void Tick(float dt)
        {
            Account.Tick();
            if (_app.League != null && _app.Match is { IsOver: true } done && !ReferenceEquals(done, _kept))
            {
                // A league's game is over: its result goes to disk at once, and then to the league. (A solo league is on this disk.)
                _kept = done;
                if (_app.League.Solo) Screens.Book(ResultBuilder.Build(done));
                else
                {
                    Account.Keep(_app.League, ResultBuilder.Build(done));
                    _ = Account.Send();
                    _again = 0;
                }
            }
            if (Account.Trouble && (_app.Current != MatchApp.Mode.Live || _app.Match is { IsOver: true }) && (_again += dt) > Resend)
            {
                _again = 0;
                _ = Account.Send();
            }
            var busy = Account.Sending || (_app.League != null && _app.Match is { IsOver: false });
            if (busy != _busy) Site.Busy(_busy = busy);
            if (_app.Current == MatchApp.Mode.Live && Screens.Open == Screens.Page.None && _app.Match != null)
            {
                _over = _app.Match.IsOver && !_app.ReplayComing ? _over + dt : 0;
                if (_over > FinalWait) Screens.Go(Screens.Page.Final);
                else if (_app.PeriodOver && !_app.Match.IsOver) Screens.Go(Screens.Page.Intermission);
            }
            Hud.Update(_app, dt);
            Film.When = Screens.Career != null ? Screens.Career.When : (System.Func<HockeyGM.Match.Career.ClipInfo, string>?)null;
            Screens.Update(dt);
            Film.Update(_app); // (after the screens: one of them may have begun a scene just now, and its first picture is black)
        }
    }
}
