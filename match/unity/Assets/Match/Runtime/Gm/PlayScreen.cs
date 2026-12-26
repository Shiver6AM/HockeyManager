#nullable enable
using System;
using System.Linq;
using System.Threading.Tasks;
using HockeyGM.Season;
using UnityEngine.UIElements;

namespace HockeyGM.Game.Gm
{
    /// <summary>Before playing the team's own game on the ice: the level and how long the periods are, as far as the league allows.</summary>
    public sealed class PlayScreen : LeaguePage<HomePage>
    {
        private Task<string>? _asked;

        public override string Title => "Play it";
        public override string Shape => "centre";
        protected override Task<HomePage> Read(ILeague league) => league.Home();

        internal override void Draw(VisualElement into)
        {
            var page = into.Box("tonight");
            if (Data.Own is not { Why: null } own || Frame.PlayGame is not { } play)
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
            page.Press("Drop the puck", () =>
            {
                if (_asked is { IsCompleted: false }) return;
                var asked = _asked = Frame.League.PlayOwnGame(level, length);
                Frame.Do(asked, () => play(asked.Result));
            }, "solid tall first");
            page.Press("Not now", () => Frame.Tab("Home"), "solid tall quiet");
            page.Text($"If you leave before the end, the game is still there to be played, from the opening faceoff.{(Frame.Overview?.Friends == null ? "" : " The league waits a few hours for the result.")}", "own-words");
        }
    }
}
