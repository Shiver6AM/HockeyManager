using System;
using System.Linq;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Physics;
using HockeyGM.Match.Rink;
using HockeyGM.Match.Sim;
using Xunit;
using static HockeyGM.Match.Tests.CareerTests;
using static HockeyGM.Match.Tests.SkaterPhysicsTests;

namespace HockeyGM.Match.Tests
{
    /// <summary>The four skills with a motion of their own (Match.Moves.cs), each against the same thing done without it.</summary>
    public class MovesTests
    {
        private const IntentButtons Mine = IntentButtons.Person | IntentButtons.Direct;

        /// <summary>Him with the puck, one of theirs somewhere near, and everybody else a long way off.</summary>
        private static (Sim.Match M, PlayerState Me, PlayerState Him) Two(string? skill, Vec2 at, Vec2 him, uint seed = 7, bool puck = true)
        {
            var id = "";
            var m = Ready(s =>
            {
                s.Seed = seed;
                var p = OnIce(s, Side.Home, "C");
                p.Skills = skill == null ? Skills() : Skills(skill);
                id = p.Id;
            });
            var me = m.Players[m.IndexOf(id)];
            var other = m.Players.First(p => p.OnIce && !p.IsGoalie && p.Side == Side.Away);
            var n = 0;
            foreach (var p in m.Players) if (p.OnIce && !p.IsGoalie && p != me && p != other) Place(p, new Vec2(-22, -10 + 2.5 * n++));
            Place(me, at);
            Place(other, him);
            if (puck) Give(m, me);
            return (m, me, other);
        }

        private static void Go(Sim.Match m, params (PlayerState P, SkaterIntent X)[] does)
        {
            var input = new TickInput();
            foreach (var (p, x) in does) input.SetIntent(p.Index, x);
            m.Step(input);
        }

        private static SkaterIntent Skate(Vec2 way, IntentButtons more = 0) => SkaterIntent.Skate(way, 1, Mine | more);

        /// <summary>He's going up the ice, and one of theirs comes at him from his left. When he covers it is up to him.</summary>
        private static (bool Kept, bool Up, bool Spun, double Turned, bool HimLeft, double Near) Side_(string? skill, Func<int, bool> covers, uint seed)
        {
            var (m, me, him) = Two(skill, new Vec2(-4, -4), new Vec2(1, 1.2), seed);
            me.Velocity = new Vec2(5, 0);
            him.Velocity = new Vec2(0, -5);
            him.Facing = -Math.PI / 2;
            var (spun, turned, was, left) = (false, 0.0, me.Facing, false);
            var apart = double.MaxValue;
            for (var t = 0; t < 110; t++)
            {
                // (until they meet: a tick before, he's this far off)
                var gap = Vec2.Distance(me.Position, him.Position);
                apart = Math.Min(apart, gap);
                Go(m, (me, Skate(new Vec2(1, 0), covers((int)(60 * (gap - 0.9) / 5)) ? IntentButtons.Protect : 0)),
                    (him, spun || t > 70 ? default : Skate((me.Position + me.Velocity * (gap / 16) - him.Position).Normalized()).WithAction(gap < 2.4 ? ActionKind.BodyCheck : ActionKind.None, (me.Position + me.Velocity * 0.15 - him.Position).Normalized())));
                spun |= me.Action == ActionKind.Spin;
                turned += Skating.AngleBetween(Vec2.FromAngle(was), Vec2.FromAngle(me.Facing));
                was = me.Facing;
                left |= him.StumbleTicks > 20;
                if (me.DownTicks > 0) return (false, false, spun, turned, left, apart);
            }
            return (m.Puck.Carrier == me.Index, true, spun, turned, left, apart);
        }

        [Fact]
        public void HeRollsOffAHitFromTheSide()
        {
            var some = 0;
            for (uint k = 1; k <= 6; k++)
            {
                var r = Side_("spin", away => away < 14, k);
                if (!r.Spun) continue;
                some++;
                Assert.True(r.Up && r.Kept && r.HimLeft && r.Near > 0.5, $"{k}: {r}");
                Assert.InRange(Math.Abs(r.Turned), 2 * Math.PI - 0.7, 2 * Math.PI + 0.7); // once round, and he's going the way he was
            }
            Assert.True(some >= 5, $"{some}");
            // Covering it all along isn't timing it, and without the skill there's nothing to time.
            Assert.All(new uint[] { 1, 2, 3 }, k => Assert.False(Side_("spin", _ => true, k).Spun));
            Assert.All(new uint[] { 1, 2, 3 }, k => Assert.False(Side_(null, away => away < 14, k).Spun));
        }

