using System;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Rink;
using HockeyGM.Match.Sim;

namespace HockeyGM.Match.Physics
{
    /// <summary>What a loose puck touched during one tick.</summary>
    [Flags]
    public enum PuckContact : ushort
    {
        None = 0,
        Ice = 1 << 0,
        Boards = 1 << 1,
        Glass = 1 << 2,
        Post = 1 << 3,
        Crossbar = 1 << 4,
        /// <summary>The outside of the net: its back, sides or top.</summary>
        NetOutside = 1 << 5,
        /// <summary>Crossed the goal line between the posts and under the bar this tick.</summary>
        EnteredNet = 1 << 6,
        /// <summary>Went over the glass: out of play.</summary>
        OutOfPlay = 1 << 7,
        Body = 1 << 8,
        /// <summary>A piece of a goalie's gear.</summary>
        Gear = 1 << 9,
    }

    /// <summary>Something hard or soft for the puck to hit.</summary>
    public readonly struct Surface
    {
        /// <summary>Share of its speed a gentle touch gives back, the speed (m/s) at which that has halved, and how much it rubs.</summary>
        public readonly double Hard, Halves, Grip;

        public Surface(double hard, double halves, double grip)
        {
            Hard = hard;
            Halves = halves;
            Grip = grip;
        }

        /// <summary>The share of <paramref name="into"/> (m/s, straight into it) that comes back out.</summary>
        public double Back(double into) => Hard / (1 + into / Halves);
    }

    /// <summary>A vertical cylinder the puck bounces off: a skater, a goalie, a shot-blocker.</summary>
    public readonly struct PuckObstacle
    {
        public readonly int Player;
        public readonly Vec2 Centre;
        public readonly double Radius;
        public readonly double Height;
        public readonly Vec2 Velocity;
        /// <summary>Share of the puck's speed into the body that it keeps (0 = dead puck).</summary>
        public readonly double Restitution;

        public PuckObstacle(int player, Vec2 centre, double radius, double height, Vec2 velocity, double restitution)
        {
            Player = player;
            Centre = centre;
            Radius = radius;
            Height = height;
            Velocity = velocity;
            Restitution = restitution;
        }
    }

    /// <summary>How this game's puck differs from a real one, from the player's own sliders. Nothing set is a real one.</summary>
    public readonly struct PuckFeel
    {
        private readonly double _bounce, _friction;

        /// <param name="bounce">Times what the boards and glass give back.</param>
        /// <param name="glide">Divides the friction of the ice.</param>
        public PuckFeel(double bounce, double glide) => (_bounce, _friction) = (bounce - 1, 1 / glide - 1);

        public double Bounce => 1 + _bounce;
        public double Friction => 1 + _friction;
    }

    /// <summary>
    /// A loose puck in 3D: gravity, ice friction and air drag, bounces off the ice, boards and
    /// glass (different restitution), posts and the crossbar, the outside of the net, and bodies;
    /// the mesh catches it inside the goal; over the glass is out of play. The step is cut into
    /// substeps short enough that the puck can't pass through a post. Pure maths on the puck's
    /// state, so it runs the same in tests, in the match and in Unity.
    /// </summary>
    public static class PuckPhysics
    {
        public const double Gravity = 9.81;
        /// <summary>Sliding friction, m/s² of slowing on the ice.</summary>
        public const double IceFriction = 0.70;
        /// <summary>Air drag: slowing of k·v² (m/s²).</summary>
        public const double Drag = 0.004;
        // What it hits, by what it's made of. A game puck is frozen: six ounces of hard rubber with little spring left in it,
        // so the give is all in the other thing, and the harder the hit the smaller the share that comes back.
        /// <summary>Steel pipe: rings, and sends it back the best of anything on the ice.</summary>
        public static readonly Surface Post = new Surface(0.58, 60, 0.12);
        /// <summary>Plastic sheet over a frame that gives: a dull knock.</summary>
        public static readonly Surface Dasher = new Surface(0.32, 28, 0.16);
        /// <summary>Acrylic, which bows and drops it.</summary>
        public static readonly Surface Glass = new Surface(0.26, 28, 0.12);
        /// <summary>Ice under a heavy flat puck: it slaps down and stays down.</summary>
        public static readonly Surface Ice = new Surface(0.16, 12, 0.10);
        /// <summary>Netting: next to nothing.</summary>
        public const double MeshRestitution = 0.06;
        /// <summary>Below this vertical speed a puck landing on the ice settles flat.</summary>
        public const double SettleSpeed = 0.5;

