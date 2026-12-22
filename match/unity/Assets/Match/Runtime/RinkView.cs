#nullable enable
using System;
using System.Collections.Generic;
using HockeyGM.Match.Contract;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Physics;
using HockeyGM.Match.Rink;
using UnityEngine;

namespace HockeyGM.Game
{
    /// <summary>
    /// The rink, built from the core's own geometry: ice with its lines, dots, circles and creases, boards and
    /// glass, nets with posts, frame and netting, benches and penalty boxes. <see cref="ArenaView"/> is around it.
    /// </summary>
    public sealed class RinkView : MonoBehaviour
    {
        public static readonly Color IceColour = new Color(0.84f, 0.88f, 0.92f);
        public static readonly Color Red = new Color(0.66f, 0.06f, 0.09f);
        public static readonly Color Blue = new Color(0.06f, 0.16f, 0.55f);
        public static readonly Color CreaseBlue = new Color(0.30f, 0.52f, 0.72f);

        private const float Mark = 0.004f;
        private const float Mark2 = 0.006f;

        public static RinkView Build(Transform? parent = null)
        {
            var go = new GameObject("Rink");
            if (parent != null) go.transform.SetParent(parent, false);
            var rink = go.AddComponent<RinkView>();
            rink.BuildAll();
            return rink;
        }

        /// <summary>The boards' inside edge, counter-clockwise from above, in core coordinates.</summary>
        public static List<Vec2> Outline(int perCorner = 16)
        {
            var pts = new List<Vec2>();
            var cx = RinkGeometry.HalfLength - RinkGeometry.CornerRadius;
            var cy = RinkGeometry.HalfWidth - RinkGeometry.CornerRadius;
            var corners = new[] { (cx, cy, 0.0), (-cx, cy, 90.0), (-cx, -cy, 180.0), (cx, -cy, 270.0) };
            foreach (var (x, y, start) in corners)
            {
                for (var i = 0; i <= perCorner; i++)
                {
                    var a = (start + 90.0 * i / perCorner) * Math.PI / 180;
                    pts.Add(new Vec2(x + RinkGeometry.CornerRadius * Math.Cos(a), y + RinkGeometry.CornerRadius * Math.Sin(a)));
                }
            }
            return pts;
        }

        /// <summary>Half the rink's width at a point along it (narrower in the corners).</summary>
        public static double HalfWidthAt(double x)
        {
            var into = Math.Abs(x) - (RinkGeometry.HalfLength - RinkGeometry.CornerRadius);
            if (into <= 0) return RinkGeometry.HalfWidth;
            var r = RinkGeometry.CornerRadius;
            return RinkGeometry.HalfWidth - r + Math.Sqrt(Math.Max(0, r * r - into * into));
        }

        private void BuildAll()
        {
            var outline = Outline();
            Ice(outline);
            Markings();
            Boards(outline);
            Net(RinkGeometry.Net(1));
            Net(RinkGeometry.Net(-1));
            Benches();
        }

        private static Vector3 U(Vec2 p, double h) => Coords.ToUnity(p, h);

        private void Ice(List<Vec2> outline)
        {
            var mb = new MeshBuilder { Uv = (p, _) => new Vector2(p.x, p.z) / 15f };
            for (var i = 0; i < outline.Count; i++)
                mb.Tri(U(Vec2.Zero, 0), U(outline[i], 0), U(outline[(i + 1) % outline.Count], 0));
            var ice = Mats.Picture(IceSheet(), 0, IceColour);
            if (ice != null) ice.SetFloat("_Smoothness", 0.62f);
            mb.Spawn("Ice", transform, ice);
        }

