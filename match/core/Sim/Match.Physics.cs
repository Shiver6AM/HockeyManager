using System;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Physics;
using HockeyGM.Match.Rink;

namespace HockeyGM.Match.Sim
{
    /// <summary>
    /// Stage 3: actions with phases, body contact, the carried puck's wobble, the loose puck's
    /// flight, pickups and stoppages. Every random draw here comes from the match's generator in a
    /// fixed order (player index order), so games stay deterministic.
    /// </summary>
    public sealed partial class Match
    {
        /// <summary>Who just released the puck can't touch it again for this long.</summary>
        public const int ReleaseGraceTicks = 12;
        public const int KnockdownTicks = 90;
        public const int LiftedTicks = 40;
        /// <summary>Puck height a stick can play.</summary>
        public const double StickHeight = 0.25;

        /// <summary>What the loose puck touched last tick (for tests, the viewer and later the rules).</summary>
        public PuckContact LastPuckContact { get; private set; }

        private PuckObstacle[] _obstacles = new PuckObstacle[0];
        private int _obstacleCount;

        // ------------------------------------------------------------------ actions

        /// <summary>Top speed while he gets his feet back under him.</summary>
        public const double StumbleSpeed = 0.55;

        /// <summary>How much of his speed a man rocked by a bump goes without, at most.</summary>
        public const double RockedSpeed = 0.35;

        // The league's sliders and the player's own physics (Settings, Physics) on top, 1 each unless they've been changed.
        private static double Within(double? v, double least, double most = 2) => Math.Max(least, Math.Min(most, v ?? 1));
        /// <summary>How hard body checks land, 0 to 2.</summary>
        public double Hitting => Within(Setup.Rules.Sliders.Hitting, 0);
        /// <summary>How fast everybody skates, 0.5 to 2.</summary>
        public double SkatingPace => Within(Setup.Rules.Sliders.Skating, 0.5);
        /// <summary>How hard shots leave the stick, 0.5 to 2.</summary>
        public double ShotPower => Within(Setup.Rules.Sliders.ShotPower, 0.5);
        /// <summary>How easily nets come off, 0 (never) to 3.</summary>
        public double NetsLoose => Within(Setup.Rules.Sliders.Nets, 0, 3);
        /// <summary>How fast everybody tires, 0 to 2.</summary>
        public double Tiring => Within(Setup.Rules.Sliders.Fatigue, 0);
        /// <summary>How the puck comes off the boards and slides.</summary>
        public PuckFeel Feel => new PuckFeel(Within(Setup.Rules.Sliders.Bounce, 0), Within(Setup.Rules.Sliders.Glide, 0.25));

        /// <summary>The share of his speed a man keeps with the puck on his stick.</summary>
        public const double CarryPace = 0.95;

        internal double SpeedScale(PlayerState p) => OwnSpeed(p) * SkatingPace * p.Pace;

        private double OwnSpeed(PlayerState p)
        {
            var carrying = Puck.Carrier == p.Index;
            var scale = p.Can(Skill.CoastToCoast) ? carrying ? CoastWith : CoastWithout : carrying ? CarryPace : 1.0;
            if (carrying && p.Can(Skill.AllTheTimeInTheWorld)) scale *= WorldPace;
            if (carrying && p.Can(Skill.WalkTheLine) && OnTheLine(p)) scale /= CarryPace;
            if (carrying && p.Intent.Has(IntentButtons.Protect) && !p.Can(Skill.Turtle)) scale *= ProtectSpeed; // shielding it, low and slow
            if (p.StumbleTicks > 0) scale *= StumbleSpeed;
            else scale *= 1 - RockedSpeed * p.Rocked;
            if (p.Action == ActionKind.None) return carrying && p.Intent.Has(IntentButtons.Shoot) ? scale * 0.85 : scale;
            var spec = ActionSpec.Of(p.Action);
            switch (p.Action)
            {
                case ActionKind.ShotBlock when p.ActionPhase != ActionPhase.Recovery:
                    return 0;
                case ActionKind.BodyCheck when p.ActionPhase != ActionPhase.Recovery:
                    return 1.08; // the stride into a hit
                case ActionKind.OneHand:
                case ActionKind.Spin:
                    return scale; // at full stride: that's the point of them
                case ActionKind.ReverseHit when p.ActionPhase != ActionPhase.Recovery:
                    return 0.7 * scale;
                case ActionKind.SlapPass when p.ActionPhase != ActionPhase.Recovery:
                case ActionKind.SlapShot when p.ActionPhase != ActionPhase.Recovery:
                case ActionKind.OneTimer when p.ActionPhase != ActionPhase.Recovery:
                    return 0.6 * scale;
            }
            return spec.IsShot || spec.IsPass ? 0.85 * scale : scale;
        }

        /// <summary>Start an action on a new request, then advance the one under way through its phases.</summary>
        private void StepAction(PlayerState p)
        {
            if (p.LiftedTicks > 0) p.LiftedTicks--;
            var req = p.Intent.Action;
            if (req != p.LastRequest && p.StumbleTicks == 0)
            {
                p.LastRequest = req;
                if (req != ActionKind.None && p.Action == ActionKind.None && p.DownTicks == 0 && !Smothered(p, req)) StartAction(p, req);
            }
            if (p.Action == ActionKind.None) return;
            // A person aims until the puck leaves the stick.
            if (req == p.Action && p.Intent.Has(IntentButtons.Direct) && ActionSpec.Of(req).IsShot && !p.ActionLanded && p.ActionPhase != ActionPhase.Recovery && p.Intent.Aim.Length > 1e-6)
                (p.ActionAim, p.ActionLoft) = (p.Intent.Aim, p.Intent.LoftFraction);
            if (p.DownTicks > 0)
            {
                p.Action = ActionKind.None;
                return;
            }
            var nearly = p.Action == ActionKind.BodyCheck && p.Intent.Has(IntentButtons.Direct) && AimHelp > 0 && !p.ActionLanded && p.ActionPhase != ActionPhase.Recovery && LineUp(p)
                && p.ActionPhase == ActionPhase.Release && p.ActionTicks < ActionSpec.Of(ActionKind.BodyCheck).Release + ReachesFor; // a step away: he finishes it

            var spec = ActionSpec.Of(p.Action);
            // Lost the puck during the windup: the shot or pass never happens.
            if (spec.NeedsPuck && p.ActionPhase == ActionPhase.Windup && Puck.Carrier != p.Index)
            {
                p.ActionPhase = ActionPhase.Recovery;
                p.ActionTicks = 0;
            }

            p.ActionTicks++;
            var length = p.ActionPhase == ActionPhase.Windup ? spec.Windup : p.ActionPhase == ActionPhase.Release ? spec.Release : spec.Recovery;
            if (p.ActionPhase == ActionPhase.Release) Defend(p);
            // A one-timer's swing meets the puck when it gets there.
            if (p.Action == ActionKind.OneTimer && p.ActionPhase == ActionPhase.Release && !p.ActionLanded) Launch(p, spec);
            if (p.ActionTicks < length || nearly) return;
            p.ActionTicks = 0;
            switch (p.ActionPhase)
            {
                case ActionPhase.Windup:
                    p.ActionPhase = ActionPhase.Release;
                    if (spec.IsShot || spec.IsPass || spec.NeedsPuck) Launch(p, spec);
                    break;
                case ActionPhase.Release:
                    if (_skilled.Length > 0 && p.Action == ActionKind.PokeCheck && !p.ActionLanded) Fooled(p);
                    p.ActionPhase = ActionPhase.Recovery;
                    break;
                default:
                    p.Action = ActionKind.None;
                    break;
            }
        }

