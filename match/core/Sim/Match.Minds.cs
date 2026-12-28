using System;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Physics;
using HockeyGM.Match.Rink;

namespace HockeyGM.Match.Sim
{
    /// <summary>
    /// The skills that change what other people do: who comes at him, who goes with him, who loses his head. The match says here what is so; the teams'
    /// thinking (AI/TeamBrain, AI/TeamAI, AI/Decisions) asks it. In a game where nobody has skills every answer is no, at once.
    /// </summary>
    public sealed partial class Match
    {
        public const double Standing = 1.6, StandsFor = 1.5, WorldPace = 0.75, HalfPace = 0.62, ShadowNear = 4.5, ShadowPace = 0.88, ShadowPush = 0.75, ShadowTires = 1.5, FlyingAt = 0.88;
        public const double DoorWithin = 4.6, HashMarks = 7.5, ScrapsWithin = 3.6, ScrapsReach = 1.5, EyesPush = 0.45, CoastBack = 1.7, StaysAbove = 40, BankWithin = 7, DropsAt = 0.22;
        public const int ReelFor = 4 * CoreInfo.TickRate, StruckFor = 3 * CoreInfo.TickRate, StaleAfter = 10 * CoreInfo.TickRate, SlowedFor = 3 * CoreInfo.TickRate, RushingFor = 5 * CoreInfo.TickRate, AngryFor = 60 * CoreInfo.TickRate;
        public const int PatienceAfter = 2 * CoreInfo.TickRate, PatienceBefore = CoreInfo.TickRate, FlatFor = CoreInfo.TickRate, FooledFor = 85, ReturnFor = 5 * CoreInfo.TickRate, WorkedOutAfter = 4;

        /// <summary>The one he chose before the game: the skill's number is 2 and up from the first man in the setup, or 1 to leave it to him.</summary>
        internal PlayerState? Chosen(PlayerState p, Skill s)
        {
            var n = (int)p.Level(s) - 2;
            if (n >= 0 && n < _players.Count) return _players[n];
            PlayerState? best = null;
            foreach (var q in _players)
                if (q != p && !q.IsGoalie && (q.Side == p.Side) == (s == Skill.NobodyTouchesHim) && (s == Skill.NobodyTouchesHim || !IsDefence(q)) && (best == null || q.Setup.Overall > best.Setup.Overall)) best = q;
            return best;
        }

        /// <summary>What a skilled man's skills do to the others' legs. (Part of <see cref="Uplift"/>: from the snapshot and nothing else.)</summary>
        private void Others(PlayerState me)
        {
            ref var s = ref me.Feats;
            if (!me.OnIce) return;
            var carrying = Puck.Carrier == me.Index;
            // "Your team won't go with you if you hurry."
            var hurries = carrying && me.Can(Skill.SlowTheGame) && Math.Abs(me.Position.X) < RinkGeometry.BlueLineX && me.Velocity.Length > 0.7 * me.Skating.TopSpeed;
            var shadow = me.Can(Skill.TheShadow) ? Chosen(me, Skill.TheShadow) : null;
            var ward = me.Can(Skill.NobodyTouchesHim) ? Chosen(me, Skill.NobodyTouchesHim) : null;
            foreach (var p in _players)
            {
                if (p.IsGoalie || !p.OnIce || p == me) continue;
                if (p.Side == me.Side)
                {
                    if (s.Struck > 0) (p.Pace, p.Push) = (p.Pace * 1.07, p.Push * 1.3);
                    if (s.Rushing > 0) p.Pace *= 1.04;
                    if (hurries) p.Pace *= 0.82;
                    if (p == ward) p.Pace *= 1.03;
                    continue;
                }
                if (s.TheirBreak > 0) (p.Pace, p.Push) = (p.Pace * 1.07, p.Push * 1.3);
                if (s.Slowed > 0) p.Pace *= 0.88;
                if (p == shadow && Vec2.Distance(p.Position, me.Position) < ShadowNear) (p.Pace, p.Push, p.Thrift) = (p.Pace * ShadowPace, p.Push * ShadowPush, p.Thrift * ShadowTires);
            }
        }

