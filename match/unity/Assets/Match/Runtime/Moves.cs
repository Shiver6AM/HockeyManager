#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using HockeyGM.Match.Sim;
using UnityEngine;

namespace HockeyGM.Game
{
    /// <summary>
    /// A place on a man that can be moved and turned by hand. Top and low are his hands on the stick (a goalie's blocker and his
    /// glove). Left and right are his own, for a man who shoots left; one who shoots right is his mirror image.
    /// </summary>
    public enum Node
    {
        Hips, Chest, Head, TopShoulder, LowShoulder, TopElbow, LowElbow, TopHand, LowHand, Stick, Blade, LeftKnee, RightKnee, LeftSkate, RightSkate, LeftPad, RightPad,
    }

    /// <summary>
    /// How far each node is from where the game would have it: moved in metres (to his right, up, ahead) and turned in degrees (bent
    /// forward, turned to his right, tipped to his left). The stick's own turns are tipped, swung round, and rolled about its shaft.
    /// </summary>
    public sealed class MovePose
    {
        public static readonly int Nodes = Enum.GetValues(typeof(Node)).Length;
        /// <summary>After the nodes: how far down the shaft his low hand is slid, how much it's off the stick; and for a goalie's save,
        /// how far down he is, how far a pad is out (to his right), where his glove is and where his blocker is.</summary>
        public static readonly int Slide = Nodes * 6, Off = Slide + 1, Down = Slide + 2, Pad = Slide + 3, Glove = Slide + 4, Blocker = Slide + 7, Width = Slide + 10;

        public readonly float[] V = new float[Width];

        public static int At(Node n) => (int)n * 6;
        public Vector3 Move(Node n) => new Vector3(V[At(n)], V[At(n) + 1], V[At(n) + 2]);
        public Vector3 Turn(Node n) => new Vector3(V[At(n) + 3], V[At(n) + 4], V[At(n) + 5]);
        public Vector3 Place(int k) => new Vector3(V[k], V[k + 1], V[k + 2]);
        public void Put(int k, Vector3 v) => (V[k], V[k + 1], V[k + 2]) = (v.x, v.y, v.z);
        public void Clear() => Array.Clear(V, 0, Width);

        public bool Any(Node n)
        {
            for (var k = At(n); k < At(n) + 6; k++)
                if (Mathf.Abs(V[k]) > 1e-5f) return true;
            return false;
        }

        /// <summary>Whether he's any different from how the game has him (what a goalie's save says of his stance isn't counted).</summary>
        public bool Moves
        {
            get
            {
                for (var k = 0; k < Down; k++)
                    if (Mathf.Abs(V[k]) > 1e-5f) return true;
                return false;
            }
        }

        public void Add(MovePose o, float by)
        {
            for (var k = 0; k < Width; k++) V[k] += o.V[k] * by;
        }

        /// <summary>The same for a man who shoots the other way.</summary>
        public void Mirror()
        {
            for (var n = 0; n < Nodes; n++)
            {
                var k = n * 6;
                (V[k], V[k + 4], V[k + 5]) = (-V[k], -V[k + 4], -V[k + 5]);
            }
            foreach (var (a, b) in new[] { (Node.LeftKnee, Node.RightKnee), (Node.LeftSkate, Node.RightSkate), (Node.LeftPad, Node.RightPad) })
                for (var k = 0; k < 6; k++) (V[At(a) + k], V[At(b) + k]) = (V[At(b) + k], V[At(a) + k]);
        }
    }

    public enum MoveGroup { Shot, Pass, Skate, Save }

    /// <summary>What a goalie stops it with.</summary>
    public enum StopWith { Glove, Blocker, LeftPad, RightPad, Stick, Body }

    /// <summary>
    /// One movement as somebody has changed it, or a goalie's save made from nothing: moments, with a smooth curve through them. A shot's and a pass's are timed in
    /// seconds from when the puck leaves, a save's from when it gets to him, and a skating one's go round and round, 0 to 1.
    /// </summary>
    public sealed class Move
    {
        public sealed class Moment
        {
            public float At;
            public readonly MovePose Pose = new MovePose();
            public Moment(float at) => At = at;
            public Moment Copy()
            {
                var m = new Moment(At);
                Array.Copy(Pose.V, m.Pose.V, MovePose.Width);
                return m;
            }
        }

