#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using HockeyGM.Match;
using HockeyGM.Match.Contract;
using HockeyGM.Match.Online;
using UnityEngine;
using UnityEngine.UIElements;

namespace HockeyGM.Game
{
    /// <summary>
    /// Playing friends on their own computers, or with them, up to five a side: open a room and tell them its code, or type theirs. Nobody needs an account. Everybody
    /// takes a place, and the host drops the puck. The computer plays in the places nobody has taken.
    /// </summary>
    public sealed class OnlineScreen : WebsitePage
    {
        private readonly Action _back, _leave, _play;
        private readonly Action<VisualElement> _teams;
        private readonly Func<MatchSetup> _setup;
        private readonly Func<OnlineRoom, bool> _in;
        private OnlineRoom? _room;
        private string _drawn = "";
        private Button? _drop;

        /// <param name="teams">Puts the two teams to choose from in.</param>
        /// <param name="setup">The game as it's been chosen, with a place for everybody in its people.</param>
        /// <param name="into">There's a room now. It says whether this page is still up to show it.</param>
        /// <param name="play">The puck is dropped.</param>
        public OnlineScreen(VisualElement panel, LeagueAccount account, OnlineRoom? room, Action<VisualElement> teams, Func<MatchSetup> setup, Func<OnlineRoom, bool> into, Action play, Action leave, Action back) : base(panel, account)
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
                    Say("Copied. Send it to your friends.");
                });
                if (_room.Hosting) (_drop = Foot.Press("Drop the puck", _play, "button main first")).SetEnabled(false);
                Update();
                return;
            }
            Foot.Press("Back", _back);
            var name = Field("Your name", "name", Known(Account), 20);
            name.RegisterValueChangedCallback(e => Prefs.Name = e.newValue.Trim());
            // (A code that has just been copied from a friend's message is the one he's here to type.)
            var copied = RelayDesk.Tidy(GUIUtility.systemCopyBuffer is { Length: < 20 } c ? c : "");
            var code = Field("Friend's code", "room", RelayDesk.Could(copied) ? copied : "", 14);
            void Join() => Busy("Looking for the game...", async () => Enter(await OnlineRoom.Join(Account, code.value, name.value)));
            code.RegisterCallback<KeyDownEvent>(e =>
            {
                if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) Join();
            }, TrickleDown.TrickleDown);
            code.parent.Press("Join", Join, "button").name = "Join";
            Body.Text("Or host one: your computer runs the game, and your friends type the code you get.", "online-or");
            _teams(Body);
            Body.Pick("People on your team", new[] { "1", "2", "3", "4", "5" }, Prefs.Mates - 1, i => Many(() => Prefs.Mates = i + 1));
            Body.Pick("On the other team", new[] { "0", "1", "2", "3", "4", "5" }, Prefs.Rivals, i => Many(() => Prefs.Rivals = i));
            if (Prefs.Mates >= Kept)
                Body.Pick("Your position", Places, Math.Max(0, Array.IndexOf(Places, Prefs.Place)), i => Prefs.Place = Places[i]);
            Body.Pick("Computer players", MatchApp.LevelNames, Math.Max(0, Array.IndexOf(MatchApp.Levels, Prefs.Level)), i => Prefs.Level = MatchApp.Levels[i]);
            Body.Pick("Periods", MatchApp.PeriodChoices.Select(n => $"{n} min").ToArray(), Math.Max(0, Array.IndexOf(MatchApp.PeriodChoices, Prefs.Minutes)), i => Prefs.Minutes = MatchApp.PeriodChoices[i]);
            Body.Pick("Your team is", new[] { "At home", "Away" }, Prefs.AtHome ? 0 : 1, i => Prefs.AtHome = i == 0);
            _opens = Foot.Press("Open a room", () => Busy("Opening a room...", async () => Enter(await OnlineRoom.Open(Account, _setup()))), "button main first");
            _opens.SetEnabled(Prefs.Mates + Prefs.Rivals > 1);
        }

        /// <summary>What he's called: as he has said, or as the website knows him.</summary>
        public static string Known(LeagueAccount account) => Prefs.Name != "" ? Prefs.Name : account.Name;

        private Button? _opens;

        /// <summary>This many on a side keep a position each, so that nobody fights over the puck. Fewer switch from man to man.</summary>
        public const int Kept = 3;
        public static readonly string[] Places = { "C", "LW", "RW", "LD", "RD" };

        private void Many(Action change)
        {
            var kept = Prefs.Mates >= Kept;
            change();
            if (kept != Prefs.Mates >= Kept) Body.schedule.Execute(Draw);
            else _opens?.SetEnabled(Prefs.Mates + Prefs.Rivals > 1);
        }

        /// <summary>Everybody's place: the host's first, his team's, and the other's.</summary>
        public static List<Person> People(string here, string there, string name, int mates, int rivals, string place)
        {
            var all = new List<Person>();
            void Side(string side, int count, IEnumerable<string> places)
            {
                var p = places.ToList();
                for (var i = 0; i < count; i++) all.Add(new Person { Side = side, Position = count >= Kept ? p[i] : null });
            }
            Side(here, mates, Places.OrderBy(p => p != place));
            Side(there, rivals, Places);
            all[0].Name = name;
            return all;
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
            string State(int i) => i == room.Me ? "Here" : room.Names[i] == "" ? "Free" : !room.There(i) && !(room.Hosting && room.Match.Here(i)) ? "Gone quiet"
                : (room.Hosting ? room.Match.Here(i) : room.Match.Here(room.Me)) ? "Connected" : "Connecting...";
            var now = string.Join("|", room.Names.Select((n, i) => $"{n} {State(i)}")) + room.Stuck;
            if (now == _drawn) return;
            _drawn = now;
            Body.Clear();
            if (room.Hosting)
            {
                Body.Text(room.Names.Length > 2 ? "Tell your friends this code. They press Play online and type it." : "Tell your friend this code. They press Play online and type it.", "wrap");
                Body.Text(room.Id, "online-code");
            }
            Body.Text(room.Match.Game?.Match.Setup is { } s ? $"{s.Away.City} at {s.Home.City}, {s.Rules.PeriodSeconds / 60}-minute periods" : "", "dim");
            // One column for each team there are places on.
            var sides = Body.Box("online-sides");
            var full = room.Sides.GroupBy(x => x).Any(g => g.Count() > 4); // (no room for a second line each)
            foreach (var side in room.Sides.Distinct())
            {
                var box = sides.Box("online-side");
                var team = room.Match.Game?.Match.Setup is { } g ? (side == "home" ? g.Home : g.Away).City : side == "home" ? "Home" : "Away";
                box.Text(team, "looks-title");
                for (var i = 0; i < room.Names.Length; i++)
                {
                    if (room.Sides[i] != side) continue;
                    var seat = i;
                    var row = box.Box("league-card");
                    if (room.Positions[i] != "") row.Text(room.Positions[i], "online-place");
                    var words = row.Box("league-words");
                    var kept = room.Names[i] == "" && room.KeptFor[i] != "";
                    words.Text(kept ? room.KeptFor[i] : room.Names[i] == "" ? "The computer" : i == room.Me ? $"{room.Names[i]} (you)" : room.Names[i], "league-game");
                    if (!full) words.Text(kept ? "has been asked, in the league" : room.Names[i] == "" ? "until somebody takes this place" : i == 0 ? "hosts the game" : room.Positions[i] == "" ? "goes from man to man" : "", "dim");
                    if (kept) row.Text("Not here yet", "online-state");
                    else if (room.Names[i] == "" && !room.Hosting) row.Press("Take it", () => Busy("", () => room.Sit(seat)), "button").name = "Take " + i;
                    else row.Text(State(i), "online-state" + (State(i) is "Here" or "Connected" ? " good" : ""));
                }
            }
            var ready = room.Ready;
            if (_drop != null)
            {
                var was = _drop.enabledSelf;
                _drop.SetEnabled(ready);
                if (ready && !was) _drop.Focus();
            }
            if (room.Stuck)
                Say(room.Hosting ? "The two computers can't reach each other, not even by the relay. Check that no firewall stops the game, or let your friend host."
                    : "The two computers can't reach each other, not even by the relay. Check that no firewall stops the game, or host it yourself.", true);
            else if (!room.Hosting && room.Match.Here(room.Me)) Say("The host drops the puck.");
            else Say("");
        }
    }
}