        /// <summary>Longest substep near a net (shorter than a post plus the puck) and elsewhere.</summary>
        public const double FineStep = 0.03;
        public const double CoarseStep = 0.25;
        private const double NearNet = 3.0;

        private static readonly double R = PuckState.Radius;
        private static readonly double HalfThick = PuckState.Thickness / 2;

        /// <summary>Glass top at a point on the boards: higher at the ends.</summary>
        public static double GlassTop(Vec2 p) =>
            Math.Abs(p.X) > RinkGeometry.HalfLength - RinkGeometry.CornerRadius ? RinkGeometry.EndGlassTop : RinkGeometry.SideGlassTop;

        /// <summary>
        /// Advance a loose puck by <paramref name="dt"/>. <paramref name="inNet"/> is true once the
        /// puck is inside a goal (the mesh then holds it there). Bodies may be empty.
        /// </summary>
        public static PuckContact Step(ref Vec3 pos, ref Vec3 vel, ref bool inNet, double dt, ReadOnlySpan<PuckObstacle> bodies, out int bodyHit) =>
            Step(ref pos, ref vel, ref inNet, dt, bodies, ReadOnlySpan<GearPlate>.Empty, out bodyHit, out _, out _);

        /// <param name="gearHit">The first plate it struck, or -1, and <paramref name="into"/> how fast it went into it.</param>
        public static PuckContact Step(ref Vec3 pos, ref Vec3 vel, ref bool inNet, double dt, ReadOnlySpan<PuckObstacle> bodies, ReadOnlySpan<GearPlate> gear, out int bodyHit, out int gearHit, out double into, PuckFeel feel = default)
        {
            bodyHit = -1;
            gearHit = -1;
            into = 0;
            var contact = PuckContact.None;
            var speed = vel.Length;
            var nearNet = Math.Abs(Math.Abs(pos.X) - RinkGeometry.GoalLineX) < NearNet && Math.Abs(pos.Y) < NearNet;
            var maxStep = nearNet || inNet ? FineStep : CoarseStep;
            var n = Math.Max(1, Math.Min(64, (int)Math.Ceiling(speed * dt / maxStep)));
            var h = dt / n;
            for (var i = 0; i < n; i++)
            {
                contact |= SubStep(ref pos, ref vel, ref inNet, h, bodies, gear, ref bodyHit, ref gearHit, ref into, feel);
                if ((contact & PuckContact.OutOfPlay) != 0) break;
            }
            return contact;
        }

        public static PuckContact Step(ref Vec3 pos, ref Vec3 vel, ref bool inNet, double dt, PuckFeel feel = default) =>
            Step(ref pos, ref vel, ref inNet, dt, ReadOnlySpan<PuckObstacle>.Empty, ReadOnlySpan<GearPlate>.Empty, out _, out _, out _, feel);

        /// <summary>Take <paramref name="by"/> off its speed along a surface, down to nothing.</summary>
        private static Vec2 Rub(Vec2 v, double by)
        {
            var s = v.Length;
            return s <= by || s < 1e-9 ? Vec2.Zero : v * (1 - by / s);
        }