        private void StartAction(PlayerState p, ActionKind kind)
        {
            var spec = ActionSpec.Of(kind);
            if (spec.NeedsPuck && Puck.Carrier != p.Index) return;
            p.Action = kind;
            p.ActionPhase = ActionPhase.Windup;
            p.ActionTicks = 0;
            p.ActionLanded = false;
            var aim = p.Intent.Aim;
            p.ActionAim = kind == ActionKind.ReverseHit && Comes(p) is { } him ? (him.Position - p.Position).Normalized() : aim.Length > 1e-6 ? aim : Vec2.FromAngle(p.Facing) * 0.7;
            p.ActionLoft = p.Intent.LoftFraction;
            // A puck already drawn back is windup done: a flick off the drawback has only the swing left.
            if (spec.DrawnBack && p.Drawback > 0)
            {
                p.ActionTicks = spec.Windup - spec.Until(p.Drawback);
                // How far a slap shot was wound up is how hard it goes: remembered until it's gone.
                if (kind == ActionKind.SlapShot) p.DrawbackGrace = Stick.DrawbackGraceTicks;
                else (p.Drawback, p.DrawbackGrace) = (0, 0);
            }
        }

        /// <summary>A person's hit goes at the man he's nearly pointing at: one this near (metres), and this little off his aim (radians).</summary>
        public const double LineUpWithin = 3.6, LineUpCone = 0.95;
        /// <summary>...and how hard his feet carry him round onto that line until he gets there, m/s².</summary>
        public const double LineUpPush = 45;
        /// <summary>...and how much longer he drives through it when the man is only a step away, ticks.</summary>
        public const int ReachesFor = 14;
        /// <summary>...and the last stride into him: from this far off (metres between them), closing at least this fast (m/s), as hard as his legs can (m/s²).</summary>
        public const double LungeFrom = 1.0, Lunge = 2.6, LungePush = 14;

        /// <summary>
        /// Aim help for a person's hit, as for his shot: from overhead half a metre off is a miss, and a shoulder that only catches
        /// the edge of a man does nothing to him. He steps into where the man will be, and square. True if he's a step away.
        /// </summary>
        private bool LineUp(PlayerState p)
        {
            var aim = p.ActionAim.Normalized();
            var least = LineUpCone;
            Vec2? at = null;
            PlayerState? mark = null;
            foreach (var q in _players)
            {
                if (!q.OnIce || q.IsGoalie || q.Side == p.Side || q.DownTicks > 0) continue;
                var gap = Vec2.Distance(q.Position, p.Position);
                if (gap > LineUpWithin) continue;
                var to = q.Position + (q.Velocity - p.Velocity * 0.5) * Math.Min(0.3, gap / 9) - p.Position;
                // The man with the puck is the one he means, if it's close.
                var off = Math.Abs(Skating.AngleBetween(aim, to)) - (Puck.Carrier == q.Index ? 0.3 : 0);
                if (off >= least) continue;
                least = off;
                at = to;
                mark = q;
            }
            if (!(at is Vec2 way) || way.Length < 1e-6) return false;
            p.ActionAim = way.Normalized() * p.ActionAim.Length;
            // His speed comes round onto it with him.
            p.Velocity += (p.ActionAim.Normalized() * p.Velocity.Length - p.Velocity).ClampLength(LineUpPush * CoreInfo.Dt);
            // Into it: his last stride closes on the man, however he's going, or a man skating away is never quite reached.
            if (p.Intent.Has(IntentButtons.Person) && mark is PlayerState him && way.Length < 2 * p.Radius + LungeFrom)
            {
                var n = way.Normalized();
                var short_ = Lunge - Vec2.Dot(p.Velocity - him.Velocity, n);
                if (short_ > 0) p.Velocity += n * Math.Min(short_, LungePush * CoreInfo.Dt);
            }
            return way.Length < 2 * p.Radius + 1.3;
        }

        /// <summary>The share of a shot's speed a man right on the shooter takes off it.</summary>
        public const double RushedSpeed = 0.2;

        /// <summary>Top speed while protecting the puck.</summary>
        public const double ProtectSpeed = 0.7;

        /// <summary>How fast a shot would leave his stick as things are.</summary>
        public double ShotSpeed(PlayerState p, ActionSpec spec)
        {
            var speed = spec.ShotSpeed(p.Ratings, p.Energy);
            if (spec.Kind == ActionKind.SlapShot) speed *= ActionSpec.SlapPower(p.Drawback);
            if (spec.Kind != ActionKind.OneTimer) speed *= 1 - RushedSpeed * Rush(p); // a man on him, he can't lean into it
            if (p.Has != null)
            {
                speed *= 1 + HardEach * p.Level(Skill.HardShot);
                if (p.Can(Skill.Cannon) && spec.Kind != ActionKind.SlapShot && Vec2.Distance(NetAttackedBy(p.Side).GoalCentre, p.Blade) > CannonFrom) speed *= 0.5;
                if (OnlyAPass(p)) speed *= 0.4;
                speed *= p.Feats.StickAs == 2 ? 1.05 : p.Feats.StickAs == 3 ? 0.97 : 1;
            }
            return speed * (1 - 0.25 * p.Jarred) * ShotPower;
        }

