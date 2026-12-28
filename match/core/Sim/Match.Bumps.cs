using System;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Physics;
using HockeyGM.Match.Rink;

namespace HockeyGM.Match.Sim
{
    // Contact nobody meant as a hit (stage 15.18): men brushing past and running into each other, the boards, a goal frame, and
    // somebody lying on the ice. What each knock takes out of a man's balance stays with him for a moment
    // (PlayerState.Rocked), so a second one on top of it does more than the first.
    public sealed partial class Match
    {
        /// <summary>A change of speed he feels, m/s: below it they're only leaning on each other.</summary>
        public const double BumpAt = 0.8;
        /// <summary>Speed into the boards worth a bump, m/s. Slower, he puts a hand out.</summary>
        public const double BoardsAt = 2.0;
        /// <summary>How fast a man has to be going to go over somebody lying in his way, m/s.</summary>
        public const double TripAt = 3.5;
        /// <summary>How fast a body has to go into a goal frame to lift it off its pegs, m/s, for a man of 100 kg.</summary>
        public const double PegsHold = 8.0;
        /// <summary>The referee sees the net off, and the whistle goes: until then a goal still counts.</summary>
        private const int NetWhistle = 24;

        /// <summary>Where the net at each end (-x, then +x) has been knocked to from its place, metres, until the next faceoff.</summary>
        public Vec2[] NetKnocked { get; } = new Vec2[2];
        private int _netOffTicks;
        private bool _netByAttack;

        /// <summary>Still on him from a moment ago: leaning, not another bump.</summary>
        private static bool StillLeaning(PlayerState p, double jolt) => p.Knock.Kind != KnockKind.None && p.Knock.Ticks < 30 && jolt < 1.5 * p.Knock.Push.Length;

        /// <summary>
        /// He's been bumped: it rocks him, by how much it was next to what he can take. The puck may come off his stick.
        /// </summary>
        private void Bumped(PlayerState p, int by, Vec2 way, double jolt, double across, double hold, bool jostle)
        {
            if (StillLeaning(p, jolt)) return;
            var force = jolt / hold;
            p.Rocked = Math.Min(1, p.Rocked + Math.Min(0.6, 0.9 * force));
            p.Knock = new Knock { Kind = KnockKind.Bump, Push = way * jolt, Spin = Math.Max(-6, Math.Min(6, across * 0.4)), Force = Math.Min(0.6, force) };
            if (!jostle || Puck.Carrier != p.Index || SafeHands(p) || Phase != MatchPhase.Play) return;
            var hands = ActionSpec.Scale(p.Ratings?.Handling ?? 50);
            if (_rng.Chance(0.35 * force * (1.3 - 0.6 * hands) * (p.Intent.Has(IntentButtons.Protect) ? 0.5 : 1) * (Behind(_players[by], p) ? FromBehind : 1))) KnockLoose(p.Velocity + way * 0.8, by);
        }

        /// <summary>Two men touched and neither threw a check: each feels the change in his speed.</summary>
        private void Brush(PlayerState a, PlayerState b, in BodyContact.Meeting met, double holdA, double holdB, bool opponents)
        {
            // Teammates see it coming and give way, and nobody loses the puck to his own man.
            var share = opponents ? 1 : 0.7;
            var (joltA, joltB) = (met.Shove / a.Mass * share, met.Shove / b.Mass * share);
            if (joltA > BumpAt && a.DownTicks == 0) Bumped(a, b.Index, -met.N, joltA, met.Across, holdA, opponents && !a.IsGoalie);
            if (joltB > BumpAt && b.DownTicks == 0) Bumped(b, a.Index, met.N, joltB, met.Across, holdB, opponents && !b.IsGoalie);
        }