        private static PuckContact SubStep(ref Vec3 pos, ref Vec3 vel, ref bool inNet, double h, ReadOnlySpan<PuckObstacle> bodies, ReadOnlySpan<GearPlate> gear, ref int bodyHit, ref int gearHit, ref double into, PuckFeel feel)
        {
            var contact = PuckContact.None;
            var prev = pos;
            var onIce = pos.Z <= 1e-9 && vel.Z <= 1e-9;

            // Forces: drag always, gravity in the air, friction on the ice.
            var v = vel;
            var speed = v.Length;
            if (speed > 0) v = v * Math.Max(0, 1 - Drag * speed * h);
            if (onIce)
            {
                var flat = v.XY;
                var fs = flat.Length;
                var rub = IceFriction * feel.Friction * h;
                flat = fs > rub ? flat * (1 - rub / fs) : Vec2.Zero;
                v = new Vec3(flat, 0);
            }
            else v = new Vec3(v.X, v.Y, v.Z - Gravity * h);
            pos = pos + v * h;

            // The ice.
            if (pos.Z < 0)
            {
                pos = new Vec3(pos.X, pos.Y, 0);
                if (v.Z < 0)
                {
                    contact |= PuckContact.Ice;
                    var up = -v.Z * Ice.Back(-v.Z);
                    v = new Vec3(Rub(v.XY, Ice.Grip * (up - v.Z)), up < SettleSpeed ? 0 : up);
                }
            }

            contact |= Nets(prev, ref pos, ref v, ref inNet);

            for (var i = 0; i < bodies.Length; i++)
            {
                if (Body(bodies[i], ref pos, ref v))
                {
                    contact |= PuckContact.Body;
                    bodyHit = bodies[i].Player;
                }
            }

            for (var i = 0; i < gear.Length; i++)
            {
                if (!OffGear(gear[i], prev, ref pos, ref v, out var hard)) continue;
                contact |= PuckContact.Gear;
                if (gearHit < 0 || hard > into) (gearHit, into) = (i, hard);
            }

            // Last, so nothing above can leave the puck through the boards.
            contact |= Boards(ref pos, ref v, feel);

            vel = v;
            return contact;
        }

        /// <summary>Boards and glass bounce the puck back; above the glass it carries on, and once clear of the boards it's out of play.</summary>
        private static PuckContact Boards(ref Vec3 pos, ref Vec3 v, PuckFeel feel)
        {
            var contact = PuckContact.None;
            var xy = pos.XY;
            var d = RinkGeometry.BoardDistance(xy);
            if (d > -R)
            {
                var top = GlassTop(xy);
                if (pos.Z >= top)
                {
                    if (d > R) contact |= PuckContact.OutOfPlay;
                }
                else
                {
                    var nrm = RinkGeometry.InwardNormal(xy);
                    var back = RinkGeometry.ClampInside(xy, R);
                    pos = new Vec3(back, pos.Z);
                    var vn = v.X * nrm.X + v.Y * nrm.Y;
                    if (vn < 0)
                    {
                        var glass = pos.Z > RinkGeometry.BoardHeight;
                        contact |= glass ? PuckContact.Glass : PuckContact.Boards;
                        // It rubs along the wall by how hard it's pressed on it, so a rim runs round the corner and a shot straight in dies.
                        var wall = glass ? Glass : Dasher;
                        var e = Math.Min(0.95, wall.Back(-vn) * feel.Bounce);
                        var tangent = Rub(new Vec2(v.X - nrm.X * vn, v.Y - nrm.Y * vn), wall.Grip * -vn * (1 + e));
                        v = new Vec3(tangent - nrm * (vn * e), v.Z * 0.9);
                    }
                }
            }

            return contact;
        }

        // ------------------------------------------------------------------ nets

        private static PuckContact Nets(Vec3 prev, ref Vec3 pos, ref Vec3 v, ref bool inNet)
        {
            if (Math.Abs(Math.Abs(pos.X) - RinkGeometry.GoalLineX) > NetGeometry.Depth + 0.3 || Math.Abs(pos.Y) > NetGeometry.BaseWidth / 2 + 0.3) return PuckContact.None;
            var net = RinkGeometry.Net(pos.X > 0 ? 1 : -1);
            var c = PuckContact.None;
            c |= OffPost(net.LeftPost, ref pos, ref v);
            c |= OffPost(net.RightPost, ref pos, ref v);
            c |= Crossbar(net, ref pos, ref v);
            c |= Frame(net, prev, ref pos, ref v, ref inNet);
            return c;
        }

        /// <summary>A post: a vertical cylinder from the ice to the crossbar.</summary>
        private static PuckContact OffPost(Vec2 centre, ref Vec3 pos, ref Vec3 v)
        {
            if (pos.Z > NetGeometry.Height + NetGeometry.PostRadius) return PuckContact.None;
            var off = pos.XY - centre;
            var reach = NetGeometry.PostRadius + R;
            var dist = off.Length;
            if (dist >= reach) return PuckContact.None;
            var nrm = dist > 1e-9 ? off / dist : new Vec2(-Math.Sign(centre.X), 0);
            pos = new Vec3(centre + nrm * reach, pos.Z);
            var vn = v.X * nrm.X + v.Y * nrm.Y;
            if (vn >= 0) return PuckContact.None;
            var flat = new Vec2(v.X, v.Y) - nrm * (vn * (1 + Post.Back(-vn)));
            v = new Vec3(flat, v.Z);
            return PuckContact.Post;
        }

