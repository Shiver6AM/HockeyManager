using System;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Physics;
using HockeyGM.Match.Rink;
using HockeyGM.Match.View;

namespace HockeyGM.Match.Sim
{
    /// <summary>
    /// The skill web on the ice: what each skill keeps count of, and the rules it bends. Each one is looked at where the rule itself is (a poke in
    /// Defend, a goalie's read in ReadShot), so nothing here runs in a game where nobody has any.
    /// </summary>
    public sealed partial class Match
    {
        // The small ones: what one of them is worth.
        public const double FirstStepEach = 0.05, CloseEach = 0.05, HandsEach = 0.05, SpreadEach = 0.04, HardEach = 0.012, SolidEach = 0.03, NerveEach = 0.06, LinematesEach = 0.03, PokeEach = 0.03, FlatEach = 0.05;

        public const double NeverStopsEach = 0.02, NeverStopsMost = 0.12, NeverStopsSlack = 0.9, NeverStopsTurn = 0.6, NeverStopsBrake = 0.35;
        public const double StartPush = 1.9, SlipstreamWithin = 2.2, CrossunderGain = 1.4, CrossunderMost = 1.04;
        public const int StartFor = 45, StoppedWithin = 50, BackpedalFor = 3 * CoreInfo.TickRate, GetItBackFor = CoreInfo.TickRate, DragLasts = 24, LiftFor = 60 * CoreInfo.TickRate;
        public const double SpentUntil = 60, CoastWith = 1.05, CoastWithout = 0.93, Crawl = 0.45, BurstPush = 6, BurstCost = 5;
        public const double LiftPace = 1.04, BloodGives = 12;
        public const int ShortShift = 35 * CoreInfo.TickRate, QuickDrawWithin = CoreInfo.TickRate / 2, PuppeteerShoots = CoreInfo.TickRate;
        public const double StayHomeNear = 7, StayHomeFrom = 10, CannonFrom = 9, LooksAway = 0.6;

        /// <summary>The players who brought skills.</summary>
        private readonly int[] _skilled;
        /// <summary>What skills did to the shot in the air.</summary>
        private ShotMarks _marks;

        private void WriteSkills(System.IO.BinaryWriter w)
        {
            if (_skilled.Length > 0) w.Write((byte)_marks);
        }

        private void ReadSkills(System.IO.BinaryReader r)
        {
            if (_skilled.Length > 0) _marks = (ShotMarks)r.ReadByte();
            Uplift();
        }

        /// <summary>
        /// What everybody has in him now, from what's in the snapshot and nothing else, so that a game taken up again half way goes on the same.
        /// </summary>
        private void Uplift()
        {
            if (_skilled.Length == 0) return;
            foreach (var p in _players) if (!p.IsGoalie) (p.Pace, p.Push, p.Thrift) = (1, 1, 1);
            foreach (var i in _skilled)
            {
                var me = _players[i];
                me.Feel(me.Can(Skill.TheLastTenMinutes) ? LastTen ? 2 : 1 : 0, false, !me.Can(Skill.EyeForAnEye) ? 0 : me.Feats.Angry > 0 ? 1 : me.Feats.Foe > 0 ? 2 : 0);
                if (me.Can(Skill.TheLastTenMinutes)) me.Pace *= LastTen ? 1.04 : 0.985;
                if (me.Can(Skill.NeverStops)) me.Pace *= 1 + Math.Min(NeverStopsMost, NeverStopsEach * me.Feats.Streak);
                if (me.Feats.Start > 0) me.Push *= StartPush;
                Others(me);
                Followed(me);
                OnHisBadSide(me);
                var (thrift, star) = (Math.Max(0.5, 1 - LinematesEach * me.Level(Skill.Linemates)), me.Can(Skill.AllForOne) && me.Goals == 0);
                foreach (var p in _players)
                {
                    if (p.IsGoalie || p.Side != me.Side) continue;
                    var with = me.OnIce && p.OnIce;
                    if (with && me.Feats.Lift > 0) p.Pace *= LiftPace;
                    if (p == me) continue;
                    if (with) p.Thrift *= thrift;
                    if (p.Has == null) p.Feel(0, with && star);
                }
            }
        }

