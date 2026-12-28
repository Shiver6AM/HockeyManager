#nullable enable
using HockeyGM.Match.Sound;
using HockeyGM.Match.View;
using UnityEngine;

namespace HockeyGM.Game
{
    public enum Names
    {
        Everyone,
        YourTeam,
        Off,
    }

    /// <summary>The settings, remembered between runs.</summary>
    public static class Prefs
    {
        public static readonly string[] StickNames = { "Low", "Medium", "High" };
        private static readonly float[] StickPixels = { 220, 150, 100 };

        /// <summary>A build checking itself, or a test, never changes the owner's settings.</summary>
        public static bool ReadOnly;

        public static Names Names { get => (Names)Get("names", 0, 2); set => Set("names", (int)value); }
        public static int Stick { get => Get("stick", 1, 2); set => Set("stick", value); }
        /// <summary>How far the mouse goes for a full push of the skill stick.</summary>
        public static float StickTravel => StickPixels[Stick];
        /// <summary>What a gamepad's buttons do.</summary>
        public static PadScheme Scheme { get => (PadScheme)Get("scheme", 0, 1); set => Set("scheme", (int)value); }
        public static bool Vibration { get => Get("vibration", 1, 1) == 1; set => Set("vibration", value ? 1 : 0); }
        /// <summary>In a pro career, while he sits on the bench: 0 goes straight to his next shift, 1 is fast, 2 as it is.</summary>
        public static int Bench { get => Get("bench", 0, 2); set => Set("bench", value); }
        public static readonly string[] BenchNames = { "To your next shift", "Fast", "Watch it" };
        public static bool Hints { get => Get("hints", 1, 1) == 1; set => Set("hints", value ? 1 : 0); }
        public static string Mine { get => PlayerPrefs.GetString("mine", "REG"); set => Text("mine", value); }
        public static string Theirs { get => PlayerPrefs.GetString("theirs", "MIL"); set => Text("theirs", value); }
        public static string Level { get => PlayerPrefs.GetString("level", "pro"); set => Text("level", value); }
        public static int Minutes { get => PlayerPrefs.GetInt("minutes", 5); set => Set("minutes", value); }
        /// <summary>Online: people on your team, yourself too, and on the other one; and the position you keep when everybody keeps one.</summary>
        public static int Mates { get => Mathf.Max(1, Get("mates", 1, 5)); set => Set("mates", value); }
        public static int Rivals { get => Get("rivals", 1, 5); set => Set("rivals", value); }
        public static string Place { get => PlayerPrefs.GetString("place", "C"); set => Text("place", value); }
        /// <summary>What the others see you as. Empty until you've said.</summary>
        public static string Name { get => PlayerPrefs.GetString("name", ""); set => Text("name", value); }
        public static bool AtHome { get => Get("athome", 1, 1) == 1; set => Set("athome", value ? 1 : 0); }

        public static readonly string[] VolumeNames = { "Off", "Low", "Medium", "High" };
        private static readonly float[] Volumes = { 0, 0.3f, 0.65f, 1 };
        private static readonly string[] VolumeKeys = { "volume.rink", "volume.crowd", "volume.music" };

        /// <summary>How loud a kind of sound is, as one of <see cref="VolumeNames"/>.</summary>
        public static int Loudness(SoundGroup g) => Get(VolumeKeys[(int)g], 2, 3);
        public static void Loudness(SoundGroup g, int value) => Set(VolumeKeys[(int)g], value);
        public static float Volume(SoundGroup g) => Volumes[Loudness(g)];

        /// <summary>Goals are shown again, and games begin with the matchup card.</summary>
        public static bool Broadcast { get => Get("broadcast", 1, 1) == 1; set => Set("broadcast", value ? 1 : 0); }

        /// <summary>What's shown before the puck drops: one of <see cref="PreGame.Lengths"/>.</summary>
        public static int Evening { get => ReadOnly ? 2 : Get("evening", 0, 2); set => Set("evening", value); }

        /// <summary>Your team wears its third jersey.</summary>
        public static bool Third { get => Get("third", 0, 1) == 1; set => Set("third", value ? 1 : 0); }

        public static readonly string[] TextNames = { "Small", "Normal", "Large", "Largest" };
        private static readonly float[] TextScales = { 0.88f, 1, 1.15f, 1.3f };
        /// <summary>How large a league's pages are, as one of <see cref="TextNames"/>.</summary>
        public static int TextSize { get => _textSize ?? Get("text", 1, 3); set => Set("text", (int)(_textSize = value)); }
        /// <summary>(Remembered here too, so that a test or a build checking itself can change it without keeping it.)</summary>
        private static int? _textSize;
        public static float TextScale => TextScales[TextSize];

        /// <summary>Ask GitHub now and then if there's a newer version (<see cref="UpdateCheck"/>).</summary>
        public static bool Updates { get => Get("updates", 1, 1) == 1; set => Set("updates", value ? 1 : 0); }
        /// <summary>The day it last asked, and the release it was told of.</summary>
        public static string UpdateDay { get => PlayerPrefs.GetString("updates.day", ""); set => Text("updates.day", value); }
        public static string UpdateFound { get => PlayerPrefs.GetString("updates.found", ""); set => Text("updates.found", value); }

        /// <summary>How much is asked of the graphics card (<see cref="Quality"/>), guessed until it's been set.</summary>
        public static int Graphics
        {
            get => PlayerPrefs.HasKey("graphics") ? Get("graphics", 2, 2) : Quality.Guess();
            set => Set("graphics", value);
        }

        /// <summary>For a test: as if it had never been run before, until it has been shown something.</summary>
        public static bool Fresh;

        /// <summary>He's been shown how to play a game, and how to run a league. (A build checking itself isn't.)</summary>
        public static bool ShownGame { get => Shown("shown.game"); set => Show("shown.game", value); }
        public static bool ShownLeague { get => Shown("shown.league"); set => Show("shown.league", value); }
        private static bool Shown(string key) => ReadOnly ? !Fresh : Get(key, 0, 1) == 1;

        private static void Show(string key, bool value)
        {
            if (ReadOnly) Fresh = !value;
            else Set(key, value ? 1 : 0);
        }

        private static int Get(string key, int fallback, int most) => Mathf.Clamp(PlayerPrefs.GetInt(key, fallback), 0, most);

        private static void Set(string key, int value)
        {
            if (ReadOnly) return;
            PlayerPrefs.SetInt(key, value);
            Keep();
        }

        private static void Text(string key, string value)
        {
            if (ReadOnly) return;
            PlayerPrefs.SetString(key, value);
            Keep();
        }

        /// <summary>A browser page is closed without warning, so there settings are written as they change.</summary>
        public static void Keep()
        {
            if (Site.Here != null) PlayerPrefs.Save();
        }
    }
}