        private void Markings()
        {
            var red = new MeshBuilder();
            var blue = new MeshBuilder();
            var crease = new MeshBuilder();
            var white = new MeshBuilder();
            var hw = RinkGeometry.HalfWidth;
            var lw = RinkGeometry.LineWidth / 2;

            Strip(red, 0, lw, hw, Mark);
            for (var y = -hw + 0.45; y < hw - 0.3; y += 0.9) Patch(white, -lw * 0.55, lw * 0.55, y, y + 0.3, Mark2); // centre ice's line is broken
            foreach (var s in new[] { -1, 1 })
            {
                Strip(blue, s * RinkGeometry.BlueLineX, lw, hw, Mark);
                var gx = s * RinkGeometry.GoalLineX;
                Strip(red, gx, RinkGeometry.GoalLineWidth / 2, HalfWidthAt(gx), Mark);
                Crease(crease, red, RinkGeometry.Net(s));
                Trapezoid(red, s);
            }

            Ring(blue, RinkGeometry.CentreDot, RinkGeometry.FaceoffCircleRadius - 0.03, RinkGeometry.FaceoffCircleRadius + 0.03, Mark2);
            Disc(blue, RinkGeometry.CentreDot, 0.15, Mark2);
            for (var i = 1; i < RinkGeometry.FaceoffDots.Length; i++)
            {
                var dot = RinkGeometry.FaceoffDots[i];
                Disc(red, dot, RinkGeometry.FaceoffDotRadius, Mark2);
                if (Math.Abs(dot.X) <= RinkGeometry.BlueLineX) continue;
                Ring(red, dot, RinkGeometry.FaceoffCircleRadius - 0.03, RinkGeometry.FaceoffCircleRadius + 0.03, Mark2);
                foreach (var a in new[] { -1, 1 })
                    foreach (var c in new[] { -1, 1 })
                    {
                        // The L's beside the dot, where the centres put their skates.
                        Patch(red, dot.X + a * 0.61, dot.X + a * 1.83, dot.Y + c * 0.23, dot.Y + c * 0.28, Mark2);
                        Patch(red, dot.X + a * 0.61, dot.X + a * 0.66, dot.Y + c * 0.23, dot.Y + c * 1.14, Mark2);
                        // The hash marks on the circle.
                        var reach = RinkGeometry.FaceoffCircleRadius;
                        Patch(red, dot.X + a * 0.86, dot.X + a * 0.91, dot.Y + c * (reach - 0.05), dot.Y + c * (reach + 0.61), Mark2);
                    }
            }
            red.Spawn("Red lines", transform, Mats.Solid(Red));
            blue.Spawn("Blue lines", transform, Mats.Solid(Blue));
            crease.Spawn("Creases", transform, Mats.Solid(CreaseBlue));
            white.Spawn("Broken line", transform, Mats.Solid(IceColour));
        }

        private Material? _spot;

        /// <summary>The home team's logo at centre ice, the right way up for the main camera.</summary>
        public void Dress(TeamDesign home)
        {
            const float half = 2.9f, h = 0.0075f;
            var picture = Designs.Logo(home);
            if (_spot == null)
            {
                var mb = new MeshBuilder { Uv = (p, _) => new Vector2(p.x / (2 * half) + 0.5f, p.z / (2 * half) + 0.5f) };
                mb.Face(new Vector3(-half, h, -half), new Vector3(half, h, -half), new Vector3(half, h, half), new Vector3(-half, h, half), Vector3.up);
                _spot = Mats.Picture(picture, 2, new Color(0.86f, 0.88f, 0.9f, 0.92f));
                mb.Spawn("Centre logo", transform, _spot);
            }
            if (_spot == null) return;
            _spot.SetTexture("_BaseMap", picture);
        }

        private static void Patch(MeshBuilder mb, double x0, double x1, double y0, double y1, float h) =>
            mb.Quad(U(new Vec2(x0, y0), h), U(new Vec2(x1, y0), h), U(new Vec2(x1, y1), h), U(new Vec2(x0, y1), h));

        /// <summary>Behind the net, where the goalie may play the puck: 22 ft wide at the goal line, 28 at the boards.</summary>
        private static void Trapezoid(MeshBuilder mb, int s)
        {
            const double near = 11 * RinkGeometry.Feet, far = 14 * RinkGeometry.Feet, w = 0.03;
            double x0 = s * RinkGeometry.GoalLineX, x1 = s * RinkGeometry.HalfLength;
            foreach (var c in new[] { -1, 1 })
                mb.Quad(U(new Vec2(x0, c * near - w), Mark), U(new Vec2(x0, c * near + w), Mark), U(new Vec2(x1, c * far + w), Mark), U(new Vec2(x1, c * far - w), Mark));
        }