        /// <summary>The puck leaves the stick: direction from the aim, speed and accuracy from the ratings, lift from the loft.</summary>
        private void Launch(PlayerState p, ActionSpec spec)
        {
            if (Puck.Carrier != p.Index)
            {
                // A one-timer swings at whatever has arrived on the blade.
                if (p.Action != ActionKind.OneTimer || Puck.Carrier >= 0 || Puck.InNet) return;
                if (Passed(Puck.Position.XY - p.Blade, Puck.Velocity.XY - p.Velocity) > (p.Can(Skill.NeverSettles) ? 0.95 : 0.5) || Puck.Position.Z > StickHeight) return;
            }
            p.ActionLanded = true;
            var r = p.Ratings;
            var dir = p.ActionAim.Normalized();
            var power = Math.Min(1, p.ActionAim.Length);
            var speed = spec.IsShot ? ShotSpeed(p, spec) : spec.PassSpeed(r, power) * (1 - 0.25 * p.Jarred);
            var rating = spec.IsShot ? r?.Shooting ?? 50 : r?.Passing ?? 50;
            var marks = p.Has == null || !spec.IsShot ? ShotMarks.None : Marks(p, spec, dir, speed);
            if (p.Can(Skill.OneSpot) && spec.IsShot && (marks & ShotMarks.HisSpot) == 0) rating -= 20;
            var rush = (marks & ShotMarks.HisSpot) != 0 ? 0 : Rush(p);
            var assisted = spec.IsShot && Assisted(p, dir);
            var err = spec.Error(rating) * (spec.IsShot ? ShotError * (1 + (assisted ? AssistHurry : HurryError) * rush) : 1) * (1 + 0.8 * p.Rocked) * (1 + 1.2 * p.Jarred);
            if (assisted) err *= Helped(Help(spec.Kind, Vec2.Distance(NetAttackedBy(p.Side).GoalCentre, p.Blade)));
            if (p.Has != null) err *= Truer(p, spec);
            if (_skilled.Length > 0 && spec.IsPass) err *= PassNerves(p);
            if (p.PinnedBy >= 0) (speed, err) = (speed * 0.6, err * 1.6); // off the toe of his stick, with a man on his back
            var yaw = dir.Angle + err * (_rng.Next() + _rng.Next() - 1);
            var lift = spec.MinLift + (spec.MaxLift - spec.MinLift) * p.ActionLoft;
            // Sending it down the ice, he keeps it under the glass: how high it can go depends on how far off the boards are that way.
            if (!spec.IsPass && spec.Kind != ActionKind.FlipDump && !InAttackingZone(p)) lift = UnderTheGlass(p.Blade, dir, speed, lift);
            lift += err * 0.5 * (_rng.Next() + _rng.Next() - 1);
            lift = Math.Max(0, lift);
            var flat = Vec2.FromAngle(yaw) * (speed * DetMath.Cos(lift));
            Puck.Carrier = -1;
            Puck.InNet = false;
            Puck.Position = new Vec3(RinkGeometry.ClampInside(p.Blade, PuckState.Radius), 0);
            Puck.Velocity = new Vec3(flat, speed * DetMath.Sin(lift));
            Puck.LastTouch = p.Index;
            Puck.ReleasedBy = p.Index;
            Puck.ReleaseTicks = ReleaseGraceTicks;
            Puck.LooseTicks = 0; // from now the others have to read it
            Puck.Flipped = spec.Kind == ActionKind.FlipDump;
            Touched(p);
            if (spec.IsShot) Controls(p);
            Released(p);
            if (p.Has != null) (p.Feats.Passing, p.Feats.LookedOff, p.Feats.Drag) = (spec.IsPass, spec.IsPass && p.Can(Skill.LookOff) && Math.Abs(Skating.AngleBetween(Vec2.FromAngle(p.Facing), dir)) > LooksAway, 0);
            if (p.Has != null) Dropped(p, spec, dir);
            if (spec.Kind == ActionKind.SlapPass) Sold(p);
            _marks = marks;
            if (spec.IsShot) StartShot(p);
        }

        /// <summary>How far below the top of the glass he means to keep a puck he sends the length of the ice (metres).</summary>
        public const double GlassRoom = 0.9;

        /// <summary>The launch angle he wants, or the highest that still meets the boards well under the top of the glass.</summary>
        internal static double UnderTheGlass(Vec2 from, Vec2 dir, double speed, double lift)
        {
            var far = 0.0;
            var at = from;
            while (far < 70 && RinkGeometry.Contains(at)) at = from + dir * (far += 0.5);
            var top = PuckPhysics.GlassTop(RinkGeometry.ClampInside(at, 0)) - GlassRoom;
            for (; lift > 0.02; lift -= 0.02)
            {
                var t = far / (speed * DetMath.Cos(lift));
                if (speed * DetMath.Sin(lift) * t - 0.5 * PuckPhysics.Gravity * t * t <= top) break;
            }
            return Math.Max(0, lift);
        }

        /// <summary>
        /// Aim assist: how much of the usual spread a person's shot at the net keeps from inside the attacking zone, and
        /// how much a man on him widens it (<see cref="HurryError"/> for anyone else). His rating still sets the spread; a
        /// person has a fraction of a second to pick a spot from overhead, so most of the misses weren't his doing.
        /// </summary>
        public const double AssistCone = 0.3, AssistHurry = 1.5;
        /// <summary>From further out than this (metres) his spread stops growing with the distance: what it is on the net from here, it is from the blue line.</summary>
        public const double AssistRange = 9;
        /// <summary>...and a one-timer, the wildest shot there is, keeps this much of what's left.</summary>
        public const double AssistOneTimer = 0.6;
        /// <summary>The point man with a skate on the blue line counts as in the zone (metres).</summary>
        public const double AssistSlack = 1;

        /// <summary>The share of the usual spread a person's shot keeps from this far.</summary>
        public static double Help(ActionKind kind, double distance) =>
            AssistCone * (kind == ActionKind.OneTimer ? AssistOneTimer : 1) * AssistRange / Math.Max(AssistRange, distance);

        /// <summary>How much a person's shots and hits are steered at what he aims at, 0 to 2 (Settings).</summary>
        public double AimHelp => Within(Setup.Rules.Sliders.AimHelp, 0);

        /// <summary>That share with his own slider on it: all of the spread with no help, half of what's usually left with the most.</summary>
        private double Helped(double kept) => AimHelp <= 1 ? 1 + (kept - 1) * AimHelp : kept * (1.5 - 0.5 * AimHelp);

        /// <summary>A shot aimed within this of the middle of the net (radians) is a shot at the net.</summary>
        public const double AssistAngle = 0.5;

        /// <summary>Does a person's aim get help with this shot: from inside the attacking zone, at the net?</summary>
        public bool Assisted(PlayerState p, Vec2 dir)
        {
            if (!p.Intent.Has(IntentButtons.Direct) || !InAttackingZone(p, AssistSlack)) return false;
            return Math.Abs(Skating.AngleBetween(dir, NetAttackedBy(p.Side).GoalCentre - p.Blade)) < AssistAngle;
        }

        /// <summary>Over the other team's blue line, and not behind their net.</summary>
        public bool InAttackingZone(PlayerState p, double slack = 0)
        {
            var u = p.Position.X * AttackSign(p.Side);
            return u > RinkGeometry.BlueLineX - slack && u < RinkGeometry.GoalLineX;
        }

        /// <summary>One man can hold the puck this long (seconds) before the other side starts to read him.</summary>
        public const double ReadAfter = 6;
        /// <summary>By this long (seconds) they have him read, and every stick goes for where the puck will be.</summary>
        public const double ReadBy = 14;

        /// <summary>
        /// How well the defending side has read a man who won't give the puck up, 0 to 1. The AI moves it long before
        /// this matters; without it a person could skate in circles with the puck all night.
        /// </summary>
        public double Overheld => Puck.Carrier < 0 || _players[Puck.Carrier].IsGoalie || Phase != MatchPhase.Play ? 0
            : Math.Max(0, Math.Min(1, (Puck.CarryTicks * CoreInfo.Dt - ReadAfter) / (ReadBy - ReadAfter)));

