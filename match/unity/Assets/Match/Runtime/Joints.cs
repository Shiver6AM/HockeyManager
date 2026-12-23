#nullable enable
using UnityEngine;

namespace HockeyGM.Game
{
    /// <summary>
    /// What a body can do. Every joint of every man has the range a real one has, and <see cref="PlayerModel.Turn"/> and
    /// <see cref="PlayerModel.Reach"/> keep to it, so there is no way to draw him in a pose nobody could get into, whatever asks
    /// for it: a stride, a shot, a save, a fall.
    /// </summary>
    /// <remarks>
    /// The figures are an athlete's, from the tables doctors measure by (docs/hockey-motion-notes.md, "What a body can do"). A joint
    /// is measured as they do it. A shoulder and a hip: which way the limb points in the frame of the trunk, and how far it's turned
    /// about itself from hanging with the elbow bent forward (the knee: back). A neck and a back: turned, and tipped forward, back
    /// or to the side. An elbow and a knee are hinges; a forearm turns, and the glove shows it, so that's at the hand.
    /// Turns are away from the rest pose, a bone's from its parent's: arms straight and 45 degrees out, thumbs forward.
    /// </remarks>
    public static class Joints
    {
        /// <summary>Degrees. The trunk is the chest from the hips, the neck the head from the chest.</summary>
        public const float TrunkTurn = 50, TrunkForward = 70, TrunkBack = 25, TrunkSide = 35;
        public const float NeckTurn = 75, NeckForward = 50, NeckBack = 60, NeckSide = 40;
        /// <summary>How far a shoulder blade carries the shoulder.</summary>
        public const float Girdle = 28;
        /// <summary>An arm behind him: hanging, and lifted out to the side; across him, in front (his shoulder blade coming round with it) and behind; and overhead, in shoulder pads.</summary>
        public const float ArmBack = 52, ArmBackLifted = 30, ArmAcross = 50, ArmAcrossBehind = 8, ArmUp = 160;
        /// <summary>Turned about itself: in, and out by his side and lifted.</summary>
        public const float ArmIn = 80, ArmOut = 60, ArmOutLifted = 95;
        public const float Elbow = 145;
        public const float Forearm = 80, WristBend = 65, WristThumb = 22, WristLittle = 38;
        public const float HipForward = 122, HipBack = 22, HipOut = 50, HipAcross = 28, HipTurnedOut = 55, HipTurnedIn = 45;
        /// <summary>Goalies get further: the butterfly takes a hip past where he could turn it himself, the ice pushing.</summary>
        public const float GoalieHipIn = 56;
        public const float Knee = 150, ShinTurn = 28;
        /// <summary>In a skate, laced: toe down, toe up, tipped, and turned (part of that in the shin). A boot is built leaning forward, its heel up, so with the blade flat a shin leans further than a bare ankle would let it.</summary>
        public const float ToeDown = 35, ToeUp = 33, AnkleSide = 20, AnkleTurn = 25;

        public static Bone Parent(Bone b) => b switch
        {
            Bone.Spine or Bone.Chest or Bone.ThighL or Bone.ThighR => Bone.Hips,
            Bone.Neck or Bone.Head or Bone.ShoulderL or Bone.ShoulderR => Bone.Chest,
            // Measured from the chest: a shoulder blade goes with the arm.
            Bone.UpperArmL or Bone.UpperArmR => Bone.Chest,
            Bone.ForearmL => Bone.UpperArmL, Bone.ForearmR => Bone.UpperArmR,
            Bone.HandL => Bone.ForearmL, Bone.HandR => Bone.ForearmR,
            Bone.ShinL => Bone.ThighL, Bone.ShinR => Bone.ThighR,
            Bone.FootL => Bone.ShinL, Bone.FootR => Bone.ShinR,
            _ => Bone.Hips,
        };

        private static float Side(Bone b) => b is Bone.ShoulderR or Bone.UpperArmR or Bone.ForearmR or Bone.HandR or Bone.ThighR or Bone.ShinR or Bone.FootR ? 1 : -1;