        /// <summary>What these skills keep count of, once a tick, for a man on the ice.</summary>
        private void Minds(PlayerState p, ref SkillState s)
        {
            int Down(int n) => n > 0 ? n - 1 : 0;
            (s.Struck, s.TheirBreak, s.Slowed, s.Rushing, s.Angry, s.FooledFor, s.ReturnFor) = (Down(s.Struck), Down(s.TheirBreak), Down(s.Slowed), Down(s.Rushing), Down(s.Angry), Down(s.FooledFor), Down(s.ReturnFor));
            var sign = AttackSign(p.Side);
            var u = p.Position.X * sign;
            var speed = p.Velocity.Length;
            var carrying = Puck.Carrier == p.Index;
            var held = Puck.Carrier >= 0 ? _players[Puck.Carrier].Side == p.Side : s.Ours > 0 && (Puck.LastTouch < 0 || _players[Puck.LastTouch].Side == p.Side);
            s.Ours = held ? s.Ours + 1 : 0;
            s.Still = carrying && speed < Standing ? s.Still + CoreInfo.Dt : 0;
            var net = NetAttackedBy(p.Side);
            var off = p.Position - net.GoalCentre;
            var before = Vec2.Dot(off, net.Facing) > 0;
            s.Front = carrying && before && off.Length < 13 ? s.Front + 1 : 0;
            s.Planted = p.Can(Skill.Tenant) && before && off.Length < DoorWithin && p.DownTicks == 0;
            s.Flying = p.Can(Skill.FreightTrain) && p.DownTicks == 0 && speed > FlyingAt * p.Skating.TopSpeed * (carrying ? CarryPace : 1);
            if (p.DownTicks > 0 && p.Can(Skill.BounceUp))
            {
                p.DownTicks = Math.Max(1, p.DownTicks - 1);
                if (p.DownTicks <= 2) s.Start = StartFor;
            }
            if (p.Can(Skill.HighlightReel) && carrying) Beats(p, ref s, sign);
            // Over their line at half pace, and all five back off.
            if (carrying && u > RinkGeometry.BlueLineX && s.Outside && p.Can(Skill.SlowTheGame) && speed < HalfPace * p.Skating.TopSpeed) s.Slowed = SlowedFor;
            if (carrying && u > -RinkGeometry.BlueLineX && s.Deep && p.Can(Skill.FiveManRush)) s.Rushing = RushingFor;
            (s.Outside, s.Deep) = (carrying && u <= RinkGeometry.BlueLineX, carrying && u <= -RinkGeometry.BlueLineX);
            s.Last = p.Can(Skill.LastMan) && AloneAgainstTwo(p, sign, u);
            if (s.Foe > 0 && (Team(_players[s.Foe - 1].Side).IsHurt(s.Foe - 1) || Phase == MatchPhase.Shootout)) s.Foe = 0;
            if (carrying && p.Can(Skill.WalkTheLine) && OnTheLine(p) && p.Intent.MoveX * sign > -0.6)
            {
                // It doesn't slip over: he and the puck stay inside.
                var least = ZoneEdge + 0.15;
                if (u < least + 0.4 && p.Velocity.X * sign < 0) p.Velocity = new Vec2(0, p.Velocity.Y);
            }
        }

        /// <summary>Men in front of him who end up behind him, and he's still got it.</summary>
        private void Beats(PlayerState p, ref SkillState s, int sign)
        {
            foreach (var q in _players)
            {
                if (q.Side == p.Side || q.IsGoalie || q.Index >= 64) continue;
                var bit = 1ul << q.Index;
                var ahead = (q.Position.X - p.Position.X) * sign;
                var far = Vec2.Distance(q.Position, p.Position);
                if (!q.OnIce || far > 7) s.Ahead &= ~bit;
                else if (ahead > 0.4 && far < 3.2) s.Ahead |= bit;
                else if (ahead < -0.6 && (s.Ahead & bit) != 0) (s.Ahead, s.Beaten) = (s.Ahead & ~bit, s.Beaten + 1);
            }
        }