        /// <summary>The last ten minutes of the third, or the same share of a shorter one, and overtime.</summary>
        private bool LastTen => IsOvertime || Period == Setup.Rules.Periods && PeriodTicks * 2 >= PeriodLengthTicks;

        /// <summary>Everything the skills keep count of, once a tick of play before anybody moves.</summary>
        private void Feats()
        {
            foreach (var i in _skilled)
            {
                var p = _players[i];
                ref var s = ref p.Feats;
                Called(p, ref s);
                if (s.Lift > 0) s.Lift--;
                if (s.Lost > 0) s.Lost--;
                if (s.On != p.OnIce)
                {
                    if (!p.OnIce) s.Quick = p.Can(Skill.ShortShifts) && s.Shift < ShortShift;
                    (s.On, s.Shift, s.Streak, s.Fastest, s.Start) = (p.OnIce, 0, 0, 0, 0);
                    (s.Still, s.Front, s.Struck, s.TheirBreak, s.Slowed, s.Rushing, s.FooledFor, s.ReturnFor, s.Flying, s.Planted, s.Last, s.Outside, s.Deep) = (0, 0, 0, 0, 0, 0, 0, 0, false, false, false, false, false);
                }
                if (!p.OnIce)
                {
                    if (p.Energy > SpentUntil) s.Spent = false;
                    continue;
                }
                s.Shift++;
                var speed = p.Velocity.Length;
                // Never Stops: any real slowing, and it's gone.
                s.Fastest = Math.Max(speed, s.Fastest - CoreInfo.Dt);
                if (speed < 3 || speed < s.Fastest - NeverStopsSlack || p.DownTicks > 0) (s.Streak, s.Fastest) = (0, speed);
                else s.Streak += CoreInfo.Dt;
                // Start and Stop: the first strides after a hard stop.
                s.SinceFast = speed > 4.5 ? 0 : Math.Min(1000, s.SinceFast + 1);
                if (p.Can(Skill.StartAndStop) && speed < 1.2 && s.SinceFast < StoppedWithin) s.Start = StartFor;
                else if (s.Start > 0 && p.Intent.Move.Length > 0.3) s.Start--;
                s.Back = p.Intent.Has(IntentButtons.Backskate) ? Math.Min(BackpedalFor, s.Back + 1) : Math.Max(0, s.Back - 2);
                s.Covered = Puck.Carrier == p.Index && p.Intent.Has(IntentButtons.Protect) ? s.Covered + 1 : 0;
                if (s.Past > 0 && p.Action != ActionKind.Spin && (Puck.Carrier != p.Index || Vec2.Distance(_players[s.Past - 1].Position, p.Position) > 4)) s.Past = 0;
                s.Drag = Puck.Carrier == p.Index && p.Intent.Has(IntentButtons.Toe) ? DragLasts : Math.Max(0, s.Drag - 1);
                var burst = p.Can(Skill.TwoSpeeds) && Hustling(p);
                if (burst && !s.Burst) p.Energy = Math.Max(0, p.Energy - BurstCost);
                s.Burst = burst;
                if (p.Energy <= 0.5 && s.WindIn != Period && p.Can(Skill.SecondWind)) (p.Energy, s.WindIn) = (50, Period);
                Minds(p, ref s);
                Callings(p, ref s);
                if (p.Energy <= 0.5 && !s.Spent && p.Can(Skill.RedLine)) (s.Spent, s.Sits) = (true, 2);
            }
        }

        /// <summary>Slipstream: close behind whoever has the puck, going his way, the skating's free.</summary>
        private bool InTheDraught(PlayerState p)
        {
            if (!p.Can(Skill.Slipstream) || Puck.Carrier < 0 || Puck.Carrier == p.Index) return false;
            var c = _players[Puck.Carrier];
            var to = c.Position - p.Position;
            return c.Velocity.Length > 2 && to.Length < SlipstreamWithin && Vec2.Dot(to, c.Velocity) > 0;
        }

