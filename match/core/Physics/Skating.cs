using System;
using HockeyGM.Match.Contract;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Rink;
using HockeyGM.Match.Sim;

namespace HockeyGM.Match.Physics
{
    /// <summary>
    /// A skater's limits from his ratings and body. Skating sets top speed, acceleration, braking
    /// and how hard he can lean into a turn (so the turn radius grows with speed); backward skating
    /// is slower; energy (drained faster with low endurance) lowers all of them.
    /// </summary>
    public sealed class SkatingLimits
    {
        public double TopSpeed { get; }
        public double Acceleration { get; }
        /// <summary>Hockey-stop deceleration, m/s².</summary>
        public double Braking { get; }
        /// <summary>Most sideways acceleration in a turn, m/s²; radius = v² / this.</summary>
        public double Lean { get; }
        /// <summary>Turn rate at a standstill, rad/s.</summary>
        public double Pivot { get; }
        public double BackwardTopSpeed => TopSpeed * 0.65;
        public double BackwardAcceleration => Acceleration * 0.7;

        public SkatingLimits(PlayerSetup p)
        {
            var s = ActionSpec.Scale(p.Skater?.Skating ?? 50);
            TopSpeed = 7.6 + 2.6 * s;
            Acceleration = 3.4 + 2.6 * s;
            Braking = 6.0 + 4.0 * s;
            Lean = 6.0 + 4.0 * s;
            Pivot = 7.0 + 3.0 * s;
        }

        /// <summary>Everything scales with energy: 80% at empty, 100% fresh.</summary>
        public static double Fatigue(double energy) => 0.8 + 0.2 * Math.Max(0, Math.Min(100, energy)) / 100;

        /// <summary>Turn radius at a speed (metres).</summary>
        public double TurnRadius(double speed, double energy) => speed * speed / (Lean * Fatigue(energy));

        /// <summary>Distance to stop from a speed with a hockey stop.</summary>
        public double StoppingDistance(double speed, double energy) => speed * speed / (2 * Braking * Fatigue(energy));
    }

    public static class Skating
    {
        /// <summary>A knocked-down skater slides to a stop at this rate (m/s²).</summary>
        public const double SlideFriction = 3.0;
        /// <summary>Above this angle between where he's going and where he wants to go, he stops first.</summary>
        public const double StopAngle = 1.75;

        // A person's skater (IntentButtons.Direct) answers the stick: from the owner's playtest, where real
        // momentum meant he went more than 30 degrees off the key held for a third of the time.
        /// <summary>Above this angle he stops and comes back rather than carving round.</summary>
        public const double DirectStopAngle = 2.3;
        /// <summary>Turn rate at any speed, as a share of his standing pivot (so better skaters still cut harder).</summary>
        public const double DirectTurn = 0.38;
        /// <summary>How much harder he digs in to stop.</summary>
        public const double DirectBrake = 1.6;
        /// <summary>The first strides: quicker off the mark up to half his top speed, and the extra fades from there instead of stopping dead.</summary>
        public const double DirectStart = 1.25, DirectStartFades = 0.95;
        /// <summary>A person holding the stick right over means it: his ordinary pace is nearly all he has, where the computer's paces itself (<see cref="Cruise"/>).</summary>
        public const double DirectCruise = 0.94;
        /// <summary>A hard cut costs speed, but never below this (m/s).</summary>
        public const double DirectCutSpeed = 4.0;

        /// <summary>Ordinary skating, at full stick: this share of his top speed, and of his push.</summary>
        public const double Cruise = 0.84, CruisePush = 0.85;
        /// <summary>Done hustling, he glides back down to his ordinary pace this gently (m/s²).</summary>
        public const double EaseOff = 1.2;