        /// <summary>How often a stick that gets to the carrier's puck knocks it off him.</summary>
        private double PokeChance(PlayerState p, PlayerState c)
        {
            if (c.PinnedBy >= 0 && c.PinnedBy != p.Index && !c.Can(Skill.ThePuckIsYours)) return PokePinned; // it's sitting there in his feet
            return PokeOpen(p, c) * (Behind(p, c) ? FromBehind : 1);
        }

        /// <summary>A second man digging for the puck under a pinned one gets it this often; and from behind a man who's on his way, a stick gets round him this much less than it would from in front.</summary>
        public const double PokePinned = 0.6, FromBehind = 0.35;

        /// <summary>Is he behind the man with the puck: chasing him, or at his back if he's standing?</summary>
        public static bool Behind(PlayerState p, PlayerState c)
        {
            var way = c.Velocity.Length > 2 ? c.Velocity.Normalized() : Vec2.FromAngle(c.Facing);
            return Vec2.Dot((p.Position - c.Position).Normalized(), way) < -0.35;
        }

        private double PokeOpen(PlayerState p, PlayerState c)
        {
            var chance = PokeBase + 0.4 * (ActionSpec.Scale(p.Ratings?.Checking ?? 50) - ActionSpec.Scale(c.Ratings?.Handling ?? 50));
            chance = Math.Max(0.1, Math.Min(0.8, chance));
            if (c.Can(Skill.ThePuckIsYours)) return 0;
            chance = Math.Min(0.9, chance * KnowsHim(p, c));
            if (p.Feats.Lost > 0 && p.Can(Skill.GetItBack)) return 1;
            // A puck on the move is harder to poke; a protected one harder still.
            if (c.Intent.Has(IntentButtons.Stick)) chance *= 1 - 0.45 * Math.Min(1, c.BladeVelocity.Length / FullStroke);
            if (c.Intent.Has(IntentButtons.Protect)) chance *= 0.6;
            return chance + (0.9 - chance) * Overheld;
        }

        /// <summary>Even checking against even hands, a poke that reaches the puck gets it this often.</summary>
        public const double PokeBase = 0.35;
        /// <summary>A lift from behind is the honest way to get one back, so it keeps more of its chance than a poke does.</summary>
        public const double LiftFromBehind = 0.65;
        /// <summary>A stick held out has to come across the puck at least this fast (m/s, his hands only) to sweep it away.</summary>
        public const double SweepSpeed = 3.5;
        public const int SweepTicks = 30;

        /// <summary>
        /// A stick held out in one hand (<see cref="IntentButtons.Reach"/>) and swept across the carrier's puck: a poke without
        /// the lunge, if it's quick enough. Miss the puck and catch the man, and it's the same foul.
        /// </summary>
        private void Sweep(PlayerState p)
        {
            if (p.SweepWait > 0) p.SweepWait--;
            if (p.SweepWait > 0 || p.StickWait > 0 || p.IsGoalie || p.Action != ActionKind.None || !p.Intent.Has(IntentButtons.Reach) || p.HandOff < Grip.HandTicks || p.LiftedTicks > 0) return;
            if (Puck.Carrier < 0 || p.BladeVelocity.Length < SweepSpeed) return;
            var c = _players[Puck.Carrier];
            if (c.Side == p.Side || c.IsGoalie || Shielded(p) || Vec2.Distance(p.Blade, Puck.Position.XY) > 0.3) return;
            p.SweepWait = SweepTicks;
            if (_rng.Chance(PokeChance(p, c))) KnockLoose(c.Velocity + p.BladeVelocity.ClampLength(4), p.Index);
            else if (Vec2.Distance(p.Blade, c.Position) < 0.55) StickFoul(p, c);
        }

        /// <summary>A poke check or stick lift while it's live (body checks land in <see cref="Collide"/>).</summary>
        private void Defend(PlayerState p)
        {
            if (p.ActionLanded) return;
            var r = p.Ratings;
            switch (p.Action)
            {
                case ActionKind.PokeCheck:
                {
                    if (Vec2.Distance(p.Blade, Puck.Position.XY) > 0.35 + 0.35 * Overheld + (p.Feats.Lost > 0 && p.Can(Skill.GetItBack) ? 0.6 : 0) || Puck.Position.Z > StickHeight || Puck.InNet || Shielded(p))
                    {
                        // Missed the puck and caught the man.
                        if (Puck.Carrier >= 0 && _players[Puck.Carrier] is PlayerState man && man.Side != p.Side && !man.IsGoalie && Vec2.Distance(p.Blade, man.Position) < 0.55)
                        {
                            p.ActionLanded = true;
                            StickFoul(p, man);
                        }
                        return;
                    }
                    p.ActionLanded = true;
                    var away = (Puck.Position.XY - p.Position).Normalized();
                    if (Puck.Carrier >= 0)
                    {
                        var c = _players[Puck.Carrier];
                        if (c.Side == p.Side) return;
                        if (!_rng.Chance(PokeChance(p, c)))
                        {
                            if (_skilled.Length > 0) Fooled(p);
                            GoesDown(c, p);
                            return;
                        }
                        KnockLoose(c.Velocity + away * 4.0, p.Index);
                    }
                    else
                    {
                        Puck.Velocity = new Vec3(Puck.Velocity.XY + away * 4.0, 0);
                        Puck.LastTouch = p.Index;
                    }
                    return;
                }
                case ActionKind.StickLift:
                {
                    PlayerState? target = null;
                    var best = 0.6;
                    foreach (var q in _players)
                    {
                        if (!q.OnIce || q.Side == p.Side || q.IsGoalie) continue;
                        var d = Vec2.Distance(q.Blade, p.Blade);
                        if (d < best)
                        {
                            best = d;
                            target = q;
                        }
                    }
                    if (target == null) return;
                    p.ActionLanded = true;
                    target.LiftedTicks = LiftedTicks;
                    Lifts++;
                    LiftFoul(p, target);
                    GoesDown(target, p);
                    if (Puck.Carrier == target.Index && !target.Can(Skill.ThePuckIsYours))
                    {
                        var chance = 0.5 + 0.4 * (ActionSpec.Scale(r?.Checking ?? 50) - ActionSpec.Scale(target.Ratings?.Handling ?? 50));
                        chance = Math.Max(0.15, Math.Min(0.85, chance)) * KnowsHim(p, target);
                        if (_rng.Chance((chance + (0.9 - chance) * Overheld) * (Behind(p, target) ? LiftFromBehind : 1))) KnockLoose(target.Velocity * 0.6, p.Index);
                    }
                    return;
                }
            }
        }

        // ------------------------------------------------------------------ bodies