        /// <summary>He's asked to come off, or been told to: his line goes on without him until its next turn.</summary>
        private void AsksOff(PlayerState p)
        {
            if (p.Has != null && p.OnIce && p.Feats.Sits == 0 && Phase == MatchPhase.Play && Array.IndexOf(TargetUnit(Team(p.Side)), p.Index) >= 0) p.Feats.Sits = 1;
        }

        /// <summary>He's out of this turn (<see cref="SkillState.Sits"/>).</summary>
        private bool Sits(int i) => _players[i].Has != null && _players[i].Feats.Sits > 0;

        /// <summary>A line's turn has come: whoever was sitting one out has done it.</summary>
        private void TurnOf(int[] unit)
        {
            if (_skilled.Length == 0) return;
            foreach (var i in unit) if (_players[i].Has != null && _players[i].Feats.Sits > 0) _players[i].Feats.Sits--;
        }

        /// <summary>His input once anything he called has been heard.</summary>
        private SkaterIntent Heard(PlayerState p, SkaterIntent x)
        {
            if (x.Action == ActionKind.Call)
            {
                Called(p, x);
                x = new SkaterIntent(x.MoveX, x.MoveY, p.Intent.AimX, p.Intent.AimY, x.Buttons, p.Intent.Loft, p.Intent.Action);
            }
            else if (p.Has != null) p.Feats.LastCall = 0;
            return p.Has == null ? x : Within(p, x);
        }

        /// <summary>What he asked for, less what one of his skills has taken from him.</summary>
        private SkaterIntent Within(PlayerState p, SkaterIntent x)
        {
            if (x.Has(IntentButtons.ComeOff)) AsksOff(p);
            var (buttons, action, moveX) = (x.Buttons, x.Action, x.MoveX);
            var carrying = Puck.Carrier == p.Index;
            if (carrying && p.Can(Skill.NothingFancy)) buttons &= ~(IntentButtons.Stick | IntentButtons.Toe);
            if (carrying && p.Can(Skill.Puppeteer) && ActionSpec.Of(action).IsShot && !PadControl.Swinging(p) && !(p.Feats.Fed && Puck.CarryTicks < PuppeteerShoots) && !InShootout) (action, buttons) = (ActionKind.None, buttons & ~IntentButtons.Shoot);
            if (action == ActionKind.BodyCheck && p.Can(Skill.TheThief)) action = ActionKind.None;
            action = Moves(p, action, x, carrying);
            if (p.Can(Skill.StayHome) && Phase == MatchPhase.Play && AtHisLine(p) && moveX * AttackSign(p.Side) > 0) moveX = 0;
            return buttons == x.Buttons && action == x.Action && moveX == x.MoveX ? x : new SkaterIntent(moveX, x.MoveY, x.AimX, x.AimY, buttons, x.Loft, action);
        }

        private bool AtHisLine(PlayerState p) => p.Position.X * AttackSign(p.Side) > RinkGeometry.BlueLineX - p.Radius - 0.4;

        /// <summary>Stay Home: however he got there, he goes no further than their line.</summary>
        private void HoldAtTheLine(PlayerState p)
        {
            if (!p.Can(Skill.StayHome) || InShootout) return;
            var sign = AttackSign(p.Side);
            var most = RinkGeometry.BlueLineX - p.Radius;
            if (p.Position.X * sign <= most) return;
            p.Position = new Vec2(most * sign, p.Position.Y);
            if (p.Velocity.X * sign > 0) p.Velocity = new Vec2(0, p.Velocity.Y);
        }

        /// <summary>How hurried his shot is: by a man on him, unless that doesn't trouble him, or by one who has the whole front of his net.</summary>
        private double Rush(PlayerState p)
        {
            if (p.Action == ActionKind.OneHand) return 0; // that's what the arm's for
            var rush = p.Can(Skill.OffTheWrongFoot) ? 0 : Hurried(p) * Math.Max(0, 1 - NerveEach * p.Level(Skill.Nerve));
            foreach (var i in _skilled)
            {
                var q = _players[i];
                if (!q.OnIce || q.Side == p.Side || q.DownTicks > 0 || !q.Can(Skill.StayHome)) continue;
                var net = NetAttackedBy(p.Side);
                if (Vec2.Distance(p.Position, net.GoalCentre) < StayHomeFrom && Vec2.Dot(p.Position - net.GoalCentre, net.Facing) > 0 && Vec2.Distance(p.Position, q.Position) < StayHomeNear) return 1;
            }
            return rush;
        }