        /// <summary>Two moments are at least this far apart.</summary>
        public const float Least = 0.012f;

        public readonly MoveGroup Group;
        public string Name;
        public readonly List<Moment> Moments = new List<Moment>();
        /// <summary>A save: where the puck comes to him, metres to his right and up; what he stops it with; and whether he's still in use.</summary>
        public Vector2 Aim;
        public StopWith With;
        public bool Used = true;

        public Move(MoveGroup group, string name) => (Group, Name) = (group, name);

        public bool Round => Group == MoveGroup.Skate;
        public float From => Moments.Count == 0 ? 0 : Moments[0].At;
        public float To => Moments.Count == 0 ? 0 : Moments[Moments.Count - 1].At;
        /// <summary>A save he starts from his knees.</summary>
        public bool FromDown => Moments.Count > 0 && Moments[0].Pose.V[MovePose.Down] > 0.5f;
        public bool Blank => Group != MoveGroup.Save && Moments.All(m => !m.Pose.Moves);

        /// <summary>How he is at this time.</summary>
        public void At(float t, MovePose into)
        {
            var n = Moments.Count;
            if (n == 0)
            {
                into.Clear();
                return;
            }
            if (n == 1 || !Round && (t <= From || t >= To))
            {
                Array.Copy(Moments[n == 1 || t <= From ? 0 : n - 1].Pose.V, into.V, MovePose.Width);
                return;
            }
            if (Round) t = Mathf.Repeat(t, 1);
            var i = n - 1;
            while (i >= 0 && Moments[i].At > t) i--;
            (float At, float[] V)? Key(int k)
            {
                if (!Round) return k < 0 || k >= n ? ((float, float[])?)null : (Moments[k].At, Moments[k].Pose.V);
                var turn = Mathf.FloorToInt(k / (float)n);
                return (Moments[k - turn * n].At + turn, Moments[k - turn * n].Pose.V);
            }
            var (a, b, c, d) = (Key(i - 1), Key(i)!.Value, Key(i + 1)!.Value, Key(i + 2));
            var span = c.At - b.At;
            var u = (t - b.At) / span;
            float u2 = u * u, u3 = u2 * u;
            float h0 = 2 * u3 - 3 * u2 + 1, h1 = (u3 - 2 * u2 + u) * span, h2 = 3 * u2 - 2 * u3, h3 = (u3 - u2) * span;
            for (var k = 0; k < MovePose.Width; k++) into.V[k] = h0 * b.V[k] + h1 * Slope(a, b, c, k) + h2 * c.V[k] + h3 * Slope(b, c, d, k);
        }

        // Through a high or low point the curve is level, so nothing swings past where a moment says it should be.
        private static float Slope((float At, float[] V)? p, (float At, float[] V) q, (float At, float[] V)? r, int k)
        {
            if (!(p is { } before) || !(r is { } after)) return 0;
            float s0 = (q.V[k] - before.V[k]) / (q.At - before.At), s1 = (after.V[k] - q.V[k]) / (after.At - q.At);
            return s0 * s1 <= 0 ? 0 : 2 * s0 * s1 / (s0 + s1);
        }

        public int Find(float t, float near = Least)
        {
            for (var k = 0; k < Moments.Count; k++)
                if (Mathf.Abs(Round ? Mathf.DeltaAngle(Moments[k].At * 360, t * 360) / 360 : Moments[k].At - t) < near) return k;
            return -1;
        }

        /// <summary>The moment at this time; if there isn't one, a new one with him just as he is then.</summary>
        public int Hold(float t, float near = Least)
        {
            if (Round) t = Mathf.Repeat(t, 1);
            var at = Find(t, near);
            if (at >= 0) return at;
            var m = new Moment(t);
            At(t, m.Pose);
            at = Moments.FindIndex(x => x.At > t);
            if (at < 0) at = Moments.Count;
            Moments.Insert(at, m);
            return at;
        }

        public Move Copy(string? name = null)
        {
            var o = new Move(Group, name ?? Name) { Aim = Aim, With = With, Used = Used };
            o.Moments.AddRange(Moments.Select(m => m.Copy()));
            return o;
        }
    }