        /// <summary>The crossbar: a cylinder across the top of the mouth, its top at the net's height.</summary>
        private static PuckContact Crossbar(NetGeometry net, ref Vec3 pos, ref Vec3 v)
        {
            if (Math.Abs(pos.Y) > NetGeometry.MouthWidth / 2 + NetGeometry.PostRadius) return PuckContact.None;
            var cx = net.Sign * RinkGeometry.GoalLineX;
            var cz = NetGeometry.Height - NetGeometry.PostRadius;
            var dx = pos.X - cx;
            var dz = pos.Z - cz;
            var reach = NetGeometry.PostRadius + HalfThick;
            var dist = Math.Sqrt(dx * dx + dz * dz);
            if (dist >= reach) return PuckContact.None;
            double nx, nz;
            if (dist > 1e-9)
            {
                nx = dx / dist;
                nz = dz / dist;
            }
            else
            {
                nx = -net.Sign;
                nz = 0;
            }
            pos = new Vec3(cx + nx * reach, pos.Y, cz + nz * reach);
            var vn = v.X * nx + v.Z * nz;
            if (vn >= 0) return PuckContact.None;
            var e = Post.Back(-vn);
            v = new Vec3(v.X - nx * vn * (1 + e), v.Y, v.Z - nz * vn * (1 + e));
            return PuckContact.Crossbar;
        }

        /// <summary>
        /// The goal behind its line (<see cref="NetGeometry"/> has its shape). In through the mouth: the mesh catches it and
        /// holds it. From the back, sides or top: it bounces off the netting.
        /// </summary>
        private static PuckContact Frame(NetGeometry net, Vec3 prev, ref Vec3 pos, ref Vec3 v, ref bool inNet)
        {
            const double half = NetGeometry.MouthWidth / 2;
            var gx = net.Sign * RinkGeometry.GoalLineX;
            double Behind(Vec3 p) => (p.X - gx) * net.Sign;

            if (inNet)
            {
                // Held by the mesh: kept inside and slowed hard.
                var z = Math.Max(0, Math.Min(NetGeometry.Height - HalfThick, pos.Z));
                var at = pos.XY;
                for (var i = 0; i < 2; i++) // (twice, for a corner)
                {
                    if (net.Outside(at, z, false, out var wall, out _, out _) <= -R) break;
                    // In from the wall, the way its own face looks.
                    net.Outside(wall + (net.GoalCentre - net.Facing * (NetGeometry.Depth / 2) - wall).Normalized() * 1e-6, z, false, out _, out var face, out _);
                    at = wall - face * R;
                }
                // It doesn't come back out over the line. (On its way in there's nothing there to slow it.)
                if (Behind(new Vec3(at, z)) < R && v.X * net.Sign <= 0) at = new Vec2(gx + net.Sign * R, at.Y);
                var held = new Vec3(at, z);
                var moved = (held - pos).Length > 1e-12;
                pos = held;
                if (moved) v = v * MeshRestitution;
                return PuckContact.None;
            }

            var behind = Behind(pos);
            if (behind <= -R || behind >= NetGeometry.Depth + R || pos.Z >= NetGeometry.Height + HalfThick) return PuckContact.None;

            // Came through the mouth: in front of the goal line a moment ago, between the posts, under the bar.
            if (Behind(prev) <= 0 && behind > 0 && Math.Abs(pos.Y) < half && pos.Z < NetGeometry.Height)
            {
                inNet = true;
                return PuckContact.EnteredNet;
            }
            if (behind <= 0) return PuckContact.None; // in front of the line, beside a post: the post handles it

            // The outside of the net: out through the side or back, or up off the top, whichever is nearer.
            var deep = R - net.Outside(pos.XY, pos.Z, false, out var on, out var way, out var lean);
            if (deep <= 0) return PuckContact.None;
            var toTop = NetGeometry.Height + HalfThick - pos.Z;
            if (deep <= toTop)
            {
                pos = new Vec3(on + way * R, pos.Z);
                // The netting leans in toward the top, so a puck in the air glances up off it; one on the ice stays down.
                var n = new Vec3(way, pos.Z > 0.1 ? lean : 0);
                n *= 1 / n.Length;
                var into = Vec3.Dot(v, n);
                if (into < 0) v = (v - n * into) * 0.4 - n * (into * MeshRestitution);
            }
            else
            {
                pos = new Vec3(pos.X, pos.Y, NetGeometry.Height + HalfThick);
                if (v.Z < 0) v = new Vec3(v.X * 0.7, v.Y * 0.7, -v.Z * MeshRestitution);
            }
            return PuckContact.NetOutside;
        }

