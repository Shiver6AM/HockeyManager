using System;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Physics;
using HockeyGM.Match.Rink;

namespace HockeyGM.Match.Sim
{
    /// <summary>
    /// The goalie's body (stages 15.9 and 15.13). Nobody decides beforehand whether a shot goes in. He picks a stance and
    /// moves on his edges with real pushes and stops, and once pushed he's going where he pushed. A shot he sees after a
    /// moment, and reads a little wrong; his ratings are how soon and how wrong. Then he gets a hand, a leg or his body
    /// there in time or he doesn't, and the puck hits him or it doesn't. Afterwards he has to catch it, swallow it, cover
    /// it, or gather his legs, get up and go again, and until he has, that part of the net is open.
    /// </summary>
    public sealed partial class Match
    {
        // ------------------------------------------------------------------ moving

        /// <summary>Speed (m/s) and push (m/s²) of short side steps: square, with no glide.</summary>
        public const double ShuffleSpeed = 2.15, ShufflePush = 13;
        /// <summary>A move at least this long (metres) is a T-push.</summary>
        public const double PushFrom = 0.38;
        /// <summary>How hard he stops on his edges, and how his pads slow on the ice.</summary>
        public const double EdgeStop = 13, PadDrag = 1.8;
        /// <summary>Ticks from his knees to his feet: the slowest, and what the best reflexes take off.</summary>
        public const int GetUpTicks = 44, GetUpQuick = 18;
        /// <summary>Seconds to drop into a stance from his feet.</summary>
        public const double DropTime = 0.18;
        /// <summary>He's at the post once he's this near his place there.</summary>
        private const double AtPost = 0.45;

        /// <summary>Sliding on his pads he can only dig in a skate to stop.</summary>
        public const double PadStop = 6;
        /// <summary>Ticks to gather a leg he has kicked all the way out, or himself after throwing himself across: the slowest, and what the best reflexes take off.</summary>
        public const int GatherTicks = 40, GatherQuick = 16;

        /// <summary>
        /// The post he belongs at with the puck there: +1 with it on his left when he faces out, -1 on his right. With the puck
        /// behind the middle of the net he stays at the one he's on until it has clearly gone to the other side.
        /// </summary>
        private static int PostFor(PlayerState g, NetGeometry net, Vec2 puck)
        {
            var k = g.Keeper;
            if (k.Side != 0 && Math.Abs(puck.Y) < 0.45) return k.Side;
            if (Math.Abs(puck.Y) < 0.3) puck = g.Position;
            return (puck.Y > 0 ? 1 : -1) * -net.Sign;
        }

        private static Vec2 PostAt(NetGeometry net, int side) => side * -net.Sign > 0 ? net.LeftPost : net.RightPost;

        /// <summary>The stance the play calls for: at a post for pucks beside and behind the net, down for a scramble, otherwise on his feet.</summary>
        private GoalieStance Wanted(PlayerState g, NetGeometry net)
        {
            var k = g.Keeper;
            var puck = Puck.Position.XY;
            var d = puck - net.GoalCentre;
            var u = Vec2.Dot(d, net.Facing);
            // He stays sealed if he's on the post already; otherwise he drops when he sees it's low (PlayShot).
            if (Coming(g)) return k.Stance;
            var theirs = Puck.Carrier >= 0 ? _players[Puck.Carrier].Side != g.Side : NearestOpponent(g, puck) < 3.5;
            if (!theirs) return GoalieStance.Stand;
            var far = Vec2.Distance(puck, PostAt(net, PostFor(g, net, g.Track)));
            var angle = DetMath.Atan2(Math.Abs(d.Y), Math.Max(0.01, u));
            if (u < 0.35 || angle > 1.31)
            {
                var stay = k.Stance == GoalieStance.Rvh ? 0.6 : 0;
                if (far < 3.0 + stay) return GoalieStance.Rvh;
                return u > 0 && far < 7 && Puck.Carrier >= 0 ? GoalieStance.Vh : GoalieStance.Stand;
            }
            var off = Vec2.Distance(puck, g.Position);
            if (k.Guess == 1) return GoalieStance.Butterfly; // he has committed to the shot he saw coming
            if (Puck.Carrier < 0 && off < 2.2 && Puck.Position.Z < 0.6 && Puck.Velocity.XY.Length < 14) return GoalieStance.Butterfly;
            // Already down with the puck in tight: up is the wrong way to go.
            if (k.Stance == GoalieStance.Butterfly && off < 2.6) return GoalieStance.Butterfly;
            return GoalieStance.Stand;
        }

        private double NearestOpponent(PlayerState g, Vec2 to)
        {
            var best = double.MaxValue;
            foreach (var q in _players)
                if (q.OnIce && !q.IsGoalie && q.Side != g.Side && q.DownTicks == 0) best = Math.Min(best, Vec2.Distance(q.Position, to));
            return best;
        }

