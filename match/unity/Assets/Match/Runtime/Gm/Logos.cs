#nullable enable
using System.Collections.Generic;
using System.Threading.Tasks;
using TeamDesign = HockeyGM.Match.Contract.TeamDesign;
using HockeyGM.Match.Design;
using HockeyGM.Season;
using UnityEngine;
using UnityEngine.UIElements;

namespace HockeyGM.Game.Gm
{
    /// <summary>
    /// The logos of a league's teams. A page can want all thirty-two at once, so they're painted on other threads and each
    /// appears when it's ready.
    /// </summary>
    public static class Logos
    {
        private const int Size = 192;

        private sealed class Mark
        {
            public Task<Raster>? Painting;
            public Texture2D? Picture;
            public readonly List<VisualElement> Waiting = new List<VisualElement>();
        }

        private static readonly Dictionary<string, Mark> Known = new Dictionary<string, Mark>();
        private static readonly List<Mark> Busy = new List<Mark>();

        /// <summary>The same design read again has the same picture.</summary>
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<TeamDesign, string> Looks = new System.Runtime.CompilerServices.ConditionalWeakTable<TeamDesign, string>();
        private static string Look(TeamDesign d) => Looks.GetValue(d, HockeyGM.Match.Contract.ContractJson.Write);

        public static VisualElement Logo(this VisualElement parent, TeamInfo team, string classes) => parent.Logo(team.Abbr, team.Colors, classes);

        public static VisualElement Logo(this VisualElement parent, string abbr, (string, string) colours, string classes)
        {
            var e = parent.Box("crest " + classes);
            var made = Designs.Made(abbr);
            var key = $"{abbr} {colours} {(made == null ? "" : Look(made))}";
            if (!Known.TryGetValue(key, out var logo) || logo.Painting == null && logo.Picture == null)
            {
                var d = Designs.Worn(abbr, colours);
                logo = Known[key] = new Mark { Painting = Work.Run(Designs.LogoPainter(d, d.Logo, Size, "#f4f6fa")) };
                Busy.Add(logo);
            }
            if (logo.Picture != null) e.style.backgroundImage = Background.FromTexture2D(logo.Picture);
            else logo.Waiting.Add(e);
            return e;
        }

        /// <summary>Hang up the ones that are done. Once a frame, a few at a time.</summary>
        public static void Tick()
        {
            var hung = 0;
            for (var i = Busy.Count - 1; i >= 0 && hung < 6; i--)
            {
                var logo = Busy[i];
                if (!logo.Painting!.IsCompleted) continue;
                Busy.RemoveAt(i);
                if (logo.Painting.Status == TaskStatus.RanToCompletion)
                {
                    logo.Picture = Designs.Picture(logo.Painting.Result, "Team logo");
                    logo.Picture.hideFlags = HideFlags.DontUnloadUnusedAsset;
                    foreach (var e in logo.Waiting) e.style.backgroundImage = Background.FromTexture2D(logo.Picture);
                }
                else Debug.LogException(logo.Painting.Exception);
                logo.Painting = null;
                logo.Waiting.Clear();
                hung++;
            }
        }
    }
}
