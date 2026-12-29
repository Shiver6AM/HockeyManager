using System;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Physics;
using HockeyGM.Match.Rink;

namespace HockeyGM.Match.Sim
{
    // Pinning a man on the boards: he's held there with the puck in his feet until he fights his way out, somebody digs it
    // loose, or the referee has seen enough. The check button does it: hit him, and keep it down.
    public sealed partial class Match
    {
        /// <summary>This near the boards (his middle, metres) he can be pinned on them.</summary>
        public const double PinRoom = 1.1;
        /// <summary>This near to him (metres between them) a man can get him, and any slower next to him than this (m/s).</summary>
        public const double PinReach = 0.4, PinPace = 3.4;
        /// <summary>The puck this near to him is still his to be pinned for (metres). Once it's gone this long (ticks) he's let go.</summary>
        public const double PinPuck = 1.3;
        public const int PinLetGo = 20;
        /// <summary>Pinned on the puck this long (ticks), it's a whistle.</summary>
        public const int PinWhistle = 210;
        /// <summary>...and out of one, this long before the next.</summary>
        public const int PinAgain = 100;
        /// <summary>How fast he works himself free against an even man, a second: doing nothing, and what pushing away adds.</summary>
        private const double PinSlips = 0.12, PinFights = 0.30;
        /// <summary>How often the puck squirts out of his feet, a second.</summary>
        private const double PinSquirts = 0.16;

        /// <summary>Pins there have been, for tests and the harness, and how they ended.</summary>
        public int Pins { get; private set; }
        public int PinsBroken { get; private set; }
        public int PinWhistles { get; private set; }

        /// <summary>The man he has pinned, or nobody.</summary>
        public PlayerState? Holds(PlayerState p)
        {
            foreach (var q in _players) if (q.PinnedBy == p.Index) return q;
            return null;
        }

        /// <summary>Is the puck his, or in his feet?</summary>
        private bool HasItThere(PlayerState q) =>
            Puck.Carrier == q.Index || Puck.Carrier < 0 && Puck.Position.Z < StickHeight && Vec2.Distance(Puck.Position.XY, q.Position) < PinPuck;

        /// <summary>Could he pin this man where they are now: against the boards, with the puck, and nowhere to go but through him?</summary>
        public bool CanPin(PlayerState p, PlayerState q)
        {
            if (p.IsGoalie || q.IsGoalie || p.Side == q.Side || !p.OnIce || !q.OnIce || p.DownTicks > 0 || q.DownTicks > 0 || p.StumbleTicks > 0) return false;
            if (p.PinWait > 0 || q.PinWait > 0 || p.PinnedBy >= 0 || q.PinnedBy >= 0 || Puck.Carrier == p.Index || !HasItThere(q)) return false;
            if (-RinkGeometry.BoardDistance(q.Position) > PinRoom) return false;
            var off = p.Position - q.Position;
            return off.Length < p.Radius + q.Radius + PinReach && Vec2.Dot(off.Normalized(), RinkGeometry.InwardNormal(q.Position)) > 0.35
                && (p.Velocity - q.Velocity).Length < PinPace && q.Velocity.Length < 1.6 * PinPace;
        }

        private void PinTick()
        {
            foreach (var p in _players)
            {
                if (p.PinWait > 0) p.PinWait--;
                if (p.PinnedBy >= 0) Held(p, _players[p.PinnedBy]);
                if (Phase != MatchPhase.Play) return;
            }
            foreach (var p in _players)
            {
                if (!p.OnIce || !p.Intent.Has(IntentButtons.Check) || Holds(p) != null) continue;
                foreach (var q in _players)
                {
                    if (!CanPin(p, q)) continue;
                    (q.PinnedBy, q.PinTicks, q.PinLost, q.PinFree) = (p.Index, 0, 0, 0);
                    if (q.Action != ActionKind.None && !ActionSpec.Of(q.Action).IsPass) q.Action = ActionKind.None;
                    Pins++;
                    break;
                }
            }
        }