        /// <summary>Into the stance he wants: dropping is quick, getting back up isn't.</summary>
        private void SetStance(PlayerState g, NetGeometry net, GoalieStance want, double reflex, double? within)
        {
            ref var k = ref g.Keeper;
            k.StanceTicks++;
            if (k.PushWait > 0) k.PushWait--;
            if (k.Sprawl > 0 && k.Down > 0.3)
            {
                // Stretched out: no getting up, no new stance, until he has his legs back under him.
                k.Down = Math.Min(1, k.Down + CoreInfo.Dt / DropTime);
                return;
            }
            if (k.Recover > 0)
            {
                // One leg and then the other. A shot he can still get down for sends him straight back.
                var drop = Coming(g) && want == GoalieStance.Butterfly;
                if (!drop)
                {
                    k.Move = GoalieMove.Recover;
                    k.Down = Math.Max(0, k.Down - k.Down / k.Recover);
                    if (--k.Recover == 0) (k.Stance, k.Side, k.Down, k.StanceTicks) = (GoalieStance.Stand, 0, 0, 0);
                    return;
                }
                k.Recover = 0;
            }
            var side = PostFor(g, net, g.Track);
            var post = want == GoalieStance.Rvh || want == GoalieStance.Vh;
            // He gets to the post first, then seals it.
            if (post && Vec2.Distance(g.Position, PostSpot(net, side)) > AtPost) want = k.Stance == GoalieStance.Stand ? GoalieStance.Stand : GoalieStance.Butterfly;
            if (want != k.Stance || (post && side != k.Side))
            {
                if (want == GoalieStance.Stand)
                {
                    if (k.StanceTicks < 16) return;
                    k.Recover = Math.Max(1, (int)((GetUpTicks - GetUpQuick * reflex) * k.Down));
                    return;
                }
                (k.Stance, k.Side, k.StanceTicks) = (want, want == GoalieStance.Butterfly ? 0 : side, 0);
            }
            if (k.Stance != GoalieStance.Stand)
            {
                var rate = 1 / DropTime;
                // Dropping for a shot he goes as fast as he can fall, and that's all.
                if (within != null) rate *= 1.25 + 0.35 * reflex;
                k.Down = Math.Min(1, k.Down + rate * CoreInfo.Dt);
            }
        }

        private static Vec2 PostSpot(NetGeometry net, int side) =>
            net.GoalCentre + net.Facing * GoalieGear.PostOut + new Vec2(0, side * -net.Sign * (NetGeometry.MouthWidth / 2 - GoalieGear.PostIn));

        /// <summary>
        /// To his spot on his edges: shuffles when it's near, a T-push when it isn't, slides when he's down. He has to build
        /// speed and has to stop, and a push he has started he sees through, wherever the puck has gone since.
        /// </summary>
        private void MoveGoalie(PlayerState g, NetGeometry net, Vec2 target, double reflex)
        {
            ref var k = ref g.Keeper;
            if (k.Committed > 0)
            {
                k.Committed--;
                target = k.PushTo;
            }
            var to = target - g.Position;
            var d = to.Length;
            var way = d > 1e-6 ? to / d : Vec2.Zero;
            var v = g.Velocity;
            var f = Vec2.FromAngle(g.Facing);
            if (k.Lunge != 0)
            {
                // Throwing himself at it, off whichever leg he has under him.
                var left = new Vec2(-f.Y, f.X);
                var now = Vec2.Dot(v, left);
                var push = k.Down > 0.5 ? 16 : 24;
                v += left * Math.Max(-push * CoreInfo.Dt, Math.Min(push * CoreInfo.Dt, k.Lunge - now));
                k.Move = k.Down > 0.5 ? GoalieMove.Slide : GoalieMove.Push;
                k.PushWait = Math.Max(k.PushWait, 18);
            }
            else if (k.Sprawl > 0) v = Slow(v, k.Down > 0.5 ? PadDrag * 1.6 : EdgeStop * 0.6);
            else if (k.Recover > 0) v = Slow(v, EdgeStop * 0.5);
            else if (k.Stance != GoalieStance.Stand)
            {
                // Down: one push off the back leg's inside edge, then he glides on his pads until he digs in.
                if (k.PushWait == 0 && d > 0.22 && k.Down > 0.7)
                {
                    v = way * Math.Min(3.0 + 1.9 * reflex, Math.Sqrt(2 * PadDrag * d) + 0.7);
                    k.PushWait = (int)(28 - 9 * reflex);
                    k.Move = GoalieMove.Slide;
                }
                else v = Slow(v, d < 0.08 || Vec2.Dot(v, to) <= 0 ? PadStop : PadDrag);
                if (v.Length < 0.2) k.Move = GoalieMove.Set;
            }
            else
            {
                var far = d > (k.Move == GoalieMove.Push ? 0.12 : PushFrom);
                if (far && k.Move != GoalieMove.Push && d > 0.8)
                {
                    // A hard push across: a good goalie keeps it short enough to change his mind.
                    k.PushTo = target;
                    k.Committed = (int)Math.Min(24 - 10 * reflex, 8 + 10 * d);
                }
                k.Move = d < 0.05 && v.Length < 0.3 ? GoalieMove.Set : far ? GoalieMove.Push : GoalieMove.Shuffle;
                var top = far ? 3.8 + 2.0 * reflex : ShuffleSpeed + 0.6 * reflex;
                var push = far ? 19 + 7 * reflex : ShufflePush;
                var wish = way * Math.Min(top, Math.Sqrt(2 * EdgeStop * 0.8 * d));
                if (d < 0.03) wish = Vec2.Zero;
                var change = wish - v;
                v += change.ClampLength((wish.LengthSquared < v.LengthSquared ? EdgeStop : push) * CoreInfo.Dt);
            }
            if (k.Sprawl > 0 && k.Lunge == 0) k.Sprawl--;
            g.Velocity = v.ClampLength(GoalieTop);
            g.Position += g.Velocity * CoreInfo.Dt;
            KeepInFront(g, net);
        }

