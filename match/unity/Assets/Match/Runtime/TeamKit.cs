#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using HockeyGM.Match.Contract;
using HockeyGM.Match.Design;
using UnityEngine;

namespace HockeyGM.Game
{
    /// <summary>The design library, the designs people have made on this computer, and pictures of logos.</summary>
    public static class Designs
    {
        private static DesignParts? _parts;
        private static readonly Dictionary<string, Texture2D> Logos = new Dictionary<string, Texture2D>();

        public static DesignParts Parts => _parts ??= Library();

        private static DesignParts Library()
        {
            var p = DesignParts.Read(Resources.Load<TextAsset>("Design/parts").text);
            p.Pictures = Pictures.Get;
            return p;
        }

        /// <summary>Where designs are kept, one file a team; null keeps nothing (tests).</summary>
        public static string? Folder = null;

        private static string? PathOf(string abbr) => Folder == null ? null : Path.Combine(Folder, abbr + ".json");

        /// <summary>A sound design for this team: its own, or the one everybody starts with.</summary>
        public static TeamDesign For(TeamSetup t)
        {
            if (t.Design != null)
            {
                var errors = KitCheck.Errors(t.Design, Parts);
                if (errors.Count == 0) return t.Design;
                Debug.LogWarning($"{t.Abbr}'s design can't be used: {string.Join("; ", errors)}");
            }
            return Parts.Default(t.Abbr, t.Colors);
        }

        /// <summary>What the league that's open has its teams wear, by abbreviation, and whether what's made on this computer goes before it.</summary>
        private static Dictionary<string, TeamDesign> _league = new Dictionary<string, TeamDesign>();
        private static bool _here = true;
        private static readonly Dictionary<string, TeamDesign?> Known = new Dictionary<string, TeamDesign?>();

        /// <summary>
        /// A league has been opened, or somebody in it has designed something. In a friends' league everybody sees what its managers have made on
        /// the website, not what's made here.
        /// </summary>
        public static void In(Dictionary<string, string>? league, bool here)
        {
            (_league, _here) = (new Dictionary<string, TeamDesign>(), here);
            Known.Clear();
            foreach (var (abbr, json) in league ?? new Dictionary<string, string>())
                if (Read(json, out var problem) is { } d) _league[abbr] = d;
                else Debug.LogWarning($"{abbr}'s design can't be used: {problem}");
        }

        /// <summary>What was designed for a team of the league that's open, or null: it wears what every team starts with.</summary>
        public static TeamDesign? Made(string abbr)
        {
            if (!Known.TryGetValue(abbr, out var d)) Known[abbr] = d = (_here ? Saved(abbr) : null) ?? (_league.TryGetValue(abbr, out var l) ? l : null);
            return d;
        }

        /// <summary>What a team of the league that's open wears.</summary>
        public static TeamDesign Worn(string abbr, (string, string) colours) => Made(abbr) ?? Parts.Default(abbr, new[] { colours.Item1, colours.Item2 });

        /// <summary>The design made here for a team, or null.</summary>
        public static TeamDesign? Saved(string abbr)
        {
            var path = PathOf(abbr);
            if (path == null || !File.Exists(path)) return null;
            try
            {
                return Read(File.ReadAllText(path), out _);
            }
            catch (IOException e)
            {
                Debug.LogWarning($"Can't read {path}: {e.Message}");
                return null;
            }
        }

        /// <summary>A design from text, or null and what's wrong with it.</summary>
        public static TeamDesign? Read(string json, out string problem)
        {
            problem = "";
            try
            {
                if (json.Length > KitCheck.Bytes) throw new FormatException("it's too long");
                var d = ContractJson.ReadDesign(json);
                var errors = KitCheck.Errors(d, Parts);
                if (errors.Count == 0) return d;
                problem = errors[0];
            }
            catch (Exception e)
            {
                // Whatever is wrong with pasted text, it isn't a design.
                problem = e is FormatException ? e.Message : "it isn't a team design";
            }
            return null;
        }