        /// <summary>A line across the rink at <paramref name="x"/>.</summary>
        private static void Strip(MeshBuilder mb, double x, double halfWidth, double halfLength, float h) =>
            mb.Quad(U(new Vec2(x - halfWidth, -halfLength), h), U(new Vec2(x + halfWidth, -halfLength), h),
                U(new Vec2(x + halfWidth, halfLength), h), U(new Vec2(x - halfWidth, halfLength), h));

        private static void Disc(MeshBuilder mb, Vec2 c, double r, float h, int segs = 24)
        {
            for (var i = 0; i < segs; i++)
                mb.Tri(U(c, h), U(c + Vec2.FromAngle(2 * Math.PI * i / segs) * r, h), U(c + Vec2.FromAngle(2 * Math.PI * (i + 1) / segs) * r, h));
        }

        private static void Ring(MeshBuilder mb, Vec2 c, double r0, double r1, float h, int segs = 64)
        {
            for (var i = 0; i < segs; i++)
            {
                var a = Vec2.FromAngle(2 * Math.PI * i / segs);
                var b = Vec2.FromAngle(2 * Math.PI * (i + 1) / segs);
                var p = new[] { c + a * r0, c + a * r1, c + b * r1, c + b * r0 };
                // A ring may run off the ice at the boards; clip those pieces.
                if (Array.Exists(p, q => !RinkGeometry.Contains(q))) continue;
                mb.Quad(U(p[0], h), U(p[1], h), U(p[2], h), U(p[3], h));
            }
        }

        /// <summary>The crease: 8 ft wide, closed by a 6 ft arc from the middle of the goal line.</summary>
        private static void Crease(MeshBuilder mb, MeshBuilder edge, NetGeometry net)
        {
            var g = net.GoalCentre;
            var r = RinkGeometry.CreaseRadius;
            var hwc = RinkGeometry.CreaseHalfWidth;
            var pts = new List<Vec2> { new Vec2(g.X, -hwc) };
            const int segs = 16;
            for (var i = 0; i <= segs; i++)
            {
                var y = -hwc + 2 * hwc * i / segs;
                pts.Add(new Vec2(g.X - net.Sign * Math.Sqrt(r * r - y * y), y));
            }
            pts.Add(new Vec2(g.X, hwc));
            for (var i = 0; i < pts.Count; i++) mb.Tri(U(g, Mark), U(pts[i], Mark), U(pts[(i + 1) % pts.Count], Mark));
            for (var i = 0; i + 1 < pts.Count; i++)
            {
                var along = (pts[i + 1] - pts[i]).Normalized() * 0.025;
                var across = new Vec2(-along.Y, along.X);
                edge.Quad(U(pts[i] - along + across, Mark2), U(pts[i + 1] + along + across, Mark2), U(pts[i + 1] + along - across, Mark2), U(pts[i] - along - across, Mark2));
            }
        }

