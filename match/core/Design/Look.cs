#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using HockeyGM.Match.Contract;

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
            ("Porcelain", "#D3AB97"), ("Fair", "#CB9E86"), ("Ruddy", "#C9967E"), ("Light", "#C09071"), ("Tan", "#B08160"),
            ("Olive", "#AB7E5C"), ("Brown", "#8D6146"), ("Deep brown", "#775039"), ("Dark", "#634231"), ("Ebony", "#523629"),
        };
        public static readonly (string Name, string Hex)[] HairColours =
        {
            ("Black", "#120E0C"), ("Espresso", "#22170F"), ("Dark brown", "#35241A"), ("Brown", "#4D3524"), ("Light brown", "#6E5138"),
            ("Dirty blond", "#8C6A45"), ("Blond", "#B88C5C"), ("Auburn", "#5A2A18"), ("Ginger", "#96481F"), ("Grey", "#7C7874"), ("White", "#C9C5BE"),
        };
        public static readonly (string Name, string Hex)[] EyeColours =
        {
            ("Dark brown", "#2E1C10"), ("Brown", "#52321A"), ("Hazel", "#6B5228"), ("Green", "#4E6A42"), ("Blue", "#3E6C93"), ("Ice blue", "#7EA3B8"), ("Grey", "#69757C"),
        };
        /// <summary>The ways to wear it: what the game calls it, and the name of its model (none for what's only painted on).</summary>
        public static readonly (string Name, string Model)[] Hairs =
        {
            ("Shaved", ""), ("Buzz cut", ""), ("Cropped", "Crop"), ("Swept back", "Swept"), ("Flow", "Flow"), ("Long", "Long"), ("Mullet", "Mullet"), ("Curls", "Curls"), ("Wild", "Wild"),
            ("Fade", "Fade"), ("Side part", "Parted"),
        };
        public static readonly (string Name, string Model)[] Beards =
        {
            ("Clean", ""), ("Shadow", ""), ("Stubble", ""), ("Short", "Short"), ("Full", "Full"), ("Big", "Big"), ("Mountain man", "Mountain"),
            ("Moustache", "Moustache"), ("Horseshoe", "Horseshoe"), ("Goatee", "Goatee"), ("Mutton chops", "Chops"),
            ("Circle beard", "Circle"), ("Chin strap", "Strap"),
        };
        /// <summary>How many faces there are to start from, or to blend: men made from scans of real ones (match/art/scan).</summary>
        public const int Faces = 32;
        /// <summary>The ways to change a face from there, each from -1 to 1 (the names of the head's shapes in match/art/scan/prepare.py).</summary>
        public static readonly string[] Shapes =
        {
            "Long", "Wide", "Full", "Cheek", "Jaw", "Chin", "ChinWide", "ChinLong", "Slope", "Brow", "BrowHigh", "EyeOpen", "Apart", "EyeDeep", "Tilt", "Nose", "NoseWide", "NoseLong", "Tip",
            "Bridge", "BridgeWide", "Mouth", "Lips", "MouthLow", "Corners", "EarBig", "EarOut", "Neck", "Bent",
        };
        /// <summary>Shapes that add up on the same part of a face, and how far they can go together (one alone always goes to 1).</summary>
        private static readonly (double Most, string[] Of)[] Together =
        {
            (1.0, new[] { "Nose", "NoseLong", "Bridge", "Tip" }), (1.0, new[] { "NoseWide", "BridgeWide", "Bent" }), (1.15, new[] { "Jaw", "Full", "Wide", "Cheek", "Neck" }),
            (1.0, new[] { "Chin", "ChinWide", "ChinLong", "Long" }), (1.1, new[] { "Brow", "BrowHigh", "EyeOpen", "Apart", "EyeDeep", "Tilt", "Slope" }), (1.0, new[] { "Mouth", "Lips", "MouthLow", "Corners" }),
        };
        /// <summary>And all of them.</summary>
        private const double MostOfAll = 1.75;
        /// <summary>What they were in the first way of writing a look down.</summary>
        private static readonly string[] FirstShapes =
        {
            "Wide", "Jaw", "Chin", "ChinWide", "Long", "Nose", "NoseWide", "NoseLong", "Bridge", "Bent", "Brow", "Lips", "Mouth", "Cheek", "Full", "EarOut", "EyeOpen", "BrowHigh", "Slope",
            "Apart", "Tilt", "Corners", "MouthLow", "", "Tip", "", "", "", "",
        };

        /// <summary>What his stick can be painted: the first is however his team has it.</summary>
        public static readonly (string Name, string Hex)[] StickColours =
        {
            ("The team's", ""), ("Black", "#0E0E10"), ("Carbon", "#2C2E33"), ("Grey", "#6B7178"), ("Silver", "#B4B9BF"), ("White", "#ECECE8"), ("Red", "#B01E2A"), ("Burgundy", "#5C1522"),
            ("Orange", "#D9601A"), ("Gold", "#B98A2E"), ("Yellow", "#E6C229"), ("Lime", "#A6D62B"), ("Green", "#1F7A3D"), ("Teal", "#12787C"), ("Sky", "#5BAEDD"), ("Blue", "#1F4FB0"),
            ("Navy", "#14234A"), ("Purple", "#5A2C8C"), ("Pink", "#E0559B"), ("Wood", "#B98F5E"),
        };
        /// <summary>How the blade is taped, the end of the shaft, and what's printed down it.</summary>
        public static readonly (string Name, string Model)[] Tapes = { ("Heel to toe", ""), ("The whole blade", ""), ("Middle", ""), ("Front half", ""), ("Just the toe", ""), ("Bare", "") };
        public static readonly (string Name, string Model)[] Grips = { ("Taped", ""), ("Taped long", ""), ("Only a knob", "") };
        public static readonly (string Name, string Model)[] Prints = { ("Name and stripes", ""), ("Name", ""), ("Stripes", ""), ("Plain", "") };
        /// <summary>What can be chosen about his stick, in the order it's written down.</summary>
        public enum StickPart { Shaft, Blade, Print, Tape, Grip, Taped, Gripped, Printed }
        private static readonly int[] StickHas = { StickColours.Length, StickColours.Length, StickColours.Length, StickColours.Length, StickColours.Length, Tapes.Length, Grips.Length, Prints.Length };

        /// <summary>One number for each <see cref="StickPart"/>, all nought for the stick his team gives him.</summary>
        public int[] Stick { get; set; } = new int[StickHas.Length];

        public int this[StickPart p]
        {
            get => Stick[(int)p];
            set => Stick[(int)p] = Math.Clamp(value, 0, StickHas[(int)p] - 1);
        }

        /// <summary>The colour chosen for a part of his stick, or null if it's the team's.</summary>
        public string? StickColour(StickPart p) => this[p] == 0 ? null : StickColours[this[p]].Hex;

        /// <summary>Which lengths of the blade have tape on them: the heel, the middle, the front, and round the toe.</summary>
        public (bool Heel, bool Mid, bool Front, bool Toe) Taping => this[StickPart.Taped] switch
        {
            0 => (true, true, true, false), 1 => (true, true, true, true), 2 => (false, true, false, false), 3 => (false, true, true, true), 4 => (false, false, true, true), _ => (false, false, false, false),
        };

        public int Skin { get; set; }
        public int Hair { get; set; }
        public int HairColour { get; set; }
        public int Beard { get; set; }
        public int BeardColour { get; set; }
        public int Eyes { get; set; }
        /// <summary>How much of it has gone grey, 0 to 1.</summary>
        public double Grey { get; set; }
        /// <summary>How the years and the job have marked his skin, 0 to 1.</summary>
        public double Age { get; set; }
        /// <summary>How far his hairline has gone back, 0 to 1.</summary>
        public double Recede { get; set; }
        /// <summary>How thick his eyebrows are, 0 to 1.</summary>
        public double Brows { get; set; } = 0.6;
        /// <summary>The two faces his is made of, and how much of the second there is in it, 0 to 1.</summary>
        public int From { get; set; }
        public int Toward { get; set; }
        public double Blend { get; set; }
        /// <summary>One number for each of <see cref="Shapes"/>.</summary>
        public double[] Face { get; set; } = new double[Shapes.Length];

        public Look Copy()
        {
            var copy = (Look)MemberwiseClone();
            copy.Face = (double[])Face.Clone();
            copy.Stick = (int[])Stick.Clone();
            return copy;
        }

        /// <summary>
        /// <see cref="Face"/> as it's drawn: a face can be changed as far as one real man differs from another, not that far in every
        /// way at once, so what adds up to more is brought back in proportion.
        /// </summary>
        public double[] Drawn()
        {
            var f = (double[])Face.Clone();
            void Hold(IEnumerable<int> which, double most)
            {
                var far = Math.Sqrt(which.Sum(i => f[i] * f[i]));
                if (far > most) foreach (var i in which) f[i] *= most / far;
            }
            foreach (var (most, of) in Together) Hold(of.Select(n => Array.IndexOf(Shapes, n)).ToArray(), most);
            Hold(Enumerable.Range(0, f.Length).ToArray(), MostOfAll);
            return f;
        }

        /// <summary>No look is longer than this written down (the website holds it to the same).</summary>
        public const int MostText = 260;

        private static int Part(double x) => (int)Math.Round(x * 100);

        /// <summary>
        /// In a line of text, to keep with the player: "2:" and then the numbers, in hundredths where they're parts of one. (So the
        /// lists above can be added to at their ends, but not put in another order.) His stick comes after a ";", if it's not only the team's.
        /// </summary>
        public string Write() => "2:" + string.Join(",", new[] { Skin, Hair, HairColour, Beard, BeardColour, Eyes, Part(Grey), Part(Age), Part(Recede), Part(Brows), From, Toward, Part(Blend) }
            .Concat(Face.Select(Part)).Select(n => n.ToString(CultureInfo.InvariantCulture)))
            + (Stick.Any(n => n != 0) ? ";" + string.Join(",", Stick.Select(n => n.ToString(CultureInfo.InvariantCulture))) : "");

        /// <summary>
        /// One that was written down, or null if it isn't a look. Numbers past the ends of the lists are brought back inside them.
        /// "1:" is how they were written when every face was one face pulled about: what can be is kept, on a face that follows from the rest.
        /// </summary>
        public static Look? Read(string? text)
        {
            if (text == null || text.Length > MostText) return null;
            var first = text.StartsWith("1:", StringComparison.Ordinal);
            if (!first && !text.StartsWith("2:", StringComparison.Ordinal)) return null;
            var halves = text.Substring(2).Split(';');
            List<int> n = new List<int>(), stick = new List<int>();
            static bool Numbers(string of, List<int> to)
            {
                foreach (var part in of.Split(','))
                {
                    if (!int.TryParse(part, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var k)) return false;
                    to.Add(k);
                }
                return true;
            }
            if (halves.Length > 2 || !Numbers(halves[0], n) || halves.Length > 1 && !Numbers(halves[1], stick)) return null;
            if (n.Count < (first ? 7 : 13)) return null;
            static int In(int k, int count) => Math.Clamp(k, 0, count - 1);
            static double Of1(int k) => Math.Clamp(k, 0, 100) / 100.0;
            var look = new Look
            {
                Skin = In(n[0], Skins.Length), Hair = In(n[1], Hairs.Length), HairColour = In(n[2], HairColours.Length), Beard = In(n[3], Beards.Length), BeardColour = In(n[4], HairColours.Length),
                Eyes = In(n[5], EyeColours.Length), Grey = Of1(n[6]),
            };
            for (var i = 0; i < StickHas.Length && i < stick.Count; i++) look[(StickPart)i] = stick[i];
            if (first)
            {
                var d = new Dice(text);
                (look.From, look.Toward, look.Blend) = ((int)(d.Next() * Faces), (int)(d.Next() * Faces), Math.Round(d.Next() * 0.5, 2));
                look.Age = Math.Round(0.15 + 0.6 * look.Grey, 2);
                for (var i = 0; i < FirstShapes.Length && i + 7 < n.Count; i++)
                    if (Array.IndexOf(Shapes, FirstShapes[i]) is >= 0 and var at) look.Face[at] = Math.Round(Math.Clamp(n[i + 7], -100, 100) * 0.006, 2);
                return look;
            }
            (look.Age, look.Recede, look.Brows, look.From, look.Toward, look.Blend) = (Of1(n[7]), Of1(n[8]), Of1(n[9]), In(n[10], Faces), In(n[11], Faces), Of1(n[12]));
            for (var i = 0; i < Shapes.Length && i + 13 < n.Count; i++) look.Face[i] = Math.Clamp(n[i + 13], -100, 100) / 100.0;
            return look;
        }

        /// <summary>What a player looks like: as somebody chose, or as it follows from who he is.</summary>
        public static Look Of(PlayerSetup p) => Read(p.Look) ?? Of(p.Id, p.Age);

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
            var eyes = skin < 3 ? new double[] { 8, 26, 18, 12, 21, 6, 9 } : skin < 5 ? new double[] { 22, 38, 14, 8, 10, 4, 4 } : new double[] { 66, 30, 4, 0, 0, 0, 0 };
            var old = Math.Clamp((age - 29) / 12.0, 0, 1);
            var hair = d.Pick(new[] { 2 + 7 * old, 8 + 5 * old, 26, 18, 20 - 6 * old, 6, 3, skin > 5 ? 12 : 5, 2.5, 13, 10 });
            var grown = Math.Clamp((age - 18) / 7.0, 0, 1);  // a boy of eighteen hasn't much to show
            var beard = d.Pick(new[] { 24 - 10 * grown, 21.0, 20, 13 * grown, 8 * grown, 2.6 * grown, 1.3 * grown, 3, 0.7 * grown, 2.6 * grown, 0.5 * grown, 4 * grown, 1.5 * grown });
            var colour = d.Pick(hairs);
            var look = new Look { Skin = skin, Hair = hair, HairColour = colour, Eyes = d.Pick(eyes), Beard = beard, BeardColour = colour };
            // A fair man's beard often comes in redder than his hair.
            if (colour is >= 3 and <= 6 && d.Next() < 0.35) look.BeardColour = d.Next() < 0.6 ? 7 : 8;
            var grey = d.Next();
            look.Grey = age < 30 ? 0 : Math.Round(Math.Clamp((age - 30) / 14.0, 0, 1) * grey * grey * 0.8, 2);
            // Mostly one of the faces, with something of another in it; and then his own.
            (look.From, look.Toward, look.Blend) = ((int)(d.Next() * Faces), (int)(d.Next() * Faces), Math.Round(d.Next() * 0.5, 2));
            for (var i = 0; i < Shapes.Length; i++) look.Face[i] = Math.Round(d.Lean() * 0.6, 2);
            look.Brows = Math.Round(0.35 + 0.6 * d.Next(), 2);
            // The years show on the skin first, and on the hairline of some.
            look.Age = Math.Round(Math.Clamp((age - 19) / 19.0 * (0.7 + 0.5 * d.Next()) + 0.08, 0, 1), 2);
            var thin = d.Next();
            look.Recede = Math.Round(Math.Clamp((thin - 0.45) * 1.3, 0, 1) * Math.Clamp((age - 22) / 12.0, 0, 1), 2);
            // Broken noses come with the job.
            look.Face[Array.IndexOf(Shapes, "Bent")] = d.Next() < 0.18 ? Math.Round((d.Next() < 0.5 ? -1 : 1) * (0.35 + 0.65 * d.Next()), 2) : 0;
            return look;
        }
    }
}
