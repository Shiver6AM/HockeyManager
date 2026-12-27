using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Text;
using HockeyGM.Match.Contract;
using HockeyGM.Match.View;

namespace HockeyGM.Match.Career
{
    /// <summary>What a kept clip is of: enough to list it without reading the rest.</summary>
    public sealed class ClipInfo
    {
        /// <summary>'goal', 'assist', 'hit', or what the coach would show him: a <see cref="Moment"/>'s kind.</summary>
        public string Kind = "", Title = "";
        /// <summary>Whose it is, and the other one in it if there is one (who was hit, who scored on him).</summary>
        public string Who = "", Other = "";
        /// <summary>How much somebody would want to see it again. The coach's are 0: he's shown them once.</summary>
        public double Worth;
        public int Season, Day, Period, Second;
        public string Opponent = "";
        public bool Home;
        /// <summary>The tick it's about.</summary>
        public int At;

        internal IEnumerable<(string, string)> Pairs()
        {
            foreach (var f in Fields)
                yield return (f.Name, Convert.ToString(f.GetValue(this), CultureInfo.InvariantCulture) ?? "");
        }

        internal void Set(string key, string value)
        {
            if (Fields.FirstOrDefault(x => x.Name == key) is { } f) f.SetValue(this, Convert.ChangeType(value, f.FieldType, CultureInfo.InvariantCulture));
        }

        private static readonly FieldInfo[] Fields = typeof(ClipInfo).GetFields(BindingFlags.Public | BindingFlags.Instance);
    }

    /// <summary>
    /// A few seconds of a career's game, kept for as long as the career lasts. A recording is only inputs and plays back on the version that made it; this
    /// is what was drawn, column by column under each field's own name, so a later version reads what it knows and leaves the rest.
    /// <para>"HGMCLIP", a format number, what it's of as pairs of text, and then, squeezed: the setup, who is in it, and the columns.</para>
    /// </summary>
    public sealed class Clip
    {
        private const string Magic = "HGMCLIP";
        public const int Format = 1;
        /// <summary>Lengths and angles are kept to a ten-thousandth.</summary>
        private const double Fine = 10000;

        public ClipInfo Info = new ClipInfo();
        public MatchSetup Setup = null!;
        public List<MatchFrame> Frames = new List<MatchFrame>();

        /// <summary>The frames on a tape, for showing.</summary>
        public FrameTape Tape()
        {
            var tape = new FrameTape(Frames.Count);
            foreach (var f in Frames) tape.Add(f);
            return tape;
        }

        // ---- A column for each thing a frame says ----

        private sealed class Column
        {
            public string Name = "";
            public FieldInfo[] Way = Array.Empty<FieldInfo>();
            public Type Type => Way[Way.Length - 1].FieldType;

            public object Get(object from)
            {
                foreach (var f in Way) from = f.GetValue(from)!;
                return from;
            }

            public void Set(object into, object value, int at = 0)
            {
                if (at == Way.Length - 1)
                {
                    Way[at].SetValue(into, value);
                    return;
                }
                var inner = Way[at].GetValue(into)!;
                Set(inner, value, at + 1);
                Way[at].SetValue(into, inner);
            }
        }

        private static readonly Column[] OfFrame = Columns(typeof(MatchFrame)).ToArray(), OfPlayer = Columns(typeof(PlayerFrame)).ToArray();

        private static IEnumerable<Column> Columns(Type t, string name = "", FieldInfo[]? way = null)
        {
            foreach (var f in t.GetFields(BindingFlags.Public | BindingFlags.Instance).OrderBy(f => f.Name, StringComparer.Ordinal))
            {
                var here = (way ?? Array.Empty<FieldInfo>()).Append(f).ToArray();
                var x = f.FieldType;
                if (x.IsPrimitive || x.IsEnum) yield return new Column { Name = name + f.Name, Way = here };
                else if (x.IsValueType)
                    foreach (var c in Columns(x, name + f.Name + ".", here)) yield return c;
            }
        }

        private static long Number(object x) => x switch
        {
            double d => double.IsNaN(d) || Math.Abs(d) > 1e12 ? 0 : (long)Math.Round(d * Fine), float f => float.IsNaN(f) ? 0 : (long)Math.Round(f * Fine), bool b => b ? 1 : 0, _ => Convert.ToInt64(x, CultureInfo.InvariantCulture),
        };

        private static object Value(long n, Type t) => t == typeof(double) ? n / Fine : t == typeof(float) ? (float)(n / Fine) : t == typeof(bool) ? n != 0 : (object)Convert.ChangeType(n, t, CultureInfo.InvariantCulture)!;

        // ---- Away and back ----