        /// <summary>The fastest a goalie gets across, throwing himself at one off a push (m/s).</summary>
        public const double GoalieTop = 6.5;

        private static Vec2 Slow(Vec2 v, double by)
        {
            var s = v.Length;
            return s <= by * CoreInfo.Dt ? Vec2.Zero : v * (1 - by * CoreInfo.Dt / s);
        }

        /// <summary>He doesn't back into his own net.</summary>
        private static void KeepInFront(PlayerState g, NetGeometry net)
        {
            var u = Vec2.Dot(g.Position - net.GoalCentre, net.Facing);
            if (u < 0.2 && u > -0.6 && Math.Abs(g.Position.Y) < NetGeometry.MouthWidth / 2 + 0.1) g.Position += net.Facing * Math.Min(0.05, 0.2 - u);
        }

        /// <summary>The furthest he turns from straight out of his net while he's in it.</summary>
        public const double MostTurn = 1.22;
        /// <summary>With the puck behind the net he's only turned this far toward the post it's at; the rest he does with his head.</summary>
        public const double PostTurn = 0.30;

        /// <summary>
        /// He turns to stay square to what he's following, quicker on his feet; on a post he's turned to the corner. He never
        /// turns his back on the ice: with the puck behind the goal line he's against the post, facing out, and looks over his shoulder.
        /// </summary>
        private void TurnGoalie(PlayerState g, NetGeometry net)
        {
            var k = g.Keeper;
            var most = (k.Stance == GoalieStance.Stand ? 9 : 5) * CoreInfo.Dt;
            var now = Skating.Normalize(g.Facing - net.Facing.Angle);
            g.Facing = Skating.Normalize(net.Facing.Angle + now + Math.Max(-most, Math.Min(most, Turned(g, net) - now)));
        }

        /// <summary>How far from straight out he wants to be turned.</summary>
        private static double Turned(PlayerState g, NetGeometry net)
        {
            var k = g.Keeper;
            if (k.Stance == GoalieStance.Rvh) return k.Side * GoalieGear.RvhTurn;
            if (k.Stance == GoalieStance.Vh) return k.Side * GoalieGear.VhTurn;
            var out_ = Vec2.Dot(g.Track - net.GoalCentre, net.Facing);
            var behind = PostFor(g, net, g.Track) * PostTurn;
            if (out_ < 0) return behind;
            var look = g.Track - g.Position;
            var square = look.LengthSquared > 0.01 ? Math.Max(-MostTurn, Math.Min(MostTurn, Skating.Normalize(look.Angle - net.Facing.Angle))) : 0;
            return out_ < 0.6 ? behind + (square - behind) * out_ / 0.6 : square;
        }

        // ------------------------------------------------------------------ getting to a shot

        /// <summary>How far in front of him his gear meets the puck.</summary>
        private const double MeetAhead = 0.32;
        /// <summary>How far out he can get a hand or a pad without moving his body.</summary>
        private const double HandReach = 0.80, PadReach = 1.02;

        /// <summary>Where the puck will cross his front (to his left, up) and in how many seconds; null if it isn't coming.</summary>
        private (double Y, double Z, double T)? Crossing(PlayerState g)
        {
            var at = GoalieGear.In(g, Puck.Position);
            var f = Vec2.FromAngle(g.Facing);
            var on = Puck.Velocity.XY;
            var ahead = Vec2.Dot(on, f);
            if (ahead > -1) return null;
            var t = Math.Max(0, (at.X - MeetAhead) / -ahead);
            var z = at.Z + Puck.Velocity.Z * t - PuckPhysics.Gravity / 2 * t * t;
            return (at.Y + Vec2.Dot(on, new Vec2(-f.Y, f.X)) * t, Math.Max(0, at.Z <= 0 && Puck.Velocity.Z <= 0 ? 0 : z), t);
        }