        /// <summary>The teams that have a design made on this computer.</summary>
        public static List<string> Mine()
        {
            var all = new List<string>();
            if (Folder != null && Directory.Exists(Folder))
                foreach (var path in Directory.GetFiles(Folder, "*.json")) all.Add(Path.GetFileNameWithoutExtension(path));
            all.Sort(StringComparer.Ordinal);
            return all;
        }

        private static string? Unsent(string league) => Folder == null ? null : Path.Combine(Folder, "unsent", string.Concat(league.Split(Path.GetInvalidFileNameChars())) + ".json");

        /// <summary>Hold on to a design for a friends' league until the website has it (null for what the team started with).</summary>
        public static void Hold(string league, TeamDesign? d)
        {
            if (Unsent(league) is not { } path) return;
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, d == null ? "" : ContractJson.Write(d));
            Site.Save();
        }

        /// <summary>The website has it.</summary>
        public static void Sent(string league)
        {
            if (Unsent(league) is not { } path || !File.Exists(path)) return;
            File.Delete(path);
            Site.Save();
        }

        /// <summary>Whether there's one that never got there, and which.</summary>
        public static bool Held(string league, out TeamDesign? d)
        {
            d = null;
            if (Unsent(league) is not { } path || !File.Exists(path)) return false;
            var text = File.ReadAllText(path);
            return text == "" || (d = Read(text, out _)) != null;
        }

        public static void Save(string abbr, TeamDesign? d)
        {
            var path = PathOf(abbr);
            if (path == null) return;
            Known.Clear();
            Directory.CreateDirectory(Folder!);
            if (d == null) File.Delete(path);
            else File.WriteAllText(path, ContractJson.Write(d));
            Site.Save();
        }

        /// <summary>Put a team in the design made for it here, if there is one. Its colours go with it.</summary>
        public static void Wear(TeamSetup t)
        {
            t.Design = Saved(t.Abbr) ?? t.Design;
            if (t.Design != null) t.Colors = new List<string> { t.Design.Palette[0], t.Design.Palette[1] };
        }

        public static TeamDesign Copy(TeamDesign d) => ContractJson.ReadDesign(ContractJson.Write(d));

        /// <summary>A logo, with a thin light edge so a dark one shows on dark. Kept, so ask as often as you like.</summary>
        public static Texture2D Logo(TeamDesign d, bool alt = false)
        {
            var key = (alt ? "alt" : "logo") + ContractJson.Write(new TeamDesign { Palette = d.Palette, Logo = alt && d.Alt != null ? d.Alt : d.Logo });
            if (Logos.TryGetValue(key, out var t) && t != null) return t;
            if (Logos.Count > 60) // someone has been designing for a while
            {
                foreach (var old in Logos.Values) UnityEngine.Object.Destroy(old);
                Logos.Clear();
            }
            return Logos[key] = Picture(LogoSheet(d, alt && d.Alt != null ? d.Alt : d.Logo, 256, "#f4f6fa"), "Logo");
        }

        public static Raster LogoSheet(TeamDesign d, List<DesignLayer> layers, int size, string? edge) => LogoPainter(d, layers, size, edge)();

        /// <summary>A logo drawn, and still to be painted: that part takes longer, and can be done on another thread.</summary>
        public static Func<Raster> LogoPainter(TeamDesign d, List<DesignLayer> layers, int size, string? edge)
        {
            var artist = new Artist(Parts, d.Palette);
            var logo = artist.Logo(layers);
            var sheet = new Drawing(100, 100);
            if (edge != null) sheet.Items.AddRange(artist.Around(logo.Items, new DesignLine { Color = edge, Width = 1.5 }));
            sheet.Items.AddRange(logo.Items);
            return () =>
            {
                var r = new Raster(size, size);
                var margin = size * 0.035;
                r.Draw(sheet, margin, margin, size - 2 * margin, size - 2 * margin, (int)Math.Ceiling(margin));
                return r;
            };
        }

