using System;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Physics;
using HockeyGM.Match.Rink;

namespace HockeyGM.Match.Sim
{
    /// <summary>
    /// The goalie's body (stage 15.9). His ratings decide whether he gets to a shot (<see cref="ShotQuality"/>, and how
    /// far it is from what he covers); from there it's physics. He picks a stance, moves on his edges with real pushes
    /// and stops, gets a piece of gear to the puck, and the puck comes off that gear however it hits it. Then he has to
    /// catch it, swallow it, cover it, or get up and go again.
    /// </summary>
    public sealed partial class Match
    {
        // ------------------------------------------------------------------ moving

        /// <summary>Speed (m/s) and push (m/s²) of short side steps: square, with no glide.</summary>
        public const double ShuffleSpeed = 1.3, ShufflePush = 9;
        /// <summary>A move at least this long (metres) is a T-push.</summary>
        public const double PushFrom = 0.55;
        /// <summary>How hard he stops on his edges, and how his pads slow on the ice.</summary>
        public const double EdgeStop = 13, PadDrag = 1.8;
        /// <summary>Ticks from his knees to his feet: the slowest, and what the best reflexes take off.</summary>
        public const int GetUpTicks = 44, GetUpQuick = 18;
        /// <summary>Seconds to drop into a stance from his feet.</summary>
        public const double DropTime = 0.20;
        /// <summary>He's at the post once he's this near his place there.</summary>
        private const double AtPost = 0.45;

        /// <summary>The post on the puck's side: how far the puck is from it, and which side of him it is when he faces out.</summary>
        private static (double Distance, int Side) NearPost(NetGeometry net, Vec2 puck)
        {
            var post = puck.Y > 0 ? net.LeftPost : net.RightPost;
            return (Vec2.Distance(puck, post), Math.Sign(post.Y) * -net.Sign);
        }

        /// <summary>The stance the play calls for: at a post for pucks beside and behind the net, down for a scramble, otherwise on his feet.</summary>
        private GoalieStance Wanted(PlayerState g, NetGeometry net)
        {
            var k = g.Keeper;
            var puck = Puck.Position.XY;
            var d = puck - net.GoalCentre;
            var u = Vec2.Dot(d, net.Facing);
            if (Shot.Active && Shot.OnNet && Shot.Side != g.Side)
            {
                // Down for anything but a high one; he stays sealed if he's on the post already.
                if (k.Stance == GoalieStance.Rvh) return GoalieStance.Rvh;
                return Shot.TargetZ < 0.75 || k.Down > 0.5 ? GoalieStance.Butterfly : GoalieStance.Stand;
            }
            var theirs = Puck.Carrier >= 0 ? _players[Puck.Carrier].Side != g.Side : NearestOpponent(g, puck) < 3.5;
            if (!theirs) return GoalieStance.Stand;
            var (far, _) = NearPost(net, puck);
            var angle = DetMath.Atan2(Math.Abs(d.Y), Math.Max(0.01, u));
            if (u < 0.35 || angle > 1.31)
            {
                var stay = k.Stance == GoalieStance.Rvh ? 0.6 : 0;
                if (far < 3.0 + stay) return GoalieStance.Rvh;
                return u > 0 && far < 7 && Puck.Carrier >= 0 ? GoalieStance.Vh : GoalieStance.Stand;
            }
            var off = Vec2.Distance(puck, g.Position);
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
            if (k.Recover > 0)
            {
                // One leg and then the other. A shot he can still get down for sends him straight back.
                var drop = Shot.Active && Shot.OnNet && Shot.Side != g.Side && want == GoalieStance.Butterfly;
                if (!drop)
                {
                    k.Move = GoalieMove.Recover;
                    k.Down = Math.Max(0, k.Down - k.Down / k.Recover);
                    if (--k.Recover == 0) (k.Stance, k.Side, k.Down, k.StanceTicks) = (GoalieStance.Stand, 0, 0, 0);
                    return;
                }
                k.Recover = 0;
            }
            var side = NearPost(net, Puck.Position.XY).Side;
            var post = want == GoalieStance.Rvh || want == GoalieStance.Vh;
            // He gets to the post first, then seals it.
            if (post && Vec2.Distance(g.Position, PostSpot(net, Puck.Position.XY)) > AtPost) want = k.Stance == GoalieStance.Stand ? GoalieStance.Stand : GoalieStance.Butterfly;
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
                if (within is double t) rate = Math.Max(rate, (1 - k.Down) / Math.Max(CoreInfo.Dt, t));
                k.Down = Math.Min(1, k.Down + rate * CoreInfo.Dt);
            }
        }