        /// <summary>The piece of gear for a puck crossing there: his chest for one at him, pads along the ice, a hand for the rest.</summary>
        private static SaveKind SaveFor(double y, double z)
        {
            var a = Math.Abs(y);
            if (z < 0.34) return a < 0.10 ? SaveKind.Stick : a < 0.58 ? SaveKind.Butterfly : SaveKind.Pad;
            if (a < 0.26 && z < 1.4) return SaveKind.Body;
            return y > 0 ? SaveKind.Glove : SaveKind.Blocker;
        }

        /// <summary>Seconds before he moves for a shot he sees clean: the slowest, and what the best reflexes take off.</summary>
        public const double ReactSlow = 0.120, ReactQuick = 0.08;
        /// <summary>How far off he first reads where it's going (metres): the worst, and what the best positioning takes off.</summary>
        public const double MisreadMost = 0.23, MisreadLess = 0.15;
        /// <summary>What each body in his eyes, and being on the move, add to how long he takes and how far off he reads it. This is what a power play is after: he stops most of what he sees clean.</summary>
        public const double ScreenSlows = 1.0, ScreenFools = 1.3, MovingSlows = 0.6, MovingFools = 0.8;
        /// <summary>Three a side there's room to pick a spot, and he's facing it alone.</summary>
        public const double OpenIceSlows = 1.25, OpenIceFools = 1.7;
        /// <summary>His first read is this far put right each this many seconds he sees it.</summary>
        public const double ReadTime = 0.16;

        /// <summary>
        /// What he makes of a shot: how soon he moves, and how far off his first read of it is. Bodies in front of him, a puck
        /// that has just changed direction, and being on the move himself all cost him.
        /// </summary>
        private (double React, double Y, double Z) ReadShot(PlayerState p, PlayerState g, double blur)
        {
            var net = NetAttackedBy(p.Side);
            var nerves = Nerves(g);
            var reflex = ActionSpec.Scale((g.Setup.Goalie?.Reflexes ?? 60) - nerves) * ((_marks & ShotMarks.HisSpot) != 0 && !Shot.Tipped ? 0.5 : 1);
            var reads = ActionSpec.Scale((g.Setup.Goalie?.Positioning ?? 60) - nerves);
            var hides = p.Can(Skill.ThroughTraffic) ? 2 : 1;
            var screens = Math.Min(2 * hides, hides * Screens(Puck.Position.XY, net, p));
            var moving = Math.Min(1, g.Velocity.Length / 3);
            var react = (ReactSlow - ReactQuick * reflex) * (1 + ScreenSlows * screens + MovingSlows * moving);
            var off = (MisreadMost - MisreadLess * reads) * blur * (1 + ScreenFools * screens + MovingFools * moving) * Setup.Rules.Sliders.Scoring;
            off *= 0.85 + 0.3 * ActionSpec.Scale(p.Ratings?.Shooting ?? 50); // a good release hides where it's going
            off *= 1 + (p.Side == Side.Home ? 1 : -1) * HomeRead * Setup.Rules.Sliders.HomeIce;
            if (!InShootout && SkatersFor(p.Side) > SkatersFor(g.Side)) off *= Within(Setup.Rules.Sliders.PowerPlay, 0);
            // Alone in a shootout the shooter has his move and picks his moment.
            // A big windup gives it away, if he can see it.
            if (screens == 0 && blur <= 1) react *= p.Action == ActionKind.SlapShot ? 0.6 : p.Action == ActionKind.OneTimer ? 0.9 : 0.8;
            if (InShootout) (react, off) = (react * 1.25, off * 1.6);
            else if (IsOvertime && SkatersFor(p.Side) == 3 && SkatersFor(g.Side) == 3) (react, off) = (react * OpenIceSlows, off * OpenIceFools);
            if (_skilled.Length > 0) Disguise(p, ref react, ref off);
            return (react, off * Spread(), off * 0.8 * Spread());
        }

        /// <summary>A bell-shaped number, mostly within one of nothing and never past three.</summary>
        private double Spread() => (_rng.Next() + _rng.Next() + _rng.Next() - 1.5) * 2;

