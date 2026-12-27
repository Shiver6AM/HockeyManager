#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using HockeyGM.Game.Gm;
using HockeyGM.Match.Career;
using HockeyGM.Season;
using UnityEngine;
using UnityEngine.UIElements;

namespace HockeyGM.Game.Pro
{
    /// <summary>What's kept of his own games: cut as they're played, on a page of its own, and shown when it matters.</summary>
    public sealed partial class CareerView
    {
        /// <summary>Opens the league he plays in, to look at.</summary>
        public Action? Around;
        /// <summary>Shows clips, and comes back here after.</summary>
        public Action<IReadOnlyList<string>>? Film;

        private ReelShelf? _shelf;
        private ReelShelf Shelf => _shelf ??= new ReelShelf(League.Folder);
        private List<(string File, ClipInfo Info)> _reel = new List<(string, ClipInfo)>();
        private bool _reelRead;
        /// <summary>One that's shown before anything else, for it only happens once.</summary>
        private string? _big;
        /// <summary>From this worth a clip is shown without being asked for.</summary>
        private const double Big = 12;

        /// <summary>Goals in the league before tonight, or nothing to count from in camp.</summary>
        private double GoalsBefore => Data is not { } d || d.Next == "camp" ? double.NaN : (d.Season?.G ?? 0) + (d.Playoffs?.G ?? 0) + d.Before.Sum(l => (l.Skater?.G ?? 0) + (l.PlayoffSkater?.G ?? 0));

        /// <summary>The game's in the league: what was cut from it is put away with its day on it.</summary>
        private async Task PutAway(List<Clip> clips, Task booked)
        {
            await booked;
            var games = (await League.MyCareer()).Career.Games;
            if (games.Count == 0) return;
            var g = games[games.Count - 1];
            foreach (var c in clips) (c.Info.Season, c.Info.Day) = ((int)g.Season, g.How == "camp" ? -1 - games.Count : (int)g.Day);
            var shelf = Shelf;
            _reel = await Task.Run(() =>
            {
                shelf.Keep(clips);
                return shelf.List();
            });
            _reelRead = true;
            _big = _reel.Where(x => x.Info.Worth >= Big && x.Info.Season == (int)g.Season && x.Info.Day == (int)g.Day).Select(x => x.File).FirstOrDefault();
            _stale = true;
        }

        private void ReadReel()
        {
            if (_reelRead) return;
            _reelRead = true;
            _reel = Shelf.List();
        }

        /// <summary>Whatever can't wait: true if it's on now.</summary>
        private bool ShowBig()
        {
            if (_big is not { } file || Film == null) return false;
            _big = null;
            Film(new[] { file });
            return true;
        }

        private IEnumerable<(string File, ClipInfo Info)> Of(CareerGame g, bool coachs) => _reel.Where(x => x.Info.Season == (int)g.Season && x.Info.Opponent == g.Opponent && Reel.IsTheCoachs(x.Info.Kind) == coachs
            && (g.How == "camp" ? x.Info.Day < 0 : x.Info.Day == (int)g.Day));

        /// <summary>"At Portland, 12 October".</summary>
        public string When(ClipInfo c)
        {
            var them = Data != null && Data.Teams.TryGetValue(c.Opponent, out var t) ? t.City : c.Opponent;
            return $"{(c.Home ? "At home to" : "At")} {them}, {(c.Day < 0 ? "in camp" : Words.Date(c.Season, c.Day))}";
        }

        private void Watch(IEnumerable<(string File, ClipInfo Info)> which)
        {
            var files = which.Reverse().Select(x => x.File).ToList(); // (the list has the newest first)
            if (files.Count > 0) Film?.Invoke(files);
        }

        // ---- Where they are ----

        /// <summary>In a game's report.</summary>
        private void ReelOf(VisualElement his, VisualElement coachs, CareerGame g)
        {
            ReadReel();
            var (mine, shown) = (Of(g, false).ToList(), Of(g, true).ToList());
            if (shown.Count > 0) coachs.Press($"The coach stopped the video: {Words.Some(shown.Count, "clip")}", () => Watch(shown), "solid quiet career-play").name = "coach's clips";
            if (mine.Count > 0) his.Press(mine.Count == 1 ? $"Watch it again: {mine[0].Info.Title}" : $"Watch it again: {Words.Some(mine.Count, "clip")}", () => Watch(mine), "solid quiet career-play").name = "clips";
        }

        /// <summary>The way to them from his home page, once there are any.</summary>
        private void ReelIn(VisualElement into)
        {
            ReadReel();
            var n = _reel.Count(x => !Reel.IsTheCoachs(x.Info.Kind));
            if (n > 0) into.Press($"Your reel: {Words.Some(n, "clip")}", () => Go(Page.Reel), "solid quiet career-play").name = "reel";
        }

        /// <summary>The year, at the end of it.</summary>
        private void ReelOfTheYear(VisualElement into, CareerPage d)
        {
            ReadReel();
            var best = _reel.Where(x => !Reel.IsTheCoachs(x.Info.Kind) && x.Info.Season == (d.Career.Games.Count > 0 ? (int)d.Career.Games[^1].Season : -1)).OrderByDescending(x => x.Info.Worth).Take(5).Select(x => x.File).ToHashSet();
            if (best.Count > 0) into.Press("The year on film", () => Watch(_reel.Where(x => best.Contains(x.File))), "solid quiet career-play").name = "year on film";
        }

        private void DrawReel(CareerPage d)
        {
            ReadReel();
            var c = Sheet(1, "talks");
            _head.Text("Your reel", "scene-title");
            var his = _reel.Where(x => !Reel.IsTheCoachs(x.Info.Kind)).ToList();
            if (his.Count == 0)
            {
                c[0].Text("Nothing yet. Play a game and what's worth keeping is kept.", "home-words");
                return;
            }
            c[0].Press("All of it", () => Watch(his), "solid career-play first").name = "all clips";
            foreach (var x in his)
            {
                var row = c[0].Box("voter");
                row.Text(x.Info.Title, "line-name");
                row.Text(When(x.Info), "voter-leans");
                var acts = row.Box("voter-acts");
                acts.Press("Watch", () => Film?.Invoke(new[] { x.File }), "view").name = "watch " + System.IO.Path.GetFileName(x.File);
            }
        }
    }
}
