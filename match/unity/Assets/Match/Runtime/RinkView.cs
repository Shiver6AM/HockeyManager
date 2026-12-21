#nullable enable
using System;
using System.Collections.Generic;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Physics;
using HockeyGM.Match.Rink;
using UnityEngine;

namespace HockeyGM.Game
{
    /// <summary>
    /// The gray-box rink, built from the core's own geometry: ice with its lines, dots, circles and
    /// creases, boards and glass, nets with posts, crossbar and netting, benches and penalty boxes.
    /// </summary>
    public sealed class RinkView : MonoBehaviour
    {
        public static readonly Color IceColour = new Color(0.93f, 0.96f, 1f);
        public static readonly Color Red = new Color(0.8f, 0.1f, 0.12f);
        public static readonly Color Blue = new Color(0.1f, 0.25f, 0.75f);
        public static readonly Color CreaseBlue = new Color(0.55f, 0.75f, 0.95f);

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
            var mb = new MeshBuilder();
            for (var i = 0; i < outline.Count; i++)
                mb.Tri(U(Vec2.Zero, 0), U(outline[i], 0), U(outline[(i + 1) % outline.Count], 0));
            mb.Spawn("Ice", transform, Mats.Solid(IceColour));
        }

        private void Markings()
        {
            var red = new MeshBuilder();
            var blue = new MeshBuilder();
            var crease = new MeshBuilder();
            var hw = RinkGeometry.HalfWidth;
            var lw = RinkGeometry.LineWidth / 2;

            Strip(red, 0, lw, hw, Mark);
            foreach (var s in new[] { -1, 1 })
            {
                Strip(blue, s * RinkGeometry.BlueLineX, lw, hw, Mark);
                var gx = s * RinkGeometry.GoalLineX;
                Strip(red, gx, RinkGeometry.GoalLineWidth / 2, HalfWidthAt(gx), Mark);
                Crease(crease, RinkGeometry.Net(s));
            }

            Ring(blue, RinkGeometry.CentreDot, RinkGeometry.FaceoffCircleRadius - 0.03, RinkGeometry.FaceoffCircleRadius + 0.03, Mark2);
            Disc(blue, RinkGeometry.CentreDot, 0.15, Mark2);
            for (var i = 1; i < RinkGeometry.FaceoffDots.Length; i++)
            {
                var dot = RinkGeometry.FaceoffDots[i];
                Disc(red, dot, RinkGeometry.FaceoffDotRadius, Mark2);
                if (Math.Abs(dot.X) > RinkGeometry.BlueLineX)
                    Ring(red, dot, RinkGeometry.FaceoffCircleRadius - 0.03, RinkGeometry.FaceoffCircleRadius + 0.03, Mark2);
            }
            red.Spawn("Red lines", transform, Mats.Flat(Red));
            blue.Spawn("Blue lines", transform, Mats.Flat(Blue));
            crease.Spawn("Creases", transform, Mats.Flat(CreaseBlue));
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
        private static void Crease(MeshBuilder mb, NetGeometry net)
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
        }

        private void Boards(List<Vec2> outline)
        {
            var boards = new MeshBuilder();
            var kick = new MeshBuilder();
            var glass = new MeshBuilder();
            var bh = RinkGeometry.BoardHeight;
            const double kickTop = 0.2;
            for (var i = 0; i < outline.Count; i++)
            {
                var a = outline[i];
                var b = outline[(i + 1) % outline.Count];
                kick.Quad(U(a, 0), U(b, 0), U(b, kickTop), U(a, kickTop));
                boards.Quad(U(a, kickTop), U(b, kickTop), U(b, bh), U(a, bh));
                glass.Quad(U(a, bh), U(b, bh), U(b, PuckPhysics.GlassTop(b)), U(a, PuckPhysics.GlassTop(a)));
            }
            kick.Spawn("Kick plate", transform, Mats.Solid(new Color(0.95f, 0.8f, 0.2f)));
            boards.Spawn("Boards", transform, Mats.Solid(Color.white));
            glass.Spawn("Glass", transform, Mats.Clear(new Color(0.75f, 0.85f, 0.95f, 0.12f)));
        }

        private void Net(NetGeometry net)
        {
            var root = new GameObject(net.Sign > 0 ? "Net +x" : "Net -x").transform;
            root.SetParent(transform, false);
            var red = Mats.Solid(Red);
            var pr = NetGeometry.PostRadius;
            var h = NetGeometry.Height;
            foreach (var post in new[] { net.LeftPost, net.RightPost })
            {
                var p = Shapes.Primitive(PrimitiveType.Cylinder, "Post", root, red);
                p.transform.localPosition = U(post, h / 2);
                p.transform.localScale = new Vector3((float)(2 * pr), (float)(h / 2), (float)(2 * pr));
            }
            var bar = Shapes.Primitive(PrimitiveType.Cylinder, "Crossbar", root, red);
            bar.transform.localPosition = U(new Vec2(net.GoalCentre.X, 0), h - pr);
            bar.transform.localRotation = Quaternion.Euler(90, 0, 0);
            bar.transform.localScale = new Vector3((float)(2 * pr), (float)(NetGeometry.MouthWidth / 2 + pr), (float)(2 * pr));

            // Netting: the back, sides and top of the box the core uses for the mesh.
            var mesh = new MeshBuilder();
            var gx = net.GoalCentre.X;
            var bx = gx + net.Sign * NetGeometry.Depth;
            var hy = NetGeometry.MouthWidth / 2;
            mesh.Quad(U(new Vec2(bx, -hy), 0), U(new Vec2(bx, hy), 0), U(new Vec2(bx, hy), h), U(new Vec2(bx, -hy), h));
            foreach (var y in new[] { -hy, hy })
                mesh.Quad(U(new Vec2(gx, y), 0), U(new Vec2(bx, y), 0), U(new Vec2(bx, y), h), U(new Vec2(gx, y), h));
            mesh.Quad(U(new Vec2(gx, -hy), h), U(new Vec2(bx, -hy), h), U(new Vec2(bx, hy), h), U(new Vec2(gx, hy), h));
            mesh.Spawn("Netting", root, Mats.Clear(new Color(1f, 1f, 1f, 0.35f)));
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