    /// <summary>
    /// Every movement that has been changed by hand, and every save, as a file: the animation studio writes it and <see cref="SkaterMotion"/> plays it.
    /// The game comes with some (Resources/Players/Moves.txt); what's done on this computer goes on top of those.
    /// </summary>
    public sealed class MoveSheet
    {
        /// <summary>The ways of skating there are, in the order <see cref="SkaterMotion"/> weighs them.</summary>
        public static readonly string[] Skating = { "Standing", "Gliding", "Striding", "First steps", "Sprinting", "Crossing over, forehand side", "Crossing over, backhand side", "Backward", "Stopping" };
        public static readonly (ActionKind Kind, string Name)[] Passes =
        {
            (ActionKind.ForehandPass, "Forehand pass"), (ActionKind.BackhandPass, "Backhand pass"), (ActionKind.SaucerPass, "Saucer pass"),
            (ActionKind.Dump, "Dump"), (ActionKind.Chip, "Chip"),
        };
        private const string File_ = "Players/Moves";

        public readonly List<Move> All = new List<Move>();

        public Move? Find(MoveGroup group, string name)
        {
            foreach (var m in All)
                if (m.Group == group && m.Name == name) return m;
            return null;
        }

        /// <summary>That movement, blank if nobody has touched it.</summary>
        public Move Get(MoveGroup group, string name)
        {
            if (Find(group, name) is Move m) return m;
            m = new Move(group, name);
            All.Add(m);
            return m;
        }

        public IEnumerable<Move> Saves => All.Where(m => m.Group == MoveGroup.Save);

        public static MoveSheet Read(string text)
        {
            var sheet = new MoveSheet();
            Move? on = null;
            foreach (var raw in text.Split('\n'))
            {
                var line = raw.Trim();
                if (line.Length == 0 || line[0] == '#') continue;
                if (line.StartsWith("move ", StringComparison.Ordinal))
                {
                    var bits = line.Substring(5).Split('|').Select(b => b.Trim()).ToArray();
                    if (bits.Length < 2 || !Enum.TryParse<MoveGroup>(bits[0], out var group) || bits[1] == "" || sheet.Find(group, bits[1]) != null) throw new FormatException("not a movement: " + line);
                    sheet.All.Add(on = new Move(group, bits[1]));
                    for (var k = 2; k < bits.Length; k++)
                    {
                        var words = Words(bits[k]);
                        if (words[0] == "aim" && words.Length == 3) on.Aim = new Vector2(Number(words[1], line), Number(words[2], line));
                        else if (words[0] == "with" && words.Length == 2 && Enum.TryParse<StopWith>(words[1], out var with)) on.With = with;
                        else if (words[0] == "unused") on.Used = false;
                        else throw new FormatException("not something a movement has: " + line);
                    }
                    continue;
                }
                if (on == null) throw new FormatException("a moment before the first movement");
                var parts = line.Split('|');
                var m = new Move.Moment(Number(parts[0].Trim(), line));
                if (on.Moments.Count > 0 && m.At <= on.To) throw new FormatException("moments out of order: " + line);
                if (on.Round && (m.At < 0 || m.At >= 1)) throw new FormatException("a way of skating goes from 0 to 1: " + line);
                foreach (var part in parts.Skip(1))
                {
                    var words = Words(part);
                    if (words.Length == 0) continue;
                    var (from, count) = Where(words[0], line);
                    if (words.Length != count + 1) throw new FormatException("the wrong numbers for " + words[0] + ": " + line);
                    for (var k = 0; k < count; k++) m.Pose.V[from + k] = Number(words[k + 1], line);
                }
                on.Moments.Add(m);
            }
            foreach (var m in sheet.Saves)
                if (m.Moments.Count < 2) throw new FormatException("a save needs two moments: " + m.Name);
            return sheet;
        }

        private static string[] Words(string s) => s.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);

        private static float Number(string s, string line) =>
            float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && Mathf.Abs(v) <= 400 ? v : throw new FormatException("not a number that can be used: " + line);

        private static readonly (string Name, int From, int Count)[] Extras =
        {
            ("Slide", MovePose.Slide, 1), ("Off", MovePose.Off, 1), ("Down", MovePose.Down, 1), ("Pad", MovePose.Pad, 1), ("Glove", MovePose.Glove, 3), ("Blocker", MovePose.Blocker, 3),
        };

