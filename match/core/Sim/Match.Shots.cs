using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Physics;
using HockeyGM.Match.Rink;

namespace HockeyGM.Match.Sim
{
    /// <summary>How a goalie stopped a shot, from where it was aimed.</summary>
    public enum SaveKind : byte
    {
        None,
        Glove,
        Blocker,
        Pad,
        Butterfly,
        Stick,
        /// <summary>Into the chest or arms.</summary>
        Body,
    }

    /// <summary>The shot in flight, from release until it's saved, blocked, missed or scored.</summary>
    public sealed partial class ShotState
    {
        public bool Active;
        public int Shooter = -1;
        public Side Side;
        public int Tick;
        public Vec2 From;
        public double Speed;
        /// <summary>Its path (without bodies) ends in the net.</summary>
        public bool OnNet;
        /// <summary>Where it would cross the goal line: across (y) and up (z).</summary>
        public double TargetY, TargetZ;
        /// <summary>The tick the goalie last had to start reading it from: its release, or a tip.</summary>
        public int ReadFrom;
        /// <summary>Seconds before he moves for it, and how far off he first reads it (across and up, metres). He corrects as it comes.</summary>
        public double React, MisreadY, MisreadZ;
        public SaveKind Save;
        public bool Rebound;
        /// <summary>Chance it goes in, from <see cref="ShotQuality"/>.</summary>
        public double Chance;
        /// <summary>A teammate got a stick on it on the way.</summary>
        public bool Tipped;
        /// <summary>The men it has already gone past (one bit each): each gets one try at tipping it.</summary>
        public ulong Tried;

        public void Write(BinaryWriter w)
        {
            w.Write(Active);
            w.Write(Shooter);
            w.Write((byte)Side);
            w.Write(Tick);
            w.Write(From.X);
            w.Write(From.Y);
            w.Write(Speed);
            w.Write(OnNet);
            w.Write(TargetY);
            w.Write(TargetZ);
            w.Write(ReadFrom);
            w.Write(React);
            w.Write(MisreadY);
            w.Write(MisreadZ);
            w.Write((byte)Save);
            w.Write(Rebound);
            w.Write(Chance);
            w.Write(Tipped);
            w.Write(Tried);
        }

        public void Read(BinaryReader r)
        {
            Active = r.ReadBoolean();
            Shooter = r.ReadInt32();
            Side = (Side)r.ReadByte();
            Tick = r.ReadInt32();
            From = new Vec2(r.ReadDouble(), r.ReadDouble());
            Speed = r.ReadDouble();
            OnNet = r.ReadBoolean();
            TargetY = r.ReadDouble();
            TargetZ = r.ReadDouble();
            ReadFrom = r.ReadInt32();
            React = r.ReadDouble();
            MisreadY = r.ReadDouble();
            MisreadZ = r.ReadDouble();
            Save = (SaveKind)r.ReadByte();
            Rebound = r.ReadBoolean();
            Chance = r.ReadDouble();
            Tipped = r.ReadBoolean();
            Tried = r.ReadUInt64();
        }
    }

    /// <summary>
    /// The chance a shot on net goes in: distance, angle, speed, screens, the goalie having to move
    /// across, rebounds, the shooter's shooting and the goalie's reflexes and positioning. Save
    /// outcomes come from this, not from geometry alone (playable-games-plan, "Goalie too good or
    /// too bad"). The AI reads the same estimate to decide whether to shoot.
    /// </summary>
    public static class ShotQuality
    {
        /// <summary>Overall level, tuned so AI-vs-AI games land near the NHL's save percentage.</summary>
        public const double Scale = 0.32;

        /// <summary>What a goalie caught a full step off his spot adds to the chance: the pass across is hockey's best play.</summary>
        public const double Lateral = 2.5;

        /// <summary>What a body in the goalie's eyes adds to the chance, and what a second one adds on top.</summary>
        public const double FirstScreen = 0.9, SecondScreen = 0.5;

