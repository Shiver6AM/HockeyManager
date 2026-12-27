using System;
using System.Collections.Generic;
using System.Linq;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Physics;
using HockeyGM.Match.Rink;

namespace HockeyGM.Match.Sim
{
    /// <summary>
    /// What a career gives a man that no point can buy (docs/pro-career-plan.md, "Callings"): the three skills of the calling he was given, what the
    /// goalies have learned about him, and how the referees see him. Like the rest of the skills, a game without a career has none of it.
    /// </summary>
    public sealed partial class Match
    {
        public const int FollowFor = 30 * CoreInfo.TickRate, UnseenAfter = 30 * CoreInfo.TickRate, BehindAfter = 2 * CoreInfo.TickRate, BaitAfter = 3 * CoreInfo.TickRate / 2, SignedFor = 3 * CoreInfo.TickRate / 2, SignedAgain = 10 * CoreInfo.TickRate, MoveWithin = 2 * CoreInfo.TickRate, HeardFor = 180 * CoreInfo.TickRate;
        public const double BenchRests = 1.25, Baited = 0.35, BerthWithin = 16, OpenBy = 3, GroundPace = 0.95, GroundTires = 1.2, LastMinuteSeconds = 60;
        /// <summary>What a point of standing with the referees is worth, and how a man who goes down easily does: he gets the call this often, and is caught this often.</summary>
        public const double StandingEach = 0.04, FallsAt = 0.8, GetsIt = 0.30, CaughtAt = 0.16;
        /// <summary>Good enough that he'd rather go where there's room.</summary>
        private const int Skilled = 78;

        /// <summary>A signature is made of two of these, counted from 1.</summary>
        public static readonly string[] SignatureMoves = { "Toe drag", "Hard stop", "One hand, out wide", "Cover it", "Turn backward", "Full stride" };

        /// <summary>A man's two moves as one number for his setup, and back.</summary>
        public static double Signature(int first, int second) => first * 8 + second;

        // ------------------------------------------------------------------ once a tick

        /// <summary>What these skills keep count of, for a man on the ice.</summary>
        private void Callings(PlayerState p, ref SkillState s)
        {
            if (s.Follow > 0) s.Follow--;
            if (s.Listening > 0) s.Listening--;
            var carrying = Puck.Carrier == p.Index;
            s.Unseen = carrying ? 0 : Math.Min(100000, s.Unseen + 1);
            if (!carrying) s.Bit = false;
            if (p.Can(Skill.BackDoor)) s.Behind = carrying || p.DownTicks > 0 ? 0 : BehindHisBack(p) ? Math.Min(s.Behind + 1, 2 * BehindAfter) : Math.Max(0, s.Behind - 2);
            if (p.Can(Skill.Signature)) Signs(p, ref s, carrying);
        }

        /// <summary>The nearest of them has his back to him.</summary>
        private bool BehindHisBack(PlayerState p)
        {
            PlayerState? near = null;
            foreach (var q in _players)
                if (q.OnIce && !q.IsGoalie && q.Side != p.Side && (near == null || Vec2.Distance(q.Position, p.Position) < Vec2.Distance(near.Position, p.Position))) near = q;
            return near != null && Vec2.Distance(near.Position, p.Position) < 7 && Vec2.Dot((p.Position - near.Position).Normalized(), Vec2.FromAngle(near.Facing)) < -0.1;
        }

        private static int Doing(PlayerState p) =>
            p.Intent.Has(IntentButtons.Toe) ? 1 : p.Velocity.Length < 1.2 && p.Feats.SinceFast < StoppedWithin ? 2 : p.Intent.Has(IntentButtons.Reach) ? 3 : p.Intent.Has(IntentButtons.Protect) ? 4
            : p.Intent.Has(IntentButtons.Backskate) ? 5 : p.Velocity.Length > 0.85 * p.Skating.TopSpeed ? 6 : 0;