        private void Collide()
        {
            foreach (var t in new[] { Home, Away })
            {
                var g = _players[t.Goalie];
                g.WallHit = 0;
                Skating.Settle(g, CoreInfo.Dt);
            }
            for (var i = 0; i < _players.Count; i++)
            {
                var a = _players[i];
                if (!a.OnIce) continue;
                for (var j = i + 1; j < _players.Count; j++)
                {
                    var b = _players[j];
                    if (!b.OnIce) continue;
                    if (Vec2.Distance(a.Position, b.Position) >= a.Radius + b.Radius) continue;
                    if (Fight.Dropped && (Fight.Has(i) || Fight.Has(j))) continue;
                    if (a.DownTicks > 0 != b.DownTicks > 0 && (a.DownTicks > 0 ? Trip(b, a) : Trip(a, b))) continue;
                    if (_skilled.Length > 0 && a.Side != b.Side && (Rolls(a, b) || Rolls(b, a))) continue;
                    // What each can stand up to is what he had when they met, not after.
                    var n = (b.Position - a.Position).Normalized();
                    var (holdA, holdB) = (BodyContact.Hold(a, n, Puck.Carrier == a.Index), BodyContact.Hold(b, -n, Puck.Carrier == b.Index));
                    var (sawA, sawB) = (BodyContact.Sees(a, n, Puck.Carrier == a.Index), BodyContact.Sees(b, -n, Puck.Carrier == b.Index));
                    var opponents = a.Side != b.Side;
                    var (hitA, hitB) = (opponents && BodyContact.Hitting(a), opponents && BodyContact.Hitting(b));
                    var (wereA, wereB, wentA, wentB) = (a.Position, b.Position, a.Velocity, b.Velocity);
                    var (offA, offB) = (a.StumbleTicks > 0, b.StumbleTicks > 0);
                    if (!BodyContact.Resolve(a, b, opponents, out var met)) continue;
                    if (_skilled.Length > 0)
                    {
                        Stands(a, wereA, wentA, b);
                        Stands(b, wereB, wentB, a);
                    }
                    if (_skilled.Length > 0 && opponents && (Set(a, n) || Set(b, -n)))
                    {
                        var (me, him, to, was) = Set(a, n) ? (a, b, n, wentA) : (b, a, -n, wentB);
                        me.Velocity = was * 0.8;
                        Reversed(me, him, to, met);
                        continue;
                    }
                    if (hitA) a.ActionLanded = true;
                    if (hitB) b.ActionLanded = true;
                    if (!opponents || a.IsGoalie || b.IsGoalie)
                    {
                        if (opponents && met.Closing > RunsGoalie) Remember(a.IsGoalie ? b : a, a.IsGoalie ? a : b, false);
                        Brush(a, b, met, holdA, holdB, opponents);
                        continue;
                    }
                    var downB = TakeKnock(b, a, met.N, met, holdB, sawB, hitA);
                    var downA = TakeKnock(a, b, -met.N, met, holdA, sawA, hitB);
                    if (!hitA && !hitB && !downA && !downB && a.StumbleTicks == 0 && b.StumbleTicks == 0) Brush(a, b, met, holdA, holdB, true);
                    if (hitA) LandHit(a, b, met.Closing, downB, Vec2.Dot(wentA, n), offB);
                    if (hitB) LandHit(b, a, met.Closing, downA, Vec2.Dot(wentB, -n), offA);
                }
            }
            foreach (var p in _players)
            {
                if (!p.OnIce) continue;
                OffTheNet(p);
                if (!RinkGeometry.Contains(p.Position, p.Radius))
                {
                    var n = RinkGeometry.InwardNormal(p.Position);
                    p.Position = RinkGeometry.ClampInside(p.Position, p.Radius);
                    Skating.OffTheBoards(p, n);
                }
                if (p.WallHit > 0) IntoTheBoards(p);
            }
        }

        /// <summary>How close to a goal frame a skater's middle can get: he leans over it, so less than his width.</summary>
        public const double NetRoom = 0.25;

        /// <summary>A skater can't go through a goal frame: he's turned along it. The goalie finds his own way round (<see cref="GoalieWay"/>).</summary>
        private void OffTheNet(PlayerState p)
        {
            if (p.IsGoalie) return;
            p.Position = RinkGeometry.Net(p.Position.X > 0 ? 1 : -1).KeepOut(p.Position, NetRoom, out var way);
            var into = Vec2.Dot(p.Velocity, way);
            if (into >= 0) return;
            p.Velocity -= way * into;
            if (into < -1) IntoTheNet(p, p.Position.X > 0 ? 1 : 0, -way, -into);
        }

        /// <summary>What meeting another man does to him: nothing much, off balance, or off his feet, and the puck off his stick. True if he went down.</summary>
        private bool TakeKnock(PlayerState p, PlayerState by, Vec2 way, in BodyContact.Meeting met, double hold, bool saw, bool check)
        {
            if (Phase != MatchPhase.Play || p.DownTicks > 0 || p.Feats.Flying) return false;
            var luck = (_rng.Next() + _rng.Next() + _rng.Next() - 1.5) * 2;
            var blow = check || BodyContact.Hitting(p) || p.Action == ActionKind.BodyCheck && !p.Intent.Has(IntentButtons.Person) ? 1 : saw ? BodyContact.RideOff : BodyContact.Blindside;
            var knock = BodyContact.Judge(p, way, met.Shove * blow * (check ? Hitting : 1), met.Across, hold, luck);
            var ranOver = RunOver(p, by, way, ref knock);
            if (knock.Kind == KnockKind.None || (knock.Kind == KnockKind.Bump && !check)) return false; // leaning on each other
            p.Knock = knock;
            var lasts = BodyContact.Lasts(knock);
            var down = knock.Kind >= KnockKind.Fall;
            if (down)
            {
                (p.DownTicks, p.StumbleTicks) = (lasts, 0);
                HurtByFall(p, knock);
            }
            else p.StumbleTicks = Math.Max(p.StumbleTicks, lasts);
            if (knock.Kind >= KnockKind.Stumble && !BodyContact.Hitting(p)) p.Action = ActionKind.None;
            // The harder he's rocked, the likelier it comes off his stick; good hands keep more of them.
            var hands = ActionSpec.Scale(p.Ratings?.Handling ?? 50);
            if (Puck.Carrier == p.Index && !(SafeHands(p) && !down) && (down || check && p.Can(Skill.ThePuckIsYours) || _rng.Chance((0.12 + 0.60 * (knock.Force - 0.25)) * (1.3 - 0.6 * hands)))) KnockLoose(p.Velocity, by.Index);
            if (ranOver && !check) LandHit(by, p, met.Closing, down, met.Closing, false);
            return down;
        }

        private void LandHit(PlayerState hitter, PlayerState target, double closing, bool down, double own = 0, bool falling = false, bool foul = true)
        {
            hitter.Hits++;
            if (hitter.Can(Skill.PaidInBlood)) hitter.Energy = Math.Min(100, hitter.Energy + BloodGives);
            Lifted(hitter);
            Emit("hit", hitter.Side, hitter.Id, target.Id, at: target.Position);
            Landed(hitter, target, closing, down);
            if (foul) HitFoul(hitter, target, own, falling, down);
        }