        public static double Chance(double distance, double angle, double speed, int screens, double goalieOff, bool rebound,
            double shooting, double goalieReflexes, double goaliePositioning)
        {
            var q = Scale * (0.03 + 0.42 * DetMath.Exp(-distance / 4.5));
            q *= DetMath.Pow(Math.Max(0.25, DetMath.Cos(angle)), 0.7);
            q *= DetMath.Pow(Math.Max(10, speed) / 31.0, 1.2);
            q *= 1 + FirstScreen * Math.Min(1, screens) + SecondScreen * Math.Max(0, Math.Min(1, screens - 1));
            q *= 1 + Lateral * Math.Min(1, goalieOff / 1.2);
            if (rebound) q *= 1.8;
            q *= 0.8 + 0.4 * ActionSpec.Scale(shooting);
            q *= 1.7 - 1.2 * ActionSpec.Scale((goalieReflexes + goaliePositioning) / 2);
            return Math.Max(0.005, Math.Min(0.7, q));
        }

        /// <summary>Distance (m) and angle off the net's axis (radians) of a spot from a net.</summary>
        public static (double Distance, double Angle) Geometry(Vec2 from, NetGeometry net)
        {
            var d = from - net.GoalCentre;
            var u = Vec2.Dot(d, net.Facing);
            return (d.Length, DetMath.Atan2(Math.Abs(d.Y), Math.Max(0.01, u)));
        }
    }

    public sealed partial class Match
    {
        public ShotState Shot { get; } = new ShotState();
        /// <summary>Tick of the last save, for rebounds.</summary>
        private int _lastSave = int.MinValue / 2;
        /// <summary>The last three players of the team in possession to touch the puck, latest first (-1 for none).</summary>
        private readonly int[][] _touches = { new[] { -1, -1, -1, -1 }, new[] { -1, -1, -1, -1 } };

        /// <summary>A shot stays live this long at most.</summary>
        public const int ShotTicks = 90;
        /// <summary>A shot within this many ticks of a save is a rebound.</summary>
        public const int ReboundTicks = 90;
        /// <summary>A goalie holding the puck this long freezes it.</summary>
        public const int FreezeTicks = 30;

        /// <summary>The players of a side who have played the puck since the other side last controlled it, newest first (-1 for none).</summary>
        public IReadOnlyList<int> Touches(Side side) => _touches[(int)side];

        private void WriteShots(BinaryWriter w)
        {
            Shot.Write(w);
            w.Write(_lastSave);
            w.Write(_froze);
            w.Write(Tips);
            w.Write(KnockDowns);
            foreach (var k in NetKnocked)
            {
                w.Write(k.X);
                w.Write(k.Y);
            }
            w.Write(_netOffTicks);
            w.Write(_netByAttack);
            w.Write(Trips);
            w.Write(NetsOff);
            foreach (var side in _touches) foreach (var t in side) w.Write(t);
        }

        private void ReadShots(BinaryReader r)
        {
            Shot.Read(r);
            _lastSave = r.ReadInt32();
            _froze = r.ReadBoolean();
            Tips = r.ReadInt32();
            KnockDowns = r.ReadInt32();
            for (var k = 0; k < NetKnocked.Length; k++) NetKnocked[k] = new Vec2(r.ReadDouble(), r.ReadDouble());
            _netOffTicks = r.ReadInt32();
            _netByAttack = r.ReadBoolean();
            Trips = r.ReadInt32();
            NetsOff = r.ReadInt32();
            foreach (var side in _touches) for (var i = 0; i < side.Length; i++) side[i] = r.ReadInt32();
        }

        // Assists go to the last two teammates to play the puck before the scorer, back to when the other side last
        // had it under control. As an NHL scorer sees it, a touch, a bobble or a hurried clear that's kept in isn't
        // control, and nor is a pass that's straight back off his stick; holding it a second and a half or shooting is. So each side keeps its own history, and
        // one side's control ends the other's.

