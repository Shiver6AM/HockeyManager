using System;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Physics;

namespace HockeyGM.Match.Sim
{
    // A puck floating by at head height used to be nobody's: sticks can't reach it, and men skated to where it was over
    // their heads (the owner's third playtest, of chips out of the zone). A skater can put a hand up and knock it down.
    public sealed partial class Match
    {
        /// <summary>He gets a glove to pucks up to this far over the top of his head, and this far from him (metres).</summary>
        public const double GloveOver = 0.25, GloveReach = 1.05;
        /// <summary>Faster than this past him (m/s), it's by before he can move.</summary>
        public const double GloveFast = 15;
        /// <summary>One try at each puck: ticks before he can have another, and how long his hand is up.</summary>
        public const int GloveAgain = 45, GloveUp = 16;

        /// <summary>The chance he gets a glove on a puck going by: slow ones mostly, by hands and by reading it, less behind him or over his head.</summary>
        public static double GloveChance(PlayerState p, Vec3 puck, Vec2 puckVelocity)
        {
            var r = p.Setup.Skater;
            var skill = 0.5 * ActionSpec.Scale(r?.DefIQ ?? 50) + 0.5 * ActionSpec.Scale(r?.Handling ?? 50);
            var speed = (puckVelocity - p.Velocity).Length;
            var to = puck.XY - p.Position;
            var behind = to.Length > 0.3 && Vec2.Dot(to.Normalized(), Vec2.FromAngle(p.Facing)) < -0.3;
            var chance = 0.95 - 0.05 * speed + 0.3 * (skill - 0.5) - (behind ? 0.35 : 0) - (puck.Z > p.BodyHeight ? 0.2 : 0);
            return Math.Max(0.05, Math.Min(0.92, chance));
        }

        /// <summary>The other team's puck in the air within his reach: he puts a hand up, and may drop it at his feet.</summary>
        private void KnockDown()
        {
            foreach (var p in _players)
            {
                if (p.GloveTicks > 0) p.GloveTicks--;
                if (p.GloveWait > 0) p.GloveWait--;
            }
            var z = Puck.Position.Z;
            if (Puck.Carrier >= 0 || Puck.InNet || Shot.Active || InShootout || z < 0.45 || Puck.LastTouch < 0) return;
            foreach (var p in _players)
            {
                if (!p.OnIce || p.IsGoalie || p.Side == _players[Puck.LastTouch].Side || p.GloveWait > 0 || p.DownTicks > 0 || p.StumbleTicks > 0 || p.Action != ActionKind.None) continue;
                if (z > p.BodyHeight + GloveOver || Vec2.Distance(p.Position, Puck.Position.XY) > GloveReach || StaysOff(p) || !Reacted(p)) continue;
                var on = Puck.Velocity.XY - p.Velocity;
                if (on.Length > GloveFast) continue;
                p.GloveWait = GloveAgain;
                p.GloveTicks = GloveUp;
                if (!_rng.Chance(GloveChance(p, Puck.Position, Puck.Velocity.XY))) continue;
                // Down in front of him, on his stick side, going with him.
                var f = Vec2.FromAngle(p.Facing);
                var feet = p.Position + f * 0.8 + new Vec2(-f.Y, f.X) * (0.25 * p.Hand);
                var drop = Math.Sqrt(2 * z / PuckPhysics.Gravity);
                Puck.Velocity = new Vec3(p.Velocity + (feet - Puck.Position.XY) / Math.Max(0.2, drop) + on * 0.05, 0);
                Puck.LastTouch = p.Index;
                Puck.LooseTicks = 0;
                Puck.ReleasedBy = -1;
                Puck.ReleaseTicks = 0;
                _cleanRelease = -1;
                KnockDowns++;
                Touched(p);
                return;
            }
        }

        /// <summary>Pucks gloved down out of the air, by both teams this game.</summary>
        public int KnockDowns { get; private set; }
    }
}