        private static Vec2 PostSpot(NetGeometry net, Vec2 puck) =>
            net.GoalCentre + net.Facing * GoalieGear.PostOut + new Vec2(0, (puck.Y > 0 ? 1 : -1) * (NetGeometry.MouthWidth / 2 - GoalieGear.PostIn));

        /// <summary>To his spot on his edges: shuffles when it's near, a T-push when it isn't, slides when he's down. He has to build speed and has to stop.</summary>
        private void MoveGoalie(PlayerState g, NetGeometry net, Vec2 target, double reflex)
        {
            ref var k = ref g.Keeper;
            var to = target - g.Position;
            var d = to.Length;
            var way = d > 1e-6 ? to / d : Vec2.Zero;
            var v = g.Velocity;
            if (k.Recover > 0) v = Slow(v, EdgeStop * 0.5);
            else if (k.Stance != GoalieStance.Stand)
            {
                // Down: one push off the back leg's inside edge, then he glides on his pads until he digs in.
                if (k.PushWait == 0 && d > 0.22 && k.Down > 0.7)
                {
                    v = way * Math.Min(2.1 + 1.7 * reflex, Math.Sqrt(2 * PadDrag * d) + 0.7);
                    k.PushWait = (int)(28 - 9 * reflex);
                    k.Move = GoalieMove.Slide;
                }
                else v = Slow(v, d < 0.08 || Vec2.Dot(v, to) <= 0 ? EdgeStop : PadDrag);
                if (v.Length < 0.2) k.Move = GoalieMove.Set;
            }
            else
            {
                var far = d > (k.Move == GoalieMove.Push ? 0.12 : PushFrom);
                k.Move = d < 0.05 && v.Length < 0.3 ? GoalieMove.Set : far ? GoalieMove.Push : GoalieMove.Shuffle;
                var top = far ? 2.9 + 2.0 * reflex : ShuffleSpeed + 0.6 * reflex;
                var push = far ? 12 + 6 * reflex : ShufflePush;
                var wish = way * Math.Min(top, Math.Sqrt(2 * EdgeStop * 0.8 * d));
                if (d < 0.03) wish = Vec2.Zero;
                var change = wish - v;
                v += change.ClampLength((wish.LengthSquared < v.LengthSquared ? EdgeStop : push) * CoreInfo.Dt);
            }
            g.Velocity = v;
            g.Position += v * CoreInfo.Dt;
            KeepInFront(g, net);
        }

        private static Vec2 Slow(Vec2 v, double by)
        {
            var s = v.Length;
            return s <= by * CoreInfo.Dt ? Vec2.Zero : v * (1 - by * CoreInfo.Dt / s);
        }

        /// <summary>He doesn't back into his own net.</summary>
        private static void KeepInFront(PlayerState g, NetGeometry net)
        {
            var u = Vec2.Dot(g.Position - net.GoalCentre, net.Facing);
            if (u < 0.2 && u > -0.6 && Math.Abs(g.Position.Y) < NetGeometry.MouthWidth / 2 + 0.1) g.Position += net.Facing * (0.2 - u);
        }