        /// <summary>A skater who has held the puck this long has it under control.</summary>
        public const int ControlTicks = CoreInfo.TickRate * 3 / 2;

        /// <summary>He played the puck: the newest in his side's history, each man once (a give-and-go doesn't push out the man who started it).</summary>
        private void Touched(PlayerState p)
        {
            var mine = _touches[(int)p.Side];
            var at = Array.IndexOf(mine, p.Index);
            if (at < 0) at = mine.Length - 1;
            for (; at > 0; at--) mine[at] = mine[at - 1];
            mine[0] = p.Index;
        }

        /// <summary>His side has the puck under control: what the other side did before is history.</summary>
        private void Controls(PlayerState p)
        {
            var theirs = _touches[1 - (int)p.Side];
            for (var i = 0; i < theirs.Length; i++) theirs[i] = -1;
        }

        private void ClearTouches()
        {
            foreach (var side in _touches)
                for (var i = 0; i < side.Length; i++) side[i] = -1;
        }

        private NetGeometry NetAttackedBy(Side side) => RinkGeometry.Net(AttackSign(side));

        /// <summary>A shot just left the stick: count the attempt, see whether it's on net, and decide it.</summary>
        private void StartShot(PlayerState p)
        {
            EndShot(); // a shot still live (a quick rebound) is over
            var team = Team(p.Side);
            if (!InShootout)
            {
                team.ShotAttempts++;
                p.Attempts++;
            }
            Shot.Active = true;
            Shot.Shooter = p.Index;
            Shot.Side = p.Side;
            Shot.Tick = Tick;
            Shot.From = Puck.Position.XY;
            Shot.Speed = Puck.Velocity.Length;
            Shot.Save = SaveKind.None;
            Shot.Rebound = Tick - _lastSave < ReboundTicks;
            Shot.Tipped = false;
            Shot.Tried = 0;
            Judge(p, 1);
        }

        /// <summary>
        /// Where the puck is heading now, and what the goalie makes of it: how soon he moves, and how well he reads where it's
        /// going. Nothing here says whether it goes in. That's up to where he is, and what the puck hits.
        /// </summary>
        private void Judge(PlayerState p, double blur)
        {
            var net = NetAttackedBy(p.Side);
            // Where would it cross the goal line with nobody in the way?
            var pos = Puck.Position;
            var vel = Puck.Velocity;
            var inNet = false;
            Shot.OnNet = false;
            for (var t = 0; t < ShotTicks && !inNet; t++)
            {
                var before = pos;
                var c = PuckPhysics.Step(ref pos, ref vel, ref inNet, CoreInfo.Dt, Feel);
                if (inNet)
                {
                    Shot.OnNet = (before.X - net.GoalCentre.X) * net.Sign < 0.5; // in through the mouth, not round the back
                    Shot.TargetY = before.Y;
                    Shot.TargetZ = Math.Max(0, Math.Min(NetGeometry.Height, before.Z));
                }
                if ((c & PuckContact.OutOfPlay) != 0 || vel.Length < 2) break;
            }

            var goalie = GoalieFacing(p.Side);
            Shot.ReadFrom = Tick;
            Shot.Save = SaveKind.None;
            Shot.Chance = !Shot.OnNet ? 0 : goalie == null ? 1 : Chance(p, goalie);
            if (goalie == null) return;
            (Shot.React, Shot.MisreadY, Shot.MisreadZ) = ReadShot(p, goalie, blur);
        }

        // ------------------------------------------------------------------ tips

