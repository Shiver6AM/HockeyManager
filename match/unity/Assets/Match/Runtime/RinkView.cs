#nullable enable
using System;
using System.Collections.Generic;
using HockeyGM.Match.Contract;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Physics;
using HockeyGM.Match.Rink;
using HockeyGM.Match.View;
using UnityEngine;

namespace HockeyGM.Game
{
    /// <summary>
    /// The rink, built from the core's own geometry: ice with its lines, dots, circles and creases, boards and
    /// glass, nets with posts, frame and netting, benches and penalty boxes. <see cref="ArenaView"/> is around it.
    /// </summary>
    public sealed class RinkView : MonoBehaviour
    {
        public static readonly Color IceColour = new Color(0.90f, 0.93f, 0.96f);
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
            OnIce(mb.Spawn("Ice", transform, Mats.Ice(IceColour, IceSheet())));
        }

        /// <summary>In the ice: the camera that films its reflections doesn't see it.</summary>
        private static void OnIce(GameObject go) => go.layer = Layers.Ice;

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
            OnIce(red.Spawn("Red lines", transform, Mats.Ice(Red)));
            OnIce(blue.Spawn("Blue lines", transform, Mats.Ice(Blue)));
            OnIce(crease.Spawn("Creases", transform, Mats.Ice(CreaseBlue)));
            OnIce(white.Spawn("Broken line", transform, Mats.Ice(IceColour)));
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
                _spot = Mats.Ice(new Color(0.86f, 0.88f, 0.9f, 0.92f), picture, true);
                OnIce(mb.Spawn("Centre logo", transform, _spot));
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
            var edge = new MeshBuilder();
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
                double ta = PuckPhysics.GlassTop(a), tb = PuckPhysics.GlassTop(b);
                edge.Quad(U(a, ta), U(b, tb), U(Out(b, 0.02), tb), U(Out(a, 0.02), ta));
                glass.Quad(U(a, bh), U(b, bh), U(b, PuckPhysics.GlassTop(b)), U(a, PuckPhysics.GlassTop(a)));
            }
            kick.Spawn("Kick plate", transform, Mats.Hard(new Color(0.86f, 0.66f, 0.08f), 0.55f));
            boards.Spawn("Boards", transform, Mats.Hard(new Color(0.88f, 0.90f, 0.92f), 0.72f));
            rail.Spawn("Rail", transform, Mats.Hard(new Color(0.07f, 0.16f, 0.46f), 0.6f));
            posts.Spawn("Glass posts", transform, Mats.Hard(new Color(0.62f, 0.65f, 0.70f), 0.6f, 0.8f));
            edge.Spawn("Glass edge", transform, Mats.Clear(new Color(0.72f, 0.92f, 0.90f, 0.45f)));
            var pane = Mats.Of("Glass");
            pane?.SetTexture("_Marks", Feel.Marks);
            glass.Spawn("Glass", transform, pane ?? Mats.Clear(new Color(0.80f, 0.90f, 1f, 0.05f)));
        }

        private readonly Transform?[] _nets = new Transform?[2];
        private readonly float[] _off = new float[2];

        /// <summary>Each net where it is: on its pegs, or shoved off them and turned a little.</summary>
        public void Nets(MatchFrame f, float dt)
        {
            for (var k = 0; k < 2; k++)
            {
                var root = _nets[k];
                if (root == null) continue;
                var at = Coords.ToUnity(k == 0 ? f.NetMinus : f.NetPlus);
                if (at == Vector3.zero)
                {
                    if (_off[k] > 0) root.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
                    _off[k] = 0;
                    continue;
                }
                // Steel sliding on ice: off quickly and slowing. It turns about its own middle, away from the side that was hit.
                _off[k] = Mathf.Lerp(_off[k], 1, 1 - Mathf.Exp(-7 * dt));
                var middle = Coords.ToUnity(RinkGeometry.Net(k == 0 ? -1 : 1).GoalCentre);
                var turn = Quaternion.Euler(0, (14 * at.z / at.magnitude + 5) * _off[k], 0);
                root.SetLocalPositionAndRotation(middle + at * _off[k] - turn * middle, turn);
            }
        }

        private readonly Vector4[] _hits = new Vector4[4];
        private readonly float[] _hard = new float[4];
        private int _hit;

        /// <summary>Something went into the boards or the glass there: the panes shiver for a second.</summary>
        public void Shake(Vector3 at, float hard)
        {
            if (hard < 0.08f) return;
            // The same knock a tick later isn't another one.
            var last = (_hit + 3) % 4;
            if (Time.time - _hits[last].w < 0.12f && ((Vector3)_hits[last] - at).sqrMagnitude < 4 && _hard[last] >= hard) return;
            _hits[_hit] = new Vector4(at.x, at.y, at.z, Time.time);
            _hard[_hit] = hard;
            _hit = (_hit + 1) % 4;
            Shader.SetGlobalVectorArray("_GlassHits", _hits);
            Shader.SetGlobalFloatArray("_GlassHard", _hard);
        }

        private void Net(NetGeometry net)
        {
            var root = new GameObject(net.Sign > 0 ? "Net +x" : "Net -x").transform;
            root.SetParent(transform, false);
            _nets[net.Sign > 0 ? 1 : 0] = root;
            var red = Mats.Hard(new Color(0.74f, 0.05f, 0.07f), 0.62f, 0, 0.6f);
            var white = Mats.Hard(new Color(0.88f, 0.89f, 0.9f), 0.4f);
            const double pr = NetGeometry.PostRadius, h = NetGeometry.Height;

            // The core's outline of the frame at a height: from one post round the back to the other.
            Vector3[] Round(double z)
            {
                var n = NetGeometry.Points;
                var pts = new Vector3[2 * n - 1];
                for (var k = 0; k < n; k++)
                {
                    var o = NetGeometry.Outline(k, z);
                    var x = net.GoalCentre.X + net.Sign * o.X;
                    pts[k] = U(new Vec2(x, o.Y), z);
                    pts[2 * n - 2 - k] = U(new Vec2(x, -o.Y), z);
                }
                return pts;
            }

            // Red posts and crossbar in one bent pipe; a white base pipe and shelf.
            Vec2 l = net.LeftPost, r = net.RightPost;
            const double bend = 0.05;
            Tube("Posts and crossbar", root, red, pr, U(l, 0), U(l, h - pr - bend), U(l + (r - l).Normalized() * (bend * 0.3), h - pr - bend * 0.3), U(l + (r - l).Normalized() * bend, h - pr),
                U(r + (l - r).Normalized() * bend, h - pr), U(r + (l - r).Normalized() * (bend * 0.3), h - pr - bend * 0.3), U(r, h - pr - bend), U(r, 0));
            Vector3[] Lift(Vector3[] pts, float y) => System.Array.ConvertAll(pts, p => new Vector3(p.x, y, p.z));
            Tube("Base", root, white, 0.04, Lift(Round(0), 0.04f));
            Tube("Shelf", root, white, 0.02, Lift(Round(h), (float)(h - pr)));

            // The netting: flat strips from the base up to the shelf, and over the top. The strings run on unbroken round it.
            var mesh = new Mesh { name = "Netting" };
            var v = new List<Vector3>();
            var uv = new List<Vector2>();
            var tri = new List<int>();
            Vector3[] low = Round(0), top = Round(h);
            var along = 0f;
            const float squares = 0.4f; // the picture is this wide, metres
            for (var k = 0; k < low.Length; k++)
            {
                if (k > 0) along += ((low[k] - low[k - 1]).magnitude + (top[k] - top[k - 1]).magnitude) / 2;
                v.Add(low[k]);
                v.Add(top[k]);
                uv.Add(new Vector2(along / squares, 0));
                uv.Add(new Vector2(along / squares, (top[k] - low[k]).magnitude / squares));
                if (k > 0) tri.AddRange(new[] { 2 * k - 2, 2 * k - 1, 2 * k, 2 * k, 2 * k - 1, 2 * k + 1 });
            }
            var first = v.Count;
            foreach (var p in top)
            {
                v.Add(p);
                uv.Add(new Vector2(p.x, p.z) / squares);
            }
            for (var k = 1; k + 1 < top.Length; k++) tri.AddRange(new[] { first, first + k, first + k + 1 });
            mesh.SetVertices(v);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(tri, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            Draw("Netting", root, mesh, Mats.Picture(Mesh(), 2, Color.white)).shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        private static MeshRenderer Draw(string name, Transform parent, Mesh mesh, Material? material)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            if (material != null) r.sharedMaterial = material;
            return r;
        }

        /// <summary>A smooth round pipe through these points.</summary>
        private static void Tube(string name, Transform parent, Material? material, double radius, params Vector3[] pts)
        {
            const int sides = 14;
            var v = new List<Vector3>();
            var normals = new List<Vector3>();
            var tri = new List<int>();
            var side = Vector3.zero;
            for (var i = 0; i < pts.Length; i++)
            {
                var way = (pts[Mathf.Min(i + 1, pts.Length - 1)] - pts[Mathf.Max(i - 1, 0)]).normalized;
                // Carry the ring's side along the pipe so it doesn't twist.
                side = i == 0 ? Vector3.Cross(way, Mathf.Abs(way.y) > 0.9f ? Vector3.right : Vector3.up) : side - way * Vector3.Dot(side, way);
                side.Normalize();
                var up = Vector3.Cross(way, side);
                for (var k = 0; k <= sides; k++)
                {
                    var a = 2 * Mathf.PI * k / sides;
                    var n = side * Mathf.Cos(a) + up * Mathf.Sin(a);
                    normals.Add(n);
                    v.Add(pts[i] + n * (float)radius);
                    if (i == 0 || k == 0) continue;
                    var at = i * (sides + 1) + k;
                    int b = at - 1, c = at - sides - 1, d = c - 1;
                    tri.AddRange(new[] { at, b, c, b, d, c });
                }
            }
            var mesh = new Mesh { name = name };
            mesh.SetVertices(v);
            mesh.SetNormals(normals);
            mesh.SetTriangles(tri, 0);
            mesh.RecalculateBounds();
            Draw(name, parent, mesh, material);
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

        /// <summary>The benches and the penalty boxes: a floor, a bench to sit on, and a wall behind with a rail along it.</summary>
        private void Benches()
        {
            var floor = Mats.Hard(new Color(0.09f, 0.10f, 0.12f), 0.25f);
            var wood = Mats.Hard(new Color(0.42f, 0.30f, 0.19f), 0.5f);
            var wall = Mats.Hard(new Color(0.16f, 0.18f, 0.22f), 0.35f);
            // (Painted, not polished: from straight above steel is a mirror for the lights in the roof.)
            var rail = Mats.Hard(new Color(0.30f, 0.32f, 0.36f), 0.35f);
            void Block(string name, Material? m, double x, double y, float up, double wide, float deep, float tall)
            {
                var b = Shapes.Primitive(PrimitiveType.Cube, name, transform, m);
                b.transform.localPosition = U(new Vec2(x, y), up);
                b.transform.localScale = new Vector3((float)wide, tall, deep);
            }
            void Box(string name, (double From, double To) range, int side)
            {
                double x = (range.From + range.To) / 2, wide = range.To - range.From, w = RinkGeometry.HalfWidth;
                Block(name, floor, x, side * (w + 1.25), 0.17f, wide, 2.1f, 0.34f);
                Block(name + " seat", wood, x, side * (w + 1.42), 0.77f, wide - 0.3, 0.32f, 0.04f);
                Block(name + " back", wall, x, side * (w + 2.32), 0.75f, wide, 0.08f, 1.5f);
                Block(name + " rail", rail, x, side * (w + 2.30), 1.53f, wide, 0.12f, 0.05f);
                foreach (var end in new[] { range.From, range.To }) Block(name + " end", wall, end, side * (w + 1.25), 0.75f, 0.07, 2.1f, 1.5f);
            }
            Box("Home bench", RinkGeometry.HomeBench, 1);
            Box("Away bench", RinkGeometry.AwayBench, 1);
            Box("Home penalty box", RinkGeometry.HomePenaltyBox, -1);
            Box("Away penalty box", RinkGeometry.AwayPenaltyBox, -1);
        }
    }
}
