#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using HockeyGM.Match.Contract;
using HockeyGM.Match.Design;
using HockeyGM.Season;
using UnityEngine;
using TeamDesign = HockeyGM.Match.Contract.TeamDesign;
using DesignLine = HockeyGM.Match.Contract.DesignLine;

namespace HockeyGM.Game.Gm
{
    /// <summary>What a page wants to see of a dressing room: whose, from where, whose sweaters are hanging in it, and what's on the screen.</summary>
    public sealed class RoomView
    {
        /// <summary>"home": standing in it. "team": from higher up, for a table over most of it. "stall": near one place on the benches, the
        /// first man's; "empty": the same, and he has gone.</summary>
        public string From = "home";
        public TeamInfo Team = null!;
        /// <summary>The first hang where they're seen best.</summary>
        public IReadOnlyList<(string Name, string Number)> Men = Array.Empty<(string, string)>();
        /// <summary>On the screen: who's next, and when. With neither, the club's own crest.</summary>
        public TeamInfo? Next;
        public string When = "";

        internal bool Near => From is "stall" or "empty";
        internal string Key(TeamDesign d) => $"{ContractJson.Write(d)} {string.Join(",", Men)} {Next?.Id} {When} {Near}";
    }

    /// <summary>
    /// The dressing room behind a league's pages, in the club's own colours, crest and sweaters. It was built and lit in Blender
    /// (match/art/build_room.py); what a club changes is painted here on another thread and the lot put together once by
    /// Room.shader. The last few are kept, so going back to a page shows it at once.
    /// </summary>
    public sealed class Room : IDisposable
    {
        private const int Bays = 24, Across = 8, Down = 3, Cell = 512, Kept = 4;
        /// <summary>How much of the sheet the sweaters fill; the names over them are under it. (As CELLS in build_room.py.)</summary>
        private const float Fill = 0.75f;
        /// <summary>The places on the benches (left side near to far, then the right's), the best seen first: past the cards and tables, by the screen.</summary>
        private static readonly int[] Best = { 23, 11, 22, 10, 21, 9, 20, 8, 19, 7, 18, 6, 17, 5, 16, 4, 15, 3, 14, 2, 13, 1, 12, 0 };
        /// <summary>The same from near one of them (NEAR in build_room.py): it, and those beside it.</summary>
        private static readonly int[] Beside = Enumerable.Range(0, Bays).OrderBy(k => Math.Abs(k - 17)).ThenBy(k => k).ToArray();
        private static readonly string[] Lights = { "base", "shelf", "carpet", "shirt", "gear", "sheet" };

        [Serializable]
        private sealed class Places
        {
            public float[] crest = Array.Empty<float>(), screen = Array.Empty<float>();
        }

        private sealed class Paints
        {
            public Raster Cloth = null!, Crest = null!, Screen = null!;
            public (double R, double G, double B) Mean;
        }

        private sealed class Job
        {
            public string Key = "", From = "";
            public Color Wall, Helmets, Gloves, Skates;
            public Task<Paints> Painting = null!;
            public ResourceRequest[] Lit = null!;
        }

        private readonly List<(string Key, RenderTexture Picture)> _done = new List<(string, RenderTexture)>();
        private Job? _job;
        /// <summary>What was painted last, for the same club seen from somewhere else.</summary>
        private (string Key, Task<Paints> Painting)? _last;
        private string _want = "";

        /// <summary>The one asked for last, or null while it's being painted.</summary>
        public Texture? Picture { get; private set; }
        /// <summary>There's still something to paint.</summary>
        public bool Busy => _job != null;

        /// <summary>The design a team of the league wears: the one made for it, or the one it starts with.</summary>
        public static TeamDesign DesignOf(TeamInfo t) => Designs.Worn(t.Abbr, t.Colors);

        public void Want(RoomView? view)
        {
            if (view == null)
            {
                (_want, Picture, _job) = ("", null, null);
                return;
            }
            var d = DesignOf(view.Team);
            var painted = view.Key(d);
            var key = $"{view.From} {painted}";
            if (key == _want) return;
            _want = key;
            var had = _done.FindIndex(p => p.Key == key && p.Picture.IsCreated());
            if (had >= 0)
            {
                var p = _done[had];
                _done.RemoveAt(had);
                _done.Add(p);
                (Picture, _job) = (p.Picture, null);
                return;
            }
            Picture = null;
            _job = Start(key, painted, d, view);
        }