        /// <summary>Tips by both teams this game.</summary>
        public int Tips { get; private set; }
        /// <summary>A shot passing this near his stick, or this near his body, is one he can get a piece of (metres).</summary>
        public const double TipStick = 0.7, TipBody = 1.0;
        /// <summary>Sticks above the crossbar don't count.</summary>
        public const double TipHeight = 1.15;
        /// <summary>He has to be this near the net for it to be a tip rather than a man in the way.</summary>
        public const double TipWithin = 7;
        /// <summary>How often the worst hands get a piece of it, and what the best add.</summary>
        public const double TipBase = 0.12, TipHands = 0.36;
        /// <summary>The goalie was set for the first shot: how much worse he reads one that changes direction in front of him.</summary>
        public const double TipSurprise = 1.7;

        /// <summary>How likely this man is to tip a shot going by: his hands and his eye for the play, better if he lives in front of the net, worse with a man on him.</summary>
        public double TipChance(PlayerState p)
        {
            var r = p.Ratings;
            var hands = 0.65 * ActionSpec.Scale(r?.Handling ?? 50) + 0.35 * ActionSpec.Scale(r?.OffIQ ?? 50);
            var chance = TipBase + TipHands * hands + (AI.Playbook.IsNetFront(p.Setup) ? 0.08 : 0);
            return chance * (1 - 0.35 * Rush(p));
        }

        /// <summary>A shot going past a teammate in front of the net: his one chance to get a stick on it.</summary>
        private void TryTips()
        {
            if (!Shot.Active || InShootout || Puck.Carrier >= 0 || Puck.InNet || Shot.Tipped || Puck.Position.Z > TipHeight) return;
            var net = NetAttackedBy(Shot.Side);
            var puck = Puck.Position.XY;
            var vel = Puck.Velocity.XY;
            if (vel.Length < 12 || Vec2.Dot(net.GoalCentre - puck, vel) <= 0) return;
            foreach (var p in _players)
            {
                if (!p.OnIce || p.IsGoalie || p.Side != Shot.Side || p.Index == Shot.Shooter || p.DownTicks > 0 || p.Index >= 64) continue;
                if ((Shot.Tried & (1UL << p.Index)) != 0) continue;
                if (Vec2.Distance(p.Position, net.GoalCentre) > TipWithin || Vec2.Dot(p.Position - net.GoalCentre, net.Facing) < 0.3) continue;
                if (Passed(puck - p.Blade, vel - p.Velocity) > TipStick && Passed(puck - p.Position, vel - p.Velocity) > TipBody) continue;
                Shot.Tried |= 1UL << p.Index;
                if (!_rng.Chance(TipChance(p))) continue;
                Tip(p, net);
                return;
            }
        }

        /// <summary>He got a piece of it: it changes direction a little, sometimes past the net, and it's his shot now.</summary>
        private void Tip(PlayerState p, NetGeometry net)
        {
            var hands = ActionSpec.Scale(p.Ratings?.Handling ?? 50);
            var from = Puck.Position;
            var on = _rng.Chance(0.5 + 0.25 * hands);
            var side = _rng.Chance(0.5) ? 1.0 : -1.0;
            var y = net.GoalCentre.Y + side * (on ? 0.75 * Math.Sqrt(_rng.Next()) : 1.1 + 1.4 * _rng.Next());
            var z = on ? 0.05 + 0.9 * _rng.Next() : 0.05 + 1.6 * _rng.Next();
            var to = new Vec2(net.GoalCentre.X, y) - from.XY;
            var speed = Math.Max(14, Puck.Velocity.Length * (0.7 + 0.15 * _rng.Next()));
            var time = Math.Max(0.03, to.Length / speed);
            var up = (z - from.Z + 0.5 * 9.81 * time * time) / time;
            Puck.Velocity = new Vec3(to.Normalized() * speed, Math.Max(-from.Z / time, Math.Min(speed * 0.6, up)));
            Puck.LastTouch = p.Index;
            Touched(p);
            var shooter = _players[Shot.Shooter];
            shooter.Attempts--;
            p.Attempts++;
            Tips++;
            Shot.Shooter = p.Index;
            Shot.From = from.XY;
            Shot.Speed = speed;
            Shot.Tipped = true;
            Judge(p, TipSurprise);
        }

