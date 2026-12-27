using System;
using System.IO;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Rink;
using HockeyGM.Match.Sim;

namespace HockeyGM.Match.Physics
{
    /// <summary>What a knock did to a man.</summary>
    public enum KnockKind : byte
    {
        None,
        /// <summary>He felt it and skated on.</summary>
        Bump,
        /// <summary>Off balance: slow, and no use with his stick, for a moment.</summary>
        Stumble,
        /// <summary>Off his feet.</summary>
        Fall,
        /// <summary>Flattened: his body goes where the hit sends it.</summary>
        Ragdoll,
    }

    /// <summary>The last knock a man took: what it did, and which way and how hard it sent him. The viewer throws his body with it.</summary>
    public struct Knock
    {
        public KnockKind Kind;
        /// <summary>Ticks since it landed.</summary>
        public int Ticks;
        /// <summary>The change of velocity it gave him, m/s along the ice.</summary>
        public Vec2 Push;
        /// <summary>How fast it lifted him, m/s, and how fast it turned him, radians a second to his left.</summary>
        public double Lift, Spin;
        /// <summary>How hard it was next to what he could take: 1 puts him down.</summary>
        public double Force;

        public void Write(BinaryWriter w)
        {
            w.Write((byte)Kind);
            w.Write(Ticks);
            w.Write(Push.X);
            w.Write(Push.Y);
            w.Write(Lift);
            w.Write(Spin);
            w.Write(Force);
        }

        public static Knock Read(BinaryReader r) => new Knock
        {
            Kind = (KnockKind)r.ReadByte(),
            Ticks = r.ReadInt32(),
            Push = new Vec2(r.ReadDouble(), r.ReadDouble()),
            Lift = r.ReadDouble(),
            Spin = r.ReadDouble(),
            Force = r.ReadDouble(),
        };
    }

    /// <summary>
    /// Two men meeting (stage 15.10). The collision is worked out as one: they trade momentum by their weights and
    /// closing speed, and a man throwing a check adds the drive of his legs, which pushes back on him as much as it
    /// pushes the other. What it does to each depends on the jolt he takes, the change in his speed, against the
    /// jolt he can stand up to: his strength, balance and legs, whether he saw it coming, and what he was doing.
    /// </summary>
    public static class BodyContact
    {
        /// <summary>How much of the closing speed bounces back when two bodies meet (bodies are soft).</summary>
        public const double Restitution = 0.15;
        /// <summary>The drive of a check, N s: about 1 to 2 kN through the shoulder for a seventh of a second.</summary>
        public const double DriveLeast = 60, DriveMore = 200;
        /// <summary>The jolt an average man, set and looking, stays up through, m/s.</summary>
        public const double Steady = 5.6;
        /// <summary>Shares of what puts him down: over the first he stumbles, over 1 he falls, over the last he's flattened.</summary>
        public const double StumbleAt = 0.62, RagdollAt = 1.55;
        /// <summary>
        /// With nobody throwing a check, a man who sees the other coming turns a shoulder and rides off him, so little of the
        /// meeting is a blow; one who doesn't still has the other man giving way.
        /// </summary>
        public const double RideOff = 0.34, Blindside = 0.60;
        /// <summary>Throwing one, he's low, wide and shoulder first: this much harder to move. (A person's man more so: he pressed it, and ending up on the ice himself reads as the game getting it wrong.)</summary>
        public const double Braced = 1.45, BracedPerson = 1.7;
        /// <summary>Luck: how the skates happened to be under him.</summary>
        public const double Luck = 0.12;

        /// <summary>
        /// Strength, 0 to 1. There's no rating for it, so it's his size, and how thick he is for his height, with what he
        /// has learned to do with it (checking).
        /// </summary>
        public static double Strength(PlayerState p)
        {
            var lb = p.Setup.WeightLb > 0 ? p.Setup.WeightLb : 200;
            var tall = p.Setup.HeightIn > 0 ? p.Setup.HeightIn : 73;
            var size = Clamp01((lb - 165) / 75.0);
            var thick = Clamp01(0.5 + (lb - (200 + (tall - 73) * 5.5)) / 50.0);
            return 0.4 * size + 0.2 * thick + 0.4 * ActionSpec.Scale(p.Ratings?.Checking ?? 50);
        }

