#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;

namespace HockeyGM.Match.Design
{
    /// <summary>
    /// What a player looks like under his gear: skin, eyes, hair, beard and the shape of his face. Everybody has one, worked out from
    /// who he is so that it's always the same, until somebody chooses another.
    /// </summary>
    public sealed class Look
    {
        /// <summary>Skin from the fairest to the darkest.</summary>
        public static readonly (string Name, string Hex)[] Skins =
        {
            ("Porcelain", "#DDB7A4"), ("Fair", "#D1A58D"), ("Ruddy", "#C9967E"), ("Light", "#C09071"), ("Tan", "#B08160"),
            ("Olive", "#AB7E5C"), ("Brown", "#8D6146"), ("Deep brown", "#6E4935"), ("Dark", "#533629"), ("Ebony", "#3E2921"),
        };
        public static readonly (string Name, string Hex)[] HairColours =
        {
            ("Black", "#120E0C"), ("Espresso", "#22170F"), ("Dark brown", "#35241A"), ("Brown", "#4D3524"), ("Light brown", "#6E5138"),
            ("Dirty blond", "#8F7149"), ("Blond", "#B89560"), ("Auburn", "#5A2A18"), ("Ginger", "#96481F"), ("Grey", "#7C7874"), ("White", "#C9C5BE"),
        };
        public static readonly (string Name, string Hex)[] EyeColours =
        {
            ("Dark brown", "#2E1C10"), ("Brown", "#52321A"), ("Hazel", "#6B5228"), ("Green", "#4E6A42"), ("Blue", "#3E6C93"), ("Ice blue", "#7EA3B8"), ("Grey", "#69757C"),
        };
        /// <summary>The ways to wear it: what the game calls it, and the name of its model (none for what's only painted on).</summary>
        public static readonly (string Name, string Model)[] Hairs =
        {
            ("Shaved", ""), ("Buzz cut", ""), ("Cropped", "Crop"), ("Swept back", "Swept"), ("Flow", "Flow"), ("Long", "Long"), ("Mullet", "Mullet"), ("Curls", "Curls"), ("Wild", "Wild"),
        };
        public static readonly (string Name, string Model)[] Beards =
        {
            ("Clean", ""), ("Shadow", ""), ("Stubble", ""), ("Short", "Short"), ("Full", "Full"), ("Big", "Big"), ("Mountain man", "Mountain"),
            ("Moustache", "Moustache"), ("Horseshoe", "Horseshoe"), ("Goatee", "Goatee"), ("Mutton chops", "Chops"),
        };
        /// <summary>The ways a face can differ, each from -1 to 1 (the names of the head's shapes in match/art/head.py).</summary>
        public static readonly string[] Shapes =
        {
            "Wide", "Jaw", "Chin", "ChinWide", "Long", "Nose", "NoseWide", "NoseLong", "Bridge", "Bent", "Brow", "Lips", "Mouth", "Cheek", "Full", "Ears", "Lids", "BrowHigh", "Slope",
        };

        public int Skin { get; set; }
        public int Hair { get; set; }
        public int HairColour { get; set; }
        public int Beard { get; set; }
        public int BeardColour { get; set; }
        public int Eyes { get; set; }
        /// <summary>How much of it has gone grey, 0 to 1.</summary>
        public double Grey { get; set; }
        /// <summary>One number for each of <see cref="Shapes"/>.</summary>
        public double[] Face { get; set; } = new double[Shapes.Length];

        /// <summary>Which hair, beard and so on by the name the game shows.</summary>
        public static int Find((string Name, string)[] list, string name)
        {
            var i = Array.FindIndex(list, x => x.Name == name);
            return i < 0 ? throw new ArgumentException($"There's no \"{name}\"", nameof(name)) : i;
        }

        /// <summary>Numbers that follow from a name: the same name always gives the same ones.</summary>
        private sealed class Dice
        {
            private ulong _s;

            public Dice(string seed)
            {
                _s = 14695981039346656037;
                foreach (var c in seed) _s = unchecked((_s ^ c) * 1099511628211);
            }

            public double Next()
            {
                unchecked
                {
                    _s += 0x9E3779B97F4A7C15;
                    var z = _s;
                    z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9;
                    z = (z ^ (z >> 27)) * 0x94D049BB133111EB;
                    return ((z ^ (z >> 31)) >> 11) * (1.0 / 9007199254740992.0);
                }
            }

            /// <summary>One of several, the bigger numbers more often.</summary>
            public int Pick(IReadOnlyList<double> odds)
            {
                var x = Next() * odds.Sum();
                for (var i = 0; i < odds.Count; i++) if ((x -= odds[i]) < 0) return i;
                return odds.Count - 1;
            }

            /// <summary>Mostly near nought, now and then near one end.</summary>
            public double Lean() => Math.Clamp((Next() + Next() + Next() - 1.5) / 0.8, -1, 1);
        }

        /// <param name="who">Who he is: his id if he has one, or his name.</param>
        public static Look Of(string who, int age = 26)
        {
            var d = new Dice(who);
            var skin = d.Pick(new double[] { 10, 24, 14, 20, 9, 5, 4, 4, 3, 2 });
            // The darker the skin the darker the hair and eyes, mostly.
            var hairs = skin < 3 ? new double[] { 4, 12, 22, 24, 15, 9, 6, 4, 4, 0, 0 } : skin < 5 ? new double[] { 18, 26, 26, 16, 7, 3, 1, 1, 0.5, 0, 0 } : new double[] { 70, 24, 5, 1, 0, 0, 0, 0, 0, 0, 0 };
            var eyes = skin < 3 ? new double[] { 6, 20, 14, 12, 26, 14, 8 } : skin < 5 ? new double[] { 22, 38, 14, 8, 10, 4, 4 } : new double[] { 66, 30, 4, 0, 0, 0, 0 };
            var old = Math.Clamp((age - 29) / 12.0, 0, 1);
            var hair = d.Pick(new[] { 2 + 7 * old, 8 + 5 * old, 26, 18, 20 - 6 * old, 6, 3, skin > 5 ? 12 : 5, 2.5 });
            var grown = Math.Clamp((age - 18) / 7.0, 0, 1);  // a boy of eighteen hasn't much to show
            var beard = d.Pick(new[] { 24 - 10 * grown, 21.0, 20, 13 * grown, 8 * grown, 2.6 * grown, 1.3 * grown, 3, 0.7 * grown, 2.6 * grown, 0.5 * grown });
            var colour = d.Pick(hairs);
            var look = new Look { Skin = skin, Hair = hair, HairColour = colour, Eyes = d.Pick(eyes), Beard = beard, BeardColour = colour };
            // A fair man's beard often comes in redder than his hair.
            if (colour is >= 3 and <= 6 && d.Next() < 0.35) look.BeardColour = d.Next() < 0.6 ? 7 : 8;
            var grey = d.Next();
            look.Grey = age < 30 ? 0 : Math.Round(Math.Clamp((age - 30) / 14.0, 0, 1) * grey * grey * 0.8, 2);
            for (var i = 0; i < Shapes.Length; i++) look.Face[i] = Math.Round(d.Lean(), 2);
            // Broken noses come with the job.
            look.Face[Array.IndexOf(Shapes, "Bent")] = d.Next() < 0.18 ? Math.Round((d.Next() < 0.5 ? -1 : 1) * (0.4 + 0.6 * d.Next()), 2) : 0;
            return look;
        }
    }
}