        /// <summary>The goalie in the net this side attacks, or null if it's empty.</summary>
        private PlayerState? GoalieFacing(Side shooterSide)
        {
            var t = Opponent(shooterSide);
            var g = _players[t.Goalie];
            return g.OnIce && !t.GoaliePulled ? g : null;
        }

        /// <summary>What playing at home adds to a shot's chance, and takes off the visitors', at the league's normal setting.</summary>
        public const double HomeIce = 0.05;
        /// <summary>...and at home the crowd and the last change are worth this much on what the goalie makes of a shot.</summary>
        public const double HomeRead = 0.25;

        /// <summary>The chance a shot from <paramref name="p"/> beats <paramref name="goalie"/>, as things stand.</summary>
        public double Chance(PlayerState p, PlayerState goalie, Vec2? from = null, double? speed = null)
        {
            var at = from ?? Puck.Position.XY;
            var net = NetAttackedBy(p.Side);
            var (dist, angle) = ShotQuality.Geometry(at, net);
            var screens = Screens(at, net, p);
            var off = Vec2.Distance(goalie.Position, GoalieSpot(goalie, at));
            var g = goalie.Setup.Goalie;
            var v = speed ?? ActionSpec.Of(ActionKind.WristShot).ShotSpeed(p.Ratings, p.Energy);
            var nerves = Nerves(goalie);
            var chance = ShotQuality.Chance(dist, angle, v, screens, off, Tick - _lastSave < ReboundTicks,
                p.Ratings?.Shooting ?? 50, (g?.Reflexes ?? 60) - nerves, (g?.Positioning ?? 60) - nerves);
            chance *= 1 + (p.Side == Side.Home ? 1 : -1) * HomeIce * Setup.Rules.Sliders.HomeIce;
            // Caught out of his net, he isn't stopping it.
            if (off > 2) chance = Math.Max(chance, Math.Min(0.95, (off - 2) * 0.6));
            // Alone in a shootout he picks his moment and his move: about a 30% attempt for an average shooter, as in the NHL, still ordered by the shot's quality
            // (measured against the overall level, so a scoring slider doesn't change shootouts).
            return InShootout ? Math.Min(0.6, ShootoutBase + ShootoutScale * chance / ShotQuality.Scale) : chance;
        }

        public const double ShootoutBase = 0.14, ShootoutScale = 1.6;

        /// <summary>Bodies (either team) between the shot and the net, near enough to the net to block the goalie's view.</summary>
        private int Screens(Vec2 from, NetGeometry net, PlayerState shooter)
        {
            var n = 0;
            var to = net.GoalCentre;
            var d = to - from;
            var len2 = d.LengthSquared;
            if (len2 < 1) return 0;
            foreach (var q in _players)
            {
                if (!q.OnIce || q.IsGoalie || q == shooter) continue;
                if (Vec2.Distance(q.Position, to) > 6) continue;
                var t = Vec2.Dot(q.Position - from, d) / len2;
                if (t < 0.1 || t > 0.95) continue;
                if (Vec2.Distance(from + d * t, q.Position) < 0.7) n += q.Has != null && q.Feats.Planted ? 2 : 1;
            }
            return n;
        }

        /// <summary>
        /// Where a goalie wants to be: on the arc between the puck and the middle of his net, deeper
        /// for far shots and closer to the line for near ones, or tight to a post when the puck is
        /// behind the goal line.
        /// </summary>
        public Vec2 GoalieSpot(PlayerState g, Vec2 puck)
        {
            var net = RinkGeometry.Net(-AttackSign(g.Side));
            var n = net.GoalCentre;
            var d = puck - n;
            var u = Vec2.Dot(d, net.Facing);
            if (u < 0.3) return PostSpot(net, PostFor(g, net, puck)); // behind or on the goal line: hug the post on that side
            var dist = d.Length;
            // Out to the top of his crease for a man in the slot, to take the net away; back on his line only for one right on top of him.
            var depth = dist < 3.5 ? 0.30 + 0.20 * dist : dist < 16 ? 1.0 + 0.035 * (dist - 3.5) : 1.44 - 0.02 * Math.Min(20, dist - 16);
            if (_skilled.Length > 0) depth = Math.Max(0.3, depth - Crowded(g));
            return n + d / dist * depth;
        }

