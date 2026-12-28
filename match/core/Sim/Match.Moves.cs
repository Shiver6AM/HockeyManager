using System;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Physics;
using HockeyGM.Match.Rink;

namespace HockeyGM.Match.Sim
{
    /// <summary>
    /// The four skills with a motion of their own. None has a button: each is what one he already has does when he's got the skill.
    /// Shoot with a man held off, and it goes one-handed (Free Arm). Cover the puck just as somebody arrives from the side, and he rolls off him (Spin).
    /// Throw a hit at the man who's coming to hit him, and that one falls (Reverse Hit). Pass with the stick drawn back, and it's a slap shot that isn't (Slap Pass).
    /// </summary>
    public sealed partial class Match
    {
        /// <summary>Metres: a man near enough to brace for.</summary>
        public const double BraceWithin = 3.4;
        /// <summary>Ticks: how long before he's reached he may start covering it for a spin; how long his man is left standing; how long a goalie who went for a shot that was a pass takes over it; how far back the stick is first.</summary>
        public const int SpinWithin = 22, LeftStanding = 50, SoldFor = 26, WoundUp = 12;
        /// <summary>How often the computer times a spin, and how likely it is to see the hit coming, a tick.</summary>
        public const double SpinRoom = 0.78;
        public const double SpinsOff = 0.35, SeesItComing = 0.10;

        /// <summary>What he asked for, as the move his skill makes of it.</summary>
        private ActionKind Moves(PlayerState p, ActionKind asked, SkaterIntent x, bool carrying)
        {
            if (p.Action != ActionKind.None || p.DownTicks > 0 || p.StumbleTicks > 0 || Phase != MatchPhase.Play && Phase != MatchPhase.Shootout) return asked;
            var person = x.Has(IntentButtons.Person);
            if (p.Can(Skill.ReverseHit) && (asked == ActionKind.BodyCheck || !person && carrying && asked == ActionKind.None) && Comes(p) is { } him
                && (person || BodyContact.Hitting(him) && _rng.Chance(SeesItComing))) return ActionKind.ReverseHit;
            if (!carrying) return asked;
            if (asked != ActionKind.OneHand && ActionSpec.Of(asked).IsShot && p.Can(Skill.FreeArm) && (person ? x.Has(IntentButtons.Protect) : Hurried(p) > 0.7)) return ActionKind.OneHand;
            if (person && ActionSpec.Of(asked).IsPass && p.Can(Skill.SlapPass) && p.Drawback >= WoundUp) return ActionKind.SlapPass;
            return asked;
        }

        /// <summary>The man coming at him, if anybody is.</summary>
        private PlayerState? Comes(PlayerState p)
        {
            PlayerState? him = null;
            var near = BraceWithin;
            foreach (var q in _players)
            {
                if (!q.OnIce || q.IsGoalie || q.Side == p.Side || q.DownTicks > 0) continue;
                var to = p.Position - q.Position;
                var far = to.Length;
                if (far >= near || !BodyContact.Hitting(q) && (Puck.Carrier != p.Index || Vec2.Dot(q.Velocity, to.Normalized()) < 2)) continue;
                (near, him) = (far, q);
            }
            return him;
        }

        /// <summary>Set to meet somebody from there: braced, and more or less turned to him.</summary>
        private static bool Set(PlayerState p, Vec2 from) =>
            p.Action == ActionKind.ReverseHit && p.ActionPhase != ActionPhase.Recovery && !p.ActionLanded && Vec2.Dot(p.ActionAim.Normalized(), from) > 0.2;

        /// <summary>The hit was for him. It's the other one who goes down.</summary>
        private void Reversed(PlayerState p, PlayerState by, Vec2 toHim, in BodyContact.Meeting met)
        {
            (p.ActionLanded, p.StumbleTicks, p.ActionPhase, p.ActionTicks) = (true, 0, ActionPhase.Recovery, 0);
            by.Knock = new Knock { Kind = KnockKind.Fall, Push = toHim * Math.Min(6, 2.6 + 0.4 * met.Closing), Lift = 0.45, Force = 1.2 };
            by.Velocity = p.Velocity + toHim * Math.Min(3.5, 1 + 0.3 * met.Closing); // back the way he came
            (by.DownTicks, by.StumbleTicks, by.Action) = (BodyContact.Lasts(by.Knock), 0, ActionKind.None);
            if (Puck.Carrier == by.Index) KnockLoose(by.Velocity, p.Index);
            LandHit(p, by, met.Closing, true, foul: false);
        }