        /// <summary>Skating into a man who's lying on the ice, he may go over him. True if he did.</summary>
        private bool Trip(PlayerState p, PlayerState lying)
        {
            if (Phase != MatchPhase.Play || p.IsGoalie || p.DownTicks > 0 || lying.DownTicks < 12) return false;
            var way = (lying.Position - p.Position).Normalized();
            var fast = Vec2.Dot(p.Velocity - lying.Velocity, way);
            if (fast < TripAt || p.Knock.Kind != KnockKind.None && p.Knock.Ticks < 30) return false; // he's the one who put him there
            var sees = BodyContact.Sees(p, way, Puck.Carrier == p.Index);
            var skating = ActionSpec.Scale(p.Ratings?.Skating ?? 50);
            p.Knock = new Knock { Kind = KnockKind.Bump, Push = p.Velocity * -0.15, Force = 0.3 };
            if (!_rng.Chance(Math.Min(0.8, (fast - TripAt + 1) / 7) * (sees ? 0.45 : 1) * (1.25 - 0.5 * skating))) return false;
            // His skates stop and the rest of him doesn't.
            p.Knock = new Knock { Kind = KnockKind.Fall, Push = p.Velocity * 0.25, Lift = 0.5, Force = 1.05 };
            (p.DownTicks, p.StumbleTicks) = (BodyContact.Lasts(p.Knock), 0);
            p.Action = ActionKind.None;
            if (Puck.Carrier == p.Index) KnockLoose(p.Velocity, p.Index);
            Trips++;
            return true;
        }

        /// <summary>Men who went over somebody on the ice, and times a net came off (for tests and the harness).</summary>
        public int Trips { get; private set; }
        public int NetsOff { get; private set; }

        /// <summary>He met the boards this tick, at <see cref="PlayerState.WallHit"/>.</summary>
        private void IntoTheBoards(PlayerState p)
        {
            if (p.WallHit < BoardsAt || p.DownTicks > 0 || p.IsGoalie || Phase != MatchPhase.Play) return;
            var n = RinkGeometry.InwardNormal(p.Position);
            var carrying = Puck.Carrier == p.Index;
            var hold = BodyContact.Hold(p, -n, carrying);
            // Put into them by somebody, he has no say in how he meets them. Skating in, he gets a shoulder and his hands up, if he's looking.
            var driven = p.Knock.Kind != KnockKind.None && p.Knock.Ticks < 24 && p.Knock.Force > 0.25;
            var blow = driven ? 0.8 : BodyContact.Sees(p, -n, carrying) ? 0.42 : 0.6;
            var knock = BodyContact.Judge(p, n, p.WallHit * p.Mass * blow, 0, hold, (_rng.Next() + _rng.Next() + _rng.Next() - 1.5) * 2);
            if (knock.Kind < KnockKind.Stumble)
            {
                Bumped(p, p.Index, n, p.WallHit * 0.6, 0, hold, true);
                return;
            }
            p.Knock = knock;
            var lasts = BodyContact.Lasts(knock);
            if (knock.Kind >= KnockKind.Fall)
            {
                (p.DownTicks, p.StumbleTicks) = (lasts, 0);
                if (carrying) KnockLoose(p.Velocity, p.Index);
            }
            else p.StumbleTicks = Math.Max(p.StumbleTicks, lasts);
            p.Rocked = Math.Min(1, p.Rocked + 0.5);
            p.Action = ActionKind.None;
        }

        /// <summary>He went into a goal frame at <paramref name="speed"/> m/s, going <paramref name="way"/>: it holds, or it comes off its pegs.</summary>
        private void IntoTheNet(PlayerState p, int end, Vec2 way, double speed)
        {
            if (Phase != MatchPhase.Play) return;
            var hold = BodyContact.Hold(p, way, Puck.Carrier == p.Index);
            if (p.DownTicks == 0 && speed > BoardsAt * 0.75) Bumped(p, p.Index, -way, speed * 0.6, 0, hold, true);
            if (_netOffTicks > 0 || speed * p.Mass * NetsLoose < PegsHold * 100) return;
            NetKnocked[end] = way * Math.Min(1.3, 0.16 * speed * p.Mass / 100);
            _netByAttack = AttackSign(p.Side) == (end == 1 ? 1 : -1);
            _netOffTicks = 1;
            NetsOff++;
        }

        /// <summary>A net's off: a moment later, the whistle.</summary>
        private void NetOff()
        {
            if (_netOffTicks == 0 || Phase != MatchPhase.Play || ++_netOffTicks < NetWhistle) return;
            var end = NetKnocked[1].Length > 0 ? 1 : -1;
            var defending = AttackSign(Side.Home) == end ? Side.Away : Side.Home;
            // The side that knocked it off doesn't gain by it.
            Stop(StoppageReason.NetOff, _netByAttack ? NeutralDot(defending == Side.Home ? Side.Away : Side.Home, Puck.Position.Y) : EndDot(defending, Puck.Position.Y));
        }

        /// <summary>The linesmen put it back.</summary>
        private void NetsBack()
        {
            NetKnocked[0] = NetKnocked[1] = Vec2.Zero;
            _netOffTicks = 0;
        }
    }
}
