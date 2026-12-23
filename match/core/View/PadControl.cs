using System;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Physics;
using HockeyGM.Match.Rink;
using HockeyGM.Match.Sim;

namespace HockeyGM.Match.View
{
    /// <summary>
    /// A controller's state for one tick, already turned into rink directions (the camera does that).
    /// Buttons are "held now"; <see cref="PadControl"/> finds presses and releases itself.
    /// </summary>
    public struct PadState
    {
        /// <summary>Skating direction and effort, length up to 1, rink coordinates.</summary>
        public Vec2 Move;
        /// <summary>
        /// Where on the ice the person is pointing (the mouse cursor), if anywhere: passes go to the
        /// teammate nearest it (or to the spot), shots to the part of the net nearest it, checks toward
        /// it. Without it, the skating direction aims.
        /// </summary>
        public Vec2? AimAt;
        /// <summary>The skill stick is in use (middle mouse held, or the right stick pushed).</summary>
        public bool StickMode;
        /// <summary>
        /// The skill stick in rink directions, length up to 1: where the blade goes around him, at that
        /// fraction of his reach (0 is the ready spot in front, on his forehand).
        /// </summary>
        public Vec2 Stick;
        /// <summary>Without the puck a flick of the skill stick throws a hit that way, unless his stick is held out: then it's a poke.</summary>
        public bool FlickHits;
        /// <summary>Held to wind up (the puck drawn back), released to shoot: a tap is a wrist shot, a long hold a slap shot.</summary>
        public bool Shoot;
        /// <summary>Released to pass: a tap is a flat pass, a longer hold a saucer. Without the puck, a poke.</summary>
        public bool Pass;
        public bool Saucer;
        public bool Check;
        /// <summary>Pressed: a poke. Kept down: the stick stays out in one hand, at the cursor (or the stick).</summary>
        public bool Poke;
        public bool Lift;
        public bool Block;
        public bool Backskate;
        /// <summary>Skate all out.</summary>
        public bool Hustle;
        /// <summary>Shield the puck: slower, tighter, harder to poke.</summary>
        public bool Protect;
        /// <summary>Ask the AI carrier on your team to pass to you.</summary>
        public bool CallForPuck;
    }

    /// <summary>
    /// Stage 8's controls for one skater, turned into the same <see cref="SkaterIntent"/> the AI
    /// uses, so a person can do nothing the core doesn't allow anyone.
    /// <list type="bullet">
    /// <item>Skill stick: the blade follows the stick around the skater (the core keeps it within his
    /// reach and out of his body), and the carried puck follows the blade. Pulling it back beside him
    /// winds up a shot; a quick stroke forward shoots (a slap shot if it was drawn back long enough, a
    /// backhand from the backhand side), as hard as the stroke. Without the puck, a stroke forward
    /// is a poke, or a hit where the layout says so. With a pass on its way it's a one-timer. At a faceoff it goes for the puck
    /// and picks the draw in one.</item>
    /// <item>Shoot: hold to draw it back, release to shoot at the spot you're aiming at. The hold is the
    /// windup, so a long hold releases a slap shot at once. Without the puck it's a one-timer.</item>
    /// <item>Poke (or pass, without the puck): a press jabs where you aim. Kept down, he holds his stick out in one hand and it follows
    /// the aim: longer, in the way, and a quick sweep across the puck knocks it loose. Flick the skill stick, or press the
    /// other of the two buttons, to jab again from there. Letting go never passes a puck he won that way. One hand can't catch a hard pass or shoot.</item>
    /// <item>Pass: to the teammate nearest where you aim (or into the space there); hold for a saucer.</item>
    /// </list>
    /// </summary>
    public sealed class PadControl
    {
        /// <summary>Hold shoot (or keep the puck drawn back) at least this long for a slap shot.</summary>
        public const int SlapHoldTicks = 20;
        /// <summary>Hold pass this long for a saucer pass.</summary>
        public const int SaucerHoldTicks = 15;
        public const double ShotLoft = 0.25;

