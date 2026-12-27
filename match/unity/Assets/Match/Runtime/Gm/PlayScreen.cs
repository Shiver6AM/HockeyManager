#nullable enable
using System;
using System.Linq;
using System.Threading.Tasks;
using HockeyGM.Season;
using UnityEngine.UIElements;

namespace HockeyGM.Game.Gm
{
    /// <summary>
    /// Before playing the team's own game on the ice: the level and how long the periods are, as far as the league allows, and who else plays:
    /// friends on your team, and in a friends' league the other team's manager (stage S15).
    /// </summary>
    public sealed class PlayScreen : LeaguePage<HomePage>
    {
        private Task<string>? _asked;
        /// <summary>People on your team, yourself too, and on the other one. That may be nobody only where the computer can have it.</summary>
        private int _mates = 1, _rivals = -1;
        private bool Together => _mates + _rivals > 1;
        private string Go => Together ? "Open a room" : "Drop the puck";

        public override string Title => "Play it";
        public override string Shape => "centre";
        protected override Task<HomePage> Read(ILeague league) => league.Home();

        internal override void Draw(VisualElement into)
        {
            var page = into.Box("tonight");
            if (Data.Own is not { } own || own.Why != null && !(own.Online && Frame.PlayTogether != null) || Frame.PlayGame is not { } play)
            {
                page.Text(Data.Own?.Why ?? "Your team has no game to play", "tonight-when");
                page.Press("Back", () => Frame.Tab("Home"), "solid tall first");
                return;
            }
            page.Text(own.Home ? "Tonight, at home" : "Tonight, on the road", "tonight-when");
            if (Data.Opponent != null) page.Text($"{(own.Home ? "Against" : "At")} {Data.Opponent.Team.City}", "side-title");
            // Starting from what you used last.
            var levels = MatchApp.Levels.Skip(Math.Max(0, Array.IndexOf(MatchApp.Levels, own.Easiest))).ToArray();
            var minutes = MatchApp.PeriodChoices.Where(m => m >= own.Shortest).ToArray();
            var level = levels.Contains(Prefs.Level) ? Prefs.Level : levels[0];
            var length = minutes.Contains(Prefs.Minutes) ? Prefs.Minutes : minutes[0];
            var choices = page.Box("play-choices");
            choices.Pick("Difficulty", levels.Select(l => MatchApp.LevelNames[Array.IndexOf(MatchApp.Levels, l)]).ToArray(), Array.IndexOf(levels, level), i => Prefs.Level = level = levels[i]);
            choices.Pick("Periods", minutes.Select(m => $"{m} min").ToArray(), Array.IndexOf(minutes, length), i => Prefs.Minutes = length = minutes[i]);
            Button drop = null!;
            var fewest = own.Why == null ? 0 : 1;
            if (_rivals < fewest) _rivals = fewest;
            if (own.Online && Frame.PlayTogether != null)
            {
                void Many(Action change)
                {
                    var kept = _mates >= OnlineScreen.Kept;
                    change();
                    drop.text = Go;
                    if (kept != _mates >= OnlineScreen.Kept) Frame.Redraw();
                }
                choices.Pick("Your team", new[] { "Just you", "2 people", "3", "4", "5" }, _mates - 1, i => Many(() => _mates = i + 1));
                if (_mates >= OnlineScreen.Kept)
                    choices.Pick("You play", OnlineScreen.Places, Math.Max(0, Array.IndexOf(OnlineScreen.Places, Prefs.Place)), i => Prefs.Place = OnlineScreen.Places[i]);
                if (own.Rival != null)
                    choices.Pick("Other team", new[] { "Computer", "1 person", "2 people", "3", "4", "5" }.Skip(fewest).ToArray(), _rivals - fewest, i => Many(() => _rivals = i + fewest));
            }
            drop = page.Press(Go, () =>
            {
                if (_asked is { IsCompleted: false }) return;
                if (!Together)
                {
                    var asked = _asked = Frame.League.PlayOwnGame(level, length);
                    Frame.Do(asked, () => play(asked.Result));
                    return;
                }
                var people = OnlineScreen.People(own.Home ? "home" : "away", own.Home ? "away" : "home", "", _mates, _rivals, Prefs.Place);
                var opened = _asked = Frame.League.PlayOwnGame(level, length, people.Select(p => new Chair { Home = p.Side == "home", Position = p.Position }).ToList());
                Frame.Do(opened, () => Frame.Do(Frame.PlayTogether!(opened.Result, people)));
            }, "solid tall first");
            // (In a league of your own that's asked for beside this, and for anybody's game.)
            if (own.Why == null && Frame.Overview?.Friends != null && Frame.WatchGame is { } watch)
                page.Press("Let the computer play, and watch", () =>
                {
                    if (_asked is { IsCompleted: false }) return;
                    var asked = _asked = Frame.League.PlayOwnGame(level, length);
                    Frame.Do(asked, () => watch(asked.Result, false));
                }, "solid tall quiet").name = "on the ice";
            page.Press("Not now", () => Frame.Tab("Home"), "solid tall quiet");
            if (Frame.PlayTogether == null && Site.Here == null) page.Text("To play it with friends on their own computers, sign in under Friends' leagues on the main menu first.", "own-words");
            else if (own.Rival != null) page.Text($"{own.Rival} has the other team. Against them, it counts once both of your computers have sent the same result.", "own-words");
            page.Text($"If you leave before the end, the game is still there to be played, from the opening faceoff.{(Frame.Overview?.Friends == null ? "" : " The league waits a few hours for the result.")}", "own-words");
        }
    }
}