        // ------------------------------------------------------------------ the puck

        /// <summary>A flipped puck comes down tumbling, and keeps this much of its way along the ice: it skids on, a good deal slower than a flat one. (At 0.45 it looked stuck where it fell.)</summary>
        public const double FlipKeeps = 0.75;

        /// <summary>Stick lifts that got a stick (for tests, and to be heard).</summary>
        public int Lifts { get; private set; }

        /// <summary>Move the puck one tick. False if it went out of play or into a net, which stops play.</summary>
        private bool MovePuck()
        {
            if (Puck.ReleaseTicks > 0 && --Puck.ReleaseTicks == 0) Puck.ReleasedBy = -1;
            Puck.LooseTicks++;
            LastPuckContact = PuckContact.None;
            KnockDown();
            if (Puck.Carrier >= 0)
            {
                Puck.Flipped = false;
                _players[Puck.Carrier].HadIt = Tick;
                Carry(_players[Puck.Carrier]);
                if (Puck.Carrier >= 0 && Puck.CarryTicks == ControlTicks) Controls(_players[Puck.Carrier]);
                if (Puck.Carrier >= 0) return true;
            }

            TryTips();
            if (_obstacles.Length < _players.Count) _obstacles = new PuckObstacle[_players.Count];
            _obstacleCount = 0;
            foreach (var p in _players)
            {
                if (!p.OnIce || p.Index == Puck.ReleasedBy) continue;
                if (p.IsGoalie) continue; // his gear is its own shape (SetGear)
                if (p.Action == ActionKind.ShotBlock && p.ActionPhase == ActionPhase.Release) AddObstacle(new PuckObstacle(p.Index, p.Position, 0.6, 0.7, p.Velocity, 0.05));
                else if (p.DownTicks > 0) AddObstacle(new PuckObstacle(p.Index, p.Position, 0.6, 0.4, p.Velocity, 0.10));
                else if (Shot.Active && Shot.Side != p.Side && (_marks & ShotMarks.Dragged) != 0) continue; // round him
                else AddObstacle(new PuckObstacle(p.Index, p.Position, p.Radius * (!Shot.Active ? 1 : Shot.Side != p.Side ? ShotBodyWidth * Within(Setup.Rules.Sliders.Blocking, 0) * (Shot.Shooter >= 0 && _players[Shot.Shooter].Can(Skill.AroundTheBlock) ? 1.5 : 1) : OwnShotWidth), p.BodyHeight, p.Velocity, 0.14));
            }
            var pos = Puck.Position;
            var vel = Puck.Velocity;
            var inNet = Puck.InNet;
            var span = new ReadOnlySpan<PuckObstacle>(_obstacles, 0, _obstacleCount);
            var gear = new ReadOnlySpan<GearPlate>(_gear, 0, SetGear());
            LastPuckContact = PuckPhysics.Step(ref pos, ref vel, ref inNet, CoreInfo.Dt, span, gear, out var hit, out var struck, out var into, Feel);
            Puck.Position = pos;
            Puck.Velocity = vel;
            Puck.InNet = inNet;
            if (Puck.Flipped && (LastPuckContact & (PuckContact.Ice | PuckContact.Body | PuckContact.Gear)) != 0)
            {
                Puck.Flipped = false;
                Puck.Velocity = new Vec3(Puck.Velocity.XY * FlipKeeps, Puck.Velocity.Z);
            }
            Banked();
            if (hit >= 0)
            {
                Puck.LastTouch = hit;
                Touched(_players[hit]);
            }
            if (struck >= 0)
            {
                if (!Puck.InNet) OffTheGoalie(gear[struck], into); // off him and in is in
            }
            var outOfPlay = (LastPuckContact & PuckContact.OutOfPlay) != 0;
            var deflected = hit >= 0 || (LastPuckContact & (PuckContact.Boards | PuckContact.Glass | PuckContact.Post | PuckContact.Crossbar | PuckContact.NetOutside | PuckContact.Body | PuckContact.Gear)) != 0;
            if (InShootout)
            {
                if (Puck.InNet || outOfPlay)
                {
                    ShootoutPuckDead();
                    return false;
                }
                ShotTick(hit);
                PickUp();
                return true;
            }
            if (Puck.InNet)
            {
                PuckInNet();
                if (IsOvertime && Phase == MatchPhase.Play) Emit("period-end", null); // sudden death
                Stop(StoppageReason.InNet, RinkGeometry.CentreDot);
                return false;
            }
            ShotTick(hit);
            if (outOfPlay)
            {
                EndShot();
                OverTheGlass(deflected);
                return false;
            }
            if (deflected) _cleanRelease = -1;
            PickUp();
            return true;
        }

        private void AddObstacle(PuckObstacle o) => _obstacles[_obstacleCount++] = o;

        /// <summary>
        /// Play has stopped: skaters coast to a stop (they can still skate, but no actions), a puck in
        /// the net settles in the mesh, and a puck over the glass is gone.
        /// </summary>
        private void StoppageTick()
        {
            foreach (var p in _players)
            {
                if (!p.OnIce || p.IsGoalie || Fight.Dropped && Fight.Has(p.Index)) continue; // (Match.Fight.cs)
                p.Action = ActionKind.None;
                Skating.Step(p, 1.0, CoreInfo.Dt);
            }
            Collide();
            foreach (var p in _players)
            {
                if (!p.OnIce) continue;
                Grip.Step(this, p);
                Stick.Step(p, CoreInfo.Dt);
            }
            if (Puck.InNet)
            {
                var pos = Puck.Position;
                var vel = Puck.Velocity;
                var inNet = true;
                PuckPhysics.Step(ref pos, ref vel, ref inNet, CoreInfo.Dt, Feel);
                Puck.Position = pos;
                Puck.Velocity = vel;
            }
        }

        /// <summary>Blade speed (relative to the body) of a full stroke: the hardest flick, the fastest hands.</summary>
        public const double FullStroke = 10.0;

        /// <summary>
        /// The carrier's body is between a poking stick and the puck: the stick can't get there
        /// without going through him (it catches the man instead).
        /// </summary>
        private bool Shielded(PlayerState poker)
        {
            if (Puck.Carrier < 0) return false;
            var c = _players[Puck.Carrier];
            if (c.Side == poker.Side || c.IsGoalie) return false;
            var from = poker.Position;
            var to = Puck.Position.XY;
            var d = to - from;
            var len2 = d.LengthSquared;
            if (len2 < 1e-9) return false;
            var t = Vec2.Dot(c.Position - from, d) / len2;
            if (t <= 0 || t >= 1) return false;
            return Vec2.Distance(from + d * t, c.Position) < c.Radius * 0.9;
        }