        /// <summary>
        /// One tick of skating from the skater's intent. <paramref name="speedScale"/> is 1 normally,
        /// less while carrying the puck or winding up, 0 when down or blocking a shot.
        /// </summary>
        /// <param name="watch">What he turns to face when he's standing still: the puck.</param>
        public static void Step(PlayerState p, double speedScale, double dt, Vec2? watch = null)
        {
            var lim = p.Skating;
            var f = p.Wind;
            var backward = p.Intent.Has(IntentButtons.Backskate);
            var v = p.Velocity;
            var speed = v.Length;
            var want0 = p.Intent.Move.Length;
            var direct = p.Intent.Has(IntentButtons.Direct);
            var person = p.Intent.Has(IntentButtons.Person);
            var easy = !backward && !p.Intent.Has(IntentButtons.Hustle);

            if (p.DownTicks > 0 || speedScale <= 0)
            {
                p.Velocity = speed > SlideFriction * dt ? v * (1 - SlideFriction * dt / speed) : Vec2.Zero;
            }
            else
            {
                var top = (backward && !(p.Can(Skill.Backpedal) && p.Feats.Back < Sim.Match.BackpedalFor) ? lim.BackwardTopSpeed : lim.TopSpeed) * f * speedScale;
                var accel = (backward ? lim.BackwardAcceleration : lim.Acceleration) * f;
                if (direct) accel *= 1 + (DirectStart - 1) * Math.Max(0, Math.Min(1, person ? (DirectStartFades - speed / top) / (DirectStartFades - 0.5) : speed < top * 0.5 ? 1 : 0));
                accel *= p.Push;
                if (p.Has != null)
                {
                    if (speed < top * 0.5) accel *= 1 + Sim.Match.FirstStepEach * p.Level(Skill.FirstStep);
                    if (p.Can(Skill.TwoSpeeds)) (top, accel) = Sim.Match.Hustling(p) ? (top, accel * Sim.Match.BurstPush) : (top * Sim.Match.Crawl, accel);
                }
                if (easy)
                {
                    top *= person ? DirectCruise : Cruise;
                    if (!person) accel *= CruisePush;
                }
                var desired = p.Intent.Move * top;
                var want = desired.Length;
                if (speed < 0.3)
                {
                    // From (nearly) a standstill he can push off any way.
                    p.Velocity = v + (desired - v).ClampLength(accel * dt);
                }
                else
                {
                    var dir = v / speed;
                    var angle = want > 1e-6 ? Math.Abs(AngleBetween(dir, desired / want)) : 0;
                    if (want < 1e-6 || angle > (direct ? DirectStopAngle : StopAngle))
                    {
                        // Stop (or just glide to a stop with no input, more gently).
                        var b = want < 1e-6 ? lim.Braking * f * 0.35 : lim.Braking * f * (direct ? DirectBrake : 1);
                        if (p.Can(Skill.NeverStops)) b *= Sim.Match.NeverStopsBrake;
                        if (p.Feats.Flying) b *= 0.4;
                        var s = Math.Max(0, speed - b * dt);
                        p.Velocity = dir * s;
                    }
                    else
                    {
                        // Turn toward the wanted direction no faster than the lean allows at this speed.
                        var rate = Math.Min(lim.Pivot, lim.Lean * f / speed);
                        if (direct) rate = Math.Max(rate, lim.Pivot * f * DirectTurn);
                        if (p.Can(Skill.NeverStops)) rate *= Sim.Match.NeverStopsTurn;
                        if (p.Feats.Flying) rate *= 0.4;
                        var cuts = angle > 0.2 && speed > 3 && p.Can(Skill.Crossunder);
                        var maxTurn = rate * dt;
                        var heading = TurnToward(v.Angle, desired.Angle, maxTurn);
                        var s = want > speed ? Math.Min(want, speed + accel * dt) : Math.Max(want, speed - (easy && want0 > 0.9 ? EaseOff : lim.Braking * f * 0.5) * dt);
                        // Cutting hard scrubs speed off instead of building it.
                        if (cuts) s = Math.Min(Math.Max(s, top * Sim.Match.CrossunderMost), Math.Max(s, speed + Sim.Match.CrossunderGain * dt));
                        else if (direct && angle > 0.35 && speed > DirectCutSpeed)
                            s = Math.Min(s, Math.Max(DirectCutSpeed, speed - lim.Braking * f * Math.Min(1, angle / (Math.PI / 2)) * dt));
                        p.Velocity = Vec2.FromAngle(heading) * s;
                    }
                }
            }

            p.WallHit = 0;
            if (!direct && p.DownTicks == 0) MindTheBoards(p, lim.Braking * f, dt);
            var next = p.Position + p.Velocity * dt;
            if (!RinkGeometry.Contains(next, p.Radius))
            {
                var n = RinkGeometry.InwardNormal(next);
                next = RinkGeometry.ClampInside(next, p.Radius);
                OffTheBoards(p, n);
            }
            p.Position = next;

            // The body faces the way he's going, or away from it skating backward.
            if (p.Action == ActionKind.Spin) { } // (the match turns him)
            else if (FollowingThrough(p)) { } // his shoulders are still coming round after the shot: he doesn't turn till he's done
            else if (p.DownTicks == 0 && direct && speedScale > 0 && want0 > 0.1)
            {
                // Steered by a person, he turns to where he's told to go, before his feet get there.
                var to = backward ? (-p.Intent.Move).Angle : p.Intent.Move.Angle;
                p.Facing = Normalize(TurnToward(p.Facing, to, lim.Pivot * dt));
            }
            else if (p.DownTicks == 0 && p.Velocity.Length > 0.5)
            {
                var face = backward ? (-p.Velocity).Angle : p.Velocity.Angle;
                p.Facing = Normalize(TurnToward(p.Facing, face, lim.Pivot * dt));
            }
            else if (p.DownTicks == 0 && watch is Vec2 at && want0 < 0.1 && Vec2.Distance(at, p.Position) > 0.5)
                p.Facing = Normalize(TurnToward(p.Facing, (at - p.Position).Angle, lim.Pivot * 0.6 * dt)); // standing still, he turns to watch the puck
            if (p.DownTicks > 0) p.DownTicks--;
            if (p.StumbleTicks > 0) p.StumbleTicks--;
            Settle(p, dt);
        }