        private static double Clamp01(double x) => Math.Max(0, Math.Min(1, x));

        /// <summary>
        /// He's throwing a check, and it hasn't landed. If they meet while a person's man is still loading up for it, it goes off early, with what he had
        /// in his legs by then: a man who has made up his mind to hit isn't the one caught standing.
        /// </summary>
        public static bool Hitting(PlayerState p) => p.Action == ActionKind.BodyCheck && !p.ActionLanded
            && (p.ActionPhase == ActionPhase.Release || p.ActionPhase == ActionPhase.Windup && p.Intent.Has(IntentButtons.Person));

        /// <summary>How much of the drive he had ready: all of it once he's into it.</summary>
        private static double Loaded(PlayerState p) => p.ActionPhase == ActionPhase.Windup ? 0.55 + 0.45 * Math.Min(1, p.ActionTicks / (double)ActionSpec.Of(ActionKind.BodyCheck).Windup) : 1;

        /// <summary>What his legs put into a check along <paramref name="n"/>, N s: less if he's tired or it isn't square.</summary>
        public static double Drive(PlayerState p, Vec2 n)
        {
            var aim = p.ActionAim.Length > 1e-6 ? p.ActionAim.Normalized() : Vec2.FromAngle(p.Facing);
            var square = Math.Max(0, Vec2.Dot(aim, n));
            var checking = ActionSpec.Scale(p.Ratings?.Checking ?? 50);
            return (DriveLeast + DriveMore * (0.6 * checking + 0.4 * Strength(p))) * (0.3 + 0.7 * square) * Loaded(p) * SkatingLimits.Fatigue(p.Energy);
        }

        /// <summary>
        /// Whether he can see a man that way coming: in front of him, or just past his shoulder. With the puck on his stick he's looking at it, and
        /// sees less. A person sees the whole rink from above, so his man knows about anybody who isn't right behind him.
        /// </summary>
        public static bool Sees(PlayerState p, Vec2 way, bool carrying) =>
            Math.Abs(Skating.AngleBetween(Vec2.FromAngle(p.Facing), way)) < (p.Intent.Has(IntentButtons.Person) ? 2.5 : carrying ? 1.25 : 1.85);

        /// <summary>The jolt he can take and stay on his feet, m/s, from a man that way.</summary>
        public static double Hold(PlayerState p, Vec2 way, bool carrying)
        {
            var r = p.Ratings;
            var steady = 0.5 * Strength(p) + 0.25 * ActionSpec.Scale(r?.Checking ?? 50) + 0.25 * ActionSpec.Scale(r?.Skating ?? 50);
            var hold = Steady * (0.70 + 0.60 * steady) * (0.5 + 0.5 * SkatingLimits.Fatigue(p.Energy));
            var person = p.Intent.Has(IntentButtons.Person);
            if (p.Action == ActionKind.BodyCheck && (person || Hitting(p) || p.ActionPhase != ActionPhase.Windup)) hold *= person ? BracedPerson : Braced; // leaning into it, shoulder first
            else if (!Sees(p, way, carrying)) hold *= 0.72;
            else if (p.Action != ActionKind.None) hold *= 0.85; // shooting or reaching, his weight is on one leg
            else if (carrying && p.Intent.Has(IntentButtons.Protect)) hold *= 1.2; // low and wide, his back to it
            // Side on, there's only the width of his skates to stop him; from in front or behind he can step into it or go with it.
            var across = Math.Abs(DetMath.Sin(Skating.AngleBetween(Vec2.FromAngle(p.Facing), way)));
            hold *= 1.08 - 0.16 * across;
            // Flying, it takes less.
            hold *= 1.08 - 0.016 * Math.Min(10, p.Velocity.Length);
            if (p.Has != null)
            {
                hold *= 1 + Sim.Match.SolidEach * p.Level(Skill.Solid);
                if (carrying && p.Can(Skill.ThePuckIsYours)) hold *= 0.78;
                if (p.Feats.Planted) hold *= 3;
            }
            if (p.StumbleTicks > 0) hold *= 0.7;
            else hold *= 1 - 0.2 * p.Rocked; // still finding his feet from the last one
            return hold;
        }