        /// <summary>
        /// The club's colour as a room of it would be painted: its first, unless that's nearly white; a very dark one lighter and a
        /// very bright one deeper, so the crest and the sweaters stand out on it.
        /// </summary>
        public static Color Wall(TeamDesign d)
        {
            var of = d.Palette.Take(2).Select(c => Shapes.Parse(c, Color.gray).linear).ToArray();
            static float Light(Color c) => 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b;
            static float Grey(Color c) => 1 - (Mathf.Max(c.r, c.g, c.b) - Mathf.Min(c.r, c.g, c.b)) / Mathf.Max(0.0001f, Mathf.Max(c.r, c.g, c.b));
            var wall = of[0];
            if (of.Length > 1 && Light(wall) > 0.3f && Light(of[1]) < Light(wall)) wall = of[1];
            var (light, grey) = (Light(wall), Grey(wall) > 0.75f);
            var to = grey ? Mathf.Clamp(light, 0.022f, 0.09f) : Mathf.Clamp(light, 0.045f, 0.075f);
            wall *= to / Mathf.Max(light, 0.0005f);
            wall.a = 1;
            return wall;
        }

        private Job Start(string key, string painted, TeamDesign d, RoomView view)
        {
            var parts = Designs.Parts;
            var u = d.Home;
            var kit = new Kit(parts, d, u, view.Team.Name);
            var artist = new Artist(parts, d.Palette);
            Color Of(string c)
            {
                var (r, g, b) = Tone.Parse(kit.Colour(c));
                return new Color((float)r, (float)g, (float)b).linear;
            }
            var wall = Wall(d);
            if (_last is not { } last || last.Key != painted || last.Painting.IsFaulted) _last = last = (painted, Painting(kit, artist, d, view, wall));
            return new Job
            {
                Key = key, From = view.From, Wall = wall, Helmets = Of(u.Helmet), Gloves = Of(u.Gloves.Base), Skates = Of(u.Skates),
                Lit = Lights.Select(l => Resources.LoadAsync<Texture2D>($"Room/{view.From}-{l}")).ToArray(), Painting = last.Painting,
            };
        }

        private static Task<Paints> Painting(Kit kit, Artist artist, TeamDesign d, RoomView view, Color wall)
        {
            // Drawn here (the library isn't for sharing between threads), painted there.
            var (body, sleeve) = (kit.Body(), kit.Sleeve());
            var men = Enumerable.Range(0, Bays).Select(bay => Array.IndexOf(view.Near ? Beside : Best, bay)).Select(i => i < view.Men.Count ? (kit.Letters(view.Men[i].Name, view.Men[i].Number), kit.SleeveNumber(view.Men[i].Number), Tag(artist, view.Men[i].Name)) : ((Drawing, Drawing, Drawing)?)null).ToArray();
            var crest = new Drawing(100, 100);
            var logo = artist.Logo(d.Logo).Items;
            crest.Items.AddRange(artist.Around(logo, new DesignLine { Color = "#f4f6fa", Width = 3.2 }));
            crest.Items.AddRange(logo);
            var screen = Screen(d, view, artist);
            var plate = Hex(wall);
            return Work.Run(() => Paint(body, sleeve, men, crest, screen, plate));
        }