        /// <summary>His shot has gone and he's finishing the swing.</summary>
        public static bool FollowingThrough(PlayerState p) => p.ActionLanded && p.DownTicks == 0 && p.Action != ActionKind.None && ActionSpec.Of(p.Action).IsShot;

        /// <summary>A knock wears off.</summary>
        public static void Settle(PlayerState p, double dt)
        {
            p.Rocked = p.Rocked < 0.01 ? 0 : p.Rocked * (1 - dt / Settles);
            if (p.Knock.Kind != KnockKind.None && p.Knock.Ticks < 600) p.Knock.Ticks++;
        }

        /// <summary>How long a man takes to get most of his balance back after a bump, seconds.</summary>
        public const double Settles = 0.55;
        /// <summary>The boards give a little: how much of his speed into them he comes off with, if it was enough to flex them.</summary>
        public const double BoardsGive = 0.18, BoardsFlex = 1.5;

        /// <summary>
        /// Nobody skates flat out into the boards: coming up on them he digs in, so that he gets there no faster than he can take with
        /// his hands. Finishing a check, or already off balance, he doesn't. (A person skates where he likes.)
        /// </summary>
        private static void MindTheBoards(PlayerState p, double braking, double dt)
        {
            if (p.StumbleTicks > 0 || p.Action == ActionKind.BodyCheck) return;
            var room = -RinkGeometry.BoardDistance(p.Position) - p.Radius;
            var net = RinkGeometry.Net(p.Position.X > 0 ? 1 : -1);
            if (net.Near(p.Position, 3))
            {
                // A goal frame's the same.
                var off = Vec2.Distance(net.KeepOut(p.Position, 3, out var way), p.Position); // how far short of three metres off he is
                Slow(p, way, 3 - off - Sim.Match.NetRoom, braking, dt);
            }
            if (room > 6) return;
            var n = RinkGeometry.InwardNormal(p.Position);
            Slow(p, n, room, braking, dt);
        }

