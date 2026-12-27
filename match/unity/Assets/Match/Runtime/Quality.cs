#nullable enable
using System;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace HockeyGM.Game
{
    /// <summary>
    /// How much is asked of the graphics card. High is the game as it's meant to look; Medium and Low leave out what costs the most
    /// and is missed the least. Nothing in a game depends on it. A picture is about 2.5 million triangles, so what counts most is how
    /// many times they're drawn: once for the picture, and again for the corners, the ice's reflection and each part of the shadows.
    /// </summary>
    public static class Quality
    {
        public static readonly string[] Names = { "Low", "Medium", "High" };

        /// <summary>For measuring: "-graphics 0" on the command line, whatever the settings say.</summary>
        public static int? Told = From(Environment.GetCommandLineArgs());
        private static UniversalRenderPipelineAsset? _own;

        public static int Level => Told ?? Prefs.Graphics;

        /// <summary>The ice's reflection is filmed at the screen's size over this; 0 is no filmed reflection, only the shine of the lamps.</summary>
        public static int Mirror => Level switch { 0 => 0, 1 => 3, _ => 2 };

        /// <summary>The ice reflects the crowd too, which is a second crowd to draw.</summary>
        public static bool MirrorsCrowd => Level == 2;

        /// <summary>Which renderer draws the game: the first shades corners, for which everything is drawn an extra time. The second doesn't.</summary>
        public static int Renderer => Level == 2 ? 0 : 1;

        /// <summary>Shadows with soft edges.</summary>
        public static bool Soft => Level > 0;

        /// <summary>Times how far off the crowd is still drawn finely.</summary>
        public static float Crowd => Level switch { 0 => 0, 1 => 0.7f, _ => 1 };

        /// <summary>The first guess, from the graphics card: one built into the processor gets Low, a small one Medium.</summary>
        public static int Guess(string card, int megabytes)
        {
            bool Has(string s) => card.IndexOf(s, StringComparison.OrdinalIgnoreCase) >= 0;
            var builtIn = Has("Intel") && !Has("Arc") || Has("Radeon") && Has("Graphics") && !Has("RX") && !Has("Pro");
            return builtIn || megabytes < 2500 ? 0 : megabytes < 5000 ? 1 : 2;
        }

        public static int Guess() => Guess(SystemInfo.graphicsDeviceName, SystemInfo.graphicsMemorySize);

        /// <summary>Put it into effect, at once. (Not in the editor, where it would be written into the project's own settings.)</summary>
        public static void Apply()
        {
            if (Application.isEditor) return;
            if (_own == null)
            {
                if (UniversalRenderPipeline.asset is not { } asset) return;
                _own = UnityEngine.Object.Instantiate(asset);
                QualitySettings.renderPipeline = _own;
            }
            (_own.renderScale, _own.msaaSampleCount, _own.shadowCascadeCount, _own.shadowDistance) = Level switch
            {
                0 => (0.75f, 2, 1, 70f),
                1 => (1f, 2, 2, 80f),
                _ => (1f, 4, 4, 110f),
            };
        }

        private static int? From(string[] args)
        {
            var i = Array.IndexOf(args, "-graphics");
            return i >= 0 && i + 1 < args.Length && int.TryParse(args[i + 1], out var n) ? Mathf.Clamp(n, 0, 2) : (int?)null;
        }
    }
}
