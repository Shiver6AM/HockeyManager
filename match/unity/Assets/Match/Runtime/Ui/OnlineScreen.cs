#nullable enable
using System;
using System.Linq;
using System.Threading.Tasks;
using HockeyGM.Match;
using HockeyGM.Match.Contract;
using UnityEngine;
using UnityEngine.UIElements;

namespace HockeyGM.Game
{
    /// <summary>
    /// Playing somebody on another computer, or with them: open a room and tell them its six letters, or type theirs. Once both are in it, the
    /// host drops the puck.
    /// </summary>
    public sealed class OnlineScreen : WebsitePage
    {
        private readonly Action _back, _leave, _play;
        private readonly Action<VisualElement> _teams;
        private readonly Func<bool, MatchSetup> _setup;
        private readonly Func<OnlineRoom, bool> _in;
        private OnlineRoom? _room;
        private string _drawn = "";
        private Button? _drop;

        /// <param name="teams">Puts the two teams to choose from in.</param>
        /// <param name="setup">The game as it's been chosen: together, or against each other.</param>
        /// <param name="into">There's a room now. It says whether this page is still up to show it.</param>
        /// <param name="play">The puck is dropped.</param>
        public OnlineScreen(VisualElement panel, LeagueAccount account, OnlineRoom? room, Action<VisualElement> teams, Func<bool, MatchSetup> setup, Func<OnlineRoom, bool> into, Action play, Action leave, Action back) : base(panel, account)
        {
            (_room, _teams, _setup, _in, _play, _leave, _back) = (room, teams, setup, into, play, leave, back);
            Draw();
        }

        private void Draw()
        {
            Body.Clear();
            Foot.Clear();
            (_drawn, _drop) = ("", null);
            if (_room != null)
            {
                Foot.Press("Leave the room", _leave);
                Foot.Press("Copy the code", () =>
                {
                    GUIUtility.systemCopyBuffer = _room.Id;
                    Say("Copied. Send it to your friend.");
                });
                if (_room.Hosting) (_drop = Foot.Press("Drop the puck", _play, "button main first")).SetEnabled(false);
                Update();
                return;
            }
            Foot.Press("Back", _back);
            if (!Account.SignedIn)
            {
                Body.Text("Play against a friend, or with one, each on your own computer. One of your computers runs the game, and the website only introduces them.", "wrap");
                Body.Text("Both of you need an account there. On the website, open a league, press Play at the top, and get a code.", "dim wrap");
                SignIn(() =>
                {
                    Draw();
                    Say("");
                    return Task.CompletedTask;
                });
                return;
            }
            var code = Field("Friend's code", "room", "", 7);
            void Join() => Busy("Looking for the game...", async () => Enter(await OnlineRoom.Join(Account, code.value)));
            code.RegisterCallback<KeyDownEvent>(e =>
            {
                if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) Join();
            }, TrickleDown.TrickleDown);
            code.parent.Press("Join", Join, "button").name = "Join";
            Body.Text("Or host one: your computer runs the game.", "online-or");
            _teams(Body);
            Body.Pick("You play", new[] { "Against each other", "On the same team" }, Prefs.Together ? 1 : 0, i => Prefs.Together = i == 1);
            Body.Pick("Computer players", MatchApp.LevelNames, Math.Max(0, Array.IndexOf(MatchApp.Levels, Prefs.Level)), i => Prefs.Level = MatchApp.Levels[i]);
            Body.Pick("Periods", MatchApp.PeriodChoices.Select(n => $"{n} min").ToArray(), Math.Max(0, Array.IndexOf(MatchApp.PeriodChoices, Prefs.Minutes)), i => Prefs.Minutes = MatchApp.PeriodChoices[i]);
            Body.Pick("Your team is", new[] { "At home", "Away" }, Prefs.AtHome ? 0 : 1, i => Prefs.AtHome = i == 0);
            Foot.Press("Open a room", () => Busy("Opening a room...", async () => Enter(await OnlineRoom.Open(Account, _setup(Prefs.Together)))), "button main first");
        }

        private void Enter(OnlineRoom room)
        {
            if (!_in(room)) return;
            _room = room;
            Draw();
            Say("");
        }

        /// <summary>Who's here, once a frame; drawn again when it changes.</summary>
        public void Update()
        {
            if (_room is not { } room) return;
            string State(int i) => i == room.Me ? "Here" : room.Names[i] == "" ? "Waiting for them to join"
                : (room.Hosting ? room.Match.Here(i) : room.Match.Here(room.Me)) ? "Connected" : "Connecting...";
            var now = string.Join("|", room.Names.Select((n, i) => $"{n} {State(i)}")) + room.Stuck;
            if (now == _drawn) return;
            _drawn = now;
            Body.Clear();
            if (room.Hosting)
            {
                Body.Text("Tell your friend this code. They press Play online and type it.", "wrap");
                Body.Text(room.Id, "online-code");
            }
            var together = room.Sides.Distinct().Count() == 1;
            Body.Text(room.Match.Game?.Match.Setup is { } s ? $"{s.Away.City} at {s.Home.City}, {s.Rules.PeriodSeconds / 60}-minute periods, {(together ? "both on the same team" : "against each other")}" : "", "dim");
            for (var i = 0; i < room.Names.Length; i++)
            {
                var row = Body.Box("league-card");
                var words = row.Box("league-words");
                words.Text(room.Names[i] == "" ? "Your friend" : i == room.Me ? $"{room.Names[i]} (you)" : room.Names[i], "league-game");
                var team = room.Match.Game?.Match.Setup is { } g ? (room.Sides[i] == "home" ? g.Home : g.Away).City : "";
                words.Text(i == 0 ? $"{team}{(team == "" ? "" : ", ")}hosts the game" : team, "dim");
                row.Text(State(i), "online-state" + (State(i) is "Here" or "Connected" ? " good" : ""));
            }
            var ready = room.Hosting && Enumerable.Range(0, room.Names.Length).All(room.Match.Here);
            if (_drop != null)
            {
                var was = _drop.enabledSelf;
                _drop.SetEnabled(ready);
                if (ready && !was) _drop.Focus();
            }
            if (room.Stuck)
                Say(room.Hosting ? $"The two computers can't reach each other. Let your friend host instead, or open UDP port {room.Port} to this computer on your router."
                    : "The two computers can't reach each other. Try hosting it yourself instead, and have your friend join.", true);
            else if (!room.Hosting && room.Match.Here(room.Me)) Say("The host drops the puck.");
            else Say("");
        }
    }
}