        /// <summary>The nearest a joint can come to this. <paramref name="turn"/> is from the bone before it, <paramref name="along"/> the way the limb runs at rest.</summary>
        public static Quaternion Within(Bone b, Quaternion turn, Vector3 along, bool goalie)
        {
            switch (b)
            {
                case Bone.Hips: return turn;
                case Bone.Spine: return Column(turn, TrunkTurn * 0.6f, TrunkForward * 0.6f, TrunkBack * 0.6f, TrunkSide * 0.6f);
                case Bone.Chest: return Column(turn, TrunkTurn, TrunkForward, TrunkBack, TrunkSide);
                case Bone.Neck: return Column(turn, NeckTurn * 0.6f, NeckForward * 0.6f, NeckBack * 0.6f, NeckSide * 0.6f);
                case Bone.Head: return Column(turn, NeckTurn, NeckForward, NeckBack, NeckSide);
                case Bone.ShoulderL: case Bone.ShoulderR: return Quaternion.RotateTowards(Quaternion.identity, turn, Girdle);
                case Bone.UpperArmL: case Bone.UpperArmR: case Bone.ThighL: case Bone.ThighR:
                {
                    var (to, about) = Ball(turn, along, Side(b));
                    var arm = b is Bone.UpperArmL or Bone.UpperArmR;
                    var ok = arm ? ArmWay(to) : HipWay(to);
                    var (least, most) = arm ? ArmTurn(ok) : (-HipTurnedOut, goalie ? GoalieHipIn : HipTurnedIn);
                    return OfBall(ok, Mathf.Clamp(about, least, most), along, Side(b));
                }
                case Bone.ForearmL: case Bone.ForearmR: return Hinge(turn, along, 1, Elbow, 0);
                case Bone.ShinL: case Bone.ShinR: return Hinge(turn, along, -1, Knee, ShinTurn);
                case Bone.HandL: case Bone.HandR: return Hand(turn, along);
                default: return Column(turn, AnkleTurn, ToeDown, ToeUp, AnkleSide);
            }
        }

        /// <summary>How far past what it can do a joint is, degrees.</summary>
        public static float Past(Bone b, Quaternion turn, Vector3 along, bool goalie) => Apart(turn, Within(b, turn, along, goalie));

        /// <summary>
        /// A joint in the numbers it's judged by, degrees. A shoulder or a hip: forward, out to the side, turned in. An elbow or a knee: bent, off
        /// its hinge, the shin turned. A hand: the forearm's turn, toward the thumb, toward the palm's side. The rest: turned, forward, to the side.
        /// </summary>
        public static Vector3 Read(Bone b, Quaternion q, Vector3 along)
        {
            switch (b)
            {
                case Bone.UpperArmL: case Bone.UpperArmR: case Bone.ThighL: case Bone.ThighR:
                    var (to, about) = Ball(q, along, Side(b));
                    return new Vector3(Mathf.Atan2(to.z, -to.y) * Mathf.Rad2Deg, Mathf.Asin(Mathf.Clamp(to.x, -1, 1)) * Mathf.Rad2Deg, about);
                case Bone.ForearmL: case Bone.ForearmR: case Bone.ShinL: case Bone.ShinR:
                    return new Vector3(Vector3.Angle(along, q * along), Past(b, q, along, false), 0);
                case Bone.HandL: case Bone.HandR:
                {
                    var way = q * along;
                    var turn = Signed(Quaternion.Inverse(Quaternion.FromToRotation(along, way)) * q, along);
                    var thumb = Quaternion.AngleAxis(turn, along) * Vector3.forward;
                    var straight = Mathf.Max(1e-3f, Vector3.Dot(way, along));
                    return new Vector3(turn, Mathf.Atan2(Vector3.Dot(way, thumb), straight) * Mathf.Rad2Deg, Mathf.Atan2(Vector3.Dot(way, Vector3.Cross(along, thumb)), straight) * Mathf.Rad2Deg);
                }
                default:
                {
                    var up = q * Vector3.up;
                    return new Vector3(Signed(Quaternion.Inverse(Quaternion.FromToRotation(Vector3.up, up)) * q, Vector3.up), Mathf.Atan2(up.z, up.y) * Mathf.Rad2Deg, Mathf.Asin(Mathf.Clamp(up.x, -1, 1)) * Mathf.Rad2Deg);
                }
            }
        }

