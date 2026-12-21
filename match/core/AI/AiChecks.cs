using System;
using System.Linq;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Sim;

namespace HockeyGM.Match.AI
{
    /// <summary>
    /// The failure checks the team AI must pass (docs/playable-games-plan.md, "Common failures"):
    /// swarming, double-chasing and jitter. Feed it every tick; read the rates at the end.
    /// </summary>
    public sealed class AiChecks
    {
        public const double SwarmRadius = 4.0;
        /// <summary>A role that comes back within this many ticks of leaving was a flip.</summary>
        public const int FlipTicks = 60;
        /// <summary>Two direction reversals this close together are dithering.</summary>
        public const int DitherTicks = 60;

        public int PlayTicks, TeamTicks, SwarmTicks, DoubleChaseTicks;
        public long SkaterTicks;
        public double NearestMateSum;
        public long NearestMateSamples;
        public int RoleChanges, RoleFlips, Reversals, Dithers;

        private Role[] _role = Array.Empty<Role>();
        private Role[] _prevRole = Array.Empty<Role>();
        private int[] _roleAt = Array.Empty<int>();
        private Vec2[] _dir = Array.Empty<Vec2>();
        private int[] _reversedAt = Array.Empty<int>();

        public void Observe(Sim.Match m, TeamAI ai)
        {
            var n = m.Players.Count;
            if (_role.Length != n)
            {
                _role = new Role[n];
                _prevRole = new Role[n];
                _roleAt = Enumerable.Repeat(int.MinValue / 2, n).ToArray();
                _dir = new Vec2[n];
                _reversedAt = Enumerable.Repeat(int.MinValue / 2, n).ToArray();
            }
            if (m.Phase != MatchPhase.Play) return;
            PlayTicks++;
            var puck = m.Puck.Position.XY;
            foreach (var side in new[] { Side.Home, Side.Away })
            {
                TeamTicks++;
                var team = m.OnIce(side).Where(p => !p.IsGoalie).ToList();
                if (team.Count(p => Vec2.Distance(p.Position, puck) < SwarmRadius) >= 3) SwarmTicks++;
                if (team.Count(p => ai.IsChasing(p.Index) && p.Index != m.Puck.Carrier) >= 2) DoubleChaseTicks++;
                foreach (var p in team)
                {
                    SkaterTicks++;
                    var near = team.Where(q => q != p).Select(q => Vec2.Distance(p.Position, q.Position)).DefaultIfEmpty(0).Min();
                    NearestMateSum += near;
                    NearestMateSamples++;

                    var r = ai.RoleOf(p.Index, side);
                    if (r != _role[p.Index])
                    {
                        if (_role[p.Index] != Role.None)
                        {
                            RoleChanges++;
                            if (r == _prevRole[p.Index] && m.Tick - _roleAt[p.Index] < FlipTicks) RoleFlips++;
                        }
                        _prevRole[p.Index] = _role[p.Index];
                        _role[p.Index] = r;
                        _roleAt[p.Index] = m.Tick;
                    }

                    var mv = p.Intent.Move;
                    if (mv.Length < 0.3) continue;
                    var d = mv.Normalized();
                    if (_dir[p.Index].LengthSquared > 0 && Vec2.Dot(d, _dir[p.Index]) < -0.5)
                    {
                        Reversals++;
                        if (m.Tick - _reversedAt[p.Index] < DitherTicks) Dithers++;
                        _reversedAt[p.Index] = m.Tick;
                    }
                    _dir[p.Index] = d;
                }
            }
        }

        /// <summary>Share of team-ticks with three or more of one team within 4 m of the puck.</summary>
        public double SwarmShare => TeamTicks == 0 ? 0 : (double)SwarmTicks / TeamTicks;
        /// <summary>Share of team-ticks with two of one team going for the puck (the carrier aside).</summary>
        public double DoubleChaseShare => TeamTicks == 0 ? 0 : (double)DoubleChaseTicks / TeamTicks;
        public double MeanNearestMate => NearestMateSamples == 0 ? 0 : NearestMateSum / NearestMateSamples;
        private double SkaterMinutes => SkaterTicks / (60.0 * CoreInfo.TickRate);
        public double RoleChangesPerMinute => SkaterMinutes == 0 ? 0 : RoleChanges / SkaterMinutes;
        public double RoleFlipsPerMinute => SkaterMinutes == 0 ? 0 : RoleFlips / SkaterMinutes;
        public double ReversalsPerSecond => SkaterTicks == 0 ? 0 : Reversals / (SkaterTicks * CoreInfo.Dt);
        public double DithersPerMinute => SkaterMinutes == 0 ? 0 : Dithers / SkaterMinutes;

        public override string ToString() =>
            $"swarm {SwarmShare:P1}, double-chase {DoubleChaseShare:P1}, nearest mate {MeanNearestMate:0.0} m, " +
            $"role changes {RoleChangesPerMinute:0.0}/min (flips {RoleFlipsPerMinute:0.00}), reversals {ReversalsPerSecond:0.000}/s (dithers {DithersPerMinute:0.00}/min)";
    }
}