        /// <summary>A man this close (metres) starts to hurry a shooter; right on him it's a full 1.</summary>
        public const double HurryDistance = 3.0;
        /// <summary>How much wilder a fully hurried shot is.</summary>
        public const double HurryError = 5;
        /// <summary>How much wilder a shot is than a pass by the same hands.</summary>
        public const double ShotError = 1.68;
        /// <summary>Sticks, legs and gloves make a man wider against the other side's shots than his body is.</summary>
        public const double ShotBodyWidth = 1.7;

        /// <summary>His own side's shot he gets out of the way of: he's there to be seen past, not to block it.</summary>
        public const double OwnShotWidth = 0.45;

        /// <summary>How much a shooter is hurried, 0 to 1, by the nearest opponent.</summary>
        public double Hurried(PlayerState p)
        {
            var near = HurryDistance;
            foreach (var q in _players)
                if (q.OnIce && !q.IsGoalie && q.Side != p.Side && q.DownTicks == 0) near = Math.Min(near, Vec2.Distance(q.Position, p.Position));
            return Math.Max(0, Math.Min(1, (HurryDistance - near) / (HurryDistance - 1.0)));
        }

        /// <summary>The carried puck rides the blade with a wobble that grows with speed and pressure and shrinks with handling.</summary>
        private void Carry(PlayerState c)
        {
            if (!c.OnIce || c.DownTicks > 0)
            {
                KnockLoose(c.Velocity, c.Index);
                return;
            }
            var old = Puck.Position.XY;
            Vec2 at;
            var up = 0.0;
            if (c.IsGoalie)
            {
                var held = HeldAt(c);
                (at, up) = (held.XY, held.Z);
            }
            else
            {
                var amp = WobbleAmplitude(c);
                var t = Puck.CarryTicks * CoreInfo.Dt;
                var w = 2 * Math.PI * 1.3;
                var f = Vec2.FromAngle(c.Facing);
                var side = new Vec2(-f.Y, f.X);
                var offset = f * (amp * DetMath.Sin(w * t + Puck.WobblePhase)) + side * (amp * 0.6 * DetMath.Sin(1.7 * w * t + 2 * Puck.WobblePhase));
                at = c.Blade + offset;
                // A big wobble can get away from him.
                if (amp > LoseWobble && !SafeHands(c) && _rng.Chance((amp - LoseWobble) * 5.0 * CoreInfo.Dt))
                {
                    Puck.Position = new Vec3(RinkGeometry.ClampInside(at, PuckState.Radius), 0);
                    KnockLoose(c.Velocity + offset.Normalized() * 1.5, c.Index);
                    return;
                }
            }
            at = RinkGeometry.ClampInside(at, PuckState.Radius);
            if (!c.IsGoalie) at = RinkGeometry.Net(at.X > 0 ? 1 : -1).KeepStickOut(at, PuckState.Radius);
            Puck.Velocity = new Vec3((at - old) / CoreInfo.Dt, 0);
            Puck.Position = new Vec3(at, up);
            Puck.CarryTicks++;
        }

        /// <summary>Above this wobble (metres) the carrier starts to lose the puck.</summary>
        public const double LoseWobble = 0.09;

        /// <summary>How far the carried puck strays from the blade's centre, metres.</summary>
        public double WobbleAmplitude(PlayerState c)
        {
            var speedFrac = Math.Min(1.2, c.Velocity.Length / c.Skating.TopSpeed);
            var pressure = Busy(c);
            var handling = ActionSpec.Scale(c.Ratings?.Handling ?? 50);
            var amp = 0.03 + 0.08 * speedFrac + 0.10 * pressure;
            if (c.Intent.Has(IntentButtons.Stick))
            {
                // Quick hands and a long reach cost control; good hands pay less for both.
                amp += 0.05 * Math.Min(1.2, c.BladeVelocity.Length / FullStroke);
                amp += 0.05 * Math.Max(0, Vec2.Distance(c.Blade, c.Position) / c.Reach - 0.8) / 0.2;
            }
            amp += 0.03 * c.Jarred;
            if (c.Intent.Has(IntentButtons.Protect)) amp *= 0.7;
            return amp * (1.15 - 0.7 * handling) * Math.Max(0.3, 1 - CloseEach * c.Level(Skill.CloseControl));
        }

        /// <summary>How close the other team is to the carrier's puck: 0 with nobody within a couple of sticks, 1 on it.</summary>
        public double Busy(PlayerState c)
        {
            var pressure = 0.0;
            foreach (var q in _players)
            {
                if (!q.OnIce || q.Side == c.Side || q.IsGoalie || q.DownTicks > 0) continue;
                var d = Math.Min(Vec2.Distance(q.Blade, Puck.Position.XY), Vec2.Distance(q.Position, Puck.Position.XY));
                pressure = Math.Max(pressure, Math.Max(0, Math.Min(1, 1 - d / 2.5)));
            }
            return pressure;
        }

        /// <summary>What an ordinary stretch of a shift takes out of him, and skating all out, as shares of the usual drain.</summary>
        public const double EasyDrain = 0.75, HustleDrain = 2.0;

        /// <summary>He's skating all out, and going somewhere.</summary>
        public static bool Hustling(PlayerState p) => p.Intent.Has(IntentButtons.Hustle) && p.Intent.Move.Length > 0.5 && p.DownTicks == 0;

        /// <summary>A skater who loses the puck can't get his stick back on it at once.</summary>
        public const int FumbleTicks = 20;

        private void KnockLoose(Vec2 velocity, int touchedBy)
        {
            var loser = Puck.Carrier;
            if (loser >= 0 && _players[loser].Has != null)
            {
                _players[loser].Feats.Lost = GetItBackFor;
                velocity = OffTheBoards(_players[loser], velocity);
            }
            Puck.Carrier = -1;
            Puck.Velocity = new Vec3(velocity, 0);
            Puck.Position = new Vec3(Puck.Position.XY, 0);
            Puck.LastTouch = touchedBy;
            Puck.ReleasedBy = loser;
            Puck.ReleaseTicks = loser >= 0 ? FumbleTicks : 0;
        }

        /// <summary>Seconds before a stick on the other team goes after a pass or shot: from this down to half of it with defIQ.</summary>
        public const double StickReaction = 0.045;

        /// <summary>...and what a passer allows for it when he judges whether a lane is open (seconds): he's careful.</summary>
        public const double LaneRead = 0.225;

        /// <summary>Has he read the pass yet? His blade stays where it was until he has (a pass straight at it is still his).</summary>
        private bool Reacted(PlayerState p) =>
            Puck.LastTouch < 0 || _players[Puck.LastTouch].Side == p.Side || p.Can(Skill.StickInTheLane)
            || Puck.LooseTicks >= StickReaction * (_players[Puck.LastTouch].Feats.LookedOff ? 5 : 1) * Level(p.Side).Reaction * (1 - 0.5 * ActionSpec.Scale(p.Ratings?.DefIQ ?? 50)) * CoreInfo.TickRate;