        private void Boards(List<Vec2> outline)
        {
            var boards = new MeshBuilder();
            var kick = new MeshBuilder();
            var glass = new MeshBuilder();
            var rail = new MeshBuilder();
            var posts = new MeshBuilder();
            var bh = RinkGeometry.BoardHeight;
            const double kickTop = 0.2;
            for (var i = 0; i < outline.Count; i++)
            {
                var a = outline[i];
                var b = outline[(i + 1) % outline.Count];
                kick.Quad(U(a, 0), U(b, 0), U(b, kickTop), U(a, kickTop));
                boards.Quad(U(a, kickTop), U(b, kickTop), U(b, bh), U(a, bh));
                Vec2 Out(Vec2 p, double by)
                {
                    var c = new Vec2(Math.Clamp(p.X, -RinkGeometry.HalfLength + RinkGeometry.CornerRadius, RinkGeometry.HalfLength - RinkGeometry.CornerRadius),
                        Math.Clamp(p.Y, -RinkGeometry.HalfWidth + RinkGeometry.CornerRadius, RinkGeometry.HalfWidth - RinkGeometry.CornerRadius));
                    return p + (p - c).Normalized() * by;
                }
                // The boards have a top you can lean on, and the glass stands in posts.
                rail.Quad(U(a, bh), U(b, bh), U(Out(b, 0.16), bh), U(Out(a, 0.16), bh));
                boards.Quad(U(Out(a, 0.16), 0), U(Out(b, 0.16), 0), U(Out(b, 0.16), bh), U(Out(a, 0.16), bh));
                var length = (b - a).Length;
                var n = Math.Max(1, (int)Math.Round(length / 1.9));
                for (var k = 0; k < n; k++)
                {
                    var p = a + (b - a) * ((double)k / n);
                    var side = (b - a).Normalized() * 0.02;
                    var top = PuckPhysics.GlassTop(p);
                    posts.Quad(U(p - side, bh), U(p + side, bh), U(p + side, top), U(p - side, top));
                }
                glass.Quad(U(a, bh), U(b, bh), U(b, PuckPhysics.GlassTop(b)), U(a, PuckPhysics.GlassTop(a)));
            }
            kick.Spawn("Kick plate", transform, Mats.Solid(new Color(0.80f, 0.62f, 0.10f)));
            boards.Spawn("Boards", transform, Mats.Solid(new Color(0.80f, 0.82f, 0.85f)));
            rail.Spawn("Rail", transform, Mats.Solid(new Color(0.10f, 0.20f, 0.50f)));
            posts.Spawn("Glass posts", transform, Mats.Solid(new Color(0.55f, 0.58f, 0.62f)));
            glass.Spawn("Glass", transform, Mats.Clear(new Color(0.80f, 0.90f, 1f, 0.05f)));
        }

        private void Net(NetGeometry net)
        {
            var root = new GameObject(net.Sign > 0 ? "Net +x" : "Net -x").transform;
            root.SetParent(transform, false);
            var red = Mats.Solid(Red);
            var white = Mats.Solid(new Color(0.88f, 0.89f, 0.9f));
            var pr = NetGeometry.PostRadius;
            var h = NetGeometry.Height;
            void Pipe(string name, Vector3 a, Vector3 b, double radius, Material? m)
            {
                var p = Shapes.Primitive(PrimitiveType.Cylinder, name, root, m);
                p.transform.localPosition = (a + b) / 2;
                p.transform.localRotation = Quaternion.FromToRotation(Vector3.up, b - a);
                p.transform.localScale = new Vector3((float)(2 * radius), (b - a).magnitude / 2, (float)(2 * radius));
            }
            var gx = net.GoalCentre.X;
            var bx = gx + net.Sign * NetGeometry.Depth;
            var hy = NetGeometry.MouthWidth / 2;
            foreach (var post in new[] { net.LeftPost, net.RightPost }) Pipe("Post", U(post, 0), U(post, h), pr, red);
            Pipe("Crossbar", U(new Vec2(gx, -hy - pr), h - pr), U(new Vec2(gx, hy + pr), h - pr), pr, red);
            // The frame behind: along the ice, up the back and round the top.
            foreach (var y in new[] { -hy, hy })
            {
                Pipe("Base", U(new Vec2(gx, y), 0.05), U(new Vec2(bx, y), 0.05), 0.05, white);
                Pipe("Back post", U(new Vec2(bx, y), 0), U(new Vec2(bx, y), h), 0.02, white);
                Pipe("Top", U(new Vec2(gx, y), h - 0.02), U(new Vec2(bx, y), h - 0.02), 0.02, white);
            }
            Pipe("Base", U(new Vec2(bx, -hy), 0.05), U(new Vec2(bx, hy), 0.05), 0.05, white);
            Pipe("Top", U(new Vec2(bx, -hy), h - 0.02), U(new Vec2(bx, hy), h - 0.02), 0.02, white);

            // Netting: the back, sides and top of the box the core uses for the mesh.
            var mesh = new MeshBuilder { Uv = (p, n) => (Mathf.Abs(n.y) > 0.5f ? new Vector2(p.x, p.z) : new Vector2(Mathf.Abs(n.x) > 0.5f ? p.z : p.x, p.y)) / 0.4f };
            mesh.Quad(U(new Vec2(bx, -hy), 0), U(new Vec2(bx, hy), 0), U(new Vec2(bx, hy), h), U(new Vec2(bx, -hy), h));
            foreach (var y in new[] { -hy, hy })
                mesh.Quad(U(new Vec2(gx, y), 0), U(new Vec2(bx, y), 0), U(new Vec2(bx, y), h), U(new Vec2(gx, y), h));
            mesh.Quad(U(new Vec2(gx, -hy), h), U(new Vec2(bx, -hy), h), U(new Vec2(bx, hy), h), U(new Vec2(gx, hy), h));
            mesh.Spawn("Netting", root, Mats.Picture(Mesh(), 2, Color.white));
        }

