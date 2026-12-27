using System;
using System.Linq;
using HockeyGM.Match.Contract;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Physics;
using HockeyGM.Match.Rink;

namespace HockeyGM.Match.Sim
{
    /// <summary>What a man can call for besides the puck, if he has the skill for it. It travels in his input (<see cref="SkaterIntent.Calling"/>).</summary>
    public enum Call : byte
    {
        None,
        /// <summary>Go There: the nearest teammate, to a spot (the aim is where).</summary>
        Go,
        /// <summary>Settle Down: a tap for the goalie, after a goal.</summary>
        Tap,
        /// <summary>Chirp: at this player.</summary>
        Chirp,
        Timeout,
        /// <summary>Coach on the Ice: this one of <see cref="Calls"/>' options.</summary>
        Forecheck, Attack, PowerPlay, Kill,
        /// <summary>Never Off Duty: this line, or pair, next. And one of ours whenever this one of theirs is out.</summary>
        Forwards, Pair, Against,
        /// <summary>Won Clean: where a draw he wins goes.</summary>
        Draws,
        /// <summary>Tape Job: which stick he comes out with.</summary>
        Stick,
        /// <summary>Last Word: this man is one of the five for the last minute, or isn't any more.</summary>
        Last,
        /// <summary>To a referee, at a whistle; and whether he goes down when a stick touches him.</summary>
        Argue, Falls,
        /// <summary>Not a person's: the computer's man with the puck means to pass to this one, and somebody can see it coming (The Thief).</summary>
        Tell,
    }

    /// <summary>What there is to call.</summary>
    public static class Calls
    {
        public static readonly string[] Forechecks = { "balanced", "aggressive", "trap" }, Attacks = { "cycle", "crash", "perimeter", "rush" }, PowerPlays = { "umbrella", "1-3-1", "overload" }, Kills = { "box", "diamond", "aggressive" };
        public static readonly string[] Falls = { "Stay on your feet", "Go down" };
        public static readonly string[] Draws = { "Wherever you send it", "The strong side point", "The far point", "Your left wing", "Your right wing" };
        public static readonly string[] Sticks = { "As it was", "More curve", "More flex", "Longer" };
    }

    /// <summary>The skills with a button of their own.</summary>
    public sealed partial class Match
    {
        public const int GoFor = 5 * CoreInfo.TickRate, PreyFor = 45 * CoreInfo.TickRate, TellFor = CoreInfo.TickRate / 2, ReadsAgain = 4 * CoreInfo.TickRate;
        /// <summary>A line he calls for goes now, unless it hasn't been back this long, and one he wants against theirs waits this long into a shift.</summary>
        private const int AgainstAfter = 12 * CoreInfo.TickRate;
        /// <summary>How well a draw has to be won to be sent somewhere; what a longer stick adds; and how near a man has to be for The Thief to read him (metres): from any farther, and more often than every few seconds, all their passing slowed down for him.</summary>
        public const double CleanWin = 0.3, LongerStick = 0.17, ReadsWithin = 11;

        /// <summary>Somebody in this game has this skill, whichever side he's on, whether or not he's on the ice.</summary>
        private PlayerState? Holder(Skill s, Side? side = null)
        {
            foreach (var i in _skilled)
                if (_players[i].Can(s) && (side == null || _players[i].Side == side)) return _players[i];
            return null;
        }