        private static void Slow(PlayerState p, Vec2 off, double room, double braking, double dt)
        {
            var into = -Vec2.Dot(p.Velocity, off);
            var most = Math.Sqrt(HandsOn * HandsOn + 2 * 0.8 * braking * Math.Max(0, room));
            if (into > most) p.Velocity += off * Math.Min(into - most, braking * 1.5 * dt);
        }

        /// <summary>How fast into the boards a man is happy to arrive, m/s.</summary>
        public const double HandsOn = 2.2;

        /// <summary>Stop him going through the boards; hard into them, he comes off them again.</summary>
        public static void OffTheBoards(PlayerState p, Vec2 inward)
        {
            var into = -Vec2.Dot(p.Velocity, inward);
            if (into <= 0) return;
            p.WallHit = Math.Max(p.WallHit, into);
            p.Velocity += inward * (into > BoardsFlex ? into * (1 + BoardsGive) : into);
        }

        public static double AngleBetween(Vec2 a, Vec2 b) => DetMath.Atan2(a.X * b.Y - a.Y * b.X, Vec2.Dot(a, b));

        public static double TurnToward(double from, double to, double maxStep)
        {
            var d = Normalize(to - from);
            return from + Math.Max(-maxStep, Math.Min(maxStep, d));
        }

        public static double Normalize(double a)
        {
            while (a > Math.PI) a -= 2 * Math.PI;
            while (a < -Math.PI) a += 2 * Math.PI;
            return a;
        }
    }

    /// <summary>Where the stick blade is: ahead and to the shooting side, by height, following the body with a little lag.</summary>
    public static class Stick
    {
        /// <summary>Fastest the blade moves relative to the body, m/s.</summary>
        public const double BladeSpeed = 14.0;
        /// <summary>How fast a puck is pulled in with the toe of the blade, m/s: about a sixth of a second from out wide to his feet.</summary>
        public const double DragSpeed = 6.0;

        /// <summary>+1 for a left shot (blade on the left of the body), -1 for a right shot.</summary>
        public static int Hand(PlayerSetup p) => p.Shoots == "R" ? -1 : 1;

        /// <summary>Stick reach from the body centre, metres: a 6-foot skater reaches about 1.6 m.</summary>
        public static double Reach(PlayerSetup p) => 1.6 + ((p.HeightIn > 0 ? p.HeightIn : 73) - 73) * 0.02;

        /// <summary>How far to the side of the way he faces he can jab, radians.</summary>
        public const double PokeTurn = 0.9;

        /// <summary>Slower than this (m/s) he sets his feet to shoot; faster, he shoots in stride.</summary>
        public const double SetFeet = 3.0;

        /// <summary>Carrying it at full speed he pushes the puck this much further out in front, in units of reach.</summary>
        public const double PushAhead = 0.12;

        /// <summary>Where the blade rests on the ice, ahead of him and toward his forehand, in units of reach.</summary>
        public const double ReadyAhead = 0.72, ReadySide = 0.42;

        /// <summary>
        /// Carrying the puck his hands don't stop: he moves it from side to side in front of him, wider and quicker with a man
        /// near, and in long single pushes when he's skating hard. <paramref name="busy"/> is 0 with nobody near, 1 with a man on him.
        /// </summary>
        public static double CradleWidth(PlayerState p, double busy)
        {
            var hands = ActionSpec.Scale(p.Ratings?.Handling ?? 50);
            var fast = Math.Min(1, p.Velocity.Length / p.Skating.TopSpeed);
            return (0.10 + 0.07 * hands + 0.05 * busy) * (1 - 0.55 * Math.Max(0, fast - 0.5) * 2 * (1 - busy));
        }

