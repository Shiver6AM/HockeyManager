using System;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Physics;
using HockeyGM.Match.Rink;
using HockeyGM.Match.Sim;

namespace HockeyGM.Match.View
{
    /// <summary>A spot in the mouth of a net: across the rink (its y) and up off the ice, metres.</summary>
    public readonly struct NetSpot
    {
        public readonly double Y, Z;

        public NetSpot(double y, double z)
        {
            Y = y;
            Z = z;
        }

        public Vec3 On(NetGeometry net) => new Vec3(net.GoalCentre + new Vec2(0, Y), Z);
    }

    /// <summary>
    /// Where a person's shot is going (stage 15.26). From the moment he starts one (the puck drawn back, the shot off, or his own
    /// pass on its way to a man who'll hit it first time) until it leaves the stick, the left stick is a spot on the net, not a way to skate:
    /// right and left are the sides of the net as the shooter sees it, up is high and down is low, and a corner of the stick is a corner of
    /// the net. Straight down is between the goalie's legs.
    /// <para>At rest it's the side with more net showing. What he was pushing to skate doesn't count: the stick aims once it has moved from
    /// there, and until the shot is away he keeps going the way he was. The cursor aims at what it points at.</para>
    /// </summary>
    public sealed partial class ShotPicker
    {
        /// <summary>The stick pushed all the way: this far off the middle, this low and this high (metres). Just inside the posts and the bar, with room for a good shooter's spread.</summary>
        public const double Wide = 0.74, Low = 0.06, High = 1.03;
        /// <summary>The spot with the stick at rest, on the more open side.</summary>
        public const double RestWide = 0.5, RestHigh = 0.4;
        /// <summary>The stick has to move this far from where it was when he started the shot to aim it.</summary>
        public const double TakeAt = 0.35;
        /// <summary>Pushed less than the first it's at rest, and from the second on it's all his own pick.</summary>
        public const double RestUnder = 0.2, PickOver = 0.45;
        /// <summary>A stick pushed this far one way is all the way: few of them reach their rim in the corners.</summary>
        public const double Full = 0.92;
        /// <summary>The other side has to show this much more net before the resting spot changes over (metres).</summary>
        public const double SideHolds = 0.15;
        /// <summary>With the stick aiming he skates on for this long, then glides.</summary>
        public const int SkateOn = 60;
        /// <summary>The shot gone, a thumb still where it picked the spot doesn't steer for this long.</summary>
        public const int ThumbStays = 36;
        /// <summary>The cursor this near the net points at a spot on it; from further off, only at a side.</summary>
        public const double CursorNear = 4;
        /// <summary>The overhead camera sees a spot this high over the goal line as ice one metre behind it.</summary>
        private const double CursorRise = 0.9;

        private Vec2 _held, _picked;
        private bool _taken;
        private int _side, _since, _shooter, _after;

        /// <summary>A shot is being aimed, so the mark is on the net.</summary>
        public bool On { get; private set; }
        /// <summary>The thumb has picked: the left stick is aiming and doesn't steer.</summary>
        public bool Picking => On && _taken;
        /// <summary>Where a shot would go now.</summary>
        public NetSpot Spot { get; private set; }

        /// <summary>Once a tick, for the man who'd shoot. Returns the way he skates.</summary>
        public Vec2 Step(Sim.Match m, PlayerState me, in PadState pad, bool aiming)
        {
            var move = pad.Move.ClampLength(1);
            // The puck's gone, but his thumb is still on the corner he picked: that isn't a way to skate until he moves it, or it's been there a while.
            if (aiming) (_shooter, _after) = (me.Index, 0);
            else if (Picking && me.Index == _shooter && _after++ < ThumbStays && Vec2.Distance(move, _picked) <= TakeAt) return Vec2.Zero;
            if (!aiming) (On, _taken) = (false, false);
            else if (!On) (On, _taken, _held, _since) = (true, false, move, 0);
            _side = OpenSide(m, me, _side);
            var rest = Rest(m, me, _side);
            if (pad.AimAt is Vec2 at)
            {
                Spot = Under(m, me, at);
                return move;
            }
            if (On && !_taken && Vec2.Distance(move, _held) > TakeAt) _taken = true;
            if (!Picking)
            {
                Spot = rest;
                return move;
            }
            _picked = move;
            Spot = Pick(m.AttackSign(me.Side), move, pad.Up, rest);
            return _since++ < SkateOn ? _held : Vec2.Zero;
        }

        /// <summary>The spot the stick picks. <paramref name="up"/> is the way on the ice that's up on the stick (nothing: toward the net).</summary>
        public static NetSpot Pick(int attack, Vec2 stick, Vec2 up, NetSpot rest)
        {
            up = up.Length > 0.1 ? up.Normalized() : new Vec2(attack, 0);
            var x = Vec2.Dot(stick, new Vec2(up.Y, -up.X));
            var y = Vec2.Dot(stick, up);
            var push = Math.Min(1, stick.Length);
            var most = Math.Max(Math.Abs(x), Math.Abs(y));
            if (push <= RestUnder || most < 1e-6) return rest;
            // The stick's circle stretched to the net's corners.
            var stretch = push / (most * Full);
            (x, y) = (Unit(x * stretch), Unit(y * stretch));
            // His right as he looks at the net, or the screen's if the camera is looking back at him.
            var side = -attack * (up.X * attack < -0.5 ? -1 : 1);
            var middle = (Low + High) / 2;
            var picked = new NetSpot(x * side * Wide, middle + y * (High - middle));
            var t = Math.Min(1, (push - RestUnder) / (PickOver - RestUnder));
            return new NetSpot(rest.Y + (picked.Y - rest.Y) * t, rest.Z + (picked.Z - rest.Z) * t);
        }