        /// <summary>He's the last man back, one of ours has gone, and two of them are coming.</summary>
        private bool AloneAgainstTwo(PlayerState p, int sign, double u)
        {
            if (Puck.Carrier < 0 || _players[Puck.Carrier].Side == p.Side || _players[Puck.Carrier].IsGoalie || Puck.Position.X * sign > 4 || p.DownTicks > 0) return false;
            var puck = Puck.Position.X * sign;
            if (u > puck) return false;
            var them = 0;
            foreach (var q in _players)
            {
                if (!q.OnIce || q.IsGoalie || q == p || q.DownTicks > 0) continue;
                var x = q.Position.X * sign;
                if (q.Side == p.Side ? x < puck + 1.5 : false) return false;
                if (q.Side != p.Side && x < puck + 6) them++;
            }
            return them >= 2;
        }

        private bool OnTheLine(PlayerState p) => p.Position.X * AttackSign(p.Side) is var u && u > ZoneEdge - 0.6 && u < RinkGeometry.BlueLineX + 2.6;

        /// <summary>The puck has gone from one man to another (or off the ice to him).</summary>
        private void Changed(PlayerState p, int from)
        {
            var was = from >= 0 && from != p.Index ? _players[from] : null;
            // (He got it back. Everybody on the other bench is counting.)
            if (was != null && was.Side == p.Side && p.Feats.ReturnFor > 0 && p.Feats.Mate == was.Index + 1) (p.Feats.Returned, p.Feats.ReturnFor) = (p.Feats.Returned + 1, 0);
            if (p.Has != null && from != p.Index)
            {
                (p.Feats.Beaten, p.Feats.Ahead) = (0, 0);
                if (p.Can(Skill.StrikeBack) && was != null && was.Side != p.Side) p.Feats.Struck = StruckFor;
            }
            if (_skilled.Length > 0 && was != null && was.Side == p.Side) Completed(was, p);
            if (was?.Has == null) return;
            if (was.Side != p.Side)
            {
                if (was.Feats.Beaten > 0 && !p.IsGoalie) was.Feats.TheirBreak = ReelFor;
                (was.Feats.Beaten, was.Feats.ReturnFor) = (0, 0);
            }
            else if (was.Can(Skill.GiveAndGo) && was.Feats.Passing) (was.Feats.Mate, was.Feats.ReturnFor) = (p.Index + 1, ReturnFor);
        }

        /// <summary>Rattle: a man he has hit hard, or beaten in a fight, thinks about it for the rest of the period.</summary>
        private void Shaken(PlayerState by, PlayerState who)
        {
            if (!by.Can(Skill.Rattle) || who.Index >= 64) return;
            if (by.Feats.RattledIn != Period) by.Feats.Rattled = 0;
            (by.Feats.RattledIn, by.Feats.Rattled) = (Period, by.Feats.Rattled | 1ul << who.Index);
        }

        /// <summary>Somebody's check has landed.</summary>
        private void Landed(PlayerState hitter, PlayerState target, double closing, bool down)
        {
            if (_skilled.Length == 0) return;
            LedThem(hitter, target);
            if (down || closing > 5) Shaken(hitter, target);
            if (hitter.Has != null && hitter.Feats.Foe == target.Index + 1) hitter.Feats.Foe = 0; // that's him told
            foreach (var i in _skilled)
            {
                var me = _players[i];
                if (me.Side != target.Side || me == target) continue;
                if (down && me.Can(Skill.EyeForAnEye) && me.Feats.Foe == 0) (me.Feats.Foe, me.Feats.Angry) = (hitter.Index + 1, AngryFor);
                if (me.Can(Skill.NobodyTouchesHim) && Chosen(me, Skill.NobodyTouchesHim) == target && me.OnIce) (Fight.Answers, Fight.GrudgeBy, Fight.GrudgeOver, Fight.Grudge, Fight.GrudgeTick) = (me.Index, hitter.Index, target.Index, FightCause.Star, Tick);
            }
        }