        /// <summary>
        /// His hands and legs for the shot coming at him, once he has seen it, to where he thinks it's going, as fast as they
        /// go. Returns the seconds he has if he has to get down for it.
        /// </summary>
        private double? PlayShot(PlayerState g, double reflex)
        {
            ref var k = ref g.Keeper;
            var (glove, blocker) = GoalieGear.Hands(k.Stance, k.Side);
            var kick = k.Sprawl > 6 ? k.Kick : 0; // the leg stays out there until he gathers it
            var quick = 3.5;
            double? drop = null;
            k.Lunge = 0;
            var shot = Shot.Active && Shot.OnNet && Shot.Side != g.Side;
            if ((shot || Loose(g)) && Crossing(g) is (double, double, double) c)
            {
                var (y, z, t) = c;
                // Nobody shot it: a puck off a skate, a rebound or a pass through his crease. He only has his eyes for that.
                var seen = shot ? (Tick - Shot.ReadFrom) * CoreInfo.Dt - Shot.React : Puck.LooseTicks * CoreInfo.Dt - ReactSlow;
                if (seen > 0)
                {
                    var still = shot ? DetMath.Exp(-seen / ReadTime) : 0;
                    y += Shot.MisreadY * still;
                    z = Math.Max(0, z + Shot.MisreadZ * still);
                    var a = Math.Abs(y);
                    var way = Math.Sign(y);
                    var how = SaveFor(y, z);
                    if (shot) Shot.Save = how;
                    var sealed_ = k.Stance == GoalieStance.Rvh || k.Stance == GoalieStance.Vh;
                    if (z < 0.62 && !sealed_) drop = t;
                    var reach = how == SaveKind.Glove || how == SaveKind.Blocker ? HandReach : PadReach;
                    var there = new Vec3(MeetAhead, way * Math.Min(a, reach), z);
                    if (how == SaveKind.Glove) (glove, quick) = (there, 5.0 + 3.0 * reflex);
                    else if (how == SaveKind.Blocker) (blocker, quick) = (there, 5.0 + 3.0 * reflex);
                    else if (how == SaveKind.Pad && !sealed_) kick = way * Math.Min(0.45, a - 0.50);
                    // Further than his hand or leg goes he pushes his whole body at it, and pays for that afterwards.
                    if (shot && a > reach - 0.15 && k.Sprawl == 0 || k.Move == GoalieMove.Push && a > 0.45) k.Lunge = way * (2.8 + 1.7 * reflex);
                    var stretched = Math.Max(Math.Abs(k.Kick) / 0.45, a > reach ? 1 : 0) * (drop != null || k.Down > 0.5 ? 1 : 0.5);
                    if (stretched > 0.3 && (shot || t < 0.15)) k.Sprawl = Math.Max(k.Sprawl, (int)((GatherTicks - GatherQuick * reflex) * Math.Min(1, stretched)));
                }
            }
            else if (k.Hold == HoldKind.Body) (glove, blocker) = (new Vec3(0.34, 0.12, 0.42), new Vec3(0.34, -0.12, 0.36));
            else if (k.Hold == HoldKind.Glove) glove = new Vec3(0.36, 0.34, k.Down > 0.5 ? 0.60 : 0.90);
            else if (k.Hold == HoldKind.Cover) (glove, quick) = (new Vec3(k.Glove.X, k.Glove.Y, 0.06), 6);
            else if (k.Cover > 0)
            {
                var at = GoalieGear.In(g, Puck.Position);
                (glove, quick) = (new Vec3(at.X, at.Y, 0.07), 4.5 + 3 * reflex);
            }
            k.Glove = Toward(k.Glove, glove, quick);
            k.Blocker = Toward(k.Blocker, blocker, quick);
            var leg = (kick != 0 ? 4 + 2.5 * reflex : 2.2) * CoreInfo.Dt;
            k.Kick += Math.Max(-leg, Math.Min(leg, kick - k.Kick));
            return drop;
        }

        /// <summary>Something is on its way into his net, shot or not.</summary>
        private bool Coming(PlayerState g) => (Shot.Active && Shot.OnNet && Shot.Side != g.Side) || Loose(g);

        /// <summary>A loose puck nobody shot is on its way into his net.</summary>
        private bool Loose(PlayerState g)
        {
            if (Puck.Carrier >= 0 || Puck.InNet || Puck.ReleasedBy == g.Index) return false;
            var net = RinkGeometry.Net(-AttackSign(g.Side));
            var out_ = Vec2.Dot(Puck.Position.XY - net.GoalCentre, net.Facing);
            var into = -Vec2.Dot(Puck.Velocity.XY, net.Facing);
            if (out_ < 0 || out_ > 8 || into < 6) return false;
            return Math.Abs(Puck.Position.Y + Puck.Velocity.Y * (out_ / into)) < NetGeometry.MouthWidth / 2 + 0.2;
        }

        /// <summary>The man on the other side about to hit a pass first time, if there is one.</summary>
        private PlayerState? Swinging(PlayerState g)
        {
            foreach (var q in _players)
                if (q.OnIce && !q.IsGoalie && q.Side != g.Side && q.Action == ActionKind.OneTimer && q.ActionPhase != ActionPhase.Recovery && Vec2.Distance(q.Blade, Puck.Position.XY) < 5) return q;
            return null;
        }

        /// <summary>From this near, he can't wait to see a shot: he has to go down with it as it comes off the stick.</summary>
        public const double BlockFrom = 7.5;