        /// <summary>To the graphics card: rows bottom up, smaller copies for the distance.</summary>
        public static Texture2D Picture(Raster r, string name, bool repeat = false) => Picture(Flip(r), r.W, r.H, name, repeat);

        internal static Texture2D Picture(byte[] pixels, int w, int h, string name, bool repeat)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, true) { name = name, wrapMode = repeat ? TextureWrapMode.Repeat : TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 8 };
            Fill(t, pixels);
            return t;
        }

        internal static byte[] Flip(Raster r)
        {
            var o = new byte[r.Pixels.Length];
            var row = r.W * 4;
            for (var y = 0; y < r.H; y++)
            {
                var to = (r.H - 1 - y) * row;
                Buffer.BlockCopy(r.Pixels, y * row, o, to, row);
                if (r.Cloth is byte[] cloth)
                    for (var x = 0; x < r.W; x++) o[to + x * 4 + 3] = cloth[y * r.W + x];
            }
            return o;
        }

        internal static void Fill(Texture2D t, byte[] pixels)
        {
            t.SetPixelData(pixels, 0);
            t.Apply(true);
        }
    }

    /// <summary>
    /// One team's uniform for a game, painted: a picture for each patterned piece, a colour for the rest, and each player's own
    /// jersey with his name and number. Jerseys are painted on other threads and put on as they're ready.
    /// </summary>
    public sealed class TeamKit
    {
        /// <summary>The jersey's picture: the body fills the lower part (hem at the bottom), the sleeves the top.</summary>
        private const int Size = 2048;
        /// <summary>
        /// The sharper pictures of what people look at: one of the crest, and one for each player of his back and, beside it, a sleeve.
        /// The shader has the same figures (Gear.shader, "Close").
        /// </summary>
        private const int CloseSize = 1024, LettersW = 1344, BackPixels = 924, SleeveAt = 932;

        public readonly TeamDesign Design;
        public readonly Uniform Uniform;

        private readonly Kit _kit;
        private readonly Raster _back;
        private readonly Texture2D _crest;
        private readonly bool _live;
        private readonly Dictionary<string, Texture2D> _pictures = new Dictionary<string, Texture2D>();
        private readonly List<(Task<byte[]> Paint, Material Jersey)> _waiting = new List<(Task<byte[]>, Material)>();
        private readonly List<Texture2D> _own = new List<Texture2D>();

        /// <summary>The big pictures: the jersey without a name, and the mask, which people look at up close.</summary>
        public sealed class Woven
        {
            public readonly Raster Jersey = Sewn(Size, Size), Mask = new Raster(2048, (int)(2048 * Kit.MaskH / Kit.MaskW));
            /// <summary>The front, close up; and his back and a sleeve, before he has a name and number.</summary>
            public readonly Raster Front = Sewn(CloseSize, CloseSize), Back = Sewn(LettersW, CloseSize);

            /// <summary>Everything the graphics card gets, ready for it: all that's left for the game's own thread is to hand it over.</summary>
            internal readonly Dictionary<string, (byte[] Pixels, int W, int H)> Sheets = new Dictionary<string, (byte[], int, int)>();

            private static Raster Sewn(int w, int h) => new Raster(w, h) { Cloth = new byte[w * h] };
        }

        /// <param name="woven">The uniform if it's painted already (<see cref="Weave"/>).</param>
        /// <param name="live">For somebody changing it as he watches: it isn't squeezed to save memory, which takes the time of several frames.</param>
        public TeamKit(TeamDesign design, Uniform uniform, string teamName, Woven? woven = null, bool live = false)
        {
            _live = live;
            (Design, Uniform) = (design, uniform);
            _kit = new Kit(Designs.Parts, design, uniform, teamName);
            woven ??= Weave(_kit)();
            _back = woven.Back;
            foreach (var (piece, sheet) in woven.Sheets)
                _pictures[piece] = piece is "Jersey" or "Front" ? Fabric(sheet.Pixels, sheet.W, sheet.H, piece == "Jersey") : Designs.Picture(sheet.Pixels, sheet.W, sheet.H, "Kit", true);
            _crest = _pictures["Front"];
        }

        /// <summary>The work of painting the big pictures, which any thread can do.</summary>
        public static Func<Woven> Weave(Kit kit)
        {
            // Drawn here (the library isn't for sharing between threads), painted there.
            var (body, sleeve, mask, top) = (kit.Body(), kit.Sleeve(), kit.Mask(), kit.FrontTop);
            var rest = new (string Piece, Drawing Draw, bool Sewn, int W, int H)[]
            {
                ("Socks", kit.Socks(), false, 256, 256), ("Pants", PantsSheet(kit), true, 1024, 512), ("Pads", kit.Pad(), true, 1024, 1024),
                ("Blocker", kit.Blocker(), true, 512, 512), ("Trapper", kit.Glove(), true, 512, 512),
            };
            return () =>
            {
                body = Needle.Sew(body);
                sleeve = Needle.Sew(sleeve);
                body.Items.AddRange(kit.Seams(false).Items);
                sleeve.Items.AddRange(kit.Seams(true).Items);
                var woven = new Woven();
                var r = woven.Jersey;
                var others = new byte[rest.Length][];
                (byte[] Jersey, byte[] Front, byte[] Mask) big = default;
                System.Threading.Tasks.Parallel.Invoke(
                    () =>
                    {
                        r.Draw(body, 0, Size * 0.4, Size, Size * 0.6, 8);
                        r.Draw(sleeve, 0, 0, Size / 2, Size * 0.38, 0);
                        r.Draw(sleeve, Size / 2, 0, Size / 2, Size * 0.38, 0);
                        Bleed(r, (int)(Size * 0.38));
                        big.Jersey = Designs.Flip(r);
                    },
                    () =>
                    {
                        woven.Mask.Draw(mask, 0, 0, woven.Mask.W, woven.Mask.H);
                        big.Mask = Designs.Flip(woven.Mask);
                    },
                    () =>
                    {
                        Close(woven.Front, body, Kit.FrontX, top, Kit.FrontW, 0, CloseSize);
                        big.Front = Designs.Flip(woven.Front);
                    },
                    () => System.Threading.Tasks.Parallel.For(0, rest.Length, k =>
                    {
                        var (_, draw, sewn, w, h) = rest[k];
                        var sheet = new Raster(w, h);
                        sheet.Draw(sewn ? Needle.Sew(draw) : draw, 0, 0, w, h);
                        others[k] = Designs.Flip(sheet);
                    }),
                    () =>
                    {
                        Close(woven.Back, sleeve, Kit.SleeveX, Kit.SleeveTop, Kit.SleeveCloseW, SleeveAt, LettersW - SleeveAt);
                        Close(woven.Back, body, Kit.BackX, Kit.BackTop, Kit.BackW, 0, BackPixels);
                    });
                woven.Sheets["Jersey"] = (big.Jersey, Size, Size);
                woven.Sheets["Front"] = (big.Front, CloseSize, CloseSize);
                woven.Sheets["Mask"] = (big.Mask, woven.Mask.W, woven.Mask.H);
                for (var k = 0; k < rest.Length; k++) woven.Sheets[rest[k].Piece] = (others[k], rest[k].W, rest[k].H);
                return woven;
            };
        }

        /// <summary>Paint part of a sheet, this many centimetres of it, into a strip of a close-up picture.</summary>
        private static void Close(Raster r, Drawing d, double x, double y, double wide, int at, int pixels)
        {
            double kx = pixels / wide, ky = CloseSize / Kit.CloseH;
            r.Draw(d, at - x * kx, -y * ky, d.W * kx, d.H * ky, 0, at, at + pixels);
        }

        /// <summary>Carry the cuffs' last row down into the gap, so the cuffs don't show the body's collar from afar.</summary>
        private static void Bleed(Raster r, int from)
        {
            for (var y = from; y < from + 12; y++) Buffer.BlockCopy(r.Pixels, (from - 1) * r.W * 4, r.Pixels, y * r.W * 4, r.W * 4);
        }

        public Color Colour(string c)
        {
            var (r, g, b) = Tone.Parse(_kit.Colour(c));
            return new Color((float)r, (float)g, (float)b);
        }

        /// <summary>The jersey as it looks from the stands.</summary>
        public Color Cloth => Colour(Uniform.Jersey.Base.A);
        /// <summary>The first colour of the team's that isn't the jersey's.</summary>
        public Color Second
        {
            get
            {
                foreach (var c in Design.Palette)
                    if (Tone.Apart(Tone.Parse(c), Tone.Parse(_kit.Colour(Uniform.Jersey.Base.A))) > 25) return Colour(c);
                return Color.white;
            }
        }

        /// <summary>What's printed on a shaft: the first of the team's colours that shows on it.</summary>
        private Color Printed(string shaft)
        {
            var on = Tone.Parse(shaft);
            foreach (var c in new[] { Uniform.Jersey.Base.A, "0", "1", "2" })
                if (Tone.Apart(Tone.Parse(_kit.Colour(c)), on) > 40) return Colour(c);
            return Color.white;
        }

        /// <summary>Dress a player. <paramref name="now"/>: paint his name and number before returning (tests, pictures).</summary>
        /// <param name="keep">He keeps the jersey he has on until the new one is ready.</param>
        /// <param name="look">What he looks like; without it, it follows from his name.</param>
        public void Dress(PlayerModel m, string name, string number, bool now = false, bool keep = false, Look? look = null)
        {
            void Wear(string piece, Texture2D t)
            {
                if (m.Piece(piece) is not Material mat) return;
                mat.SetTexture("_BaseMap", t);
                mat.SetTextureScale("_BaseMap", Vector2.one);
                Gear.Colour(mat, Color.white);
            }
            var u = Uniform;
            var him = look ?? Look.Of(name);
            m.Face(him);
            if (!keep) Sweater(m, null);
            Wear("Socks", _pictures["Socks"]);
            // The legs fill the lower 70% of the pants' picture; the waist above them is plain.
            Wear("Pants", _pictures["Pants"]);
            if (m.Goalie)
            {
                Wear("Pads", _pictures["Pads"]);
                Wear("Blocker", _pictures["Blocker"]);
                Wear("Trapper", _pictures["Trapper"]);
                Wear("Mask", _pictures["Mask"]);
                m.Paint("Cage", Colour(u.Goalie.Cage));
                m.Paint("Trim", Colour(u.Goalie.One));
            }
            m.Paint("Helmet", Colour(u.Helmet));
            m.Paint("Gloves", Colour(u.Gloves.Base));
            m.Paint("Cuffs", Colour(m.Goalie ? u.Goalie.Two : u.Gloves.Cuff));
            m.Paint("Rolls", Colour(u.Gloves.Rolls));
            m.Paint("Skates", Colour(u.Skates));
            m.Paint("Holders", Colour(u.Holders));
            Stick(m, him);
            if (m.Piece("Jersey") is not Material jersey || (name == "" && number == "")) return;
            // Drawn here (the library isn't for sharing between threads), painted there.
            var (letters, sleeve) = (_kit.Letters(name, number), _kit.SleeveNumber(number));
            byte[] Paint()
            {
                var r = _back.Copy();
                Close(r, Needle.Sew(sleeve), Kit.SleeveX, Kit.SleeveTop, Kit.SleeveCloseW, SleeveAt, LettersW - SleeveAt);
                Close(r, Needle.Sew(letters), Kit.BackX, Kit.BackTop, Kit.BackW, 0, BackPixels);
                return Designs.Flip(r);
            }
            if (now) PutOn(Paint(), jersey);
            else _waiting.Add((Work.Run(Paint), jersey));
        }

        /// <summary>
        /// His stick, in the team's colours but for what he's chosen. What he hasn't goes with what he has: the blade with the shaft, the
        /// grip with the tape, and the print in whichever of the team's colours shows on it.
        /// </summary>
        public void Stick(PlayerModel m, Look look)
        {
            m.DressStick(look);
            m.Paint("Stick", StickOf(look, Look.StickPart.Shaft));
            m.Paint("Blade", StickOf(look, Look.StickPart.Blade));
            m.Paint("Tape", StickOf(look, Look.StickPart.Tape));
            m.Paint("Grip", StickOf(look, Look.StickPart.Grip));
            m.Paint("StickTrim", StickOf(look, Look.StickPart.Print));
        }

        /// <summary>The colour one part of it comes out in.</summary>
        public Color StickOf(Look look, Look.StickPart p)
        {
            var u = Uniform.Stick;
            var shaft = look.StickColour(Look.StickPart.Shaft) ?? _kit.Colour(u.Shaft);
            var tape = look.StickColour(Look.StickPart.Tape) ?? _kit.Colour(u.Tape);
            if (p == Look.StickPart.Print) return look.StickColour(p) is string print ? Shapes.Parse(print, Color.white) : Printed(shaft);
            return Shapes.Parse(look.StickColour(p) ?? (p == Look.StickPart.Tape || p == Look.StickPart.Grip ? tape : shaft), Color.black);
        }

        private static Drawing PantsSheet(Kit kit)
        {
            var legs = kit.Pants();
            var d = new Drawing(Kit.PantsW, Kit.PantsH / 0.7);
            d.Add(legs.Items.GetRange(0, 1), Affine.Scale(1, 2));
            d.Add(legs.Items, Affine.Move(0, Kit.PantsH * 0.3 / 0.7));
            return d;
        }

        private void PutOn(byte[] pixels, Material jersey)
        {
            var t = Fabric(pixels, LettersW, CloseSize, false);
            _own.Add(t);
            Sweater(jersey, t);
        }

        /// <summary>A jersey's picture: colours, and in place of see-through what it's made of and how high it's sewn.</summary>
        private Texture2D Fabric(byte[] pixels, int w, int h, bool round)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, true) { name = "Jersey", wrapMode = round ? TextureWrapMode.Repeat : TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 8 };
            Designs.Fill(t, pixels);
            if (_live) return t;
            t.Compress(false);
            t.Apply(false, true);
            return t;
        }

        private void Sweater(PlayerModel m, Texture2D? letters)
        {
            if (m.Piece("Jersey") is Material jersey) Sweater(jersey, letters);
        }

        private void Sweater(Material jersey, Texture2D? letters)
        {
            jersey.SetTexture("_BaseMap", _pictures["Jersey"]);
            jersey.SetTextureScale("_BaseMap", Vector2.one);
            Gear.Colour(jersey, Color.white);
            jersey.SetTexture("_Front", _crest);
            if (letters != null) jersey.SetTexture("_Letters", letters);
            jersey.SetVector("_Close", new Vector4(1, letters != null ? 1 : 0, (float)_kit.FrontTop, 0));
            jersey.SetFloat("_Sewn", 0.0021f);
        }

        /// <summary>How many jerseys are still being painted.</summary>
        public int Waiting => _waiting.Count;

        /// <summary>Put on one finished jersey, if there is one; call once a frame.</summary>
        public void Step()
        {
            for (var i = 0; i < _waiting.Count; i++)
            {
                var (paint, jersey) = _waiting[i];
                if (!paint.IsCompleted) continue;
                _waiting.RemoveAt(i);
                if (paint.IsFaulted) Debug.LogException(paint.Exception);
                else if (jersey != null) PutOn(paint.Result, jersey);
                return;
            }
        }

        public void Dispose()
        {
            _waiting.Clear();
            void Drop(Texture2D t)
            {
                if (t == null) return;
                if (Application.isPlaying) UnityEngine.Object.Destroy(t);
                else UnityEngine.Object.DestroyImmediate(t);
            }
            foreach (var t in _pictures.Values) Drop(t);
            foreach (var t in _own) Drop(t);
            _pictures.Clear();
            _own.Clear();
        }
    }
}