        /// <summary>The meeting of two bodies: how fast they closed, the shove along the line from the first to the second (N s), and the slide across it.</summary>
        public readonly struct Meeting
        {
            public readonly Vec2 N;
            public readonly double Closing, Shove, Across;
            public Meeting(Vec2 n, double closing, double shove, double across) => (N, Closing, Shove, Across) = (n, closing, shove, across);
        }

        /// <summary>
        /// Part two overlapping bodies and trade momentum along the line between them, with the drive of any check. False if they
        /// weren't touching or were already moving apart.
        /// </summary>
        public static bool Resolve(PlayerState a, PlayerState b, bool checks, out Meeting met)
        {
            met = default;
            var off = b.Position - a.Position;
            var dist = off.Length;
            var reach = a.Radius + b.Radius;
            if (dist >= reach) return false;
            var n = dist > 1e-9 ? off / dist : Vec2.FromAngle(a.Index * 0.7);
            var ima = 1 / a.Mass;
            var imb = 1 / b.Mass;
            var push = (reach - dist) / (ima + imb);
            a.Position -= n * (push * ima);
            b.Position += n * (push * imb);
            var rel = a.Velocity - b.Velocity;
            var closing = Vec2.Dot(rel, n);
            if (closing <= 0) return false;
            var j = (1 + Restitution) * closing / (ima + imb);
            if (checks && Hitting(a)) j += Drive(a, n);
            if (checks && Hitting(b)) j += Drive(b, -n);
            a.Velocity -= n * (j * ima);
            b.Velocity += n * (j * imb);
            met = new Meeting(n, closing, j, rel.X * n.Y - rel.Y * n.X);
            return true;
        }

        /// <summary>
        /// What a shove of <paramref name="shove"/> N s does to a man. <paramref name="hold"/> is from before they met;
        /// <paramref name="luck"/> is a normal deviate. Boards behind him hold him up a little, but he can't go with it.
        /// </summary>
        public static Knock Judge(PlayerState p, Vec2 way, double shove, double across, double hold, double luck)
        {
            var jolt = shove / p.Mass;
            // Against the boards there's something to lean on, up to a point: past it he's between them and the hit.
            var wall = -RinkGeometry.BoardDistance(p.Position) < 0.9 && Vec2.Dot(way, RinkGeometry.InwardNormal(p.Position)) < -0.4;
            var force = jolt / hold * (wall ? 0.88 : 1) * (1 + Luck * Math.Max(-2, Math.Min(2, luck)));
            var kind = force < 0.25 ? KnockKind.None : force < StumbleAt ? KnockKind.Bump : force < 1 ? KnockKind.Stumble : force < RagdollAt ? KnockKind.Fall : KnockKind.Ragdoll;
            return new Knock
            {
                Kind = kind,
                Push = way * jolt,
                // The harder it is, the more of it comes from underneath: shoulder and legs driving up through him.
                Lift = kind == KnockKind.Ragdoll ? Math.Min(1.7, 0.3 + 0.6 * (force - RagdollAt) + 0.08 * jolt) : kind == KnockKind.Fall ? 0.3 : 0,
                // Caught off centre he's turned round.
                Spin = Math.Max(-9, Math.Min(9, across * 0.55)),
                Force = force,
            };
        }

        /// <summary>How long it keeps him, in ticks: off balance, or down and getting up again.</summary>
        public static int Lasts(in Knock k) =>
            k.Kind == KnockKind.Stumble ? 14 + (int)(34 * (k.Force - StumbleAt) / (1 - StumbleAt))
            : k.Kind == KnockKind.Fall ? 66 + (int)(44 * (k.Force - 1) / (RagdollAt - 1))
            : k.Kind == KnockKind.Ragdoll ? 126 + (int)Math.Min(84, 70 * (k.Force - RagdollAt)) : 0;
    }
}
