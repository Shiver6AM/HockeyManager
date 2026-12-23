using System;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Physics;
using HockeyGM.Match.Sim;

namespace HockeyGM.Match.View
{
    /// <summary>
    /// The skill stick of a man with the puck, as hockey games have it. It's his stick, not a pointer on the screen: left is his
    /// left and right is his right whichever way he's facing, up is ahead of him and down is back. Playing the away team, left and
    /// right match the screen instead (the owner's call): they change over when he turns to skate toward the camera.
    /// <list type="bullet">
    /// <item>Left and right move the puck to his left and right, in front of him, as far as it's pushed.</item>
    /// <item>Back draws it back beside him: the windup. Letting go from there is a fake.</item>
    /// <item>Up shoots, however fast it's pushed: a slap shot off a windup, a wrist shot off a short pull or from out wide, a
    /// snap shot straight from the middle, a backhand from the backhand side.</item>
    /// <item>Rolled around the bottom from one side to the other, the puck is pulled in and dragged across.</item>
    /// </list>
    /// </summary>
    public sealed class SkillStick
    {
        /// <summary>Pushed up this far it shoots.</summary>
        public const double ShootAt = 0.6;
        /// <summary>It has to have been below this since the last shot, or since he got the puck.</summary>
        public const double RestAt = 0.3;
        /// <summary>Pulled down this far it's winding up; held there this long, it's a slap shot.</summary>
        public const double BackAt = 0.6;
        public const int SlapTicks = 8;
        /// <summary>A pull still counts this long after the stick has left the bottom.</summary>
        public const int BackGrace = 12;

        private bool _rested, _pulled, _turned, _begun;
        private int _sinceBack;
        private double _from;

        /// <summary>The stick as the thumb has it: X to his forehand, Y up.</summary>
        public Vec2 At { get; private set; }
        /// <summary>Ticks it has been held back.</summary>
        public int Back { get; private set; }
        /// <summary>It has just been pushed up, from rest.</summary>
        public bool Pushed { get; private set; }
        /// <summary>Where the blade goes, in his own frame as a part of his reach: X ahead of him, Y to his forehand.</summary>
        public Vec2 Spot => Around(At);

        /// <summary>Once a tick. The shot just asked for, or None.</summary>
        /// <param name="stick">The stick in rink directions, length up to 1.</param>
        /// <param name="up">The rink direction that's up on the stick, length 1.</param>
        public ActionKind Read(PlayerState me, Vec2 stick, Vec2 up, bool hasPuck)
        {
            stick = stick.ClampLength(1);
            var y = Vec2.Dot(stick, up);
            var right = Vec2.Dot(stick, new Vec2(up.Y, -up.X));
            if (me.Side == Side.Away)
            {
                // Never while it's pushed to a side, or while he's only sideways on: the puck would jump across him.
                var facing = Vec2.Dot(Vec2.FromAngle(me.Facing), up);
                if (!_begun) (_begun, _turned) = (true, facing < 0);
                else if (Math.Abs(right) < 0.25 && Math.Abs(facing) > 0.3) _turned = facing < 0;
            }
            var fore = right * (_turned ? 1 : -1) * me.Hand; // his forehand is his right if he shoots right
            At = new Vec2(fore, y);

            if (y < RestAt)
            {
                _rested = true;
                _from = fore;
            }
            if (y <= -BackAt)
            {
                Back = Math.Min(Back + 1, 1000);
                _sinceBack = 0;
            }
            else if (Back > 0 && ++_sinceBack > BackGrace) Back = 0;
            if (y < -0.3) _pulled = true;
            else if (Back == 0 && y < 0.05 && stick.Length < 0.2) _pulled = false; // let go in the middle

            Pushed = _rested && y >= ShootAt && y >= 0.8 * Math.Abs(fore);
            if (!Pushed) return ActionKind.None;
            var (slap, pulled) = (Back >= SlapTicks, _pulled);
            (_rested, _pulled, Back) = (false, false, 0);
            if (!hasPuck) return ActionKind.None;
            if (slap) return ActionKind.SlapShot;
            var f = Vec2.FromAngle(me.Facing);
            var across = Vec2.Dot(me.Blade - me.Position, new Vec2(-f.Y, f.X) * me.Hand) / me.Reach;
            if (_from < -0.3 || across < -0.3) return ActionKind.Backhand;
            return pulled || _from > 0.4 ? ActionKind.WristShot : ActionKind.SnapShot;
        }

        /// <summary>The stick as he has it, on the ice: up is the way he's facing and right is his right (or the screen's, as above).</summary>
        public Vec2 Own(PlayerState me, Vec2 stick, Vec2 up)
        {
            var f = Vec2.FromAngle(me.Facing);
            return f * Vec2.Dot(stick, up) + new Vec2(f.Y, -f.X) * (Vec2.Dot(stick, new Vec2(up.Y, -up.X)) * (_turned ? -1 : 1));
        }

        /// <summary>The blade's spot for the stick there: the ready spot in the middle, his full reach out wide, beside his back foot all the way back.</summary>
        public static Vec2 Around(Vec2 at)
        {
            var (x, y) = (at.X, at.Y);
            var wide = Math.Abs(x);
            var ahead = Stick.ReadyAhead - 0.32 * wide + (y > 0 ? 0.25 : 0.92) * y;
            var across = Stick.ReadySide + (x > 0 ? 0.95 - Stick.ReadySide : 0.75 + Stick.ReadySide) * x;
            if (y < 0) across += (0.6 - Stick.ReadySide) * -y * (1 - wide);
            return new Vec2(ahead, across).ClampLength(1);
        }
    }
}
