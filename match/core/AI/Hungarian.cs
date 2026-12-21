using System;

namespace HockeyGM.Match.AI
{
    /// <summary>The Hungarian method, ported from sim-core's <c>lines.ts</c> <c>assign</c>.</summary>
    public static class Hungarian
    {
        /// <summary>
        /// The cheapest way to give each row its own column (rows ≤ columns): the column for each
        /// row. <paramref name="cost"/> is rows × columns.
        /// </summary>
        public static int[] Assign(double[,] cost)
        {
            var n = cost.GetLength(0);
            var m = cost.GetLength(1);
            if (n == 0) return Array.Empty<int>();
            if (n > m) throw new ArgumentException("More rows than columns");
            var u = new double[n + 1];
            var v = new double[m + 1];
            var p = new int[m + 1]; // p[j]: row (1-based) holding column j
            var way = new int[m + 1];
            var minv = new double[m + 1];
            var done = new bool[m + 1];
            for (var i = 1; i <= n; i++)
            {
                p[0] = i;
                var j0 = 0;
                for (var j = 0; j <= m; j++)
                {
                    minv[j] = double.PositiveInfinity;
                    done[j] = false;
                }
                do
                {
                    done[j0] = true;
                    var i0 = p[j0];
                    var delta = double.PositiveInfinity;
                    var j1 = 0;
                    for (var j = 1; j <= m; j++)
                    {
                        if (done[j]) continue;
                        var cur = cost[i0 - 1, j - 1] - u[i0] - v[j];
                        if (cur < minv[j])
                        {
                            minv[j] = cur;
                            way[j] = j0;
                        }
                        if (minv[j] < delta)
                        {
                            delta = minv[j];
                            j1 = j;
                        }
                    }
                    for (var j = 0; j <= m; j++)
                    {
                        if (done[j])
                        {
                            u[p[j]] += delta;
                            v[j] -= delta;
                        }
                        else minv[j] -= delta;
                    }
                    j0 = j1;
                } while (p[j0] != 0);
                do
                {
                    var j1 = way[j0];
                    p[j0] = p[j1];
                    j0 = j1;
                } while (j0 != 0);
            }
            var outp = new int[n];
            for (var i = 0; i < n; i++) outp[i] = -1;
            for (var j = 1; j <= m; j++) if (p[j] != 0) outp[p[j] - 1] = j - 1;
            return outp;
        }
    }
}