        /// <summary>Each tick of play: is the live shot over, saved, blocked or in?</summary>
        private void ShotTick(int bodyHit)
        {
            if (!Shot.Active) return;
            if (Puck.Carrier >= 0 || Tick - Shot.Tick > ShotTicks)
            {
                EndShot();
                return;
            }
            if (bodyHit >= 0 && bodyHit != Shot.Shooter)
            {
                var b = _players[bodyHit];
                if (b.Side != Shot.Side && !b.IsGoalie)
                {
                    if (!InShootout) b.Blocks++;
                    Emit("block", b.Side, b.Id, _players[Shot.Shooter].Id, at: b.Position);
                    Lifted(b);
                    LedThem(b);
                    if (b.Can(Skill.EatTheShot)) Puck.Velocity = new Vec3(b.Velocity * 0.8, 0); // and there it is at his feet
                    else if ((_marks & ShotMarks.Slap) != 0 && _players[Shot.Shooter].Can(Skill.Cannon)) PutDown(b, Puck.Velocity.XY.Normalized());
                    else HurtByShot(b, Shot.Speed);
                    Shot.Active = false;
                    return;
                }
            }
        }

        /// <summary>A shot that didn't go in, get blocked or get saved went wide.</summary>
        private void EndShot()
        {
            if (!Shot.Active) return;
            Shot.Active = false;
            var shooter = _players[Shot.Shooter];
            Emit("miss", Shot.Side, shooter.Id, rebound: Shot.Rebound, at: Shot.From);
        }

        /// <summary>The goalie caught or smothered a shot (he holds that for a whistle) rather than picking up a loose puck.</summary>
        private bool _froze;

        /// <summary>A goalie with the puck and nobody on him moves it to the nearest teammate. False if he should hold it.</summary>
        private bool PlayItOut(PlayerState g)
        {
            var nearestOpp = double.MaxValue;
            PlayerState? mate = null;
            foreach (var q in _players)
            {
                if (!q.OnIce || q.IsGoalie) continue;
                var d = Vec2.Distance(q.Position, g.Position);
                if (q.Side != g.Side) nearestOpp = Math.Min(nearestOpp, d);
                else if (!q.Changing && d > 4 && d < 25 && !ThroughNet(RinkGeometry.Net(-AttackSign(g.Side)), Puck.Position.XY, q.Blade) && (mate == null || d < Vec2.Distance(mate.Position, g.Position))) mate = q;
            }
            if (mate == null || nearestOpp < 6) return false;
            var to = mate.Blade + mate.Velocity * 0.3 - Puck.Position.XY;
            Puck.Carrier = -1;
            Puck.Position = new Vec3(Puck.Position.XY, 0); // dropped to his stick, if it was in his glove
            g.Keeper.Hold = HoldKind.None;
            Puck.Velocity = new Vec3(to.Normalized() * Math.Min(18, 7 + to.Length * 0.6), 0);
            Puck.LastTouch = g.Index;
            Puck.ReleasedBy = g.Index;
            Puck.ReleaseTicks = ReleaseGraceTicks;
            return true;
        }

        private static Vec2 Rotate(Vec2 v, double a) => new Vec2(v.X * DetMath.Cos(a) - v.Y * DetMath.Sin(a), v.X * DetMath.Sin(a) + v.Y * DetMath.Cos(a));