        /// <summary>He turns to stay square to what he's following, quicker on his feet; on a post he's turned to the corner.</summary>
        private void TurnGoalie(PlayerState g, NetGeometry net)
        {
            var k = g.Keeper;
            var look = g.Track - g.Position;
            var want = look.LengthSquared > 0.01 ? look.Angle : net.Facing.Angle;
            if (k.Stance == GoalieStance.Rvh || k.Stance == GoalieStance.Vh) want = net.Facing.Angle + k.Side * (k.Stance == GoalieStance.Rvh ? GoalieGear.RvhTurn : GoalieGear.VhTurn);
            var by = Skating.Normalize(want - g.Facing);
            var most = (k.Stance == GoalieStance.Stand ? 9 : 5) * CoreInfo.Dt;
            g.Facing = Skating.Normalize(g.Facing + Math.Max(-most, Math.Min(most, by)));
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

        /// <summary>
        /// Goals go where he isn't. What the shot's own quality says, times this: a third for one straight into him,
        /// up to nearly twice that chance for a corner he has to stretch for.
        /// </summary>
        public static double Opening(double gap) => 0.35 + 1.45 * Math.Min(1, gap / 0.34);

        /// <summary>His hands and pads to the shot. One he stops, he gets to; one that beats him, he's late and short.</summary>
        private double? PlayShot(PlayerState g, double reflex)
        {
            ref var k = ref g.Keeper;
            var (glove, blocker) = GoalieGear.Hands(k.Stance, k.Side);
            var kick = 0.0;
            var quick = 3.5;
            double? drop = null;
            if (Shot.Active && Shot.OnNet && Shot.Side != g.Side && Crossing(g) is (double, double, double) c)
            {
                var (y, z, t) = c;
                var react = 0.17 - 0.07 * reflex;
                var seen = (Tick - Shot.Tick) * CoreInfo.Dt;
                if (Shot.Beats)
                {
                    // Late and short: under it, inside it.
                    if (seen > react)
                    {
                        quick = 5;
                        if (z > 0.34 || Math.Abs(y) > 0.8)
                        {
                            var there = new Vec3(MeetAhead, y * 0.70, Math.Max(0.2, z - 0.22));
                            if (y > 0) glove = there; else blocker = there;
                        }
                        else if (Math.Abs(y) > 0.5) kick = Math.Sign(y) * 0.10;
                    }
                }
                else
                {
                    Shot.Save = SaveFor(y, z);
                    t = Math.Max(CoreInfo.Dt, t - CoreInfo.Dt);
                    if (seen > Math.Min(react, (seen + t) * 0.4))
                    {
                        if (z < 0.75) drop = t;
                        var reach = Shot.Save == SaveKind.Glove || Shot.Save == SaveKind.Blocker ? HandReach : PadReach;
                        var there = new Vec3(MeetAhead, Math.Sign(y) * Math.Min(Math.Abs(y), reach), z);
                        if (Shot.Save == SaveKind.Glove) (glove, quick) = (there, Math.Max(5, (there - k.Glove).Length / t));
                        else if (Shot.Save == SaveKind.Blocker) (blocker, quick) = (there, Math.Max(5, (there - k.Blocker).Length / t));
                        else if (Shot.Save == SaveKind.Pad) kick = Math.Sign(y) * Math.Min(0.45, Math.Abs(y) - 0.50);
                        // Past his reach he throws himself across.
                        var more = Math.Abs(y) - reach;
                        if (more > 0)
                        {
                            var f = Vec2.FromAngle(g.Facing);
                            var by = Math.Min(more, 6 * CoreInfo.Dt * Math.Max(1, more / t / 6));
                            g.Position += new Vec2(-f.Y, f.X) * (Math.Sign(y) * by);
                        }
                    }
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
            k.Kick += Math.Max(-6 * CoreInfo.Dt, Math.Min(6 * CoreInfo.Dt, kick - k.Kick));
            if (!Shot.Beats && kick != 0 && drop is double left && left < 0.06) k.Kick = kick;
            return drop;
        }

        private static Vec3 Toward(Vec3 a, Vec3 b, double speed)
        {
            var d = b - a;
            var len = d.Length;
            var by = speed * CoreInfo.Dt;
            return len <= by ? b : a + d * (by / len);
        }

        // ------------------------------------------------------------------ what happens when it hits him

        /// <summary>The gear in the way this tick: both goalies', but not for a shot that has beaten one, or his own clearance.</summary>
        private int SetGear()
        {
            var n = 0;
            foreach (var t in new[] { Home, Away })
            {
                var g = _players[t.Goalie];
                if (!g.OnIce || g.Index == Puck.ReleasedBy) continue;
                if (Shot.Active && Shot.OnNet && Shot.Beats && Shot.Side != g.Side) continue;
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
            if (Shot.Active && Shot.OnNet && Shot.Side != g.Side) BookSave(g, kind);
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
            // A save isn't possession: the shooter still gets an assist on a rebound goal.
            Puck.LastTouch = g.Index;
        }

        /// <summary>
        /// A shot he was good enough for that slipped between his gear on the way by (bodies move while it flies): he gets
        /// the nearest piece on it where it is, and it comes off that.
        /// </summary>
        private void MakeSave(PlayerState g)
        {
            var net = RinkGeometry.Net(-AttackSign(g.Side));
            var at = GoalieGear.In(g, Puck.Position);
            var (y, z) = (at.Y, Math.Max(0.02, at.Z));
            var how = SaveFor(y, z);
            var part = how == SaveKind.Glove ? GearPart.Glove : how == SaveKind.Blocker ? GearPart.Blocker : how == SaveKind.Body ? GearPart.Body : GearPart.Pad;
            if (part == GearPart.Glove) g.Keeper.Glove = new Vec3(MeetAhead, y, z);
            if (part == GearPart.Blocker) g.Keeper.Blocker = new Vec3(MeetAhead, y, z);
            var turn = part == GearPart.Pad ? Math.Sign(y) * GoalieGear.Flare(g) : 0;
            var place = GoalieGear.Out(g, new Vec3(MeetAhead, y, z));
            // Never behind the line: it didn't go in.
            var u = Vec2.Dot(place.XY - net.GoalCentre, net.Facing);
            if (u < 0.12) place = new Vec3(place.XY + net.Facing * (0.12 - u), z);
            Puck.InNet = false;
            Puck.Position = new Vec3(RinkGeometry.ClampInside(place.XY, PuckState.Radius), z);
            var n = new Vec3(Vec2.FromAngle(g.Facing + turn), 0);
            var into = Math.Max(0, -Vec3.Dot(Puck.Velocity, n));
            var along = Puck.Velocity + n * into;
            var (bounce, slide) = part == GearPart.Body ? (0.10, 0.35) : part == GearPart.Glove ? (0.14, 0.3) : (0.40, 0.85);
            Puck.Velocity = new Vec3(along.XY * slide, along.Z * 0.6) + n * (into * bounce * (1 - Math.Min(0.4, into / 90)));
            OffTheGoalie(new GearPlate(g.Index, part, Puck.Position, n.XY, 0.1, 0.05, 0.1, Vec2.Zero, bounce, slide, 0), into);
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
            var can = Puck.Carrier < 0 && !Puck.InNet && !InShootout && Puck.ReleasedBy != g.Index && !(Shot.Active && Shot.OnNet)
                && Puck.Position.Z < 0.15 && slow < CoverSpeed && at.XY.Length < CoverReach && at.X > 0.02
                && Vec2.Dot(Puck.Position.XY - net.GoalCentre, net.Facing) > 0.05 && k.Down > 0.5 && k.Recover == 0
                && NearestOpponent(g, Puck.Position.XY) < CoverPressure;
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
            var delay = 0.25 - 0.15 * reflex;
            var seen = GoalieRead(g);
            // Screens slow him further.
            var net = RinkGeometry.Net(-AttackSign(g.Side));
            var carrier = Puck.Carrier >= 0 ? _players[Puck.Carrier] : null;
            var screened = Screens(Puck.Position.XY, net, carrier ?? g);
            delay *= 1 + 0.5 * Math.Min(2, screened);
            g.Track += (seen - g.Track) * Math.Min(1, CoreInfo.Dt / delay);

            var has = Puck.Carrier == g.Index;
            if (!has) g.Keeper.Hold = HoldKind.None;
            var behind = Vec2.Dot(g.Position - net.GoalCentre, net.Facing) < 0;
            var play = GoaliePuckSpot(g);
            g.GoalieOut = play != null || (has && behind);
            var target = GoalieSpot(g, g.Track);
            if (g.GoalieOut || behind || (Vec2.Distance(g.Position, target) > 2 && g.Keeper.Stance == GoalieStance.Stand))
            {
                // Out of his crease he skates like anyone: to a puck behind his net, or home round it.
                if (g.Keeper.Stance != GoalieStance.Stand || g.Keeper.Recover > 0) (g.Keeper.Stance, g.Keeper.Down, g.Keeper.Recover, g.Keeper.Side) = (GoalieStance.Stand, 0, 0, 0);
                g.Keeper.Move = GoalieMove.Push;
                g.Keeper.Cover = 0;
                target = has && behind ? g.Position : GoalieWay(net, g.Position, play ?? target);
                g.Velocity = ((target - g.Position) / CoreInfo.Dt).ClampLength(GoalieSkate);
                g.Position += g.Velocity * CoreInfo.Dt;
                PlayShot(g, reflex);
                var look = g.Track - g.Position;
                g.Facing = look.LengthSquared > 0.01 ? look.Angle : net.Facing.Angle;
            }
            else
            {
                var drop = PlayShot(g, reflex);
                var held = has && g.Keeper.Hold != HoldKind.Stick;
                var want = !has ? Wanted(g, net) : g.Keeper.Hold == HoldKind.Body || g.Keeper.Hold == HoldKind.Cover ? (g.Keeper.Stance == GoalieStance.Stand ? GoalieStance.Butterfly : g.Keeper.Stance) : g.Keeper.Stance;
                SetStance(g, net, drop != null && g.Keeper.Stance == GoalieStance.Stand ? GoalieStance.Butterfly : want, reflex, drop);
                if (g.Keeper.Stance == GoalieStance.Rvh || g.Keeper.Stance == GoalieStance.Vh) target = PostSpot(net, Puck.Position.XY);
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
            // With nobody near he drops it and plays on, as he must.
            if (_froze && Puck.CarryTicks == FreezeTicks && NearestOpponent(g, g.Position) > 9 && PlayItOut(g)) return;
            if (!_froze && Puck.CarryTicks == FreezeTicks / 2 && PlayItOut(g)) return;
            if (behind)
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
