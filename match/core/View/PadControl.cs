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
        /// it. Without it, the skating direction aims, and a shot goes where <see cref="ShotPicker"/> says.
        /// </summary>
        public Vec2? AimAt;
        /// <summary>The skill stick is in use (middle mouse held, or the right stick pushed).</summary>
        public bool StickMode;
        /// <summary>
        /// The skill stick in rink directions, length up to 1. <see cref="Up"/> turns it back into what the thumb did: left and
        /// right are his own left and right, up is ahead of him (<see cref="SkillStick"/>). Only a hit goes the way it points on the ice.
        /// </summary>
        public Vec2 Stick;
        /// <summary>The way that's up on the skill stick, on the ice: away from the camera. Nothing: toward the net he attacks.</summary>
        public Vec2 Up;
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
        /// <summary>Down in front of a shot; with the puck, flip it out or in.</summary>
        public bool Block;
        public bool Backskate;
        /// <summary>Skate all out.</summary>
        public bool Hustle;
        /// <summary>Shield the puck: slower, tighter, harder to poke.</summary>
        public bool Protect;
        /// <summary>Pressed: the skill stick's next pull is a toe drag (<see cref="SkillStick"/>).</summary>
        public bool Toe;
        /// <summary>Ask the AI carrier on your team to pass to you.</summary>
        public bool CallForPuck;
    }

    /// <summary>
    /// Stage 8's controls for one skater, turned into the same <see cref="SkaterIntent"/> the AI
    /// uses, so a person can do nothing the core doesn't allow anyone.
    /// <list type="bullet">
    /// <item>Skill stick, with the puck: side to side handles it, back draws it back, up shoots, whichever way he's facing
    /// (<see cref="SkillStick"/>). Without the puck, a flick is a poke, or a hit where the layout says so. With a pass on its
    /// way it's a one-timer. At a faceoff it goes for the puck and picks the draw in one.</item>
    /// <item>Shoot: hold to draw it back, release to shoot at the spot you're aiming at. The hold is the
    /// windup, so a long hold releases a slap shot at once. Without the puck it's a one-timer.</item>
    /// <item>Poke (or pass, without the puck): a press jabs where you aim. Kept down, he holds his stick out in one hand and it follows
    /// the aim: longer, in the way, and a quick sweep across the puck knocks it loose. Flick the skill stick, or press the
    /// other of the two buttons, to jab again from there. Letting go never passes a puck he won that way. One hand can't catch a hard pass or shoot.</item>
    /// <item>Check: throws a hit. Kept down, with a man against the boards who has the puck, he pins him there.</item>
    /// <item>Block: goes down in front of a shot. With the puck it's a flip: up over everybody, to come down ahead of them.</item>
    /// <item>Pass: to the teammate nearest where you aim (or into the space there); hold for a saucer.</item>
    /// <item>The goalie, while he has the puck: skate, pass and saucer are the same, shoot fires it out the way you're pushing (up the
    /// boards if you aren't), and any of protect, check, poke or block covers it for the whistle.</item>
    /// </list>
    /// </summary>
    public sealed partial class PadControl
    {
        /// <summary>Hold shoot (or keep the puck drawn back) at least this long for a slap shot.</summary>
        public const int SlapHoldTicks = 20;
        /// <summary>Hold pass this long for a saucer pass.</summary>
        public const int SaucerHoldTicks = 15;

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
        private readonly SkillStick _skill = new SkillStick();
        private readonly ShotPicker _picker = new ShotPicker();

        /// <summary>Where the shot he's getting off is aimed, or nothing if he isn't aiming one.</summary>
        public NetSpot? Aim => _picker.On ? _picker.Spot : (NetSpot?)null;

        /// <summary>The last flick's speed (stick lengths a second), for the heads-up display; 0 if none.</summary>
        public double LastFlick { get; private set; }
        /// <summary>How far a shot is wound up, by the button or the stick: 0 not at all, 1 all the way. For the heads-up display.</summary>
        public double Charge => Math.Min(1, Math.Max(_shootHeld / (double)SlapHoldTicks, ActionSpec.Wound(_skill.Back)));

        /// <summary>He has just got his goalie, and is still holding what he pressed as somebody else.</summary>
        private bool _taken, _spent, _flick;
        /// <summary>The way he was pushing the left stick when he got his goalie, until he lets it go or pushes it another way: he was skating somebody else.</summary>
        private Vec2 _was;
        /// <summary>This far round is another way (radians), and this little is let go.</summary>
        public const double AnotherWay = 1.0, LetGo = 0.3;

        private SkaterIntent Keeper(Sim.Match m, PlayerState me, PadState pad)
        {
            var flick = pad.StickMode && pad.Stick.Length > DrawPush;
            var held = flick || pad.Pass || pad.Saucer || pad.Shoot || pad.Protect || pad.Check || pad.Poke || pad.Block;
            if (!_taken) (_taken, _spent, _was) = (true, held, pad.Move);
            if (_was.Length > 0 && (_was.Length < LetGo || pad.Move.Length < LetGo || Math.Abs(Skating.AngleBetween(_was, pad.Move)) > AnotherWay)) _was = Vec2.Zero;
            if (_spent)
            {
                _spent = held;
                (pad.Pass, pad.Saucer, pad.Shoot, pad.Protect, pad.Check, pad.Poke, pad.Block) = (false, false, false, false, false, false, false);
                flick = false;
            }
            var flicked = flick && !_flick;
            _flick = flick;
            var move = pad.Move.ClampLength(1);
            var (action, aim, loft) = (ActionKind.None, Vec2.Zero, 0.0);
            if (pad.Pass) _passHeld++;
            if (!pad.Pass && _prev.Pass) (action, aim, loft) = PassTo(m, me, pad.AimAt, pad.Move, _passHeld >= SaucerHoldTicks ? ActionKind.SaucerPass : ActionKind.ForehandPass);
            else if (Pressed(pad.Saucer, _prev.Saucer)) (action, aim, loft) = PassTo(m, me, pad.AimAt, pad.Move, ActionKind.SaucerPass);
            else if (flicked || Pressed(pad.Shoot, _prev.Shoot))
            {
                // Out: the way he's pointing, else up the boards on the side it's on.
                var up = new Vec2(m.AttackSign(me.Side), 0);
                var way = flicked && Vec2.Dot(pad.Stick, up) > 0 ? pad.Stick : pad.AimAt is Vec2 at ? at - me.Position : move.Length > 0.3 ? move : up + new Vec2(0, me.Position.Y >= 0 ? 0.8 : -0.8);
                (action, aim, loft) = (ActionKind.Dump, way.Normalized(), 0.25);
            }
            if (!pad.Pass) _passHeld = 0;
            var cover = pad.Protect || pad.Check || pad.Poke || pad.Block;
            _prev = pad;
            var skate = _was.Length > 0 ? Vec2.Zero : move;
            var intent = new SkaterIntent(SkaterIntent.Quantize(skate.X), SkaterIntent.Quantize(skate.Y), 0, 0, IntentButtons.Direct | (cover ? IntentButtons.Protect : IntentButtons.None));
            return action != ActionKind.None ? intent.WithAction(action, aim, loft) : intent;
        }

        /// <summary>The stick held right over, one way, for this long (ticks): he's going somewhere, and goes all out without being asked. Not once he's this tired.</summary>
        public const int RunsAfter = 40;
        public const double RunsAbove = 25, RunsPush = 0.92, RunsTurn = 0.45;
        private int _running;
        private Vec2 _way;

        private bool Runs(PlayerState me, Vec2 move)
        {
            if (move.Length < RunsPush || me.DownTicks > 0 || me.Energy < RunsAbove) _running = 0;
            else if (_running++ == 0 || Math.Abs(Skating.AngleBetween(_way, move)) > RunsTurn) (_running, _way) = (1, move);
            else _way = _way * 0.95 + move * 0.05; // (a long curve is still one way)
            return _running > RunsAfter;
        }

        /// <summary>
        /// A fight (<see cref="FightState"/>): the button that calls for the puck says yes. Then the left stick pulls and pushes, back skating's
        /// button (or a check) takes hold of him, shielding's tucks the chin, and the right stick punches: up for one over the top, down for one from
        /// underneath. Shoot and saucer throw the same two.
        /// </summary>
        private SkaterIntent Fight(Sim.Match m, PadState pad)
        {
            var buttons = IntentButtons.Direct | IntentButtons.Person;
            if (pad.CallForPuck) buttons |= IntentButtons.CallForPuck;
            var action = ActionKind.None;
            if (m.Fight.Dropped)
            {
                if (pad.Check || pad.Backskate) buttons |= IntentButtons.Check;
                if (pad.Protect || pad.Block) buttons |= IntentButtons.Protect;
                bool Pushed(PadState s) => s.StickMode && s.Stick.Length > DrawPush;
                var up = pad.Up.Length > 0.1 ? pad.Up : new Vec2(1, 0);
                if (Pushed(pad) && !Pushed(_prev)) action = Vec2.Dot(pad.Stick, up) >= -0.25 * pad.Stick.Length ? ActionKind.Overhand : ActionKind.Uppercut;
                else if (Pressed(pad.Shoot, _prev.Shoot)) action = ActionKind.Overhand;
                else if (Pressed(pad.Saucer, _prev.Saucer) || Pressed(pad.Pass, _prev.Pass) || Pressed(pad.Poke, _prev.Poke)) action = ActionKind.Uppercut;
            }
            _prev = pad;
            var move = pad.Move.ClampLength(1);
            var intent = SkaterIntent.Skate(move, move.Length, buttons);
            return action == ActionKind.None ? intent : intent.WithAction(action, Vec2.Zero);
        }

        public SkaterIntent Produce(Sim.Match m, int player, PadState pad)
        {
            var me = m.Players[player];
            if (me.IsGoalie) return Keeper(m, me, pad);
            if (m.Fight.Has(player)) return Fight(m, pad);
            var hasPuck = m.Puck.Carrier == player;
            var buttons = IntentButtons.Direct | IntentButtons.Person;
            if (pad.Backskate) buttons |= IntentButtons.Backskate;
            if (pad.Hustle || Runs(me, pad.Move)) buttons |= IntentButtons.Hustle;
            if (pad.Protect && hasPuck) buttons |= IntentButtons.Protect;
            if (pad.CallForPuck && !hasPuck) buttons |= IntentButtons.CallForPuck;
            if (pad.Shoot && hasPuck) buttons |= IntentButtons.Shoot;
            if (pad.Check && !hasPuck) buttons |= IntentButtons.Check;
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
                _picker.Step(m, me, pad, false);
                // (Before it's dropped he can ask the other man for a fight.)
                return SkaterIntent.Skate(move, move.Length, go ? IntentButtons.Draw : pad.CallForPuck ? IntentButtons.CallForPuck | IntentButtons.Person : IntentButtons.None);
            }
            var action = ActionKind.None;
            var aim = Vec2.Zero;
            var loft = 0.0;
            if (_cooldown > 0) _cooldown--;

            // The skill stick: where the blade goes, and what the thumb has just asked for.
            var stickAim = Vec2.Zero;
            var up = pad.Up.Length > 0.1 ? pad.Up.Normalized() : new Vec2(m.AttackSign(me.Side), 0);
            var shot = _skill.Read(me, pad.StickMode ? pad.Stick : Vec2.Zero, up, hasPuck, pad.Toe);
            if (pad.StickMode)
            {
                buttons |= IntentButtons.Stick;
                if (_skill.Dragging) buttons |= IntentButtons.Toe;
                stickAim = hasPuck ? _skill.Spot : BodyFrame(me, _skill.Own(me, pad.Stick, up));
                Remember(pad.Stick);
                if (hasPuck)
                {
                    if (shot != ActionKind.None)
                    {
                        // The left stick (or the cursor) aims it, as it does off the button.
                        LastFlick = Rate;
                        action = shot;
                    }
                }
                else if (Incoming(m, me) && (_skill.Pushed || Stroke(out var way, out _) && Vec2.Dot(way, pad.Stick) > 0.4 && Math.Abs(_skill.At.Y) > 0.5))
                {
                    // Swinging at a pass on its way: whichever way he's facing.
                    _swing = SwingWait;
                    _cooldown = FlickCooldown;
                }
                else if (Flick(me, pad, up) is var flick && flick.kind != ActionKind.None) (action, aim) = flick;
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
                }
                else if (!pad.Shoot && _prev.Shoot && hasPuck)
                {
                    action = _shootHeld >= SlapHoldTicks ? ActionKind.SlapShot : ActionKind.WristShot;
                }
            }
            if (!pad.Shoot) _shootHeld = 0;

            // The shot under way, or the one just asked for, goes where he's aiming until the puck leaves the stick. While he aims, the
            // left stick doesn't steer.
            var under = Swinging(me);
            var getting = under || action != ActionKind.None && ActionSpec.Of(action).IsShot;
            var winding = hasPuck ? pad.Shoot || _skill.Back > 0 : _swing > 0 && Incoming(m, me);
            move = _picker.Step(m, me, pad, getting || winding && m.InAttackingZone(me));
            if (under) action = me.Action;
            if (getting) (aim, loft) = ShotPicker.Toward(m, me, _picker.Spot, action);
            if (_swing > 0 && !hasPuck && Incoming(m, me)) buttons |= IntentButtons.Cocked;

            // Pass: fires on release, the hold picks a saucer. Without the puck the pass button pokes.
            if (pad.Pass) _passHeld++;
            if (action == ActionKind.None && !under)
            {
                if (!pad.Pass && _prev.Pass && hasPuck && !_out)
                    (action, aim, loft) = PassTo(m, me, pad.AimAt, pad.Move, _passHeld >= SaucerHoldTicks ? ActionKind.SaucerPass : ActionKind.ForehandPass);
                else if (Pressed(pad.Saucer, _prev.Saucer) && hasPuck) (action, aim, loft) = PassTo(m, me, pad.AimAt, pad.Move, ActionKind.SaucerPass);
                else if (Pressed(pad.Pass, _prev.Pass) && !hasPuck) (action, aim) = (ActionKind.PokeCheck, Toward(me, pad.AimAt, pad.Move));
                else if (Pressed(pad.Check, _prev.Check)) (action, aim) = (ActionKind.BodyCheck, Toward(me, pad.AimAt, pad.Move));
                else if (Pressed(pad.Poke, _prev.Poke)) (action, aim) = (ActionKind.PokeCheck, Toward(me, pad.AimAt, pad.Move));
                else if (Pressed(pad.Lift, _prev.Lift)) (action, aim) = (ActionKind.StickLift, Toward(me, pad.AimAt, pad.Move));
                else if (Pressed(pad.Block, _prev.Block) && hasPuck)
                {
                    // Flipped over everybody, the way he's pointing, or up the ice.
                    var way = pad.AimAt is Vec2 at ? at - me.Position : pad.Move.Length > 0.3 ? pad.Move : new Vec2(m.AttackSign(me.Side), 0);
                    (action, (aim, loft)) = (ActionKind.FlipDump, AI.Decisions.Flip(me, AI.Decisions.FlipSpot(m, me, way)));
                }
                else if (Pressed(pad.Block, _prev.Block)) (action, aim) = (ActionKind.ShotBlock, Toward(me, pad.AimAt, pad.Move));
            }
            if (!pad.Pass) (_passHeld, _out) = (0, false);
            _prev = pad;

            var intent = new SkaterIntent(SkaterIntent.Quantize(move.X), SkaterIntent.Quantize(move.Y), 0, 0, buttons);
            if (action != ActionKind.None) return intent.WithAction(action, aim, loft);
            // No action: with the skill stick, or his stick held out, the aim axes carry the blade's spot.
            return pad.StickMode || (buttons & IntentButtons.Reach) != 0 ? intent.WithAction(ActionKind.None, stickAim) : intent;
        }

        /// <summary>He's in the middle of a shot that hasn't left his stick.</summary>
        public static bool Swinging(PlayerState me) => ActionSpec.Of(me.Action).IsShot && me.DownTicks == 0
            && (me.ActionPhase == ActionPhase.Windup || me.Action == ActionKind.OneTimer && me.ActionPhase == ActionPhase.Release && !me.ActionLanded);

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
            var out_ = to.Normalized() * Math.Min(1, to.Length / (me.Reach + Grip.ExtraReach + Grip.Longer(me)));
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

        /// <summary>How fast the stick has just moved, stick lengths a second.</summary>
        private double Rate => _strokeCount < 2 ? 0 : (_strokes[0] - _strokes[_strokeCount - 1]).Length / ((_strokeCount - 1) * CoreInfo.Dt);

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

        /// <summary>A quick stroke of the stick without the puck: a poke or a hit.</summary>
        private (ActionKind kind, Vec2 aim) Flick(PlayerState me, PadState pad, Vec2 up)
        {
            if (!Stroke(out var dir, out var rate)) return (ActionKind.None, Vec2.Zero);
            var to = _strokes[0];
            var f = Vec2.FromAngle(me.Facing);
            var hit = pad.FlickHits && !pad.Poke;
            // A hit goes out from the middle, any way but behind him. Letting the stick spring back isn't one.
            if (hit && (to.Length < 0.6 || Vec2.Dot(dir, to) < 0.4 || Vec2.Dot(dir, f) < -0.3)) return (ActionKind.None, Vec2.Zero);
            // A poke is his stick's: up is ahead of him. It's a stroke going forward-ish that ends ahead.
            if (!hit) (dir, to) = (_skill.Own(me, dir, up), _skill.Own(me, to, up));
            if (!hit && (Vec2.Dot(dir, f) < 0.2 || Vec2.Dot(to, f) < -0.1)) return (ActionKind.None, Vec2.Zero);
            _cooldown = FlickCooldown;
            LastFlick = rate;
            return (hit ? ActionKind.BodyCheck : ActionKind.PokeCheck, dir);
        }

        /// <summary>The skill stick pushed this far at a faceoff goes for the puck.</summary>
        public const double DrawPush = 0.7;

        /// <summary>Toward where he's aiming, else where he's skating, else where he faces.</summary>
        private static Vec2 Toward(PlayerState me, Vec2? aimAt, Vec2 move)
        {
            if (aimAt is Vec2 at && Vec2.Distance(at, me.Position) > 0.5) return (at - me.Position).Normalized();
            return move.Length > 0.2 ? move.Normalized() : Vec2.FromAngle(me.Facing);
        }

        /// <summary>Where a pass to him should go: his blade, led by how he's moving.</summary>
        private static Vec2 Lead(PlayerState me, PlayerState q) => q.Blade + q.Velocity * (Vec2.Distance(me.Blade, q.Blade) / 18.0);

        /// <summary>
        /// Pushed one way, a pass is for a teammate within this much of it (radians, either side); with nobody there it goes where he's
        /// pointing, into space, as hard as one meant to be met this far off (metres).
        /// </summary>
        public const double PassCone = 0.7, SpacePass = 15;
        /// <summary>What a teammate behind somebody's stick counts for against one with a clear lane: as far off as this (radians).</summary>
        public const double LaneHelp = 0.3;

        /// <summary>
        /// The teammate a pass goes to: with an aim point, the one nearest it (none if nobody is within
        /// <see cref="PassToSpaceDistance"/>: the pass goes into space); with only a direction, the one the stick points at most
        /// nearly, the open one of two (none if nobody is within <see cref="PassCone"/> of it); with neither, the nearest. -1 if none.
        /// </summary>
        public static int PassTarget(Sim.Match m, PlayerState me, Vec2? aimAt, Vec2 stick)
        {
            var bestScore = double.MaxValue;
            var best = -1;
            var pointed = aimAt == null && stick.Length > 0.3;
            foreach (var q in m.Players)
            {
                if (!q.OnIce || q.Side != me.Side || q.IsGoalie || q.Index == me.Index || q.Changing) continue;
                var lead = Lead(me, q);
                double score;
                if (aimAt is Vec2 at) score = Vec2.Distance(lead, at);
                else if (pointed)
                {
                    var to = lead - me.Blade;
                    var off = Math.Abs(Skating.AngleBetween(stick, to));
                    if (off > PassCone) continue;
                    score = off + to.Length * 0.01 + LaneHelp * (1 - AI.Decisions.LaneOdds(m, me.Side, me.Blade, lead, standing: 0));
                }
                else score = Vec2.Distance(lead, me.Blade);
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
            else
            {
                from = AI.Decisions.ReleasePoint(me, kind);
                if (aimAt is Vec2 spot) target = spot;
                else if (stick.Length > 0.3) target = from + stick.Normalized() * SpacePass;
                else return (kind, Vec2.FromAngle(me.Facing) * 0.6, 0);
            }
            var d = target - from;
            var power = AI.Decisions.PassPower(d.Length);
            var lift = kind == ActionKind.SaucerPass ? AI.Decisions.SaucerLoft(me, d.Length, out _, out _) : 0;
            return (kind, d.Normalized() * power, lift);
        }
    }
}