        public void Write(Stream into)
        {
            using var w = new BinaryWriter(into, Encoding.UTF8, true);
            w.Write(Encoding.ASCII.GetBytes(Magic));
            w.Write(Format);
            var pairs = Info.Pairs().ToList();
            w.Write(pairs.Count);
            foreach (var (key, value) in pairs)
            {
                w.Write(key);
                w.Write(value);
            }
            w.Flush();
            using var small = new GZipStream(into, CompressionLevel.Optimal, true);
            using var z = new BinaryWriter(small, Encoding.UTF8, true);
            z.Write(ContractJson.Write(Setup));
            // Only those who were on the ice in it: the rest are on the bench, and look it.
            var men = Enumerable.Range(0, Frames[0].Players.Length).Where(i => Frames.Any(f => f.Players[i].OnIce)).ToArray();
            z.Write(Frames.Count);
            z.Write(men.Length);
            foreach (var i in men) z.Write(i);
            var whole = Frames.Select(f => (object)f).ToArray();
            Put(z, OfFrame, whole);
            foreach (var i in men) Put(z, OfPlayer, Frames.Select(f => (object)f.Players[i]).ToArray());
        }

        private static void Put(BinaryWriter w, Column[] columns, object[] rows)
        {
            w.Write(columns.Length);
            foreach (var c in columns)
            {
                w.Write(c.Name);
                var n = Array.ConvertAll(rows, r => Number(c.Get(r)));
                // (An enum goes by name: somebody may put another in the middle of it one day.)
                var names = c.Type.IsEnum ? n.Distinct().Select(x => (x, Enum.GetName(c.Type, Enum.ToObject(c.Type, x)) ?? "")).ToList() : new List<(long, string)>();
                w.Write(names.Count);
                foreach (var (x, name) in names)
                {
                    w.Write(x);
                    w.Write(name);
                }
                var nothing = n.All(x => x == 0);
                w.Write(nothing);
                if (nothing) continue;
                var was = 0L;
                foreach (var x in n)
                {
                    Long(w, x - was);
                    was = x;
                }
            }
        }

        private static void Long(BinaryWriter w, long x)
        {
            var n = (ulong)((x << 1) ^ (x >> 63));
            for (; n >= 0x80; n >>= 7) w.Write((byte)(n | 0x80));
            w.Write((byte)n);
        }

        private static long Long(BinaryReader r)
        {
            ulong n = 0;
            for (var shift = 0; shift < 64; shift += 7)
            {
                var b = r.ReadByte();
                n |= (ulong)(b & 0x7F) << shift;
                if (b < 0x80) break;
            }
            return (long)(n >> 1) ^ -(long)(n & 1);
        }

        /// <summary>What it's of, without the rest.</summary>
        public static ClipInfo ReadInfo(Stream from)
        {
            using var r = new BinaryReader(from, Encoding.UTF8, true);
            if (Encoding.ASCII.GetString(r.ReadBytes(Magic.Length)) != Magic) throw new InvalidDataException("That isn't a clip");
            if (r.ReadInt32() > Format) throw new InvalidDataException("That clip was made by a newer version of the game");
            var info = new ClipInfo();
            for (var n = r.ReadInt32(); n > 0; n--)
            {
                var key = r.ReadString();
                info.Set(key, r.ReadString());
            }
            return info;
        }

        public static Clip Read(Stream from)
        {
            var clip = new Clip { Info = ReadInfo(from) };
            using var small = new GZipStream(from, CompressionMode.Decompress, true);
            using var r = new BinaryReader(small, Encoding.UTF8, true);
            clip.Setup = ContractJson.ReadSetup(r.ReadString());
            var count = r.ReadInt32();
            if (count < 2 || count > 100000) throw new InvalidDataException("There's nothing in that clip");
            var men = new int[r.ReadInt32()];
            for (var i = 0; i < men.Length; i++) men[i] = r.ReadInt32();
            var all = clip.Setup.Home.Players.Count + clip.Setup.Away.Players.Count;
            for (var i = 0; i < count; i++) clip.Frames.Add(new MatchFrame { Players = new PlayerFrame[all] });
            Take(r, OfFrame, clip.Frames.Select(f => (object)f).ToArray());
            foreach (var man in men)
            {
                var rows = clip.Frames.Select(_ => (object)new PlayerFrame()).ToArray();
                Take(r, OfPlayer, rows);
                if (man < all)
                    for (var i = 0; i < count; i++) clip.Frames[i].Players[man] = (PlayerFrame)rows[i];
            }
            return clip;
        }

        private static void Take(BinaryReader r, Column[] columns, object[] rows)
        {
            for (var k = r.ReadInt32(); k > 0; k--)
            {
                var name = r.ReadString();
                var c = columns.FirstOrDefault(x => x.Name == name); // (null: something later versions have done without)
                var names = new Dictionary<long, long>();
                for (var j = r.ReadInt32(); j > 0; j--)
                {
                    var (x, word) = (r.ReadInt64(), r.ReadString());
                    names[x] = c != null && c.Type.IsEnum && Enum.IsDefined(c.Type, word) ? Convert.ToInt64(Enum.Parse(c.Type, word), CultureInfo.InvariantCulture) : 0;
                }
                var nothing = r.ReadBoolean();
                var was = 0L;
                foreach (var row in rows)
                {
                    if (!nothing) was += Long(r);
                    if (c == null || nothing && row is PlayerFrame) continue;
                    if (c.Type.IsEnum) c.Set(row, Enum.ToObject(c.Type, names.TryGetValue(was, out var now) ? now : 0));
                    else c.Set(row, Value(was, c.Type));
                }
            }
        }
    }
}