        /// <summary>He calls something. Said twice in a row it counts once.</summary>
        private void Called(PlayerState p, SkaterIntent x)
        {
            var call = (Call)(byte)x.Loft;
            int a = x.AimX, b = x.AimY;
            if (call == Call.Tell)
            {
                foreach (var i in _skilled)
                {
                    var q = _players[i];
                    if (q.Side == p.Side || !q.OnIce || a < 0 || a >= _players.Count) continue;
                    var near = q.Can(Skill.TheThief) && Vec2.Distance(q.Position, p.Position) <= ReadsWithin + 2;
                    // (One who only knows plays he has seen twice: any other goes at once, and he's shown nothing.)
                    if (near || q.Can(Skill.SeenThisBefore)) (q.Feats.TellFrom, q.Feats.TellTo, q.Feats.Telling) = (p.Index + 1, a + 1, near || KnowsThePlay(q, p, _players[a]) ? TellFor : 1);
                }
                return;
            }
            if (p.Has == null) return;
            ref var s = ref p.Feats;
            var key = (int)call | (a & 255) << 8 | (b & 255) << 16;
            if (s.LastCall == key) return;
            s.LastCall = key;
            bool One(string[] of) => a >= 0 && a < of.Length;
            var whistle = Phase == MatchPhase.Stoppage || Phase == MatchPhase.Faceoff;
            var t = Team(p.Side);
            switch (call)
            {
                case Call.Go when p.Can(Skill.GoThere) && p.OnIce && Phase == MatchPhase.Play:
                    var spot = RinkGeometry.ClampInside(new Vec2(a / 127.0 * RinkGeometry.HalfLength, b / 127.0 * RinkGeometry.HalfWidth), 1);
                    PlayerState? near = null;
                    foreach (var q in _players)
                        if (q.OnIce && !q.IsGoalie && q.Side == p.Side && q != p && q.Index != Puck.Carrier && !q.Changing && q.DownTicks == 0 && (near == null || Vec2.Distance(q.Position, spot) < Vec2.Distance(near.Position, spot))) near = q;
                    if (near != null) (s.GoMan, s.GoX, s.GoY, s.Going) = (near.Index + 1, spot.X, spot.Y, GoFor);
                    break;
                case Call.Tap when CanTap(p):
                    s.Tapped = GameSeconds + 1;
                    break;
                case Call.Chirp when p.Can(Skill.Chirp) && whistle && a >= 0 && a < Math.Min(64, _players.Count) && _players[a].Side != p.Side && !_players[a].IsGoalie && (s.Chirped & 1ul << a) == 0:
                    (s.Prey, s.Hunted, s.Chirped) = (a + 1, PreyFor, s.Chirped | 1ul << a);
                    break;
                case Call.Timeout when p.Can(Skill.Timeout) && whistle && !s.TookTimeout:
                    s.TookTimeout = true;
                    foreach (var q in _players) if (q.OnIce) q.Energy += (100 - q.Energy) / 2;
                    break;
                case Call.Forecheck when p.Can(Skill.CoachOnTheIce) && One(Calls.Forechecks): s.Fore = a + 1; break;
                case Call.Attack when p.Can(Skill.CoachOnTheIce) && One(Calls.Attacks): s.Attack = a + 1; break;
                case Call.PowerPlay when p.Can(Skill.CoachOnTheIce) && One(Calls.PowerPlays): s.Pp = a + 1; break;
                case Call.Kill when p.Can(Skill.CoachOnTheIce) && One(Calls.Kills): s.Pk = a + 1; break;
                case Call.Forwards when p.Can(Skill.NeverOffDuty) && a >= 0 && a < t.ForwardLines.Length: Over(t, a, -1); break;
                case Call.Pair when p.Can(Skill.NeverOffDuty) && a >= 0 && a < t.DefencePairs.Length: Over(t, -1, a); break;
                case Call.Against when p.Can(Skill.NeverOffDuty) && b >= 0 && b < 4 && a >= 0 && a <= t.ForwardLines.Length:
                    s.Against = s.Against & ~(15 << 4 * b) | a << 4 * b;
                    break;
                case Call.Draws when p.Can(Skill.WonClean) && One(Calls.Draws): s.DrawTo = a; break;
                case Call.Last: Names(p, a); break;
                case Call.Argue: Argues(p); break;
                case Call.Falls when p.Can(Skill.Referees) && One(Calls.Falls): s.Falls = a; break;
                case Call.Stick when p.Can(Skill.TapeJob) && One(Calls.Sticks) && AtTheBench: s.StickAs = a; break;
            }
        }

        /// <summary>Before a period, when there's time to do something to a stick.</summary>
        public bool AtTheBench => Phase != MatchPhase.Play && PeriodTicks == 0 && !InShootout;

        /// <summary>They've just scored, and he hasn't been over to his goalie about it.</summary>
        public bool CanTap(PlayerState p) => p.Can(Skill.SettleDown) && Phase != MatchPhase.Play && _goals.Count > 0 && _goals[_goals.Count - 1].TeamId != Team(p.Side).Setup.Id
            && _goals[_goals.Count - 1] is var g && (g.Period - 1) * Setup.Rules.PeriodSeconds + g.Time >= GameSeconds - 2 && p.Feats.Tapped < GameSeconds;

        /// <summary>This line, or this pair, is next over the boards, and now.</summary>
        private void Over(TeamState t, int line, int pair)
        {
            var s = Holder(Skill.NeverOffDuty, t.Side)!;
            if (line >= 0 && t.ForwardUnit % t.ForwardLines.Length != line) (s.Feats.NextF, t.ForwardShiftTicks) = (line + 1, Math.Max(t.ForwardShiftTicks, t.ForwardShiftLength));
            if (pair >= 0 && t.DefenceUnit % t.DefencePairs.Length != pair) (s.Feats.NextD, t.DefenceShiftTicks) = (pair + 1, Math.Max(t.DefenceShiftTicks, t.DefenceShiftLength));
        }