        /// <summary>
        /// A man winding up in close: does he drop with it, or wait and see? The better he reads the game, the likelier he
        /// waits for one that isn't coming. Down for a fake, he's down.
        /// </summary>
        private void ReadWindup(PlayerState g, NetGeometry net)
        {
            if (_skilled.Length > 0 && Bites(g, net)) return;
            ref var k = ref g.Keeper;
            var c = Puck.Carrier >= 0 ? _players[Puck.Carrier] : Swinging(g);
            var up = c != null && c.Side != g.Side && !c.IsGoalie
                && (c.Drawback > 8 || (c.Action != ActionKind.None && (ActionSpec.Of(c.Action).IsShot || c.Action == ActionKind.SlapPass) && c.ActionPhase != ActionPhase.Recovery));
            var out_ = Vec2.Dot(Puck.Position.XY - net.GoalCentre, net.Facing);
            if (!up || out_ < 0.5 || Vec2.Distance(Puck.Position.XY, net.GoalCentre) > BlockFrom)
            {
                if (!Shot.Active && k.Guess != -1 && (c == null || !up)) k.Guess = -1;
                return;
            }
            if (c is { Has: not null } && k.Guess != 1 && Freezes(g, c)) k.Guess = 1;
            if (k.Guess >= 0) return;
            var real = c!.Action != ActionKind.None;
            var reads = ActionSpec.Scale((g.Setup.Goalie?.Positioning ?? 60) - Nerves(g));
            k.Guess = _rng.Chance(real ? 0.9 : 0.55 - 0.45 * reads) ? 1 : 0;
        }

        private static Vec3 Toward(Vec3 a, Vec3 b, double speed)
        {
            var d = b - a;
            var len = d.Length;
            var by = speed * CoreInfo.Dt;
            return len <= by ? b : a + d * (by / len);
        }

        // ------------------------------------------------------------------ what happens when it hits him

        /// <summary>The gear in the way this tick: both goalies', but not for his own clearance.</summary>
        private int SetGear()
        {
            var n = 0;
            foreach (var t in new[] { Home, Away })
            {
                var g = _players[t.Goalie];
                if (!g.OnIce || g.Index == Puck.ReleasedBy) continue;
                if (Vec2.Distance(g.Position, Puck.Position.XY) > 3) continue;
                n = GoalieGear.Plates(g, _gear, n);
            }
            return n;
        }

        private readonly GearPlate[] _gear = new GearPlate[2 * GoalieGear.MaxPlates];

        /// <summary>The puck has come off his gear: a save if it was a shot on net, and he keeps hold of it if he can.</summary>
        private void OffTheGoalie(in GearPlate plate, double into)
        {
            var g = _players[plate.Player];
            Puck.LastTouch = g.Index;
            var kind = plate.Part switch
            {
                GearPart.Glove => SaveKind.Glove,
                GearPart.Blocker => SaveKind.Blocker,
                GearPart.Stick => SaveKind.Stick,
                GearPart.Pad => Shot.Save == SaveKind.Pad ? SaveKind.Pad : SaveKind.Butterfly,
                _ => SaveKind.Body,
            };
            var heavy = Shot.Active && Shot.Side != g.Side && TooHeavy;
            if (Shot.Active && Shot.Side != g.Side && (_marks & ShotMarks.Slap) != 0 && _players[Shot.Shooter].Can(Skill.Cannon))
            {
                g.Velocity += RinkGeometry.Net(-AttackSign(g.Side)).Facing * -2.2; // back into his net
                g.Keeper.Recover = Math.Max(g.Keeper.Recover, 40);
            }
            if (Shot.Active && Shot.OnNet && Shot.Side != g.Side) BookSave(g, kind);
            if (OffThePad(g, plate)) return;
            if (heavy) return; // nobody holds that one
            var gr = g.Setup.Goalie;
            var spot = GoalieGear.In(g, Puck.Position);
            if (plate.Part == GearPart.Glove && into > 2)
            {
                // Into the pocket: nearly always his. A hard one can pop out.
                if (_rng.Chance(0.93 - 0.012 * Math.Max(0, into - 18) + 0.06 * ActionSpec.Scale(gr?.Reflexes ?? 60))) TakeHold(g, HoldKind.Glove);
            }
            else if (plate.Part == GearPart.Body && into > 3)
            {
                // Square in the chest he folds over it; off the shoulder or the ribs it gets away.
                var square = 1 - Math.Min(1, Math.Abs(spot.Y) / 0.30);
                if (_rng.Chance((0.30 + 0.45 * ActionSpec.Scale(gr?.Rebounds ?? 60)) * (0.35 + square))) TakeHold(g, HoldKind.Body);
            }
        }

        private void TakeHold(PlayerState g, HoldKind how)
        {
            var at = Puck.Position;
            TakePuck(g);
            Puck.Position = at; // it goes where he takes it from here (Carry)
            g.Keeper.Hold = how;
            _froze = true;
        }