        /// <summary>The puck has gone in: whose goal, who scored it, who assisted.</summary>
        private void PuckInNet()
        {
            var sign = Puck.Position.X > 0 ? 1 : -1;
            var side = AttackSign(Side.Home) == sign ? Side.Home : Side.Away;
            var opp = Opponent(side);
            PlayerState? scorer = null;
            var helpers = new List<PlayerState>();
            foreach (var t in _touches[(int)side])
            {
                if (t < 0) continue;
                var p = _players[t];
                if (p.IsGoalie) continue; // his clearance that runs into an empty net: the skater before him gets it
                if (scorer == null) scorer = p;
                else if (helpers.Count < 2) helpers.Add(p);
            }
            // Nobody on the scoring side touched it (an own goal): the last of them on the ice to have it scores.
            if (scorer == null)
            {
                scorer = OnIce(side).Where(p => !p.IsGoalie).OrderBy(p => Vec2.Distance(p.Position, Puck.Position.XY)).FirstOrDefault();
                helpers.Clear();
            }
            if (scorer == null) return;
            var wasShot = Shot.Active && Shot.Side == side;
            if (!wasShot)
            {
                // A deflection or a puck that went in off someone: still a shot on goal for the scorer.
                Team(side).ShotAttempts++;
                scorer.Attempts++;
            }
            else if (Shot.Shooter != scorer.Index && Shot.Shooter >= 0)
            {
                // Tipped in: the shot is the scorer's, not the man's who took it.
                _players[Shot.Shooter].Attempts--;
                scorer.Attempts++;
            }
            var rebound = wasShot && Shot.Rebound;
            Shot.Active = false;
            var goalie = GoalieFacing(side);
            Team(side).Shots++;
            scorer.ShotsOnGoal++;
            if (goalie != null)
            {
                goalie.ShotsAgainst++;
                goalie.GoalsAgainst++;
            }
            BookGoal(side, scorer, helpers, wasShot ? Shot.From : Puck.Position.XY, goalie?.Id, rebound);
            ClearTouches();
        }

        /// <summary>Count a goal: score, scorer, assists, plus-minus, the goal log, and sudden death.</summary>
        private void BookGoal(Side side, PlayerState scorer, List<PlayerState> helpers, Vec2 at, string? goalieId, bool rebound)
        {
            var team = Team(side);
            var opp = Opponent(side);
            var strength = StrengthFor(side);
            team.Score++;
            scorer.Goals++;
            Lifted(scorer);
            var assists = new List<string>();
            if (helpers.Count > 0 && helpers[0].Can(Skill.HotHand)) (helpers[0].Feats.HotMan, helpers[0].Feats.HotIn) = (scorer.Index + 1, Period);
            foreach (var a in helpers)
            {
                if (a == scorer || assists.Contains(a.Id) || a.Side != side) continue;
                a.Assists++;
                if (strength == "PP") a.Ppa++;
                assists.Add(a.Id);
            }
            if (strength == "PP")
            {
                team.PpGoals++;
                scorer.Ppg++;
                EndMinorOnGoal(opp);
            }
            else if (strength == "SH") scorer.Shg++;
            // A goal against a team with a delayed penalty coming wipes out a minor.
            if (_pendingSide == (int)opp.Side) AssessPending(waiveMinor: true);
            foreach (var p in OnIce(side)) if (!p.IsGoalie) p.PlusMinus++;
            foreach (var p in OnIce(opp.Side)) if (!p.IsGoalie) p.PlusMinus--;
            if (!IsOvertime) team.PeriodGoals[Period - 1]++;
            _goals.Add(new Contract.GoalEvent
            {
                Period = Period,
                Time = PeriodTicks / CoreInfo.TickRate,
                TeamId = team.Setup.Id,
                Scorer = scorer.Id,
                Assists = assists,
                Strength = strength,
            });
            Emit("goal", side, scorer.Id, goalieId, assists: assists, strength: strength, rebound: rebound, at: at);
        }
    }
}