        /// <summary>The line, or the pair, he has called for, if he has; it's used up by asking.</summary>
        private int Wanted(TeamState t, bool pair)
        {
            if (_skilled.Length == 0 || !(Holder(Skill.NeverOffDuty, t.Side) is { } p)) return -1;
            var n = (pair ? p.Feats.NextD : p.Feats.NextF) - 1;
            if (pair) p.Feats.NextD = 0;
            else p.Feats.NextF = 0;
            return n;
        }

        /// <summary>Whoever he wants out against the line they have on now.</summary>
        private void Matching(TeamState t)
        {
            if (_skilled.Length == 0 || t.ForwardShiftTicks < AgainstAfter || !(Holder(Skill.NeverOffDuty, t.Side) is { } p) || p.Feats.Against == 0 || p.Feats.NextF > 0) return;
            var o = Opponent(t.Side);
            var want = (p.Feats.Against >> 4 * (o.ForwardUnit % o.ForwardLines.Length) & 15) - 1;
            if (want >= 0 && want < t.ForwardLines.Length && Energy(t, t.ForwardLines[want]) > 60) Over(t, want, -1);
        }

        /// <summary>How a team plays when one of its own runs it, or null when its coach does.</summary>
        public Tactics? CalledBy(Side side)
        {
            if (_skilled.Length == 0 || !(Holder(Skill.CoachOnTheIce, side) is { } p)) return null;
            var (was, s) = (Team(side).Setup.Tactics, p.Feats);
            var key = s.Fore | s.Attack << 4 | s.Pp << 8 | s.Pk << 12;
            if (_plan == null || _planKey != key || _planSide != side)
            {
                (_planKey, _planSide) = (key, side);
                _plan = new Tactics
                {
                    Forecheck = s.Fore > 0 ? Calls.Forechecks[s.Fore - 1] : was.Forecheck, Offense = s.Attack > 0 ? Calls.Attacks[s.Attack - 1] : was.Offense,
                    Pp = s.Pp > 0 ? Calls.PowerPlays[s.Pp - 1] : was.Pp, Pk = s.Pk > 0 ? Calls.Kills[s.Pk - 1] : was.Pk, FUsage = was.FUsage, DUsage = was.DUsage,
                };
            }
            return _plan;
        }

        private Tactics? _plan; // (worked out from the snapshot)
        private int _planKey;
        private Side _planSide;

        /// <summary>What these skills keep count of, once a tick of play.</summary>
        private void Called(PlayerState p, ref SkillState s)
        {
            if (s.TellFrom > 0 && (Puck.Carrier != s.TellFrom - 1 || !_players[s.TellTo - 1].OnIce)) (s.Telling, s.TellFrom, s.TellTo) = (-ReadsAgain, 0, 0);
            if (s.Telling < 0) s.Telling++;
            if (s.Telling > 1) s.Telling--; // (at 1 he may pass it)
            if (s.Going > 0 && (--s.Going == 0 || Puck.Carrier == s.GoMan - 1 || Puck.Carrier >= 0 && _players[Puck.Carrier].Side != p.Side || !_players[s.GoMan - 1].OnIce)) (s.Going, s.GoMan) = (0, 0);
            if (s.Prey > 0 && _players[s.Prey - 1].OnIce && --s.Hunted <= 0) s.Prey = 0;
        }

        /// <summary>Where somebody has sent him, if he has been sent.</summary>
        public Vec2? SentTo(PlayerState p)
        {
            foreach (var i in _skilled)
                if (_players[i].Feats.Going > 0 && _players[i].Feats.GoMan == p.Index + 1) return new Vec2(_players[i].Feats.GoX, _players[i].Feats.GoY);
            return null;
        }

        /// <summary>The man he's after, whatever his job is: somebody has been talking to him.</summary>
        public PlayerState? Hunts(PlayerState p)
        {
            foreach (var i in _skilled)
                if (_players[i].Feats.Prey == p.Index + 1 && _players[i].OnIce && _players[i].Side != p.Side) return _players[i];
            return null;
        }

        /// <summary>
        /// A man who reads passes is out there against him: the computer's carrier shows this one half a second before he makes it.
        /// The first time it's asked it's no, and he has to say whom it's for (<see cref="Call.Tell"/>); once he has shown it, it's whom it was for.
        /// </summary>
        public (bool Seen, int To) Shows(PlayerState carrier)
        {
            foreach (var i in _skilled)
            {
                var p = _players[i];
                if (!p.OnIce || p.Side == carrier.Side || !p.Can(Skill.TheThief) && (!p.Can(Skill.SeenThisBefore) || p.Feats.SeenTwice == 0) || p.Feats.TellFrom != carrier.Index + 1 && (p.Feats.Telling < 0 || !p.Can(Skill.SeenThisBefore) && Vec2.Distance(p.Position, carrier.Position) > ReadsWithin)) continue;
                return (true, p.Feats.TellFrom != carrier.Index + 1 ? -1 : p.Feats.Telling > 1 ? -2 : p.Feats.TellTo - 1);
            }
            return (false, -1);
        }

