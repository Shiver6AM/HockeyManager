#nullable enable
using HockeyGM.Match.Sim;
using HockeyGM.Match.Sound;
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
        private float _over;

        public HudView Hud { get; private set; } = null!;
        public Screens Screens { get; private set; } = null!;
        public LeagueAccount Account { get; private set; } = null!;
        private CoreMatch? _kept;
        public VisualElement Root { get; private set; } = null!;

        /// <summary>The interface on screen, opened at the main menu.</summary>
        public static GameUi Attach(MatchApp app, LeagueAccount? account = null)
        {
            var go = new GameObject("Interface");
            go.SetActive(false);
            go.transform.SetParent(app.transform, false);
            var doc = go.AddComponent<UIDocument>();
            doc.panelSettings = Resources.Load<PanelSettings>("UI/Panel");
            var ui = go.AddComponent<GameUi>();
            go.SetActive(true);
            ui.Build(app, doc.rootVisualElement, account);
            app.StartDemo();
            ui.Screens.Go(Screens.Page.Main);
            Ui.Pressed = () => app.Booth?.Say(Sfx.Click, 0.6f);
            _ = ui.Account.Send(); // a result that couldn't be sent last time
            return ui;
        }

        /// <summary>Make everything under <paramref name="root"/> (a test gives its own, without a panel).</summary>
        public void Build(MatchApp app, VisualElement root, LeagueAccount? account = null)
        {
            Account = account ?? new LeagueAccount(null);
            _app = app;
            Root = root;
            root.styleSheets.Add(Resources.Load<StyleSheet>("UI/Match"));
            root.AddToClassList("root");
            root.pickingMode = PickingMode.Ignore;
            Hud = new HudView(root);
            Screens = new Screens(root, app, Teams.Load(MatchApp.FixturesDir()), Account);
        }

        private void Update()
        {
            if (_app == null) return;
            var kb = Keyboard.current;
            var pad = Gamepad.current;
            if (kb?.escapeKey.wasPressedThisFrame == true || pad?.startButton.wasPressedThisFrame == true) Screens.Escape();
            else if (Screens.Open != Screens.Page.None && pad?.buttonEast.wasPressedThisFrame == true) Screens.Escape();
            else if (kb?.hKey.wasPressedThisFrame == true && _app.Current == MatchApp.Mode.Live)
            {
                if (Screens.Open == Screens.Page.None) Screens.Go(Screens.Page.Controls);
                else if (Screens.Open == Screens.Page.Controls) Screens.Back();
            }
            Tick(Time.unscaledDeltaTime);
        }

        /// <summary>One frame: what the game is doing decides what shows.</summary>
        public void Tick(float dt)
        {
            Account.Tick();
            if (_app.League != null && _app.Match is { IsOver: true } done && !ReferenceEquals(done, _kept))
            {
                // A league's game is over: its result goes to disk at once, and then to the league.
                _kept = done;
                Account.Keep(_app.League, ResultBuilder.Build(done));
                _ = Account.Send();
            }
            if (_app.Current == MatchApp.Mode.Live && Screens.Open == Screens.Page.None && _app.Match != null)
            {
                _over = _app.Match.IsOver && !_app.ReplayComing ? _over + dt : 0;
                if (_over > FinalWait) Screens.Go(Screens.Page.Final);
                else if (_app.PeriodOver && !_app.Match.IsOver) Screens.Go(Screens.Page.Intermission);
            }
            Hud.Update(_app, dt);
            Screens.Update(dt);
        }
    }
}