        /// <summary>Eight squares of knotted string, see-through between.</summary>
        private static Texture2D Mesh()
        {
            const int n = 256, cell = n / 8;
            var t = new Texture2D(n, n, TextureFormat.RGBA32, true) { name = "Netting", wrapMode = TextureWrapMode.Repeat, anisoLevel = 8, filterMode = FilterMode.Trilinear };
            var px = new Color32[n * n];
            for (var y = 0; y < n; y++)
                for (var x = 0; x < n; x++)
                    px[y * n + x] = new Color32(245, 247, 250, (byte)(x % cell < 6 || y % cell < 6 ? 235 : 10));
            t.SetPixels32(px);
            t.Apply(true, true);
            return t;
        }

        /// <summary>Resurfaced ice, a few minutes in: slightly uneven, with the marks of skates.</summary>
        private static Texture2D IceSheet()
        {
            const int n = 1024;
            var rng = new System.Random(7);
            var grey = new float[n * n];
            for (var y = 0; y < n; y++)
                for (var x = 0; x < n; x++)
                    grey[y * n + x] = 0.955f + 0.045f * Mathf.PerlinNoise(x * 0.012f, y * 0.012f);
            for (var k = 0; k < 900; k++)
            {
                double x = rng.NextDouble() * n, y = rng.NextDouble() * n, a = rng.NextDouble() * 2 * Math.PI, bend = (rng.NextDouble() - 0.5) * 0.02;
                var depth = 0.02f + (float)rng.NextDouble() * 0.045f;
                var len = 30 + rng.Next(190);
                for (var i = 0; i < len; i++)
                {
                    var j = ((int)y & (n - 1)) * n + ((int)x & (n - 1));
                    grey[j] = Mathf.Max(0.8f, grey[j] - depth * Mathf.Sin(Mathf.PI * i / len));
                    (x, y, a) = (x + Math.Cos(a), y + Math.Sin(a), a + bend);
                }
            }
            var px = new Color32[n * n];
            for (var i = 0; i < px.Length; i++) px[i] = new Color(grey[i] * 0.985f, grey[i] * 0.995f, Mathf.Min(1, grey[i] * 1.01f));
            var t = new Texture2D(n, n, TextureFormat.RGB24, true) { name = "Ice", wrapMode = TextureWrapMode.Repeat, anisoLevel = 8, filterMode = FilterMode.Trilinear };
            t.SetPixels32(px);
            t.Apply(true, true);
            return t;
        }

        private void Benches()
        {
            var dark = Mats.Solid(new Color(0.25f, 0.27f, 0.3f));
            void Box(string name, (double From, double To) range, double y)
            {
                var b = Shapes.Primitive(PrimitiveType.Cube, name, transform, dark);
                b.transform.localPosition = U(new Vec2((range.From + range.To) / 2, y), 0.25);
                b.transform.localScale = new Vector3((float)(range.To - range.From), 0.5f, 1.6f);
            }
            var outside = RinkGeometry.HalfWidth + 1.2;
            Box("Home bench", RinkGeometry.HomeBench, outside);
            Box("Away bench", RinkGeometry.AwayBench, outside);
            Box("Home penalty box", RinkGeometry.HomePenaltyBox, -outside);
            Box("Away penalty box", RinkGeometry.AwayPenaltyBox, -outside);
        }
    }
}
