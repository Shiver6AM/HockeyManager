#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading.Tasks;
using HockeyGM.Match.Contract;
using HockeyGM.Match.Design;
using UnityEngine;

namespace HockeyGM.Game
{
    /// <summary>
    /// Pictures people bring in for their logos, jerseys and masks. Each is kept as a PNG named after what's in it, in "pictures" beside the
    /// designs, and a layer says which one it shows. The file it came from isn't needed again.
    /// </summary>
    public static class Pictures
    {
        /// <summary>The biggest files taken: a PNG in megabytes and in pixels a side, and an SVG in megabytes.</summary>
        public const int PngMegabytes = 10, PngSide = 4096, SvgMegabytes = 2;
        /// <summary>A PNG smaller than this on its longer side will look blurry.</summary>
        public const int Small = 200;

        private static readonly Dictionary<string, Picture?> Known = new Dictionary<string, Picture?>();

        private static string? Folder => Designs.Folder == null ? null : Path.Combine(Designs.Folder, "pictures");

        /// <summary>A picture by its id, or null if its file isn't here.</summary>
        public static Picture? Get(string id)
        {
            if (Known.TryGetValue(id, out var p)) return p;
            var path = Folder == null ? null : Path.Combine(Folder, id + ".png");
            try
            {
                if (path != null && File.Exists(path)) p = new Picture(Picture.Tidy(Decode(File.ReadAllBytes(path))));
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is FormatException)
            {
                Debug.LogWarning($"Can't read {path}: {e.Message}");
            }
            return Known[id] = p;
        }

        /// <summary>Bring in a PNG or SVG file. Throws a FormatException that says what's wrong with it.</summary>
        /// <returns>The picture's id, and anything worth telling whoever chose it ("" if nothing).</returns>
        public static (string Id, string Note) Import(string path)
        {
            byte[] file;
            var svg = Path.GetExtension(path).Equals(".svg", StringComparison.OrdinalIgnoreCase);
            var most = svg ? SvgMegabytes : PngMegabytes;
            try
            {
                if (new FileInfo(path).Length > most * 1024L * 1024) throw new FormatException($"it's over {most} MB");
                file = File.ReadAllBytes(path);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                throw new FormatException("the file can't be opened");
            }
            Raster r;
            var note = "";
            if (svg)
            {
                var (picture, left) = Svg.Paint(file);
                r = picture;
                if (left.Count > 0) note = $"Left out: {string.Join(", ", left)}.{(left.Contains("letters") ? " Turn letters into paths in your drawing program to keep them." : "")}";
            }
            else
            {
                r = Decode(file);
                if (Math.Max(r.W, r.H) < Small) note = $"It's only {r.W} x {r.H} pixels, so it may look blurry.";
                r = Picture.Tidy(r);
            }
            var id = Id(r);
            if (Folder != null)
            {
                try
                {
                    Directory.CreateDirectory(Folder);
                    var to = Path.Combine(Folder, id + ".png");
                    if (!File.Exists(to)) File.WriteAllBytes(to, Encode(r));
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                {
                    throw new FormatException("it can't be saved on this computer");
                }
            }
            Known[id] = new Picture(r);
            return (id, note);
        }

        /// <summary>A picture's file in base64, to send to a league; null if it isn't here.</summary>
        public static string? Packed(string id)
        {
            var path = Folder == null ? null : Path.Combine(Folder, id + ".png");
            try
            {
                return path != null && File.Exists(path) ? Convert.ToBase64String(File.ReadAllBytes(path)) : null;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                return null;
            }
        }

        /// <summary>Keep a picture that a league sent. False if it isn't the one it says it is.</summary>
        public static bool Keep(string id, string packed)
        {
            try
            {
                var file = Convert.FromBase64String(packed);
                var r = Decode(file);
                if (Id(r) != id) return false;
                if (Folder != null)
                {
                    Directory.CreateDirectory(Folder);
                    File.WriteAllBytes(Path.Combine(Folder, id + ".png"), file);
                }
                Known[id] = new Picture(r);
                return true;
            }
            catch (Exception e) when (e is FormatException || e is IOException || e is UnauthorizedAccessException)
            {
                Debug.LogWarning($"Can't keep the picture {id}: {e.Message}");
                return false;
            }
        }

        /// <summary>
        /// Get the pictures these designs show that aren't on this computer yet, from the league they're in. Do it before the designs are drawn:
        /// what's drawn is kept. One that can't be had is left out, as it is in any design.
        /// </summary>
        public static async Task Fetch(IEnumerable<TeamDesign> designs, Func<string, Task<string?>> ask)
        {
            foreach (var id in designs.SelectMany(DesignCode.PicturesIn).Distinct().Where(id => Get(id) == null).ToList())
                try
                {
                    // (Back on this thread, which is where a picture has to be opened.)
                    if (await ask(id) is { } packed) Keep(id, packed);
                }
                catch (Exception e) when (e is InvalidOperationException || e is LeagueException)
                {
                    Debug.Log($"The picture {id} can't be had: {e.Message}");
                }
        }

        private static string Id(Raster r)
        {
            using var sha = SHA256.Create();
            var size = BitConverter.GetBytes(r.W);
            sha.TransformBlock(size, 0, size.Length, null, 0);
            sha.TransformFinalBlock(r.Pixels, 0, r.Pixels.Length);
            return string.Concat(sha.Hash.Take(8).Select(b => b.ToString("x2")));
        }

        private static Raster Decode(byte[] png)
        {
            // What it is and how big, before any of it is unpacked.
            var mark = new byte[] { 0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a };
            if (png.Length < 33 || !png.Take(8).SequenceEqual(mark)) throw new FormatException("it isn't a PNG or SVG file");
            long Big(int at) => ((long)png[at] << 24) | ((long)png[at + 1] << 16) | ((long)png[at + 2] << 8) | png[at + 3];
            long w = Big(16), h = Big(20);
            if (w < 1 || h < 1) throw new FormatException("the file is damaged");
            if (w > PngSide || h > PngSide) throw new FormatException($"it's {w} x {h} pixels, and the most is {PngSide} x {PngSide}");
            var t = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                if (!t.LoadImage(png) || t.width != w || t.height != h) throw new FormatException("the file is damaged");
                var px = t.GetPixels32();
                var r = new Raster(t.width, t.height);
                for (var y = 0; y < r.H; y++)
                    for (var x = 0; x < r.W; x++)
                    {
                        var c = px[(r.H - 1 - y) * r.W + x];
                        var i = (y * r.W + x) * 4;
                        (r.Pixels[i], r.Pixels[i + 1], r.Pixels[i + 2], r.Pixels[i + 3]) = (c.r, c.g, c.b, c.a);
                    }
                return r;
            }
            finally
            {
                Drop(t);
            }
        }