        /// <summary>A skill-stick stroke faster than this (stick lengths a second) is a flick.</summary>
        public const double FlickRate = 5.0;
        /// <summary>Ticks over which a stroke is measured.</summary>
        public const int StrokeTicks = 4;
        /// <summary>After a flick, the stick can't flick again for this long.</summary>
        public const int FlickCooldown = 20;
        /// <summary>A teammate farther than this from where you aim isn't the target: the pass goes into space.</summary>
        public const double PassToSpaceDistance = 7.0;

        private PadState _prev;
        /// <summary>The pass button held this long without the puck means "stick out", not a one-touch pass.</summary>
        private const int OutTicks = 12;
        /// <summary>His stick is held out by the pass button.</summary>
        private bool _out;
        private int _shootHeld, _passHeld, _cooldown, _swing;
        /// <summary>A one-timer asked for this long before the puck gets there is still on.</summary>
        public const int SwingWait = 75;
        private readonly Vec2[] _strokes = new Vec2[StrokeTicks + 1];
        private int _strokeCount;

        /// <summary>The last flick's speed (stick lengths a second), for the heads-up display; 0 if none.</summary>
        public double LastFlick { get; private set; }
        /// <summary>Ticks the shoot button has been held (the charge), for the heads-up display.</summary>
        public int ShootHeld => _shootHeld;