        /// <summary>At full speed whoever he meets goes down, and if the puck's long gone it's a penalty every time.</summary>
        private bool RunOver(PlayerState p, PlayerState by, Vec2 way, ref Knock knock)
        {
            if (!by.Feats.Flying || by.Has == null) return false;
            if (knock.Kind < KnockKind.Fall) knock = new Knock { Kind = KnockKind.Fall, Push = way * 3, Lift = 0.3, Force = 1.1, Spin = knock.Spin };
            return true;
        }

        /// <summary>A man can be finished off for this long after the puck has left him (ticks): the hit was on its way.</summary>
        public const int FinishWithin = 48;

        private bool Late(PlayerState target) => Puck.Carrier != target.Index && Tick - target.HadIt > FinishWithin && Vec2.Distance(Puck.Position.XY, target.Position) > 3;

        /// <summary>Nobody moves him from there: whoever leans on him moves instead.</summary>
        private static void Stands(PlayerState p, Vec2 at, Vec2 velocity, PlayerState other)
        {
            if (p.Has == null || !p.Feats.Planted || other.IsGoalie) return;
            other.Position -= p.Position - at;
            (p.Position, p.Velocity) = (at, velocity);
        }

        /// <summary>Along the boards with somebody on him, it goes where he kicks it: his way, or to whoever's nearest of his own.</summary>
        private Vec2 OffTheBoards(PlayerState p, Vec2 velocity)
        {
            if (!p.Can(Skill.WinTheWall) || RinkGeometry.BoardDistance(p.Position) < -1.3) return velocity;
            var n = RinkGeometry.InwardNormal(p.Position);
            var along = new Vec2(-n.Y, n.X);
            var way = p.Intent.Move.Length > 0.3 ? Vec2.Dot(p.Intent.Move, along) : 0;
            if (Math.Abs(way) < 0.2)
            {
                var near = double.MaxValue;
                foreach (var q in _players)
                {
                    if (q == p || !q.OnIce || q.IsGoalie || q.Side != p.Side || Vec2.Distance(q.Position, p.Position) >= near) continue;
                    (near, way) = (Vec2.Distance(q.Position, p.Position), Vec2.Dot(q.Position - p.Position, along));
                }
            }
            return along * (way >= 0 ? 7 : -7) + n * 0.6;
        }

        /// <summary>Off the Wall: his own puck, just off the boards near him, comes to where he'll be.</summary>
        private void Banked()
        {
            if (_skilled.Length == 0 || (LastPuckContact & PuckContact.Boards) == 0 || Puck.Carrier >= 0 || Shot.Active || Puck.LastTouch < 0) return;
            var p = _players[Puck.LastTouch];
            if (!p.Can(Skill.OffTheWall) || p.DownTicks > 0 || p.Velocity.Length < 2 || Vec2.Distance(p.Position, Puck.Position.XY) > BankWithin) return;
            const double t = 0.55;
            Puck.Velocity = new Vec3(((p.Blade + p.Velocity * t - Puck.Position.XY) / t).ClampLength(15), 0);
            (Puck.ReleasedBy, Puck.ReleaseTicks) = (-1, 0);
        }

        /// <summary>The man who poked at it and missed is standing there.</summary>
        private void Fooled(PlayerState poked)
        {
            if (Puck.Carrier < 0 || !_players[Puck.Carrier].Can(Skill.PullThrough)) return;
            var c = _players[Puck.Carrier];
            if (c.Side != poked.Side && Vec2.Distance(c.Position, poked.Position) < 3.8) poked.StumbleTicks = Math.Max(poked.StumbleTicks, FlatFor);
        }