        private ShotMarks Marks(PlayerState p, ActionSpec spec, Vec2 dir, double speed)
        {
            var m = spec.Kind == ActionKind.SlapShot ? ShotMarks.Slap : ShotMarks.None;
            if (p.Can(Skill.AroundTheBlock) && p.Feats.Drag > 0) m |= ShotMarks.Dragged;
            if (p.Can(Skill.QuickDraw) && p.Feats.Fed && spec.NeedsPuck && Puck.CarryTicks <= QuickDrawWithin) m |= ShotMarks.Quick;
            if (p.Can(Skill.OneSpot) && OnHisSpot(p, spec, dir, p.ActionLoft, speed)) m |= ShotMarks.HisSpot;
            if (Studied(p, _players[Opponent(p.Side).Goalie], spec, dir, speed)) m |= ShotMarks.Studied;
            return m | Waited(p, spec);
        }

        /// <summary>What his skills do to how wild a shot or a pass is.</summary>
        private double Truer(PlayerState p, ActionSpec spec)
        {
            var back = p.Feats.StickAs == 1 && (spec.Kind == ActionKind.Backhand || spec.Kind == ActionKind.BackhandPass) ? 1.5 : 1;
            if (spec.IsPass) return SafeHands(p) && p.ActionAim.Length < 0.6 ? 0 : Math.Max(0.3, 1 - FlatEach * p.Level(Skill.FlatPass)) * back * (p.Feats.StickAs == 2 ? 1.3 : 1);
            if (!spec.IsShot) return 1;
            var by = Math.Max(0.3, 1 - SpreadEach * p.Level(Skill.TightSpread)) * (back > 1 ? back : p.Feats.StickAs == 1 ? 0.8 : p.Feats.StickAs == 3 ? 1.2 : 1);
            if (spec.Kind == ActionKind.OneTimer && p.Can(Skill.NeverSettles)) by *= 0.5;
            if (spec.Kind == ActionKind.SlapShot && p.Can(Skill.Knuckler)) by *= 1.6;
            return by;
        }

        /// <summary>He scored, hit or blocked: his line's a step quicker for a minute.</summary>
        private void Lifted(PlayerState p)
        {
            if (p.Can(Skill.Lift)) p.Feats.Lift = LiftFor;
        }

        /// <summary>One Spot: would this shot, going just where it's aimed, get there?</summary>
        private bool OnHisSpot(PlayerState p, ActionSpec spec, Vec2 dir, double loft, double speed) => OnSpot(p, spec, dir, loft, speed, (int)p.Level(Skill.OneSpot));

        private bool OnSpot(PlayerState p, ActionSpec spec, Vec2 dir, double loft, double speed, int spot)
        {
            var net = NetAttackedBy(p.Side);
            var out_ = net.GoalCentre.X - p.Blade.X;
            if (out_ * dir.X <= 1e-6) return false;
            var far = out_ / dir.X;
            var lift = spec.MinLift + (spec.MaxLift - spec.MinLift) * loft;
            var time = far / (speed * DetMath.Cos(lift));
            var (y, z) = (p.Blade.Y + dir.Y * far - net.GoalCentre.Y, speed * DetMath.Sin(lift) * time - 0.5 * 9.81 * time * time);
            var (wantY, wantZ) = Spot(spot, AttackSign(p.Side));
            return Math.Abs(y - wantY) < 0.36 && Math.Abs(Math.Max(0, z) - wantZ) < 0.45;
        }

        /// <summary>Where on the net each of the five is, across it and up, for a side attacking this way.</summary>
        public static (double Y, double Z) Spot(int spot, int attack)
        {
            if (spot == 5) return (0, 0.12);
            var right = spot % 2 == 0; // as he looks at it
            return ((right ? -attack : attack) * 0.62, spot <= 2 ? 0.88 : 0.15);
        }