        public SkaterIntent Produce(Sim.Match m, int player, PadState pad)
        {
            var me = m.Players[player];
            var hasPuck = m.Puck.Carrier == player;
            var buttons = IntentButtons.Direct;
            if (pad.Backskate) buttons |= IntentButtons.Backskate;
            if (pad.Hustle) buttons |= IntentButtons.Hustle;
            if (pad.Protect && hasPuck) buttons |= IntentButtons.Protect;
            if (pad.CallForPuck && !hasPuck) buttons |= IntentButtons.CallForPuck;
            if (pad.Shoot && hasPuck) buttons |= IntentButtons.Shoot;
            var move = pad.Move.ClampLength(1);
            if (m.Phase == MatchPhase.Faceoff)
            {
                // Taking the draw: the way he pushes is what he'll do with it, and any of the stick or body buttons goes for it.
                // So does a push of the skill stick, which is the pick and the swing in one.
                var flicked = pad.StickMode && pad.Stick.Length > DrawPush;
                var go = flicked && !(_prev.StickMode && _prev.Stick.Length > DrawPush) || Pressed(pad.Shoot, _prev.Shoot) || Pressed(pad.Pass, _prev.Pass) || Pressed(pad.Check, _prev.Check) || Pressed(pad.Poke, _prev.Poke) || Pressed(pad.Saucer, _prev.Saucer);
                if (flicked) move = pad.Stick.ClampLength(1);
                _prev = pad;
                (_shootHeld, _passHeld, _swing, _out) = (0, 0, 0, false);
                return SkaterIntent.Skate(move, move.Length, go ? IntentButtons.Draw : IntentButtons.None);
            }
            var action = ActionKind.None;
            var aim = Vec2.Zero;
            var loft = 0.0;
            if (_cooldown > 0) _cooldown--;

            // The skill stick: the blade's spot in his own frame, and flicks.
            var stickAim = Vec2.Zero;
            if (pad.StickMode)
            {
                buttons |= IntentButtons.Stick;
                stickAim = BodyFrame(me, pad.Stick);
                Remember(pad.Stick);
                if (!hasPuck && Incoming(m, me) && Stroke(out var way, out _) && Vec2.Dot(way, pad.Stick) > 0.4)
                {
                    // Swinging at a pass on its way: whichever way he's facing.
                    _swing = SwingWait;
                    _cooldown = FlickCooldown;
                }
                var flick = Flick(m, me, hasPuck, pad);
                if (flick.kind != ActionKind.None) (action, aim, loft) = flick;
            }
            else _strokeCount = 0;
            // The pass button is the poke button without the puck, so kept down it holds the stick out as well.
            if (!hasPuck && pad.Pass && _prev.Pass && _passHeld >= OutTicks) _out = true;
            if (!hasPuck && (pad.Poke || _out && pad.Pass))
            {
                buttons |= IntentButtons.Reach;
                if (!pad.StickMode) stickAim = OutThere(me, pad.AimAt, pad.Move);
            }

            // Shoot: the hold is the windup; it fires on release.
            if (pad.Shoot) _shootHeld++;
            if (action == ActionKind.None)
            {
                if (pad.Shoot && !_prev.Shoot && !hasPuck) _swing = SwingWait;
                if (hasPuck) _swing = 0;
                else if (_swing > 0) _swing--;
                if (_swing > 0 && !StillComing(m, me))
                {
                    _swing = 0;
                    action = ActionKind.OneTimer;
                    (aim, loft) = ShotAim(m, me, pad.AimAt, pad.Move, action);
                }
                else if (!pad.Shoot && _prev.Shoot && hasPuck)
                {
                    action = _shootHeld >= SlapHoldTicks ? ActionKind.SlapShot : ActionKind.WristShot;
                    (aim, loft) = ShotAim(m, me, pad.AimAt, pad.Move, action);
                }
            }
            if (!pad.Shoot) _shootHeld = 0;
            if (_swing > 0 && !hasPuck && Incoming(m, me)) buttons |= IntentButtons.Cocked;

            // Pass: fires on release, the hold picks a saucer. Without the puck the pass button pokes.
            if (pad.Pass) _passHeld++;
            if (action == ActionKind.None)
            {
                if (!pad.Pass && _prev.Pass && hasPuck && !_out)
                    (action, aim, loft) = PassTo(m, me, pad.AimAt, pad.Move, _passHeld >= SaucerHoldTicks ? ActionKind.SaucerPass : ActionKind.ForehandPass);
                else if (Pressed(pad.Saucer, _prev.Saucer) && hasPuck) (action, aim, loft) = PassTo(m, me, pad.AimAt, pad.Move, ActionKind.SaucerPass);
                else if (Pressed(pad.Pass, _prev.Pass) && !hasPuck) (action, aim) = (ActionKind.PokeCheck, Toward(me, pad.AimAt, pad.Move));
                else if (Pressed(pad.Check, _prev.Check)) (action, aim) = (ActionKind.BodyCheck, Toward(me, pad.AimAt, pad.Move));
                else if (Pressed(pad.Poke, _prev.Poke)) (action, aim) = (ActionKind.PokeCheck, Toward(me, pad.AimAt, pad.Move));
                else if (Pressed(pad.Lift, _prev.Lift)) (action, aim) = (ActionKind.StickLift, Toward(me, pad.AimAt, pad.Move));
                else if (Pressed(pad.Block, _prev.Block)) (action, aim) = (ActionKind.ShotBlock, Toward(me, pad.AimAt, pad.Move));
            }
            if (!pad.Pass) (_passHeld, _out) = (0, false);
            _prev = pad;

            var intent = new SkaterIntent(SkaterIntent.Quantize(move.X), SkaterIntent.Quantize(move.Y), 0, 0, buttons);
            if (action != ActionKind.None) return intent.WithAction(action, aim, loft);
            // No action: with the skill stick, or his stick held out, the aim axes carry the blade's spot.
            return pad.StickMode || (buttons & IntentButtons.Reach) != 0 ? intent.WithAction(ActionKind.None, stickAim) : intent;
        }

        /// <summary>The puck is on its way to him but not close enough to swing at yet: the swing waits for it.</summary>
        private static bool StillComing(Sim.Match m, PlayerState me)
        {
            if (m.Puck.Carrier >= 0) return false;
            var to = me.Blade - m.Puck.Position.XY;
            var rel = m.Puck.Velocity.XY - me.Velocity;
            if (rel.LengthSquared < 9) return false;
            var t = Vec2.Dot(to, rel) / rel.LengthSquared;
            if (t <= 0 || (to - rel * t).Length > me.Reach) return false; // going away, or going by
            return t * CoreInfo.TickRate > ActionSpec.Of(ActionKind.OneTimer).Windup + 1;
        }