        /// <summary>How far ahead (seconds) he reads a loose puck's way: a teammate's pass from the moment it leaves, anything else late.</summary>
        private double ReadsAhead(PlayerState p) => Puck.LastTouch >= 0 && Puck.LastTouch != p.Index && _players[Puck.LastTouch].Side == p.Side ? 0.6 : 0.12;

        /// <summary>The share of his usual reach within which he can stop the other team's pass going by at speed.</summary>
        public const double QuickReach = 0.38;

        /// <summary>A loose puck low enough to play goes to the nearest blade (or goalie) that can take it at its speed.</summary>
        private void PickUp()
        {
            if (Puck.InNet || Puck.Position.Z > StickHeight + 0.75) return;
            PlayerState? best = null;
            var bestDist = double.MaxValue;
            var pxy = Puck.Position.XY;
            foreach (var p in _players)
            {
                if (!p.OnIce || p.DownTicks > 0 || p.LiftedTicks > 0 || p.Index == Puck.ReleasedBy) continue;
                double d;
                if (p.IsGoalie)
                {
                    if (Shot.Active && Shot.OnNet) continue; // ShotTick decides that one
                    if (Team(p.Side).GoaliePulled) continue; // on his way to the bench
                    // With room, he stops it on his stick. With someone coming he covers it instead (TryCover).
                    d = Vec2.Distance(p.Position, pxy);
                    if (d > 0.75 || Puck.Position.Z > 0.3 || (Puck.Velocity.XY - p.Velocity).Length > (p.GoalieOut ? StopsInFront + 1 : 8) || Tick - _lastSave < 12) continue;
                    if (!InShootout && NearestOpponent(p, pxy) < CoverPressure && Vec2.Dot(p.Position - RinkGeometry.Net(-AttackSign(p.Side)).GoalCentre, new Vec2(AttackSign(p.Side), 0)) > 0) continue;
                }
                else
                {
                    if (Puck.Position.Z > StickHeight) continue;
                    if (StaysOff(p) || Threaded(p)) continue;
                    if (p.Action == ActionKind.OneTimer || (p.Action != ActionKind.None && p.ActionPhase == ActionPhase.Release && ActionSpec.Of(p.Action).NeedsPuck)) continue;
                    var handling = ActionSpec.Scale(p.Ratings?.Handling ?? 50);
                    d = Passed(pxy - p.Blade, Puck.Velocity.XY - p.Velocity);
                    var soft = SoftLanding(p);
                    // The other team's pass, moving: he has to be right on it, where a receiver only has to cushion it.
                    if (_skilled.Length > 0 && Scraps(p) && d < ScrapsReach && (Puck.Velocity.XY - p.Velocity).Length < 25)
                    {
                        best = p;
                        break;
                    }
                    var quick = Puck.LastTouch >= 0 && _players[Puck.LastTouch].Side != p.Side && (Puck.Velocity.XY - p.Velocity).Length > 9;
                    if (d > (0.3 + 0.15 * handling) * (quick ? p.Can(Skill.StickInTheLane) ? 2 * QuickReach : QuickReach : 1) * (1 - 0.35 * p.Jarred) * (soft ? 1.5 : 1)) continue;
                    if ((Puck.Velocity.XY - p.Velocity).Length > 14 + 16 * handling && !soft) continue;
                }
                if (d < bestDist)
                {
                    bestDist = d;
                    best = p;
                }
            }
            if (best == null || OffHisStick(best)) return;
            var on = Puck.Velocity.XY - best.Velocity;
            if (!best.IsGoalie && best.Intent.Has(IntentButtons.Reach) && best.HandOff > Grip.HandTicks / 2 && on.Length > Grip.OneHandCatch && !SoftLanding(best))
            {
                // One hand can stop a hard pass, not catch it: it drops off his blade.
                var side = _rng.Range(-1, 1);
                Puck.Velocity = new Vec3(best.Velocity + on * 0.18 + new Vec2(-on.Y, on.X) * (0.15 * side), 0);
                Puck.LastTouch = best.Index;
                Puck.ReleasedBy = best.Index;
                Puck.ReleaseTicks = Grip.HandTicks;
                Touched(best);
                return;
            }
            TakePuck(best);
        }

        /// <summary>The closest the puck came to the blade over the last tick: a fast one moves a third of a metre in it.</summary>
        private static double Passed(Vec2 now, Vec2 relative)
        {
            var step = relative * CoreInfo.Dt;
            var len2 = step.LengthSquared;
            if (len2 < 1e-9) return now.Length;
            var back = Math.Max(0, Math.Min(1, Vec2.Dot(now, step) / len2));
            return (now - step * back).Length;
        }

        private void TakePuck(PlayerState p)
        {
            _froze = false;
            Puck.Carrier = p.Index;
            Puck.InNet = false;
            Puck.CarryTicks = 0;
            Puck.LooseTicks = 0;
            Puck.WobblePhase = _rng.Range(0, 2 * Math.PI);
            var from = Puck.LastTouch;
            if (_skilled.Length > 0)
            {
                Changed(p, from);
                p.Feats.Fed = from >= 0 && from != p.Index && _players[from].Side == p.Side;
                if (from >= 0 && _players[from].Has != null && _players[from].Side != p.Side) _players[from].Feats.Lost = GetItBackFor;
            }
            Puck.LastTouch = p.Index;
            Puck.ReleasedBy = -1;
            Puck.ReleaseTicks = 0;
            if (p.IsGoalie) p.Keeper.Hold = HoldKind.Stick;
            Puck.Position = new Vec3(p.IsGoalie ? p.Position + Vec2.FromAngle(p.Facing) * 0.5 : p.Blade, 0);
            Puck.Velocity = new Vec3(p.Velocity, 0);
            Touched(p);
            if (p.IsGoalie) Controls(p);
        }

        private void ResetPuck(Vec3 at)
        {
            Puck.Carrier = -1;
            Puck.Position = at;
            Puck.Velocity = Vec3.Zero;
            Puck.InNet = false;
            Puck.LastTouch = -1;
            Puck.ReleasedBy = -1;
            Puck.ReleaseTicks = 0;
            Puck.CarryTicks = 0;
            Puck.LooseTicks = 0;
            Puck.Flipped = false;
        }

        private static void ResetBody(PlayerState p)
        {
            p.Action = ActionKind.None;
            p.ActionTicks = 0;
            p.DownTicks = 0;
            p.StumbleTicks = 0;
            (p.Rocked, p.WallHit, p.Jarred, p.StickWait, p.LegWait) = (0, 0, 0, 0, 0);
            p.Knock = default;
            p.LiftedTicks = 0;
            (p.PinnedBy, p.PinTicks, p.PinLost, p.PinFree, p.PinWait) = (-1, 0, 0, 0, 0);
            p.GloveTicks = 0;
            p.GloveWait = 0;
            p.Keeper.Reset();
        }
    }
}