        /// <summary>Signature: his two moves, one after the other with it on his stick. Whoever is in front of him buys it, and the goalie does.</summary>
        private void Signs(PlayerState p, ref SkillState s, bool carrying)
        {
            if (s.Signed > 0 && --s.Signed == 0) s.Signed = -SignedAgain;
            else if (s.Signed < 0) s.Signed++;
            if (s.MoveFor > 0) s.MoveFor--;
            var now = carrying ? Doing(p) : 0;
            var was = s.Move;
            s.Move = now;
            if (now == was || now == 0) return;
            var n = (int)p.Level(Skill.Signature);
            if (now == n % 8 && s.MoveFor > 0 && s.Signed == 0)
            {
                (s.Signed, s.MoveFor, s.Signatures) = (SignedFor, 0, s.Signatures + 1);
                foreach (var q in _players)
                {
                    var to = q.Position - p.Position;
                    if (q.OnIce && !q.IsGoalie && q.Side != p.Side && q.DownTicks == 0 && to.Length < 4 && Vec2.Dot(to, p.Velocity.Length > 1 ? p.Velocity : Vec2.FromAngle(p.Facing)) > 0) q.StumbleTicks = Math.Max(q.StumbleTicks, FlatFor * 2 / 3);
                }
            }
            else if (now == n / 8) s.MoveFor = MoveWithin;
        }

        /// <summary>Part of <see cref="Uplift"/>: what they do to other people's legs.</summary>
        private void Followed(PlayerState me)
        {
            ref var s = ref me.Feats;
            var follow = me.OnIce && s.Follow > 0 && (Puck.Carrier < 0 || _players[Puck.Carrier].Side != me.Side);
            var third = s.Ground != 0 && Period >= Setup.Rules.Periods;
            if (!follow && !third) return;
            foreach (var p in _players)
            {
                if (p.IsGoalie || !p.OnIce || p == me) continue;
                if (p.Side == me.Side)
                {
                    if (follow) (p.Pace, p.Push) = (p.Pace * 1.04, p.Push * 1.25);
                }
                else if (third && p.Index < 64 && (s.Ground & 1ul << p.Index) != 0) (p.Pace, p.Thrift) = (p.Pace * GroundPace, p.Thrift * GroundTires);
            }
        }

        /// <summary>He has hit somebody, or got in front of one: his line comes with him.</summary>
        private void LedThem(PlayerState p, PlayerState? hit = null)
        {
            if (p.Can(Skill.FollowMe)) p.Feats.Follow = FollowFor;
            if (hit == null || hit.Index >= 64 || !p.Can(Skill.GrindThemDown)) return;
            p.Feats.Ground |= 1ul << hit.Index;
            hit.Energy = Math.Max(0, hit.Energy - 5);
        }

        /// <summary>Look at the Bench: how fast a man on it gets his wind back.</summary>
        private double BenchWind(PlayerState p) => _skilled.Length > 0 && With(p.Side, Skill.LookAtTheBench) != null ? BenchRests : 1;

        // ------------------------------------------------------------------ what the others make of him

        /// <summary>They've lost him: he hasn't touched it for half a minute, or he's been behind somebody's back too long.</summary>
        public bool Unmarked(PlayerState q) => q.Has != null && (q.Can(Skill.NobodyHome) && q.Feats.Unseen > UnseenAfter || q.Can(Skill.BackDoor) && q.Feats.Behind >= BehindAfter);

        /// <summary>Wide Berth: which way across the ice a skilled man goes to keep away from him, or 0.</summary>
        public int Berth(PlayerState c)
        {
            if (_skilled.Length == 0 || c.Setup.Overall < Skilled) return 0;
            foreach (var i in _skilled)
            {
                var p = _players[i];
                if (!p.OnIce || p.Side == c.Side || p.DownTicks > 0 || !p.Can(Skill.WideBerth) || Vec2.Distance(p.Position, c.Position) > BerthWithin || (p.Position.X - c.Position.X) * AttackSign(c.Side) < 1) continue;
                return p.Position.Y > c.Position.Y ? -1 : 1;
            }
            return 0;
        }

        /// <summary>He Bites First: alone with him, the goalie goes, once each time he comes in.</summary>
        private bool Bites(PlayerState g, NetGeometry net)
        {
            if (Puck.Carrier < 0 || !_players[Puck.Carrier].Can(Skill.HeBitesFirst)) return false;
            var c = _players[Puck.Carrier];
            var off = c.Position - net.GoalCentre;
            if (c.Side == g.Side || c.Feats.Bit || off.Length > BlockFrom || off.Length < 2 || Vec2.Dot(off, net.Facing) < 0.5) return false;
            foreach (var q in _players)
                if (q.OnIce && !q.IsGoalie && q.Side == g.Side && q.DownTicks == 0 && (Vec2.Distance(q.Position, c.Position) < 2.5 || Vec2.Distance(q.Position, net.GoalCentre) < off.Length)) return false;
            c.Feats.Bit = true;
            Sold(c);
            return true;
        }

