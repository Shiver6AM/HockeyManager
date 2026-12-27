using System;
using System.Collections.Generic;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Rink;
using HockeyGM.Match.Sim;

namespace HockeyGM.Match.AI
{
    /// <summary>
    /// A 2 m grid over the rink scoring open ice for one team: far from opponents, off the boards.
    /// Attacking roles slide their anchor toward the best nearby cell with a clear passing lane.
    /// </summary>
    public sealed partial class InfluenceMap
    {
        public const double Cell = 2.0;
        public static readonly int Nx = (int)Math.Ceiling(RinkGeometry.Length / Cell);
        public static readonly int Ny = (int)Math.Ceiling(RinkGeometry.Width / Cell);
        /// <summary>Opponents farther than this count as fully open.</summary>
        public const double OpenAt = 8.0;

        /// <summary>0 (an opponent on it, or not on the ice) to 1 (open).</summary>
        public readonly double[] Open = new double[Nx * Ny];
        private readonly List<Vec2> _opponents = new List<Vec2>();

        public static Vec2 Centre(int ix, int iy) =>
            new Vec2(-RinkGeometry.HalfLength + (ix + 0.5) * Cell, -RinkGeometry.HalfWidth + (iy + 0.5) * Cell);

        public void Build(Sim.Match m, Side forSide)
        {
            _opponents.Clear();
            foreach (var p in m.Players)
                if (p.OnIce && p.Side != forSide) _opponents.Add(p.Position + p.Velocity * 0.4);
            for (var ix = 0; ix < Nx; ix++)
            for (var iy = 0; iy < Ny; iy++)
            {
                var c = Centre(ix, iy);
                if (RinkGeometry.BoardDistance(c) > -1.0)
                {
                    Open[ix * Ny + iy] = 0;
                    continue;
                }
                var near = OpenAt;
                foreach (var o in _opponents) near = Math.Min(near, Vec2.Distance(o, c));
                Open[ix * Ny + iy] = near / OpenAt;
            }
        }

        /// <summary>Is the straight pass from <paramref name="from"/> to <paramref name="to"/> clear of opponents' sticks?</summary>
        public bool LaneClear(Vec2 from, Vec2 to, double width = 1.3)
        {
            var d = to - from;
            var len2 = d.LengthSquared;
            if (len2 < 1e-6) return true;
            foreach (var o in _opponents)
            {
                var t = Math.Max(0, Math.Min(1, Vec2.Dot(o - from, d) / len2));
                if (Vec2.Distance(from + d * t, o) < width) return false;
            }
            return true;
        }

        /// <summary>The best spot within <paramref name="radius"/> of <paramref name="anchor"/>: open, near the anchor, with a clear lane from the puck.</summary>
        public Vec2 Nudge(Vec2 anchor, Vec2 puck, double radius = 4.0, double lane = 0.35, double width = 1.3)
        {
            var best = anchor;
            var bestScore = Score(anchor, anchor, puck, lane, width);
            var cx = (int)Math.Floor((anchor.X + RinkGeometry.HalfLength) / Cell);
            var cy = (int)Math.Floor((anchor.Y + RinkGeometry.HalfWidth) / Cell);
            var r = (int)Math.Ceiling(radius / Cell);
            for (var ix = Math.Max(0, cx - r); ix <= Math.Min(Nx - 1, cx + r); ix++)
            for (var iy = Math.Max(0, cy - r); iy <= Math.Min(Ny - 1, cy + r); iy++)
            {
                var c = Centre(ix, iy);
                if (Vec2.Distance(c, anchor) > radius || Open[ix * Ny + iy] <= 0) continue;
                var s = Score(c, anchor, puck, lane, width);
                if (s > bestScore + 0.05)
                {
                    bestScore = s;
                    best = c;
                }
            }
            return best;
        }

        private double Score(Vec2 at, Vec2 anchor, Vec2 puck, double lane, double width)
        {
            var near = OpenAt;
            foreach (var o in _opponents) near = Math.Min(near, Vec2.Distance(o, at));
            return near / OpenAt - 0.08 * Vec2.Distance(at, anchor) - (LaneClear(puck, at, width) ? 0 : lane);
        }
    }
}