        private void Held(PlayerState q, PlayerState by)
        {
            var gap = Vec2.Distance(q.Position, by.Position) - q.Radius - by.Radius;
            q.PinTicks++;
            q.PinLost = HasItThere(q) ? 0 : q.PinLost + 1;
            if (!by.OnIce || !q.OnIce || by.DownTicks > 0 || by.StumbleTicks > 0 || q.DownTicks > 0 || !by.Intent.Has(IntentButtons.Check)
                || gap > PinReach + 0.3 || -RinkGeometry.BoardDistance(q.Position) > PinRoom + 0.35 || q.PinLost > PinLetGo)
            {
                LetGo(q, by, false);
                return;
            }
            // Strength against strength, and whoever has more left. He has to want out, and it's away from the boards, not into them.
            double Strong(PlayerState p) => (0.5 + BodyContact.Strength(p)) * (0.6 + 0.4 * SkatingLimits.Fatigue(p.Energy));
            var fights = q.Intent.Move.Length * (Vec2.Dot(q.Intent.Move, RinkGeometry.InwardNormal(q.Position)) < -0.5 ? 0.4 : 1);
            q.PinFree += CoreInfo.Dt * (PinSlips + PinFights * Math.Min(1, fights) + (q.Intent.Has(IntentButtons.Protect) ? 0.06 : 0)) * Strong(q) / Strong(by);
            q.Energy = Math.Max(0, q.Energy - 1.5 * CoreInfo.Dt * Tiring);
            by.Energy = Math.Max(0, by.Energy - 1.5 * CoreInfo.Dt * Tiring);
            if (q.PinFree >= 1)
            {
                LetGo(q, by, true);
                return;
            }
            // Chest to back on him: neither goes anywhere, and they only shift about.
            var n = RinkGeometry.InwardNormal(q.Position);
            q.Velocity = q.Velocity * 0.8 - n * 0.15;
            var off = (by.Position - q.Position).Normalized();
            if (Vec2.Dot(off, n) < 0.8) off = (off + n * 0.1).Normalized();
            by.Velocity = ((q.Position + off * (q.Radius + by.Radius + 0.01) - by.Position) * 7).ClampLength(1.6);
            if (Puck.Carrier == q.Index && _rng.Chance(PinSquirts * CoreInfo.Dt))
                KnockLoose(new Vec2(-n.Y, n.X) * (_rng.Chance(0.5) ? 1.6 : -1.6), by.Index);
            if (q.PinTicks < PinWhistle) return;
            PinWhistles++;
            Stop(StoppageReason.Scrum, NearestDot(Puck.Position.XY));
        }

        private void LetGo(PlayerState q, PlayerState by, bool fought)
        {
            (q.PinnedBy, q.PinTicks, q.PinLost, q.PinFree) = (-1, 0, 0, 0);
            q.PinWait = by.PinWait = PinAgain;
            if (!fought) return;
            // He gets a shoulder free, and the other man is left leaning on the boards.
            PinsBroken++;
            by.Rocked = Math.Min(1, by.Rocked + 0.45);
            by.Velocity = (by.Position - q.Position).Normalized() * 1.2;
        }

        /// <summary>A pinned man's stick is tied up this long (ticks) before he gets enough of it free to slide the puck to somebody.</summary>
        public const int PinTied = 55;

        /// <summary>
        /// What a pinned man can't do: there's no room to swing, or to hit anybody. After a while he can slide it away; one who wins the
        /// wall can from the start, or kick it on up the boards.
        /// </summary>
        private static bool Smothered(PlayerState p, ActionKind asked)
        {
            if (p.PinnedBy < 0 || asked == ActionKind.None) return false;
            var wins = p.Can(Skill.WinTheWall);
            return !(ActionSpec.Of(asked).IsPass && (wins || p.PinTicks >= PinTied) || wins && asked == ActionKind.Chip);
        }
    }
}