        /// <summary>Soft Landing: nobody near him, and it settles however it comes.</summary>
        private bool SoftLanding(PlayerState p)
        {
            if (!p.Can(Skill.SoftLanding) || Puck.LastTouch < 0 || _players[Puck.LastTouch].Side != p.Side || Puck.LastTouch == p.Index) return false;
            foreach (var q in _players)
                if (q.OnIce && !q.IsGoalie && q.Side != p.Side && Vec2.Distance(q.Position, p.Position) < OpenBy) return false;
            return true;
        }

        /// <summary>Bring the House Down: what he scored on his own ice stays with their goalie twice as long.</summary>
        private double Rattles(PlayerState g, string scorer)
        {
            foreach (var i in _skilled)
                if (_players[i].Side == Side.Home && g.Side == Side.Away && _players[i].Id == scorer && _players[i].Can(Skill.BringTheHouseDown)) return 2;
            return 1;
        }

        // ------------------------------------------------------------------ seen this before

        /// <summary>A pass as a play: from which part of the ice to which, as the side that makes it sees them.</summary>
        private int PlayOf(PlayerState from, PlayerState to)
        {
            int Part(PlayerState p)
            {
                var u = p.Position.X * AttackSign(p.Side);
                return (u < -RinkGeometry.BlueLineX ? 0 : u < RinkGeometry.BlueLineX ? 1 : u < RinkGeometry.GoalLineX - 6 ? 2 : 3) * 2 + (p.Position.Y * AttackSign(p.Side) > 0 ? 1 : 0);
            }
            return Part(from) * 8 + Part(to);
        }

        /// <summary>One of theirs has got a pass to another: that's a play somebody may have seen before.</summary>
        private void Completed(PlayerState from, PlayerState to)
        {
            foreach (var i in _skilled)
            {
                var p = _players[i];
                if (p.Side == from.Side || !p.Can(Skill.SeenThisBefore)) continue;
                var bit = 1ul << PlayOf(from, to);
                if ((p.Feats.SeenOnce & bit) != 0) p.Feats.SeenTwice |= bit;
                p.Feats.SeenOnce |= bit;
            }
        }

        /// <summary>He's seen them do it twice.</summary>
        private bool KnowsThePlay(PlayerState p, PlayerState from, PlayerState to) => p.Can(Skill.SeenThisBefore) && (p.Feats.SeenTwice & 1ul << PlayOf(from, to)) != 0;

        // ------------------------------------------------------------------ the last minute

        public bool LastMinute => !InShootout && Period >= Setup.Rules.Periods && PeriodLengthTicks - PeriodTicks <= LastMinuteSeconds * CoreInfo.TickRate;

        /// <summary>The five he has named for the end of it, those of them who can play, or null.</summary>
        private int[]? LastFive(TeamState t)
        {
            if (_skilled.Length == 0 || !LastMinute || !(Holder(Skill.LastWord, t.Side) is { } p) || p.Feats.Five == 0) return null;
            return _players.Where(q => q.Index < 64 && (p.Feats.Five & 1ul << q.Index) != 0 && t.CanPlay(q.Index)).Select(q => q.Index).ToArray();
        }

        /// <summary>One more of the five, or one less.</summary>
        private void Names(PlayerState p, int who)
        {
            if (!p.Can(Skill.LastWord) || who < 0 || who >= Math.Min(64, _players.Count) || _players[who].Side != p.Side || _players[who].IsGoalie) return;
            var bit = 1ul << who;
            if ((p.Feats.Five & bit) != 0) p.Feats.Five &= ~bit;
            else if (Named(p.Feats.Five) < 5) p.Feats.Five |= bit;
        }

        public static int Named(ulong five)
        {
            var n = 0;
            for (; five != 0; five &= five - 1) n++;
            return n;
        }

        // ------------------------------------------------------------------ the referees

        /// <summary>How they see what's done to him, against 1 for anybody else; and what he does is the other way round.</summary>
        private double Seen(PlayerState victim)
        {
            if (!victim.Can(Skill.Referees)) return 1;
            return Math.Max(0.3, 1 + (victim.Level(Skill.Referees) - 10) * StandingEach) * (victim.Feats.Listening > 0 ? 1.5 : 1);
        }

        private double Watched(PlayerState p) => p.Can(Skill.Referees) ? Math.Max(0.5, 1 - (p.Level(Skill.Referees) - 10) * StandingEach) : 1;