        private static bool Pressed(bool now, bool before) => now && !before;

        /// <summary>
        /// A rink-direction stick turned into the core's blade spot in his own frame: 0 is the ready
        /// spot ahead on his forehand, full stick is full reach that way.
        /// </summary>
        public static Vec2 BodyFrame(PlayerState me, Vec2 stick)
        {
            var s = stick.ClampLength(1);
            var f = Vec2.FromAngle(me.Facing);
            var side = new Vec2(-f.Y, f.X) * me.Hand;
            var ready = new Vec2(Physics.Stick.ReadyAhead, Physics.Stick.ReadySide);
            var dir = new Vec2(Vec2.Dot(s, f), Vec2.Dot(s, side));
            return ready * (1 - s.Length) + dir;
        }

        /// <summary>His stick held out toward where he aims, no further than that, in his own frame (1 is all the way out).</summary>
        private static Vec2 OutThere(PlayerState me, Vec2? aimAt, Vec2 move)
        {
            var f = Vec2.FromAngle(me.Facing);
            var side = new Vec2(-f.Y, f.X) * me.Hand;
            var to = aimAt is Vec2 at ? at - me.Position : move.Length > 0.2 ? move.Normalized() * 9 : f * 9;
            var out_ = to.Normalized() * Math.Min(1, to.Length / (me.Reach + Grip.ExtraReach));
            return new Vec2(Vec2.Dot(out_, f), Vec2.Dot(out_, side));
        }

        private void Remember(Vec2 stick)
        {
            for (var i = StrokeTicks; i > 0; i--) _strokes[i] = _strokes[i - 1];
            _strokes[0] = stick;
            _strokeCount = Math.Min(StrokeTicks + 1, _strokeCount + 1);
        }

        /// <summary>A teammate's pass, or a loose puck off him, is about to reach this man.</summary>
        private static bool Incoming(Sim.Match m, PlayerState me)
        {
            if (m.Puck.Carrier >= 0 || m.Puck.LastTouch < 0 || m.Puck.LastTouch == me.Index || m.Players[m.Puck.LastTouch].Side != me.Side) return false;
            var to = me.Blade - m.Puck.Position.XY;
            var rel = m.Puck.Velocity.XY - me.Velocity;
            if (rel.LengthSquared < 9) return false;
            var t = Vec2.Dot(to, rel) / rel.LengthSquared;
            return t > 0 && t * CoreInfo.TickRate < SwingWait && (to - rel * t).Length <= me.Reach;
        }

        /// <summary>The stick has just moved fast: which way, and how fast (stick lengths a second).</summary>
        private bool Stroke(out Vec2 dir, out double rate)
        {
            (dir, rate) = (Vec2.Zero, 0);
            if (_cooldown > 0 || _strokeCount <= StrokeTicks) return false;
            var stroke = _strokes[0] - _strokes[StrokeTicks];
            rate = stroke.Length / (StrokeTicks * CoreInfo.Dt);
            if (rate < FlickRate) return false;
            dir = stroke.Normalized();
            return true;
        }