        /// <summary><see cref="Quaternion.Angle"/> calls anything under half a degree nothing at all; this doesn't.</summary>
        private static float Apart(Quaternion a, Quaternion b)
        {
            var d = Quaternion.Inverse(a) * b;
            return 2 * Mathf.Rad2Deg * Mathf.Asin(Mathf.Min(1, new Vector3(d.x, d.y, d.z).magnitude));
        }

        // ---- a back, a neck, an ankle: turned about its own length, then tipped ----

        private static Quaternion Column(Quaternion q, float turn, float forward, float back, float side)
        {
            var up = q * Vector3.up;
            var tip = Quaternion.FromToRotation(Vector3.up, up);
            var about = Signed(Quaternion.Inverse(tip) * q, Vector3.up);
            var lean = Mathf.Asin(Mathf.Clamp(up.x, -1, 1)) * Mathf.Rad2Deg;
            var nod = Mathf.Atan2(up.z, up.y) * Mathf.Rad2Deg;
            var (l, n, a) = (Mathf.Clamp(lean, -side, side), Mathf.Clamp(nod, -back, forward), Mathf.Clamp(about, -turn, turn));
            if (l == lean && n == nod && a == about) return q;
            float c = Mathf.Cos(l * Mathf.Deg2Rad), r = n * Mathf.Deg2Rad;
            return Quaternion.FromToRotation(Vector3.up, new Vector3(Mathf.Sin(l * Mathf.Deg2Rad), c * Mathf.Cos(r), c * Mathf.Sin(r))) * Quaternion.AngleAxis(a, Vector3.up);
        }

        private static float Signed(Quaternion q, Vector3 axis)
        {
            var a = 2 * Mathf.Atan2(q.x * axis.x + q.y * axis.y + q.z * axis.z, q.w) * Mathf.Rad2Deg;
            return Mathf.DeltaAngle(0, a);
        }

        // ---- a shoulder, a hip ----

        /// <summary>Which way a limb points (x is out from the middle of him) and how far it's turned in from hanging there.</summary>
        public static (Vector3 To, float In) Ball(Quaternion q, Vector3 along, float side)
        {
            var to = (q * along).normalized;
            var plain = Quaternion.FromToRotation(Vector3.down, to) * Quaternion.FromToRotation(along, Vector3.down);
            // About a limb pointing down, his right hand comes in across his belly turning one way, his left the other.
            var about = Signed(q * Quaternion.Inverse(plain), to) * side;
            return (new Vector3(to.x * side, to.y, to.z), about);
        }

        private static Quaternion OfBall(Vector3 to, float about, Vector3 along, float side)
        {
            to.x *= side;
            return Quaternion.AngleAxis(about * side, to) * Quaternion.FromToRotation(Vector3.down, to) * Quaternion.FromToRotation(along, Vector3.down);
        }

        /// <summary>Keep a way within so far back (z) and so far across (x), giving up the least of it.</summary>
        private static Vector3 Cone(Vector3 to, float back, float across)
        {
            for (var k = 0; k < 3; k++)
            {
                to = AtLeast(to, 2, -Mathf.Sin(back * Mathf.Deg2Rad));
                to = AtLeast(to, 0, -Mathf.Sin(across * Mathf.Deg2Rad));
            }
            return to;
        }

        private static Vector3 AtLeast(Vector3 v, int axis, float least)
        {
            if (v[axis] >= least) return v;
            v[axis] = 0;
            v = (v.sqrMagnitude > 1e-6f ? v.normalized : Vector3.down) * Mathf.Sqrt(1 - least * least);
            v[axis] = least;
            return v;
        }

        private static float Raised(Vector3 to) => Vector3.Angle(Vector3.down, to);