        /// <summary>A stick has touched him and nothing was called. He goes down as if he'd been shot, if that's what he's told himself to do.</summary>
        private void GoesDown(PlayerState p, PlayerState by)
        {
            if (p.Feats.Falls == 0 || !p.Can(Skill.Referees) || Phase != MatchPhase.Play || p.DownTicks > 0 || !_rng.Chance(FallsAt)) return;
            p.Feats.Dives++;
            p.Knock = new Knock { Kind = KnockKind.Fall, Push = p.Velocity * 0.2, Force = 1 };
            (p.DownTicks, p.StumbleTicks, p.Action) = (KnockdownTicks / 2, 0, ActionKind.None);
            if (Puck.Carrier == p.Index) KnockLoose(p.Velocity * 0.5, by.Index);
            if (_rng.Chance(GetsIt * Seen(p))) CallFoul(by, Infraction.Tripping);
            else if (_rng.Chance(CaughtAt * Watched(p))) CallFoul(p, Infraction.Diving);
        }

        /// <summary>He goes over to say something about it: once a period. They may listen, and it's never forgotten.</summary>
        private void Argues(PlayerState p)
        {
            ref var s = ref p.Feats;
            if (!CanArgue(p)) return;
            (s.ArguedIn, s.Argued) = (Period, s.Argued + 1);
            if (_rng.Chance(0.45 * Seen(p))) s.Listening = HeardFor;
            else if (s.Argued > 1 && _rng.Chance(0.35 * Watched(p))) Assess(p, Infraction.Unsportsmanlike, 2, counts: true);
        }

        public bool CanArgue(PlayerState p) => p.Can(Skill.Referees) && Phase == MatchPhase.Stoppage && !Celebrating && p.Feats.ArguedIn != Period;

        /// <summary>Bait: he stands there after a whistle and looks at them, and one of them can't leave it.</summary>
        private void Baits()
        {
            if (_skilled.Length == 0 || Phase != MatchPhase.Stoppage || Celebrating) return;
            foreach (var i in _skilled)
            {
                var p = _players[i];
                ref var s = ref p.Feats;
                if (!p.OnIce || !p.Can(Skill.Bait) || s.BaitedIn == Period) continue;
                s.Quiet = p.Velocity.Length < 0.6 && p.Intent.Move.Length < 0.2 ? s.Quiet + 1 : 0;
                if (s.Quiet < BaitAfter) continue;
                PlayerState? near = null;
                foreach (var q in _players)
                    if (q.OnIce && !q.IsGoalie && q.Side != p.Side && Vec2.Distance(q.Position, p.Position) < 9 && (near == null || Vec2.Distance(q.Position, p.Position) < Vec2.Distance(near.Position, p.Position))) near = q;
                s.Quiet = 0;
                if (near == null) continue;
                s.BaitedIn = Period;
                if (_rng.Chance(Baited * (1.5 - ActionSpec.Scale(near.Ratings?.Discipline ?? 60)))) Assess(near, Infraction.Roughing, 2, counts: true);
            }
        }

        // ------------------------------------------------------------------ the book on him

        /// <summary>
        /// What this goalie has been told about where he shoots: "book-1" to "book-5" in the goalie's setup, one for each spot (<see cref="Spot"/>), 1 for
        /// nothing known, up to 2 where they're waiting for it and down toward 0 where he never puts it.
        /// </summary>
        private void Read(PlayerState g, ref double react, ref double off)
        {
            if (g.Setup.Skills == null || Shot.Tipped || !g.Setup.Skills.TryGetValue("book-" + SpotOf(Shot.TargetY, Shot.TargetZ, AttackSign(Shot.Side)), out var n)) return;
            var knows = Math.Max(-1, Math.Min(1, n - 1));
            (react, off) = knows > 0 ? (react * (1 - 0.22 * knows), off * (1 - 0.38 * knows)) : (react * (1 - 0.12 * knows), off * (1 - 0.25 * knows));
        }

        /// <summary>Which of the five spots this is nearest, for a shot that crosses the line here (from the middle of the net, and up).</summary>
        public static int SpotOf(double y, double z, int attack)
        {
            var (best, near) = (1, double.MaxValue);
            for (var i = 1; i <= 5; i++)
            {
                var (sy, sz) = Spot(i, attack);
                var d = (sy - y) * (sy - y) + (sz - z) * (sz - z);
                if (d < near) (best, near) = (i, d);
            }
            return best;
        }
    }
}