        [Fact]
        public void TheManWhoCameToHitHimFalls()
        {
            (bool Me, bool Him, int Hits, int Fouls) Meet(string? skill, bool braces)
            {
                var (m, me, him) = Two(skill, new Vec2(0, 0), new Vec2(5, 0));
                me.Velocity = new Vec2(2, 0);
                him.Velocity = new Vec2(-6, 0);
                him.Facing = Math.PI;
                var (mine, his) = (false, false);
                for (var t = 0; t < 90; t++)
                {
                    var gap = Vec2.Distance(me.Position, him.Position);
                    Go(m, (me, Skate(new Vec2(1, 0)).WithAction(braces && gap < 2.8 ? ActionKind.BodyCheck : ActionKind.None, new Vec2(1, 0))),
                        (him, his || mine ? default : Skate(new Vec2(-1, 0)).WithAction(gap < 2.4 ? ActionKind.BodyCheck : ActionKind.None, new Vec2(-1, 0))));
                    mine |= me.DownTicks > 0;
                    his |= him.DownTicks > 0;
                }
                return (mine, his, me.Hits, m.Events.Count(e => e.Type == "penalty"));
            }
            var (down, his, hits, fouls) = Meet("reverse-hit", true);
            Assert.True(!down && his && hits == 1 && fouls == 0, $"{down} {his} {hits} {fouls}");
            Assert.False(Meet("reverse-hit", false).Him); // he has to be ready for it
        }

        [Fact]
        public void AManOnHimDoesntHurryAOneHandedShot()
        {
            (ActionKind Kind, double Speed, bool OneHand) Shoot(string? skill, bool covers)
            {
                var (m, me, him) = Two(skill, new Vec2(14, 3), new Vec2(14.2, 4.5));
                me.Velocity = new Vec2(4, 0);
                him.Velocity = new Vec2(4, 0);
                var kind = ActionKind.None;
                var one = false;
                for (var t = 0; t < 60 && !m.Shot.Active; t++)
                {
                    Go(m, (me, Skate(new Vec2(1, 0), covers ? IntentButtons.Protect : 0).WithAction(t > 15 ? ActionKind.WristShot : ActionKind.None, new Vec2(1, -0.2))), (him, SkaterIntent.Skate(new Vec2(1, 0), 0.6)));
                    if (me.Action != ActionKind.None) kind = me.Action;
                    one |= me.Action != ActionKind.None && me.HandOff == Grip.HandTicks;
                }
                return (kind, m.Shot.Speed, one);
            }
            var arm = Shoot("free-arm", true);
            Assert.True(arm.Kind == ActionKind.OneHand && arm.OneHand && arm.Speed > 18, $"{arm}");
            Assert.Equal(ActionKind.WristShot, Shoot("free-arm", false).Kind); // nobody held off: his own shot
            Assert.Equal(ActionKind.WristShot, Shoot(null, true).Kind);
        }

        [Fact]
        public void TheGoaliePlaysASlapPassLikeAShot()
        {
            // From the left point to a man beside the far post.
            (ActionKind Kind, double Off, bool Got) Pass(string? skill)
            {
                var (m, me, him) = Two(skill, new Vec2(16, 6), new Vec2(-15, 0));
                var mate = m.Players.First(p => p.OnIce && !p.IsGoalie && p.Side == Side.Home && p != me);
                Go(m, (me, Skate(Vec2.Zero)));
                Place(mate, new Vec2(24, -4)); // (once it's over the line)
                var g = m.Players[m.Away.Goalie];
                var (kind, off, got) = (ActionKind.None, 0.0, false);
                var from = 0;
                for (var t = 0; t < 130 && !got; t++)
                {
                    var x = Skate(Vec2.Zero, t < 40 ? IntentButtons.Shoot : 0);
                    if (t >= 40)
                    {
                        var (a, aim, loft) = HockeyGM.Match.View.PadControl.PassTo(m, me, mate.Blade, Vec2.Zero, ActionKind.ForehandPass);
                        x = x.WithAction(a, aim, loft);
                    }
                    Go(m, (me, x));
                    if (me.Action != ActionKind.None) kind = me.Action;
                    if (m.Puck.Carrier < 0 && from == 0) from = t;
                    got = m.Puck.Carrier == mate.Index;
                    if (from > 0) off = Math.Abs(g.Position.Y - Math.Max(-0.7, mate.Blade.Y));
                }
                return (kind, off, got);
            }
            var (shot, pass) = (Pass("slap-pass"), Pass(null));
            Assert.Equal(ActionKind.SlapPass, shot.Kind);
            Assert.Equal(ActionKind.ForehandPass, pass.Kind);
            Assert.True(shot.Got && pass.Got, $"{shot} {pass}");
            Assert.True(shot.Off > pass.Off + 0.15, $"{shot.Off:0.00} against {pass.Off:0.00}");
        }
    }
}