        /// <summary>A quick stroke of the stick: a shot with the puck (forward of him), a poke or a hit without.</summary>
        private (ActionKind kind, Vec2 aim, double loft) Flick(Sim.Match m, PlayerState me, bool hasPuck, PadState pad)
        {
            if (!Stroke(out var dir, out var rate)) return (ActionKind.None, Vec2.Zero, 0);
            var from = _strokes[StrokeTicks];
            var to = _strokes[0];
            var f = Vec2.FromAngle(me.Facing);
            if (!hasPuck && pad.FlickHits && !pad.Poke)
            {
                // A hit goes out from the middle, any way but behind him. Letting the stick spring back isn't one.
                if (to.Length < 0.6 || Vec2.Dot(dir, to) < 0.4 || Vec2.Dot(dir, f) < -0.3) return (ActionKind.None, Vec2.Zero, 0);
                _cooldown = FlickCooldown;
                LastFlick = rate;
                return (ActionKind.BodyCheck, dir, 0);
            }
            // A stroke going forward-ish that ends ahead of him; one back toward him is a drag, not a flick.
            if (Vec2.Dot(dir, f) < 0.2 || Vec2.Dot(to, f) < -0.1) return (ActionKind.None, Vec2.Zero, 0);
            _cooldown = FlickCooldown;
            LastFlick = rate;
            if (!hasPuck) return (ActionKind.PokeCheck, dir, 0);
            var side = new Vec2(-f.Y, f.X) * me.Hand;
            var backhand = Vec2.Dot(from, side) < -0.3 && Vec2.Dot(to, side) < 0.2;
            var kind = backhand ? ActionKind.Backhand : me.Drawback >= SlapHoldTicks ? ActionKind.SlapShot : ActionKind.WristShot;
            var (aim, loft) = FlickAim(m, me, dir, kind, pad.AimAt == null ? pad.Move.Y * SkateLean : 0);
            // A harder flick lifts it more.
            loft = Math.Min(0.6, loft + 0.15 * Math.Max(0, rate / FlickRate - 1));
            return (kind, aim, loft);
        }

        /// <summary>
        /// A flick toward the net goes where its line crosses the goal line (kept inside the posts);
        /// one that isn't toward the net goes where it was flicked. In the attacking zone any flick roughly at the
        /// net is a shot on it, leaning to the side it was flicked, and on a gamepad to the side the left stick is pushed.
        /// </summary>
        private static (Vec2 aim, double loft) FlickAim(Sim.Match m, PlayerState me, Vec2 dir, ActionKind kind, double skate)
        {
            var net = RinkGeometry.Net(m.AttackSign(me.Side));
            var from = AI.Decisions.ReleasePoint(me, kind);
            var toNet = net.GoalCentre - from;
            if (m.InAttackingZone(me) && Math.Abs(Skating.AngleBetween(toNet, dir)) < FlickCatch)
                return (At(net, Leaning(toNet, dir) + skate, from), ShotLoft);
            if (Math.Abs(Skating.AngleBetween(dir, toNet)) > 0.6 || Math.Abs(dir.X) < 1e-6) return (dir, ShotLoft);
            var t = (net.GoalCentre.X - from.X) / dir.X;
            if (t <= 0) return (dir, ShotLoft);
            var y = Math.Max(net.GoalCentre.Y - 0.75, Math.Min(net.GoalCentre.Y + 0.75, from.Y + dir.Y * t));
            return ((new Vec2(net.GoalCentre.X, y) - from).Normalized(), ShotLoft);
        }

        /// <summary>
        /// At the net he attacks, always: the spot nearest where he's aiming (inside the posts) if that's near
        /// the net, otherwise leaning to whichever side of the net he's pointing, as seen from the puck.
        /// </summary>
        public static (Vec2 aim, double loft) ShotAim(Sim.Match m, PlayerState me, Vec2? aimAt, Vec2 move, ActionKind kind = ActionKind.WristShot)
        {
            var net = RinkGeometry.Net(m.AttackSign(me.Side));
            // He keeps skating through the windup, so aim from where it will leave his stick.
            var from = AI.Decisions.ReleasePoint(me, kind);
            double lean;
            if (aimAt is Vec2 at && Vec2.Distance(at, net.GoalCentre) < 4) lean = (at.Y - net.GoalCentre.Y) / FullLean;
            else if (aimAt is Vec2 far && Vec2.Distance(far, from) > 0.5) lean = Leaning(net.GoalCentre - from, far - from);
            else lean = move.Y;
            return (At(net, lean, from), ShotLoft);
        }