        // ------------------------------------------------------------------ bodies

        /// <summary>
        /// Off a piece of goalie gear, out of the face it came in by. The harder it's hit the more the foam eats, so a
        /// slapper comes back at a third of its speed and a flip at nearly half.
        /// </summary>
        private static bool OffGear(in GearPlate g, Vec3 prev, ref Vec3 pos, ref Vec3 v, out double into)
        {
            into = 0;
            var f = g.Front;
            var l = new Vec2(-f.Y, f.X);
            double t = g.Through + R, a = g.Across + R * 0.7, u = g.Up + HalfThick;
            var d = pos - g.Centre;
            var (x, y, z) = (Vec2.Dot(d.XY, f), Vec2.Dot(d.XY, l), d.Z);
            if (Math.Abs(x) >= t || Math.Abs(y) >= a || Math.Abs(z) >= u) return false;
            var was = prev - g.Centre;
            var (px, py, pz) = (Vec2.Dot(was.XY, f), Vec2.Dot(was.XY, l), was.Z);
            Vec3 n;
            if (px >= t || (px > -t && Math.Abs(py) < a && Math.Abs(pz) < u))
            {
                // The face, a little round. (One the gear has moved onto comes out in front too.)
                n = new Vec3(Vec2.FromAngle(f.Angle + g.Crown * Math.Max(-1, Math.Min(1, y / g.Across))), 0);
                pos += new Vec3(f * (t - x), 0);
            }
            else if (px <= -t)
            {
                n = new Vec3(f * -1, 0);
                pos += new Vec3(f * (-t - x), 0);
            }
            else if (Math.Abs(py) >= a)
            {
                var s = Math.Sign(py);
                n = new Vec3(l * s, 0);
                pos += new Vec3(l * (s * a - y), 0);
            }
            else
            {
                var s = Math.Sign(pz);
                if (s < 0 && g.Centre.Z - u < 0.02) return false;
                n = new Vec3(0, 0, s);
                pos = new Vec3(pos.X, pos.Y, Math.Max(0, g.Centre.Z + s * u));
            }
            var rel = v - new Vec3(g.Velocity, 0);
            var vn = Vec3.Dot(rel, n);
            if (vn >= 0) return false;
            into = -vn;
            var along = rel - n * vn;
            var back = g.Restitution * (1 - Math.Min(0.4, into / 90));
            v = new Vec3(along.XY * g.Slide, along.Z * 0.6) + n * (into * back) + new Vec3(g.Velocity, 0);
            return true;
        }

        private static bool Body(in PuckObstacle b, ref Vec3 pos, ref Vec3 v)
        {
            if (pos.Z > b.Height) return false;
            var off = pos.XY - b.Centre;
            var reach = b.Radius + R;
            var dist = off.Length;
            if (dist >= reach) return false;
            var nrm = dist > 1e-9 ? off / dist : Vec2.FromAngle(0);
            pos = new Vec3(b.Centre + nrm * reach, pos.Z);
            // Bounce in the body's frame, so a moving skater carries the puck along.
            var rel = v.XY - b.Velocity;
            var vn = Vec2.Dot(rel, nrm);
            if (vn >= 0) return false;
            var tangent = (rel - nrm * vn) * 0.6;
            var flat = tangent - nrm * (vn * b.Restitution) + b.Velocity;
            v = new Vec3(flat, v.Z * 0.5);
            return true;
        }
    }
}