        private static (int From, int Count) Where(string name, string line)
        {
            if (Enum.TryParse<Node>(name, out var node) && Enum.IsDefined(typeof(Node), node)) return (MovePose.At(node), 6);
            foreach (var e in Extras)
                if (e.Name == name) return (e.From, e.Count);
            throw new FormatException("nothing called " + name + ": " + line);
        }

        public string Write()
        {
            var o = new StringBuilder("# How players move, where that's been changed by hand, and the goalies' saves. The animation studio in the game writes this file.\n"
                + "# A moment is its time, then what's moved from where the game has it: metres right, up and ahead, then degrees bent forward, turned right and tipped left.\n");
            foreach (var m in All)
            {
                WriteTo(o, m);
            }
            return o.ToString();
        }

        private static void WriteTo(StringBuilder o, Move m)
        {
            string N(float v) => Math.Round(v, 3).ToString(CultureInfo.InvariantCulture);
            o.Append("\nmove ").Append(m.Group).Append(" | ").Append(m.Name);
            if (m.Group == MoveGroup.Save) o.Append(" | aim ").Append(N(m.Aim.x)).Append(' ').Append(N(m.Aim.y)).Append(" | with ").Append(m.With);
            if (!m.Used) o.Append(" | unused");
            o.Append('\n');
            foreach (var at in m.Moments)
            {
                o.Append(N(at.At));
                void Part(string name, int from, int count)
                {
                    if (!Enumerable.Range(from, count).Any(k => Mathf.Abs(at.Pose.V[k]) > 0.0004f)) return;
                    o.Append(" | ").Append(name);
                    for (var k = from; k < from + count; k++) o.Append(' ').Append(N(at.Pose.V[k]));
                }
                foreach (Node n in Enum.GetValues(typeof(Node))) Part(n.ToString(), MovePose.At(n), 6);
                foreach (var e in Extras) Part(e.Name, e.From, e.Count);
                o.Append('\n');
            }
        }

        private static string Text(Move m)
        {
            var o = new StringBuilder();
            WriteTo(o, m);
            return o.ToString();
        }

        public static bool Same(Move? a, Move? b) => (a == null || a.Blank) && (b == null || b.Blank) || a != null && b != null && Text(a) == Text(b);

        public MoveSheet Copy()
        {
            var o = new MoveSheet();
            o.All.AddRange(All.Select(m => m.Copy()));
            return o;
        }

        // ------------------------------------------------------------------ in use

        private static MoveSheet? _now;
        private static bool _played;

        /// <summary>The movements in use.</summary>
        public static MoveSheet Now
        {
            get
            {
                if (_now == null || _played != Application.isPlaying) Now = Application.isPlaying ? Mine() : Built();
                return _now!;
            }
            set => (_now, _played) = (value, Application.isPlaying);
        }

        /// <summary>What the game came with.</summary>
        public static MoveSheet Built() => Resources.Load<TextAsset>(File_) is TextAsset t ? Read(t.text) : new MoveSheet();

        public static string Path => System.IO.Path.Combine(Application.persistentDataPath, "moves.txt");

        /// <summary>What the game came with, and over it whatever has been done on this computer.</summary>
        public static MoveSheet Mine()
        {
            var all = Built();
            try
            {
                if (File.Exists(Path)) all.Over(Read(File.ReadAllText(Path)));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or FormatException) { Debug.LogWarning($"The movements in {Path} can't be read, so the game's own are used: {e.Message}"); }
            return all;
        }

        private void Over(MoveSheet mine)
        {
            foreach (var m in mine.All)
            {
                var at = All.FindIndex(x => x.Group == m.Group && x.Name == m.Name);
                if (at >= 0) All[at] = m;
                else All.Add(m);
            }
        }

        /// <summary>Only what's different from the game's own is kept, so that a newer game's other movements are seen.</summary>
        public MoveSheet Changed()
        {
            var built = Built();
            var o = new MoveSheet();
            foreach (var m in All)
                if (!Same(m, built.Find(m.Group, m.Name))) o.All.Add(m);
            return o;
        }

        public void Save()
        {
            var o = Changed();
            if (o.All.Count > 0) File.WriteAllText(Path, o.Write());
            else if (File.Exists(Path))
            {
                File.Copy(Path, Path + ".old", true);
                File.Delete(Path);
            }
        }
    }
}