        /// <summary>Aimed all the way to one side, the shot goes this far off the middle of the net (metres): inside the post, with room for the spread.</summary>
        public const double FullLean = 0.62;
        /// <summary>Pointing this far off the middle of the net (radians) is all the way to one side.</summary>
        public const double LeanAngle = 0.3;
        /// <summary>How much of the way to a post pushing the left stick all the way across aims a flicked shot.</summary>
        public const double SkateLean = 0.8;
        /// <summary>The skill stick pushed this far at a faceoff goes for the puck.</summary>
        public const double DrawPush = 0.7;
        /// <summary>In the attacking zone, a flick within this of the net (radians) is a shot at it.</summary>
        public const double FlickCatch = 1.1;

        /// <summary>How far to one side of the net he's pointing, -1 to 1 (toward +Y is positive), as seen from the puck.</summary>
        private static double Leaning(Vec2 toNet, Vec2 pointing)
        {
            var off = Skating.AngleBetween(toNet, pointing);
            // Turning left moves the spot toward +Y for a team attacking +X, and toward -Y the other way.
            return Math.Max(-1, Math.Min(1, off / LeanAngle)) * (toNet.X >= 0 ? 1 : -1);
        }

        private static Vec2 At(NetGeometry net, double lean, Vec2 from) =>
            (new Vec2(net.GoalCentre.X, net.GoalCentre.Y + Math.Max(-1, Math.Min(1, lean)) * FullLean) - from).Normalized();

        /// <summary>Toward where he's aiming, else where he's skating, else where he faces.</summary>
        private static Vec2 Toward(PlayerState me, Vec2? aimAt, Vec2 move)
        {
            if (aimAt is Vec2 at && Vec2.Distance(at, me.Position) > 0.5) return (at - me.Position).Normalized();
            return move.Length > 0.2 ? move.Normalized() : Vec2.FromAngle(me.Facing);
        }

        /// <summary>Where a pass to him should go: his blade, led by how he's moving.</summary>
        private static Vec2 Lead(PlayerState me, PlayerState q) => q.Blade + q.Velocity * (Vec2.Distance(me.Blade, q.Blade) / 18.0);

        /// <summary>
        /// The teammate a pass goes to: with an aim point, the one nearest it (none if nobody is within
        /// <see cref="PassToSpaceDistance"/>: the pass goes into space); with only a direction, the one the
        /// stick points at (or the nearest). -1 if none.
        /// </summary>
        public static int PassTarget(Sim.Match m, PlayerState me, Vec2? aimAt, Vec2 stick)
        {
            var bestScore = double.MaxValue;
            var best = -1;
            foreach (var q in m.Players)
            {
                if (!q.OnIce || q.Side != me.Side || q.IsGoalie || q.Index == me.Index || q.Changing) continue;
                var lead = Lead(me, q);
                double score;
                if (aimAt is Vec2 at) score = Vec2.Distance(lead, at);
                else
                {
                    var to = lead - me.Blade;
                    score = stick.Length > 0.3 ? Math.Abs(Skating.AngleBetween(stick, to)) * 20 + to.Length * 0.3 : to.Length;
                }
                if (score < bestScore)
                {
                    bestScore = score;
                    best = q.Index;
                }
            }
            return aimAt != null && bestScore > PassToSpaceDistance ? -1 : best;
        }

        /// <summary>A pass to <see cref="PassTarget"/>, or into the space aimed at. The aim's length is its power.</summary>
        public static (ActionKind kind, Vec2 aim, double loft) PassTo(Sim.Match m, PlayerState me, Vec2? aimAt, Vec2 stick, ActionKind kind)
        {
            var to = PassTarget(m, me, aimAt, stick);
            Vec2 from, target;
            if (to >= 0) (from, target) = AI.Decisions.Lead(me, m.Players[to], kind);
            else if (aimAt is Vec2 spot) (from, target) = (AI.Decisions.ReleasePoint(me, kind), spot); // into space
            else return (kind, Vec2.FromAngle(me.Facing) * 0.6, 0);
            var d = target - from;
            var power = AI.Decisions.PassPower(d.Length);
            var lift = kind == ActionKind.SaucerPass ? AI.Decisions.SaucerLoft(me, d.Length, out _, out _) : 0;
            return (kind, d.Normalized() * power, lift);
        }
    }
}