        /// <summary>What the shot looks like to a goalie, by who took it and how.</summary>
        private void Disguise(PlayerState p, ref double react, ref double off)
        {
            var tipped = Shot.Tipped;
            if (!tipped && (_marks & ShotMarks.Dragged) != 0) (react, off) = (react * 1.35, off * 1.35);
            if (!tipped && (_marks & ShotMarks.Quick) != 0) (react, off) = (react * 1.30, off * 1.35);
            if (!tipped && (_marks & ShotMarks.HisSpot) != 0) (react, off) = (react * 1.30, off * 1.45);
            if (!tipped && (_marks & ShotMarks.Studied) != 0) (react, off) = (react * 1.12, off * 1.2);
            if ((_marks & ShotMarks.Slap) != 0 && p.Can(Skill.Knuckler)) off *= 1.9;
            if (!tipped && (_marks & ShotMarks.Waited) != 0) (react, off) = (react * 1.45, off * 2);
            if (!tipped && (_marks & ShotMarks.Early) != 0) (react, off) = (react * 0.65, off * 0.35);
            if (!tipped && (_marks & ShotMarks.FirstShot) != 0) (react, off) = (react * 0.4, off * 0.15);
            if (!tipped && p.Feats.Beaten > 0) (react, off) = (react * (1 + 0.12 * Math.Min(4, p.Feats.Beaten)), off * (1 + 0.2 * Math.Min(4, p.Feats.Beaten)));
            if (PassTaken(p.Side == Side.Home ? Side.Away : Side.Home)) (react, off) = (react * 0.75, off * 0.55);
            if (p.Feats.Signed > 0 && !tipped) (react, off) = (react * 1.3, off * 1.5);
            Read(_players[Opponent(p.Side).Goalie], ref react, ref off);
            if (p.Can(Skill.Heavy)) (react, off) = (react * 0.85, off * 0.6);
        }

        /// <summary>His shot can't be held: whatever stops it, it's lying there. For a second and a half nobody covers it either.</summary>
        private bool TooHeavy => _skilled.Length > 0 && Shot.Shooter >= 0 && _players[Shot.Shooter].Can(Skill.Heavy) && Tick - Shot.Tick < CoreInfo.TickRate * 2;

        /// <summary>In his own end, a man with nothing fancy about him keeps what he has.</summary>
        private bool SafeHands(PlayerState p) => p.Can(Skill.NothingFancy) && p.Position.X * AttackSign(p.Side) < -RinkGeometry.BlueLineX;

        /// <summary>He passed to a man who can't settle one down there: it's off his stick again.</summary>
        private bool OffHisStick(PlayerState p)
        {
            if (!p.Can(Skill.NeverSettles) || !InAttackingZone(p) || Puck.LastTouch < 0 || Puck.LastTouch == p.Index || _players[Puck.LastTouch].Side != p.Side || Puck.Velocity.XY.Length < 5) return false;
            var on = Puck.Velocity.XY - p.Velocity;
            Puck.Velocity = new Vec3(p.Velocity + on * 0.45 + new Vec2(-on.Y, on.X) * (0.35 * _rng.Range(-1, 1)), 0);
            Puck.LastTouch = p.Index;
            Puck.ReleasedBy = p.Index;
            Puck.ReleaseTicks = 40;
            Touched(p);
            return true;
        }

        /// <summary>A stick that's standing still, in the way of a man who passes through them.</summary>
        private bool Threaded(PlayerState stick)
        {
            if (_skilled.Length == 0 || Puck.LastTouch < 0) return false;
            var by = _players[Puck.LastTouch];
            return by.Side != stick.Side && by.Feats.Passing && by.Can(Skill.Puppeteer) && stick.Velocity.Length < 2.2 && Puck.Position.X * AttackSign(by.Side) > RinkGeometry.BlueLineX;
        }

        /// <summary>His slap shot goes through whoever is in front of it.</summary>
        private void PutDown(PlayerState p, Vec2 way)
        {
            p.Knock = new Knock { Kind = KnockKind.Fall, Push = way * 2.5, Lift = 0.3, Force = 1.2 };
            (p.DownTicks, p.StumbleTicks, p.Action) = (150, 0, ActionKind.None);
        }
    }
}