        /// <summary>The spot with nobody aiming: low on the open side, or into the middle of an empty net.</summary>
        public static NetSpot Rest(Sim.Match m, PlayerState me, int side) => new NetSpot(side * RestWide, RestHigh);

        /// <summary>The side of the net he can see more of past the goalie: 1 toward +y, -1 the other, 0 with nobody in it.</summary>
        public static int OpenSide(Sim.Match m, PlayerState me, int now = 0)
        {
            var net = RinkGeometry.Net(m.AttackSign(me.Side));
            foreach (var g in m.Players)
            {
                if (!g.IsGoalie || !g.OnIce || g.Side == me.Side) continue;
                var out_ = Vec2.Dot(me.Blade - net.GoalCentre, net.Facing);
                var his = Vec2.Dot(g.Position - net.GoalCentre, net.Facing);
                if (out_ < his + 0.3) return now != 0 ? now : me.Blade.Y > 0 ? -1 : 1; // level with him or behind: across the crease
                // Where he stands, on the goal line as seen from the puck. What's left of the net is on either side of that.
                var y = me.Blade.Y + (g.Position.Y - me.Blade.Y) * out_ / (out_ - Math.Max(0, his));
                if (now != 0 && Math.Abs(2 * y) < SideHolds) return now;
                return y > 0 ? -1 : 1;
            }
            return 0;
        }

        /// <summary>What the cursor points at: a spot on the net if it's on or near it, else the side of it that he's pointing to as seen from the puck.</summary>
        public static NetSpot Under(Sim.Match m, PlayerState me, Vec2 at)
        {
            var net = RinkGeometry.Net(m.AttackSign(me.Side));
            if (Vec2.Distance(at, net.GoalCentre) < CursorNear)
            {
                var beyond = (at.X - net.GoalCentre.X) * net.Sign;
                return new NetSpot(Clamp(at.Y, -Wide, Wide), Clamp(beyond * CursorRise, Low, High));
            }
            var pointing = at - me.Blade;
            if (pointing.Length < 0.5) return new NetSpot(0, RestHigh);
            // Turning left moves the spot toward +y for a team attacking +x, and toward -y the other way.
            var off = Skating.AngleBetween(net.GoalCentre - me.Blade, pointing);
            return new NetSpot(Unit(off / LeanAngle) * net.Sign * Wide, RestHigh);
        }

        /// <summary>Pointing this far off the middle of the net (radians) is all the way to one side.</summary>
        public const double LeanAngle = 0.3;

        /// <summary>
        /// The aim and loft that put a shot let go now, or in the middle of its windup, on that spot: from where it will leave his stick, at the
        /// speed he'll shoot it, with its drop on the way.
        /// </summary>
        public static (Vec2 aim, double loft) Toward(Sim.Match m, PlayerState me, NetSpot spot, ActionKind kind)
        {
            var net = RinkGeometry.Net(m.AttackSign(me.Side));
            var spec = ActionSpec.Of(kind);
            var from = AI.Decisions.ReleasePoint(me, kind);
            if (me.Action == kind)
            {
                var left = me.ActionPhase == ActionPhase.Windup ? Math.Max(0, spec.Windup - me.ActionTicks - 1) : 0; // on the last tick it goes from where the blade is
                from = RinkGeometry.ClampInside(me.Blade + me.Velocity * (left * CoreInfo.Dt), PuckState.Radius);
            }
            var to = new Vec2(net.GoalCentre.X, spot.Y) - from;
            var far = Math.Max(0.3, to.Length);
            var speed = Math.Max(5, m.ShotSpeed(me, spec));
            var time = (DetMath.Exp(PuckPhysics.Drag * far) - 1) / (PuckPhysics.Drag * speed);
            var lift = 0.0;
            for (var i = 0; i < 3; i++)
            {
                var t = time / DetMath.Cos(lift);
                lift = DetMath.Atan2(spot.Z + PuckPhysics.Gravity * t * t / 2, far);
            }
            return (Finest(to.Normalized()), Clamp((lift - spec.MinLift) / (spec.MaxLift - spec.MinLift), 0, 1));
        }

        /// <summary>
        /// The same way, at the length that survives being stored in two signed bytes best: at full length it can come out 15 cm off at the net
        /// from the blue line. A shot's speed doesn't depend on it.
        /// </summary>
        private static Vec2 Finest(Vec2 way)
        {
            var (best, off) = (way, double.MaxValue);
            for (var k = 64; k <= 127; k++)
            {
                var v = way * (k / 127.0);
                var kept = new Vec2(SkaterIntent.Quantize(v.X), SkaterIntent.Quantize(v.Y));
                var miss = Math.Abs(way.X * kept.Y - way.Y * kept.X) / kept.Length;
                if (miss < off) (best, off) = (v, miss);
            }
            return best;
        }

        private static double Clamp(double v, double low, double high) => Math.Max(low, Math.Min(high, v));
        private static double Unit(double v) => Clamp(v, -1, 1);
    }
}