        /// <summary>
        /// A man has got to the one with the puck, who's only just covered it: he rolls off him, and the other one skates on into nobody. Too soon, too late, or
        /// straight in front of him, and it's a hit like any other.
        /// </summary>
        private bool Rolls(PlayerState p, PlayerState q)
        {
            if (p.Action == ActionKind.Spin && p.Feats.Past == q.Index + 1)
            {
                // Round his back, and no more than touching it.
                var off_ = q.Position - p.Position;
                var out_ = off_.Length > 1e-6 ? off_.Normalized() : new Vec2(0, 1);
                q.Position = RinkGeometry.ClampInside(p.Position + out_ * Math.Max(off_.Length, Math.Min(SpinRoom, off_.Length + 0.1)), q.Radius);
                var into = Vec2.Dot(q.Velocity - p.Velocity, out_);
                if (into < 0) q.Velocity -= out_ * into;
                return true;
            }
            if (!p.Can(Skill.Spin) || Puck.Carrier != p.Index || p.DownTicks > 0 || p.StumbleTicks > 0 || p.Action != ActionKind.None || q.IsGoalie || q.Side == p.Side || q.DownTicks > 0) return false;
            var to = (q.Position - p.Position).Normalized();
            if (!BodyContact.Hitting(q) && Vec2.Dot(p.Velocity - q.Velocity, to) < 1.5) return false;
            var off = Skating.AngleBetween(Vec2.FromAngle(p.Facing), to);
            if (Math.Abs(off) < 0.35 || Math.Abs(off) > 2.8) return false;
            if (p.Intent.Has(IntentButtons.Person) ? p.Feats.Covered == 0 || p.Feats.Covered > SpinWithin : !BodyContact.Hitting(q) || p.Feats.Past == q.Index + 1 || !_rng.Chance(SpinsOff))
            {
                p.Feats.Past = q.Index + 1; // (the computer gets one go at each)
                return false;
            }
            (p.Action, p.ActionPhase, p.ActionTicks, p.ActionLanded) = (ActionKind.Spin, ActionPhase.Release, 0, false);
            // The shoulder that's hit goes back, and the rest of him goes round after it.
            p.ActionAim = new Vec2(0, off > 0 ? 1 : -1);
            p.Feats.Past = q.Index + 1;
            p.Velocity -= to * 1.1;
            q.ActionLanded = true;
            q.StumbleTicks = Math.Max(q.StumbleTicks, LeftStanding);
            Fled(p);
            return true;
        }

        /// <summary>Round he goes: once, quickest in the middle, the puck coming with him.</summary>
        private void Turn(PlayerState p)
        {
            if (p.Action != ActionKind.Spin || p.ActionPhase != ActionPhase.Release) return;
            var n = ActionSpec.Of(ActionKind.Spin).Release;
            var by = 2 * Math.PI / n * (1 - DetMath.Cos(2 * Math.PI * (p.ActionTicks - 0.5) / n)) * Math.Sign(p.ActionAim.Y);
            p.Facing = Skating.Normalize(p.Facing + by);
            var (c, s) = (DetMath.Cos(by), DetMath.Sin(by));
            var off = p.Blade - p.Position;
            p.Blade = p.Position + new Vec2(off.X * c - off.Y * s, off.X * s + off.Y * c);
        }

        /// <summary>It counts as beating him.</summary>
        private static void Fled(PlayerState p)
        {
            if (p.Can(Skill.HighlightReel)) p.Feats.Beaten++;
        }

        /// <summary>It looked like a shot, and he's gone down for it: he can't start across until he's got himself back.</summary>
        private void Sold(PlayerState p)
        {
            var g = _players[Opponent(p.Side).Goalie];
            var net = NetAttackedBy(p.Side);
            if (!g.OnIce || Vec2.Distance(Puck.Position.XY, net.GoalCentre) > 22 || Vec2.Dot(Puck.Position.XY - net.GoalCentre, net.Facing) < 0.5) return;
            ref var k = ref g.Keeper;
            (k.Guess, k.Committed, k.PushTo, k.PushWait) = (1, SoldFor, g.Position, SoldFor);
        }
    }
}