        private static Paints Paint(Drawing body, Drawing sleeve, (Drawing Back, Drawing Sleeve, Drawing Tag)?[] men, Drawing crest, Drawing screen, string plate)
        {
            // A sweater as TeamKit paints it: the body fills the lower part, the sleeves the top.
            var plain = new Raster(Cell, Cell);
            plain.Draw(body, 0, Cell * 0.4, Cell, Cell * 0.6, 8);
            plain.Draw(sleeve, 0, 0, Cell / 2, Cell * 0.38, 0);
            plain.Draw(sleeve, Cell / 2, 0, Cell / 2, Cell * 0.38, 0);
            var mean = plain.Average(0, 0.42, 1, 1);
            var sheet = new Raster(Cell * Across, (int)(Cell * Down / Fill));
            var names = (int)(sheet.H * (1 - Fill)) / Down;
            for (var i = 0; i < Bays; i++)
            {
                var (x, row) = (i % Across * Cell, i / Across);
                var own = plain;
                var tag = Plate(plate);
                if (men[i] is { } him)
                {
                    own = plain.Copy();
                    own.Draw(him.Back, 0, Cell * 0.4, Cell, Cell * 0.6);
                    own.Draw(him.Sleeve, 0, 0, Cell / 2, Cell * 0.38);
                    own.Draw(him.Sleeve, Cell / 2, 0, Cell / 2, Cell * 0.38);
                    tag.Items.AddRange(him.Tag.Items);
                }
                Lay(own, sheet, x, sheet.H - (int)(sheet.H * (1 - Fill)) - (row + 1) * Cell);
                sheet.Draw(tag, x, sheet.H - (row + 1) * names, Cell, names);
            }
            var rug = new Raster(1024, 1024);
            rug.Draw(crest, 55, 55, 914, 914, 55);
            // (Dyed wool is never as dark as a logo on paper.)
            for (var k = 0; k < rug.Pixels.Length; k++)
                if (k % 4 != 3) rug.Pixels[k] = (byte)Math.Min(255, rug.Pixels[k] * 1.25 + 14);
            var tv = new Raster(1088, 512);
            tv.Draw(screen, 0, 0, tv.W, tv.H);
            return new Paints { Cloth = sheet, Crest = rug, Screen = tv, Mean = mean };
        }

        private static void Lay(Raster from, Raster to, int x, int y)
        {
            for (var row = 0; row < from.H; row++) Buffer.BlockCopy(from.Pixels, row * from.W * 4, to.Pixels, ((y + row) * to.W + x) * 4, from.W * 4);
        }

        // ------------------------------------------------------------------ what's written and shown in it

        private static Outline Box(double x0, double y0, double x1, double y1) => Outline.Parse(FormattableString.Invariant($"M{x0} {y0}L{x1} {y0}L{x1} {y1}L{x0} {y1}Z"));
        private static string Hex(Color linear) => "#" + ColorUtility.ToHtmlStringRGB(linear.gamma).ToLowerInvariant();

        /// <summary>A line of the game's own lettering, centred on x, its capitals this tall; narrower if there isn't room.</summary>
        private static DrawItem Write(Artist artist, string text, double x, double top, double tall, double most, string colour)
        {
            var (path, width) = artist.Write(text.ToUpperInvariant(), "oswald", 6, 0);
            var k = tall / 100;
            var squeeze = Math.Min(1, most / Math.Max(1, width * k));
            return new DrawItem { Path = path.Mapped(new Affine(k * squeeze, 0, 0, k, x - width * k * squeeze / 2, top)), Fill = Match.Design.Paint.Plain(colour) };
        }

        private const double TagW = 56, TagH = 8.4;
        private static Drawing Plate(string colour)
        {
            var d = new Drawing(TagW, TagH);
            d.Items.Add(new DrawItem { Path = Box(0, 0, TagW, TagH), Fill = Match.Design.Paint.Plain(colour) });
            return d;
        }

        private static Drawing Tag(Artist artist, string name)
        {
            var d = new Drawing(TagW, TagH);
            d.Items.Add(Write(artist, name, TagW / 2, 2.2, 4, TagW * 0.8, "#f4f6fa"));
            return d;
        }