        /// <summary>Side to side and back, times a second.</summary>
        public static double CradleRate(PlayerState p, double busy)
        {
            var hands = ActionSpec.Scale(p.Ratings?.Handling ?? 50);
            var fast = Math.Min(1, p.Velocity.Length / p.Skating.TopSpeed);
            return 0.8 + 0.4 * hands + (0.5 + 0.5 * hands) * busy - 0.35 * fast * (1 - busy);
        }

        /// <summary>He's free to handle it as he likes: nothing else asks for his hands.</summary>
        public static bool Cradling(PlayerState p) => p.Action == ActionKind.None && p.DownTicks == 0 && !p.Intent.Has(IntentButtons.Stick) && !p.Intent.Has(IntentButtons.Shoot) && !p.Intent.Has(IntentButtons.Protect);

        /// <summary>Closest the blade comes to the middle of the body, metres.</summary>
        public const double BodyClearance = 0.35;

        /// <summary>
        /// The skill stick's spot: <paramref name="aim"/> in his own frame (x ahead, y toward the
        /// forehand), in units of reach. The blade goes back past the skates only a little, reaches less
        /// across to the backhand, and never through his body.
        /// </summary>
        public static Vec2 StickSpot(PlayerState p, Vec2 aim)
        {
            var f = Vec2.FromAngle(p.Facing);
            var side = new Vec2(-f.Y, f.X) * p.Hand;
            var a = aim.ClampLength(1);
            var ahead = Math.Max(-0.45, a.X);
            var across = Math.Max(-0.75, a.Y);
            var off = (f * ahead + side * across) * p.Reach;
            var len = off.Length;
            if (len < BodyClearance) off = len > 1e-6 ? off * (BodyClearance / len) : f * BodyClearance;
            return p.Position + off.ClampLength(p.Reach);
        }

        /// <summary>
        /// He reads a puck coming to him: where on its way his blade can meet it (null if it won't come
        /// within reach in the next <paramref name="ahead"/> seconds).
        /// </summary>
        private static Vec2? ComingBy(PlayerState p, Vec2 puck, Vec2 puckVelocity, double ahead)
        {
            var to = puck - p.Position;
            var rel = puckVelocity - p.Velocity;
            if (ahead <= 0 || rel.LengthSquared <= 9) return null;
            var t = -Vec2.Dot(to, rel) / rel.LengthSquared;
            var by = to + rel * t;
            var f = Vec2.FromAngle(p.Facing);
            if (t <= 0 || t >= ahead || by.Length >= (Vec2.Dot(by, f) > -0.2 * by.Length ? p.Reach + 0.2 : p.Reach * 0.8)) return null;
            if (by.Length < BodyClearance) by += new Vec2(-f.Y, f.X) * (p.Hand * BodyClearance);
            return p.Position + by.ClampLength(p.Reach);
        }