        private static Vector3 ArmWay(Vector3 to)
        {
            // Bringing it back inside one limit can take it past another, and how far back or across it goes depends on where it is: round again until it holds still.
            for (var k = 0; k < 12; k++)
            {
                var was = to;
                if (Raised(to) > ArmUp)
                {
                    // Straight up is out of reach, and so is across behind his head: it comes down in front of him or to its own side.
                    var z = to.x < 0 ? Mathf.Max(to.z, -to.x) : to.z;
                    var x = Mathf.Max(to.x, -0.3f * Mathf.Max(0, z));
                    var flat = new Vector3(x, 0, z);
                    flat = flat.sqrMagnitude > 1e-6f ? flat.normalized : Vector3.forward;
                    to = flat * Mathf.Sin(ArmUp * Mathf.Deg2Rad) + Vector3.down * Mathf.Cos(ArmUp * Mathf.Deg2Rad);
                }
                var lifted = Mathf.InverseLerp(50, 100, Vector3.Angle(Vector3.down, new Vector3(to.x, to.y, 0)));
                to = Cone(to, Mathf.Lerp(ArmBack, ArmBackLifted, lifted), Mathf.Lerp(ArmAcrossBehind, ArmAcross, Mathf.InverseLerp(-0.1f, 0.45f, to.z)));
                if ((to - was).sqrMagnitude < 1e-9f) break;
            }
            return to;
        }

        /// <summary>Lifted, an arm turns further out and not so far in.</summary>
        private static (float, float) ArmTurn(Vector3 to)
        {
            var up = Raised(to);
            return (-Mathf.Lerp(ArmOut, ArmOutLifted, Mathf.InverseLerp(15, 80, up)) - 45 * Mathf.InverseLerp(110, 150, up), ArmIn);
        }

        private static Vector3 HipWay(Vector3 to)
        {
            var side = Mathf.Asin(Mathf.Clamp(to.x, -1, 1)) * Mathf.Rad2Deg;
            var forward = Mathf.Atan2(to.z, -to.y) * Mathf.Rad2Deg;
            // Bent up, a hip opens further.
            var (s, f) = (Mathf.Clamp(side, -HipAcross, HipOut + 15 * Mathf.InverseLerp(20, 70, forward)), Mathf.Clamp(forward, -HipBack, HipForward));
            if (s == side && f == forward) return to;
            float c = Mathf.Cos(s * Mathf.Deg2Rad), r = f * Mathf.Deg2Rad;
            return new Vector3(Mathf.Sin(s * Mathf.Deg2Rad), -c * Mathf.Cos(r), c * Mathf.Sin(r));
        }

        // ---- an elbow, a knee, a wrist ----

        /// <summary>One way only, and never sideways. <paramref name="to"/>: +1 folds to the front of the limb, -1 to the back of it.</summary>
        private static Quaternion Hinge(Quaternion q, Vector3 along, float to, float most, float turn)
        {
            var axis = Vector3.Cross(along, Vector3.ProjectOnPlane(Vector3.forward, along)).normalized * to;
            var way = q * along;
            var bend = Mathf.Atan2(Vector3.Dot(Vector3.Cross(along, way), axis), Vector3.Dot(along, way)) * Mathf.Rad2Deg;
            var fold = Quaternion.AngleAxis(Mathf.Clamp(bend, 0, most), axis);
            // What's left once it lies along the hinge's own arc is a turn about the shin.
            var about = Signed(Quaternion.Inverse(fold) * Quaternion.FromToRotation(way, fold * along) * q, along);
            return fold * Quaternion.AngleAxis(Mathf.Clamp(about, -turn, turn), along);
        }

        private static Quaternion Hand(Quaternion q, Vector3 along)
        {
            var way = q * along;
            var swing = Quaternion.FromToRotation(along, way);
            var about = Mathf.Clamp(Signed(Quaternion.Inverse(swing) * q, along), -Forearm, Forearm);
            var turned = Quaternion.AngleAxis(about, along);
            // Thumb forward at rest; the palm looks across.
            Vector3 thumb = turned * Vector3.forward, palm = Vector3.Cross(along, thumb);
            var straight = Mathf.Max(1e-3f, Vector3.Dot(way, along));
            float up = Mathf.Atan2(Vector3.Dot(way, thumb), straight) * Mathf.Rad2Deg, bend = Mathf.Atan2(Vector3.Dot(way, palm), straight) * Mathf.Rad2Deg;
            float u = Mathf.Clamp(up, -WristLittle, WristThumb), b = Mathf.Clamp(bend, -WristBend, WristBend);
            if (u != up || b != bend) way = (along + thumb * Mathf.Tan(u * Mathf.Deg2Rad) + palm * Mathf.Tan(b * Mathf.Deg2Rad)).normalized;
            return Quaternion.FromToRotation(along, way) * turned;
        }
    }
}