        private static Drawing Screen(TeamDesign ours, RoomView view, Artist artist)
        {
            var d = new Drawing(212.5, 100);
            void Side(TeamDesign of, double from, double to)
            {
                d.Items.Add(new DrawItem { Path = Box(from, 0, to, 100), Fill = Match.Design.Paint.Plain(Hex(Wall(of) * 1.35f)) });
                var a = new Artist(Designs.Parts, of.Palette);
                var logo = a.Logo(of.Logo).Items;
                var tall = view.When == "" ? 74 : 62;
                var at = new Affine(tall / 100.0, 0, 0, tall / 100.0, (from + to) / 2 - tall / 2.0, view.When == "" ? 13 : 7);
                d.Add(a.Around(logo, new DesignLine { Color = "#f4f6fa", Width = 1.8 }), at);
                d.Add(logo, at);
            }
            if (view.Next == null) Side(ours, 0, 212.5);
            else
            {
                Side(ours, 0, 106.25);
                Side(DesignOf(view.Next), 106.25, 212.5);
                d.Items.Add(new DrawItem { Path = Box(105.6, 0, 106.9, 100), Fill = Match.Design.Paint.Plain("#070c18") }); // (two blue teams are still two)
            }
            if (view.When == "") return d;
            d.Items.Add(new DrawItem { Path = Box(0, 77, 212.5, 100), Fill = Match.Design.Paint.Plain("#070c18") });
            d.Items.Add(Write(artist, view.When, 106.25, 82, 12.5, 190, "#f4f6fa"));
            return d;
        }

        // ------------------------------------------------------------------ putting it together

        /// <summary>Once a frame. True when there's a new picture to show.</summary>
        public bool Step()
        {
            if (_job is not { } j || !j.Painting.IsCompleted || j.Lit.Any(l => !l.isDone)) return false;
            _job = null;
            if (j.Painting.IsFaulted)
            {
                Debug.LogException(j.Painting.Exception);
                return false;
            }
            if (j.Lit.Any(l => l.asset == null)) return false;
            var p = j.Painting.Result;
            var m = new Material(Resources.Load<Shader>("Shaders/Room"));
            for (var i = 0; i < Lights.Length; i++) m.SetTexture("_" + char.ToUpperInvariant(Lights[i][0]) + Lights[i].Substring(1), (Texture2D)j.Lit[i].asset);
            m.SetTexture("_Look", Resources.Load<Texture2D>("Room/look"));
            var painted = new[] { ("_Cloth", p.Cloth), ("_Crest", p.Crest), ("_Screen", p.Screen) }.Select(t => (t.Item1, Designs.Picture(t.Item2, "Room"))).ToList();
            foreach (var (name, t) in painted) m.SetTexture(name, t);
            m.SetVector("_Wall", j.Wall);
            m.SetVector("_Helmets", j.Helmets);
            m.SetVector("_Gloves", j.Gloves);
            m.SetVector("_Skates", j.Skates);
            m.SetVector("_ShirtMean", new Color((float)p.Mean.R, (float)p.Mean.G, (float)p.Mean.B).linear);
            var at = JsonUtility.FromJson<Places>(Resources.Load<TextAsset>($"Room/{j.From}").text);
            static Vector4[] Rows(float[] k) => new[] { new Vector4(k[0], k[1], k[2]), new Vector4(k[3], k[4], k[5]), new Vector4(k[6], k[7], k[8]) };
            // (Neither is in the picture from near by, and what's behind you mustn't be painted on it.)
            var out_ = new[] { 0f, 0, -9, 0, 0, -9, 0, 0, 1 };
            var near = j.From is "stall" or "empty";
            m.SetVectorArray("_CrestAt", Rows(near ? out_ : at.crest));
            m.SetVectorArray("_ScreenAt", Rows(near ? out_ : at.screen));
            var lit = (Texture2D)j.Lit[0].asset;
            var picture = new RenderTexture(lit.width, lit.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { name = "Dressing room", useMipMap = true, autoGenerateMips = true, filterMode = FilterMode.Trilinear };
            Graphics.Blit(null, picture, m);
            RenderTexture.active = null;
            Drop(m);
            foreach (var (_, t) in painted) Drop(t);
            foreach (var l in j.Lit) Resources.UnloadAsset(l.asset);
            _done.Add((j.Key, picture));
            while (_done.Count > Kept)
            {
                Drop(_done[0].Picture);
                _done.RemoveAt(0);
            }
            Picture = picture;
            return true;
        }

        public void Dispose()
        {
            (_job, _last, Picture) = (null, null, null);
            foreach (var (_, p) in _done) Drop(p);
            _done.Clear();
        }

        internal static void Drop(UnityEngine.Object o)
        {
            if (o is RenderTexture r) r.Release();
            if (Application.isPlaying) UnityEngine.Object.Destroy(o);
            else UnityEngine.Object.DestroyImmediate(o);
        }
    }
}