        /// <summary>The shot is stopped: on the sheet it goes. Where the puck goes is up to what it hit.</summary>
        private void BookSave(PlayerState g, SaveKind how)
        {
            var shooter = _players[Shot.Shooter];
            if (!InShootout)
            {
                Team(Shot.Side).Shots++;
                shooter.ShotsOnGoal++;
                g.ShotsAgainst++;
            }
            Shot.Save = how;
            Shot.Active = false;
            _lastSave = Tick;
            Emit("shot", Shot.Side, shooter.Id, g.Id, rebound: Shot.Rebound, at: Shot.From);
            HurtBySave(g);
            // A save isn't possession: the shooter still gets an assist on a rebound goal.
            Puck.LastTouch = g.Index;
        }

        // ------------------------------------------------------------------ covering it

        /// <summary>A loose puck this near, this slow, with one of theirs this near it, he covers.</summary>
        public const double CoverReach = 1.15, CoverSpeed = 6, CoverPressure = 4.5;

        /// <summary>A loose puck at his feet with someone coming: the glove goes down on it, if it's still there when it lands.</summary>
        private void TryCover(PlayerState g, NetGeometry net, double reflex)
        {
            ref var k = ref g.Keeper;
            var at = GoalieGear.In(g, Puck.Position);
            var slow = (Puck.Velocity.XY - g.Velocity).Length;
            var can = Puck.Carrier < 0 && !Puck.InNet && !InShootout && !TooHeavy && Puck.ReleasedBy != g.Index && !(Shot.Active && Shot.OnNet)
                && Puck.Position.Z < 0.15 && slow < CoverSpeed && at.XY.Length < CoverReach && at.X > 0.02
                && Vec2.Dot(Puck.Position.XY - net.GoalCentre, net.Facing) > 0.05 && k.Down > 0.5 && k.Recover == 0
                && NearestOpponent(g, Puck.Position.XY) < CoverPressure && k.Sprawl < 8;
            if (!can)
            {
                k.Cover = 0;
                return;
            }
            k.Cover++;
            if (k.Cover < 13 - 6 * reflex) return;
            if ((k.Glove - new Vec3(at.X, at.Y, 0.07)).Length < 0.16) TakeHold(g, HoldKind.Cover);
        }

        /// <summary>Where a puck he has is.</summary>
        private Vec3 HeldAt(PlayerState g)
        {
            var k = g.Keeper;
            var at = k.Hold == HoldKind.Glove ? k.Glove + new Vec3(0.04, 0, 0)
                : k.Hold == HoldKind.Cover ? new Vec3(k.Glove.X, k.Glove.Y, 0)
                : k.Hold == HoldKind.Body ? new Vec3(0.24, 0, 0.62 - 0.30 * k.Down) : new Vec3(0.5, 0, 0);
            var place = GoalieGear.Out(g, at);
            var net = RinkGeometry.Net(-AttackSign(g.Side));
            var u = Vec2.Dot(place.XY - net.GoalCentre, net.Facing);
            return u < 0.08 && u > -0.4 && Math.Abs(place.Y) < NetGeometry.MouthWidth / 2 ? new Vec3(place.XY + net.Facing * (0.08 - u), place.Z) : place;
        }

        // ------------------------------------------------------------------ the whole goalie, each tick