        public static byte[] Encode(Raster r)
        {
            var t = new Texture2D(r.W, r.H, TextureFormat.RGBA32, false);
            try
            {
                t.SetPixelData(Designs.Flip(r), 0);
                t.Apply(false);
                return t.EncodeToPNG();
            }
            finally
            {
                Drop(t);
            }
        }

        private static void Drop(Texture2D t)
        {
            if (Application.isPlaying) UnityEngine.Object.Destroy(t);
            else UnityEngine.Object.DestroyImmediate(t);
        }

        // ---------------------------------------------------------------- Windows' own window for choosing a file

#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct OpenFileName
        {
            public int Size;
            public IntPtr Owner, Instance;
            public string Filter;
            public IntPtr CustomFilter;
            public int MaxCustomFilter, FilterIndex;
            public IntPtr File;
            public int MaxFile;
            public IntPtr FileTitle;
            public int MaxFileTitle;
            public string? InitialDir;
            public string Title;
            public int Flags;
            public short FileOffset, FileExtension;
            public string? DefExt;
            public IntPtr CustData, Hook, TemplateName, Reserved;
            public int Reserved2, FlagsEx;
        }

        [DllImport("comdlg32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetOpenFileNameW")]
        private static extern bool GetOpenFileName(ref OpenFileName o);

        [DllImport("user32.dll")]
        private static extern IntPtr GetActiveWindow();

        public static bool CanChoose => true;

        /// <summary>Ask for a PNG or SVG file; null if they think better of it.</summary>
        public static string? Choose(string title) => Choose("Pictures (PNG, SVG)\0*.png;*.svg\0\0", title);

        /// <summary>Ask for a file, of the kinds in Windows' own list of them ("Name\0*.a;*.b\0\0").</summary>
        public static string? Choose(string kinds, string title)
        {
            const int most = 2048;
            var name = Marshal.AllocHGlobal(most * 2);
            try
            {
                Marshal.WriteInt16(name, 0);
                var o = new OpenFileName
                {
                    Owner = GetActiveWindow(), Filter = kinds, File = name, MaxFile = most, Title = title,
                    Flags = 0x00080000 | 0x00001000 | 0x00000800 | 0x00000008 | 0x00000004, // Explorer's, the file and path must exist, stay in this folder, no read-only box
                };
                o.Size = Marshal.SizeOf(o);
                return GetOpenFileName(ref o) ? Marshal.PtrToStringUni(name) : null;
            }
            finally
            {
                Marshal.FreeHGlobal(name);
            }
        }
#else
        public static bool CanChoose => false;
        public static string? Choose(string title) => null;
        public static string? Choose(string kinds, string title) => null;
#endif
    }
}