        /// <summary>Where the blade wants to be for what he's doing now.</summary>
        public static Vec2 Target(PlayerState p, Vec2? loosePuck = null, bool carrying = false, Vec2 puckVelocity = default, double ahead = 0, Vec2? lane = null)
        {
            var f = Vec2.FromAngle(p.Facing);
            var side = new Vec2(-f.Y, f.X) * p.Hand; // left of the body for a left shot
            var r = p.Reach;
            if (p.DownTicks > 0) return p.Position + side * 0.3 * r;
            var spec = p.Action == ActionKind.None ? null : ActionSpec.Of(p.Action);
            if (spec != null)
            {
                switch (p.Action)
                {
                    case ActionKind.PokeCheck when p.ActionPhase == ActionPhase.Release:
                        // One hand, at full stretch, where he's jabbing (as far round as he can).
                        return p.Position + Grip.Within(p, p.ActionAim, PokeTurn) * (r + 0.6 + Grip.Longer(p));
                    case ActionKind.OneTimer when loosePuck is Vec2 coming && ComingBy(p, coming, puckVelocity, ahead) is Vec2 meet:
                        return meet;
                    case ActionKind.SlapPass when p.ActionPhase == ActionPhase.Windup:
                    case ActionKind.SlapShot when p.ActionPhase == ActionPhase.Windup:
                    case ActionKind.OneTimer when p.ActionPhase == ActionPhase.Windup:
                        return p.Position + f * 0.45 * r + side * 0.5 * r;
                    case ActionKind.Spin:
                        return p.Position + f * 0.55 * r + side * 0.2 * r; // tight in to him
                    case ActionKind.OneHand when p.ActionPhase != ActionPhase.Recovery:
                    case ActionKind.WristShot when p.ActionPhase != ActionPhase.Recovery:
                    case ActionKind.SnapShot when p.ActionPhase != ActionPhase.Recovery:
                    case ActionKind.Backhand when p.ActionPhase != ActionPhase.Recovery:
                    {
                        // He lets it go from where he has it, if that's in front of him and on the right side of his stick.
                        var at_ = p.Blade - p.Position;
                        var (low, high) = p.Action == ActionKind.Backhand ? (-0.75, -0.42) : (0.0, 0.8); // a backhand needs an arm's length
                        var ahead_ = Math.Max(p.Action == ActionKind.WristShot ? 0.55 : 0.4, Math.Min(0.75, Vec2.Dot(at_, f) / r));
                        // Standing, a wrist shot starts from beside his back foot and is swept through; at speed it goes from where he has it.
                        if (p.Action == ActionKind.WristShot && p.ActionPhase == ActionPhase.Windup && p.Velocity.Length < SetFeet)
                            ahead_ = p.ActionTicks < 0.55 * spec.Windup ? 0.1 : 0.65;
                        return p.Position + f * ahead_ * r + side * Math.Max(low, Math.Min(high, Vec2.Dot(at_, side) / r)) * r;
                    }
                    case ActionKind.Backhand:
                    case ActionKind.BackhandPass:
                        return p.Position + f * 0.55 * r - side * 0.2 * r;
                    case ActionKind.ShotBlock when p.ActionPhase != ActionPhase.Recovery:
                        return p.Position + f * 0.5 * r;
                }
            }
            if (spec == null && carrying && p.Intent.Has(IntentButtons.Shoot))
                return p.Position - f * 0.15 * r + side * 0.6 * r; // drawn back, winding up the shot
            if (!carrying && spec == null && p.Intent.Has(IntentButtons.Reach)) return Grip.Spot(p, p.Intent.Aim);
            if (Winding(p, carrying)) return p.Position + f * 0.45 * r + side * 0.5 * r; // the stick goes up; the puck waits where he'll hit it
            if (spec == null && p.Intent.Has(IntentButtons.Stick)) return StickSpot(p, p.Intent.Aim);
            var ready = p.Position + f * ReadyAhead * r + side * ReadySide * r;
            // A loose puck within reach: the blade goes for it (in front of him, not behind).
            if (spec == null && loosePuck is Vec2 puck)
            {
                var to = puck - p.Position;
                if (ComingBy(p, puck, puckVelocity, ahead) is Vec2 meet) return meet;
                if (to.Length < r + 0.2 && Vec2.Dot(to, f) > -0.3 * to.Length) return p.Position + to.ClampLength(r);
            }
            if (spec == null && lane is Vec2 at) return p.Position + Grip.Within(p, at - p.Position, 1.3) * Math.Min(r * 0.95, Math.Max(BodyClearance, Vec2.Distance(at, p.Position) - 0.5));
            // Handling it: across to the backhand side of the puck's middle and back, a touch nearer him at each end.
            if (carrying && Cradling(p) && p.CradleWidth > 0)
                return p.Position + f * ((ReadyAhead + PushAhead * Math.Min(1, p.Velocity.Length / p.Skating.TopSpeed)) * r - 0.25 * p.CradleWidth * Math.Abs(DetMath.Sin(p.Cradle))) + side * (0.28 * r + p.CradleWidth * DetMath.Sin(p.Cradle));
            // Carrying or ready: ahead and to the shooting side.
            return ready;
        }