        /// <summary>The goalie: follows the puck (or reads the pass) after a delay, picks his stance, moves to his spot, plays the shot, and does something with what he holds.</summary>
        private void GoalieTick(PlayerState g)
        {
            var gr = g.Setup.Goalie;
            var reflex = ActionSpec.Scale((gr?.Reflexes ?? 60) - Nerves(g));
            // What he's reacting to lags the puck: 0.25 s for a weak goalie, 0.1 s for the best.
            var delay = (0.25 - 0.15 * reflex) * Level(g.Side).GoalieLag;
            var seen = GoalieRead(g);
            // A man carrying it across: he moves with him, and the better he reads it the less he trails.
            if (Puck.Carrier >= 0 && _players[Puck.Carrier].Side != g.Side) seen += _players[Puck.Carrier].Velocity * (delay * (0.5 + 0.5 * ActionSpec.Scale((gr?.Positioning ?? 60) - Nerves(g))));
            // Screens slow him further.
            var net = RinkGeometry.Net(-AttackSign(g.Side));
            var carrier = Puck.Carrier >= 0 ? _players[Puck.Carrier] : null;
            var screened = Screens(Puck.Position.XY, net, carrier ?? g);
            delay *= 1 + 0.5 * Math.Min(2, screened);
            // He sees a pass go and pushes for the man it's going to; he doesn't follow the puck over.
            if (!seen.Equals(Puck.Position.XY) && Puck.Carrier < 0) delay *= 0.35;
            g.Track += (seen - g.Track) * Math.Min(1, CoreInfo.Dt / delay);

            var has = Puck.Carrier == g.Index;
            if (!has) g.Keeper.Hold = HoldKind.None;
            var behind = Vec2.Dot(g.Position - net.GoalCentre, net.Facing) < 0;
            var play = GoaliePuckSpot(g);
            g.GoalieOut = play != null || (has && (behind || FarFromHome(g)));
            var target = GoalieSpot(g, g.Track);
            if (Steered(g) && (g.Keeper.Hold == HoldKind.Stick || g.Intent.Move.Length > 0.3))
            {
                if (g.Keeper.Stance != GoalieStance.Stand || g.Keeper.Recover > 0) (g.Keeper.Stance, g.Keeper.Down, g.Keeper.Recover, g.Keeper.Side) = (GoalieStance.Stand, 0, 0, 0);
                (g.Keeper.Sprawl, g.Keeper.Committed, g.Keeper.Guess) = (0, 0, -1);
                g.Keeper.Move = GoalieMove.Push;
                g.Keeper.Cover = 0;
                SteerGoalie(g, net);
            }
            else if (g.GoalieOut || behind || (Vec2.Distance(g.Position, target) > 2 && g.Keeper.Stance == GoalieStance.Stand))
            {
                // Out of his crease he skates like anyone: to a puck behind his net, or home round it.
                if (g.Keeper.Stance != GoalieStance.Stand || g.Keeper.Recover > 0) (g.Keeper.Stance, g.Keeper.Down, g.Keeper.Recover, g.Keeper.Side) = (GoalieStance.Stand, 0, 0, 0);
                (g.Keeper.Sprawl, g.Keeper.Committed, g.Keeper.Guess) = (0, 0, -1);
                g.Keeper.Move = GoalieMove.Push;
                g.Keeper.Cover = 0;
                target = has && g.GoalieOut ? g.Position : GoalieWay(net, g.Position, play ?? target);
                var wish = (target - g.Position) * 6;
                g.Velocity += (wish.ClampLength(GoalieSkate) - g.Velocity).ClampLength(GoaliePush * CoreInfo.Dt);
                g.Position += g.Velocity * CoreInfo.Dt;
                PlayShot(g, reflex);
                // To the puck he skates looking at it; home, he goes backward, facing out. Behind his net he looks where he's going.
                var look = g.GoalieOut ? g.Track - g.Position : behind && g.Velocity.Length > 0.5 ? g.Velocity : net.Facing;
                var to = look.LengthSquared > 0.01 ? look.Angle : net.Facing.Angle;
                g.Facing = Skating.Normalize(Skating.TurnToward(g.Facing, to, 9 * CoreInfo.Dt));
            }
            else
            {
                if (!has) ReadWindup(g, net);
                var drop = PlayShot(g, reflex);
                var held = has && g.Keeper.Hold != HoldKind.Stick;
                var want = !has ? Wanted(g, net) : g.Keeper.Hold == HoldKind.Body || g.Keeper.Hold == HoldKind.Cover ? (g.Keeper.Stance == GoalieStance.Stand ? GoalieStance.Butterfly : g.Keeper.Stance) : g.Keeper.Stance;
                SetStance(g, net, drop != null && g.Keeper.Stance == GoalieStance.Stand ? GoalieStance.Butterfly : want, reflex, drop);
                if (g.Keeper.Stance == GoalieStance.Rvh || g.Keeper.Stance == GoalieStance.Vh) target = PostSpot(net, g.Keeper.Side);
                if (held || g.Keeper.Cover > 0) target = g.Position; // he stays on it
                MoveGoalie(g, net, target, reflex);
                TurnGoalie(g, net);
                if (!has) TryCover(g, net, reflex);
            }
            GoalieHolds(g, behind);
        }

        /// <summary>He has it: a caught or covered puck is held for the whistle, one on his stick is moved if there's time.</summary>
        private void GoalieHolds(PlayerState g, bool behind)
        {
            if (Puck.Carrier != g.Index || InShootout) return;
            if (Steered(g) && PlayAsTold(g)) return;
            // With nobody near he drops it and plays on, as he must.
            if (_froze && Puck.CarryTicks == FreezeTicks && NearestOpponent(g, g.Position) > 9 && PlayItOut(g)) return;
            if (!_froze && Puck.CarryTicks == FreezeTicks / 2 && PlayItOut(g)) return;
            if (behind || FarFromHome(g))
            {
                if (Puck.CarryTicks >= FreezeTicks / 2) PlayFromBehind(g);
                return;
            }
            if (Puck.CarryTicks < FreezeTicks + (_froze ? 12 : 0)) return;
            Puck.Velocity = Vec3.Zero;
            Stop(StoppageReason.Frozen, EndDot(g.Side, Puck.Position.Y));
        }
    }
}