        /// <summary>A pass from a man with skills has just left: dropped, or thrown the length of the ice.</summary>
        private void Dropped(PlayerState p, ActionSpec spec, Vec2 dir)
        {
            if (!spec.IsPass) return;
            if (p.Can(Skill.LeaveIt) && p.Velocity.Length > 2 && Vec2.Dot(dir, p.Velocity.Normalized()) < -0.5)
            {
                Puck.Velocity = new Vec3(Puck.Velocity.XY * DropsAt, 0);
                PlayerState? on = null;
                foreach (var q in _players)
                    if (q.OnIce && !q.IsGoalie && q.Side != p.Side && Vec2.Distance(q.Position, p.Position) < 5 && (on == null || Vec2.Distance(q.Position, p.Position) < Vec2.Distance(on.Position, p.Position))) on = q;
                if (on != null) (p.Feats.Fooled, p.Feats.FooledFor) = (on.Index + 1, FooledFor);
            }
        }

        /// <summary>What these skills do to how wild a pass is.</summary>
        private double PassNerves(PlayerState p)
        {
            var by = 1 + 0.8 * Nervy(p);
            if (p.Has == null) return by;
            if (p.Can(Skill.StrikeBack)) by *= p.Feats.Struck > 0 ? 0.05 : p.Feats.Ours > StaleAfter ? 3 : 1;
            if (p.Can(Skill.HomeRun) && p.Position.X * AttackSign(p.Side) < -RinkGeometry.BlueLineX) by *= 0.15;
            return by;
        }

        /// <summary>He's shot too soon, or waited: Patience. Or it wasn't off the scraps: Garbage Man.</summary>
        private ShotMarks Waited(PlayerState p, ActionSpec spec)
        {
            var m = ShotMarks.None;
            if (p.Can(Skill.Patience) && spec.NeedsPuck) m |= p.Feats.Front >= PatienceAfter ? ShotMarks.Waited : Puck.CarryTicks < PatienceBefore ? ShotMarks.Early : 0;
            if (p.Can(Skill.GarbageMan) && Tick - _lastSave >= ReboundTicks && (!spec.NeedsPuck || p.Feats.Fed || Puck.CarryTicks > CoreInfo.TickRate)) m |= ShotMarks.FirstShot;
            return m;
        }

        /// <summary>A shot of his from out there is only a pass.</summary>
        private bool OnlyAPass(PlayerState p) => p.Can(Skill.Tenant) && Vec2.Distance(NetAttackedBy(p.Side).GoalCentre, p.Blade) > HashMarks;

        /// <summary>A loose puck this near their net is his.</summary>
        private bool Scraps(PlayerState p) => p.Can(Skill.GarbageMan) && Vec2.Distance(NetAttackedBy(p.Side).GoalCentre, Puck.Position.XY) < ScrapsWithin;

        /// <summary>He stays out for the next line while he has anything left: Rest on the Ice.</summary>
        private void Staying(TeamState t, System.Collections.Generic.List<int> list)
        {
            foreach (var i in _skilled)
            {
                var p = _players[i];
                if (p.Side != t.Side || !p.OnIce || p.Changing || p.Energy < StaysAbove || !p.Can(Skill.RestOnTheIce) || list.Contains(i) || Sits(i) || !t.CanPlay(i)) continue;
                var at = list.FindIndex(j => IsDefence(_players[j]) == IsDefence(p) && !_players[j].OnIce);
                if (at < 0) at = list.FindIndex(j => IsDefence(_players[j]) == IsDefence(p));
                if (at >= 0) list[at] = i;
            }
        }

        /// <summary>His energy for this tick, if his skill changes how he gets it back; null if it's the usual.</summary>
        private double? Rests(PlayerState p)
        {
            if (!p.Can(Skill.RestOnTheIce)) return !p.OnIce && p.Can(Skill.NeverOffDuty) ? (p.Feats.Quick ? 1.0 : 0.5) : (double?)null;
            if (!p.OnIce) return 0;
            return p.Intent.Move.Length < 0.35 || p.Intent.Move.Length < 0.75 && !Hustling(p) && p.Velocity.Length < 0.5 * p.Skating.TopSpeed ? CoastBack : (double?)null;
        }