        /// <param name="loosePuck">A loose puck low enough to play, which a free blade reaches for.</param>
        /// <param name="ahead">How many seconds ahead he reads the puck's way.</param>
        /// <param name="busy">How close a man is on him, 0 to 1 (<see cref="CradleWidth"/>).</param>
        /// <param name="lane">The carried puck he's holding his stick out toward (<see cref="Grip.InTheLane"/>).</param>
        public static void Step(PlayerState p, double dt, Vec2? loosePuck = null, bool carrying = false, Vec2 puckVelocity = default, double ahead = 0, Vec2? lane = null, double busy = 0)
        {
            if (carrying && !p.IsGoalie && Cradling(p))
            {
                p.Cradle = Skating.Normalize(p.Cradle + 2 * Math.PI * CradleRate(p, busy) * dt);
                p.CradleWidth += (CradleWidth(p, busy) - p.CradleWidth) * Math.Min(1, 4 * dt);
            }
            else (p.Cradle, p.CradleWidth) = (0, 0);
            var target = Target(p, loosePuck, carrying, puckVelocity, ahead, lane);
            var before = p.Blade;
            // The blade moves with the body, then catches up to where it should be.
            var carried = p.Blade + p.Velocity * dt;
            p.Blade = carried + (target - carried).ClampLength((Dragging(p, carrying) ? DragSpeed : BladeSpeed * (1 + Sim.Match.HandsEach * p.Level(Skill.QuickHands))) * dt);
            // It can't go through the boards or the netting.
            p.Blade = RinkGeometry.ClampInside(p.Blade, PuckState.Radius);
            if (!p.IsGoalie) p.Blade = RinkGeometry.Net(p.Blade.X > 0 ? 1 : -1).KeepStickOut(p.Blade, PuckState.Radius);
            p.BladeVelocity = (p.Blade - before) / dt - p.Velocity;

            // The drawback: the puck pulled back beside the skates is a shot's windup already done.
            var forward = Vec2.Dot(p.Blade - p.Position, Vec2.FromAngle(p.Facing)) / p.Reach;
            if (Winding(p, carrying) || carrying && p.Action == ActionKind.None && forward < DrawbackLine && !Dragging(p, carrying) && (p.Intent.Has(IntentButtons.Stick) || p.Intent.Has(IntentButtons.Shoot)))
            {
                p.Drawback = Math.Min(MaxDrawback, p.Drawback + 1);
                p.DrawbackGrace = DrawbackGraceTicks;
            }
            else if (p.DrawbackGrace > 0) p.DrawbackGrace--;
            else p.Drawback = 0;
        }

        /// <summary>Is he pulling the puck in with the toe of his blade?</summary>
        public static bool Dragging(PlayerState p, bool carrying) => carrying && p.Action == ActionKind.None && p.DownTicks == 0 && p.Intent.Has(IntentButtons.Toe);

        /// <summary>Is he winding up a slap shot: the skill stick pulled back behind this much of his reach?</summary>
        public static bool Winding(PlayerState p, bool carrying) => carrying && p.Action == ActionKind.None && p.DownTicks == 0 && !p.IsGoalie
            && p.Intent.Has(IntentButtons.Stick) && !p.Intent.Has(IntentButtons.Toe) && !p.Intent.Has(IntentButtons.Shoot) && p.Intent.Aim.X < WindLine;
        public const double WindLine = 0.2;

        /// <summary>The blade counts as drawn back behind this much of his reach ahead of his centre.</summary>
        public const double DrawbackLine = 0.1;
        public const int MaxDrawback = 60;
        /// <summary>A stroke forward has this long to turn the drawback into the shot.</summary>
        public const int DrawbackGraceTicks = 12;
    }
}