        /// <summary>The pass he can see coming, from whom to whom.</summary>
        public (PlayerState From, PlayerState To)? Sees(PlayerState p) => (p.Can(Skill.TheThief) && p.Feats.Telling > 0 || p.Can(Skill.SeenThisBefore) && p.Feats.Telling > 1) && p.Feats.TellFrom > 0 ? (_players[p.Feats.TellFrom - 1], _players[p.Feats.TellTo - 1]) : ((PlayerState, PlayerState)?)null;

        /// <summary>Read the Bounce: where a loose puck will have all but stopped, or be in two and a half seconds.</summary>
        public Vec2? Bounces(PlayerState p)
        {
            if (!p.Can(Skill.ReadTheBounce) || !p.OnIce || Phase != MatchPhase.Play || Puck.Carrier >= 0 || Puck.InNet || Puck.Velocity.Length < 2) return null;
            var (at, going, inNet) = (Puck.Position, Puck.Velocity, false);
            for (var t = 0; t < 5 * CoreInfo.TickRate / 2 && going.Length > 1 && !inNet; t++) PuckPhysics.Step(ref at, ref going, ref inNet, CoreInfo.Dt, Feel);
            return at.XY;
        }

        /// <summary>Whom he wants a draw he has won cleanly to go to.</summary>
        private PlayerState? DrawnTo(PlayerState win)
        {
            if (win.Feats.DrawTo == 0 || !win.Can(Skill.WonClean) || Draw.Clean < CleanWin) return null;
            var points = win.Feats.DrawTo <= 2;
            var men = _players.Where(p => p.OnIce && !p.IsGoalie && p.Side == win.Side && p != win && IsDefence(p) == points).ToList();
            if (men.Count == 0) return null;
            if (points)
            {
                men = men.OrderBy(p => Math.Abs(p.Position.Y - Math.Sign(_faceoffSpot.Y) * RinkGeometry.HalfWidth)).ThenBy(p => p.Index).ToList();
                return win.Feats.DrawTo == 1 ? men[0] : men[men.Count - 1];
            }
            men = men.OrderBy(p => p.Position.Y * AttackSign(win.Side)).ThenBy(p => p.Index).ToList(); // his right to his left
            return win.Feats.DrawTo == 3 ? men[men.Count - 1] : men[0];
        }

        /// <summary>Film Room: he knows this goalie's worst spot, and has put it there.</summary>
        private bool Studied(PlayerState p, PlayerState g, ActionSpec spec, Vec2 dir, double speed) => p.Can(Skill.FilmRoom) && spec.IsShot && WeakSpot(g) is var n && n > 0 && OnSpot(p, spec, dir, p.ActionLoft, speed, n);

        /// <summary>Where a goalie is weakest, 1 to 5 as in <see cref="Spot"/>, if somebody has looked at film of him.</summary>
        public static int WeakSpot(PlayerState g) => g.Setup.Skills != null && g.Setup.Skills.TryGetValue("weak-spot", out var n) ? (int)n : 0;

        /// <summary>Which way a defenceman turns badly, 1 his left, -1 his right, if somebody has looked at film of him.</summary>
        public static int BadTurn(PlayerState p) => p.Setup.Skills != null && p.Setup.Skills.TryGetValue("bad-turn", out var n) ? (n >= 2 ? -1 : 1) : 0;

        /// <summary>A man with the puck who has studied him goes by on the side he turns badly to.</summary>
        private void OnHisBadSide(PlayerState me)
        {
            if (!me.OnIce || Puck.Carrier != me.Index || !me.Can(Skill.FilmRoom)) return;
            foreach (var q in _players)
            {
                if (q.Side == me.Side || !q.OnIce || q.IsGoalie || BadTurn(q) is var turn && turn == 0 || Vec2.Distance(q.Position, me.Position) > 5) continue;
                var f = Vec2.FromAngle(q.Facing);
                var to = me.Position + me.Velocity * 0.4 - q.Position;
                if ((f.X * to.Y - f.Y * to.X) * turn > 0.5) (q.Pace, q.Push) = (q.Pace * 0.93, q.Push * 0.75);
            }
        }
    }
}