        /// <summary>How much of the net a man in his eyes makes him give up (metres of his depth).</summary>
        private double Crowded(PlayerState g)
        {
            var net = RinkGeometry.Net(-AttackSign(g.Side)).GoalCentre;
            foreach (var i in _skilled)
            {
                var p = _players[i];
                if (p.OnIce && p.Side != g.Side && p.DownTicks == 0 && p.Can(Skill.InHisEyes) && Vec2.Distance(p.Position, net) < 4 && Vec2.Dot(p.Position - net, new Vec2(-Math.Sign(net.X), 0)) > 0.3) return EyesPush;
            }
            return 0;
        }

        /// <summary>The Freeze: half a second of a windup, once a period, and down he goes.</summary>
        private bool Freezes(PlayerState g, PlayerState c)
        {
            if (!c.Can(Skill.TheFreeze) || c.Side == g.Side || c.Feats.FrozeIn == Period || c.Drawback < CoreInfo.TickRate / 2) return false;
            c.Feats.FrozeIn = Period;
            return true;
        }

        /// <summary>Low, off the pad: to where he meant it. One of his own by the net, or himself.</summary>
        private bool OffThePad(PlayerState g, in GearPlate plate)
        {
            if (_skilled.Length == 0 || Shot.Shooter < 0 || Shot.Side == g.Side || !_players[Shot.Shooter].Can(Skill.PadShot)) return false;
            if (plate.Part != GearPart.Pad && plate.Part != GearPart.Stick || Puck.Position.Z > 0.4 || Tick - Shot.Tick > CoreInfo.TickRate) return false;
            var me = _players[Shot.Shooter];
            var to = me;
            var near = 9.0;
            foreach (var q in _players)
            {
                var d = Vec2.Distance(q.Blade, Puck.Position.XY);
                if (q == me || !q.OnIce || q.IsGoalie || q.Side != me.Side || q.DownTicks > 0 || d >= near) continue;
                (near, to) = (d, q);
            }
            var way = to.Blade + to.Velocity * 0.3 - Puck.Position.XY;
            Puck.Velocity = new Vec3(way.Normalized() * Math.Min(9, Math.Max(5, way.Length * 2)), 0);
            return true;
        }

        /// <summary>How much likelier a stick is to get it off him: an old teammate sees it coming, and a man with a shadow of his own gets less from everybody else.</summary>
        private double KnowsHim(PlayerState p, PlayerState c)
        {
            if (_skilled.Length == 0) return 1;
            var by = 1.0;
            if (p.Can(Skill.PlayedWithHim) && c.Can(Skill.Known)) by *= 1.5;
            if (c.Can(Skill.PlayedWithHim) && p.Can(Skill.Known)) by *= 0.55;
            if (p.Can(Skill.TheShadow)) by *= Chosen(p, Skill.TheShadow) == c ? 1.3 : 0.65;
            return by;
        }

        // ------------------------------------------------------------------ what the teams' thinking asks

        /// <summary>He draws a second man: standing still with it until somebody has to come, or because they all want a piece of him.</summary>
        public bool DrawsAnother(PlayerState carrier) =>
            carrier.Has != null && (carrier.Can(Skill.AllTheTimeInTheWorld) && carrier.Feats.Still > StandsFor || carrier.Can(Skill.PublicEnemy) && Puck.CarryTicks > CoreInfo.TickRate / 3);

        /// <summary>How much farther off the man on the carrier stands (metres).</summary>
        public double BacksOff(PlayerState carrier) => carrier.Has != null && carrier.Feats.Slowed > 0 ? 3 : 0;

        /// <summary>How often they go at a man's body, against anybody else.</summary>
        public double HitShare(PlayerState at)
        {
            if (_skilled.Length == 0) return 1;
            if (at.Can(Skill.PublicEnemy)) return 2;
            foreach (var i in _skilled) if (_players[i].Side == at.Side && _players[i].Can(Skill.NobodyTouchesHim) && Chosen(_players[i], Skill.NobodyTouchesHim) == at) return 0.05;
            return 1;
        }

        /// <summary>The man this one is still following, who hasn't got it any more; or null.</summary>
        public PlayerState? Follows(PlayerState p)
        {
            foreach (var i in _skilled) if (_players[i].Feats.FooledFor > 0 && _players[i].Feats.Fooled == p.Index + 1) return _players[i];
            return null;
        }

        /// <summary>How much of a hurry a carrier is in to be rid of it, 0 to 1: rattled by a man who's near, or chased down in his own end.</summary>
        public double Nervy(PlayerState c)
        {
            var most = 0.0;
            foreach (var i in _skilled)
            {
                var p = _players[i];
                if (!p.OnIce || p.Side == c.Side || p.DownTicks > 0) continue;
                var far = Vec2.Distance(p.Position, c.Position);
                if (p.Can(Skill.Rattle) && p.Feats.RattledIn == Period && c.Index < 64 && (p.Feats.Rattled & 1ul << c.Index) != 0 && far < 9) most = 1;
                if (p.Can(Skill.FirstOneIn) && far < 10 && IsDefence(c) && c.Position.X * AttackSign(c.Side) < -RinkGeometry.BlueLineX - 4 && Puck.CarryTicks < 2 * CoreInfo.TickRate) most = Math.Max(most, 0.8);
            }
            return most;
        }

        /// <summary>A man inside him won't let him back to the middle.</summary>
        public bool KeptOutside(PlayerState c)
        {
            foreach (var i in _skilled)
            {
                var p = _players[i];
                if (p.OnIce && p.Side != c.Side && p.DownTicks == 0 && p.Can(Skill.SteerHim) && Vec2.Distance(p.Position, c.Position) < 6 && Math.Abs(p.Position.Y) < Math.Abs(c.Position.Y) - 0.3) return true;
            }
            return false;
        }

        /// <summary>He's scored off a pass this period, and they keep losing him.</summary>
        public bool Hot(PlayerState q)
        {
            foreach (var i in _skilled) if (_players[i].Can(Skill.HotHand) && _players[i].Feats.HotIn == Period && _players[i].Feats.HotMan == q.Index + 1) return true;
            return false;
        }

        /// <summary>Skating hard without the puck, for somebody to go with.</summary>
        public bool Lures(PlayerState q) => q.Can(Skill.Decoy) && q.OnIce && Puck.Carrier != q.Index && (Hustling(q) || q.Velocity.Length > 0.75 * q.Skating.TopSpeed);

        /// <summary>One of this side who is on the ice, up and has it; or null.</summary>
        public PlayerState? With(Side side, Skill skill)
        {
            foreach (var i in _skilled) if (_players[i].Side == side && _players[i].OnIce && _players[i].Can(skill)) return _players[i];
            return null;
        }

        /// <summary>All five are going.</summary>
        public bool AllGo(Side side) => _skilled.Length > 0 && With(side, Skill.FiveManRush) is { } p && p.Feats.Rushing > 0;

        /// <summary>The last man back has the pass covered.</summary>
        public bool PassTaken(Side side) => _skilled.Length > 0 && With(side, Skill.LastMan) is { } p && p.Feats.Last;

        /// <summary>He has had it straight back often enough that they've worked it out: when he gives it, somebody goes with him.</summary>
        public bool WorkedOut(PlayerState p) => p.OnIce && p.Feats.ReturnFor > 0 && p.Feats.Returned >= WorkedOutAfter;

        /// <summary>He was given this by a man who wants it back.</summary>
        public PlayerState? WantsItBack(PlayerState carrier)
        {
            foreach (var i in _skilled) if (_players[i].Side == carrier.Side && _players[i].OnIce && _players[i].Feats.ReturnFor > 0 && _players[i].Feats.Mate == carrier.Index + 1) return _players[i];
            return null;
        }
    }
}
