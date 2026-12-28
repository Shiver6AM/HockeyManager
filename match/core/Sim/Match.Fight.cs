using System;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Physics;
using HockeyGM.Match.Rink;

namespace HockeyGM.Match.Sim
{
    /// <summary>
    /// Fights (0.45). There's always a reason: a hit on somebody, or one man asking another. It's settled at a whistle, both have to say
    /// yes, and nobody is asked twice. Two men who drop their gloves have hold of each other: each has his balance and his wind. A punch
    /// costs wind, one that misses costs balance, a chin tucked in stops the one over the top and not the one from underneath, and a man
    /// pulled the way he isn't braced loses his feet. The one who goes down has lost, and the linesmen don't let it go on for ever.
    /// </summary>
    public sealed partial class Match
    {
        public FightState Fight { get; } = new FightState();

        /// <summary>How likely somebody put down is to want it answered, at the usual setting, before what sort of hit it was.</summary>
        private const double WantsAnswering = 0.13;
        /// <summary>Into the goalie at this speed (m/s) and somebody will have seen it.</summary>
        private const double RunsGoalie = 4.2;
        /// <summary>What a man did is remembered this long (ticks of the match).</summary>
        public const int GrudgeTicks = 120 * CoreInfo.TickRate;
        /// <summary>A person has this long to say yes, and then it's a no.</summary>
        public const int AskTicks = 150;
        /// <summary>How long the button is held to ask somebody, and to go at a man who has said no.</summary>
        public const int HoldToAsk = 20, HoldToJump = 45;
        /// <summary>How near the other man has to be.</summary>
        public const double AskWithin = 11;
        /// <summary>When the linesmen step in, and how long that takes.</summary>
        public const int FightLimit = 20 * CoreInfo.TickRate, BreakTicks = 150;
        /// <summary>How far apart they stand: a hold on each other, and not.</summary>
        public const double Close = 0.92, Apart = 1.1;

        /// <summary>An overhand and an uppercut: ticks back, through and home, and what one does to a man's balance.</summary>
        public static (double Back, double Through, double Home, double Hurts, double Costs) Swing(ActionKind punch) =>
            punch == ActionKind.Uppercut ? (9, 4, 13, 0.092, 0.055) : (13, 4, 15, 0.125, 0.075);

        // ------------------------------------------------------------------ what starts one

        /// <summary>Somebody has been put down (or the goalie run into): will his team want it answered?</summary>
        private void Remember(PlayerState by, PlayerState over, bool fromBehind)
        {
            var f = Setup.Rules.Sliders.Fights;
            var cause = over.IsGoalie ? FightCause.Goalie : fromBehind ? FightCause.FromBehind : Star(over) ? FightCause.Star : by.Hits >= 7 ? FightCause.AllNight : FightCause.BigHit;
            var much = cause switch { FightCause.Goalie => 1.6, FightCause.Star => 2, FightCause.FromBehind => 1.7, FightCause.AllNight => 1.6, _ => 1.0 };
            var luck = over.IsGoalie ? FightRng("goalie", by.Index).Next() : _rng.Next();
            if (luck >= WantsAnswering * much * f || Fight.GrudgeBy >= 0) return;
            (Fight.GrudgeBy, Fight.GrudgeOver, Fight.Grudge, Fight.GrudgeTick) = (by.Index, over.Index, cause, Tick);
        }

        /// <summary>One of his team's three best skaters.</summary>
        private bool Star(PlayerState p)
        {
            var better = 0;
            foreach (var q in _players) if (q.Side == p.Side && !q.IsGoalie && q.Setup.Overall > p.Setup.Overall && ++better >= 3) return false;
            return true;
        }

        /// <summary>Luck of its own, from the moment and the man, so a game without a fight goes as it always did.</summary>
        private Rng FightRng(string what, int man) => new Rng(Rng.DeriveSeed(Setup.Seed, $"{what} {Tick} {man}"));

        private static bool Person(PlayerState p) => p.Intent.Has(IntentButtons.Person);

        /// <summary>Whoever is holding the button has to let it go before it asks anybody anything.</summary>
        private void Spend()
        {
            foreach (var p in _players) p.CallTicks = p.Intent.Has(IntentButtons.CallForPuck) ? -1 : 0;
        }

        /// <summary>The whistle has gone: does somebody come over?</summary>
        private void MayAsk()
        {
            Spend(); // (calling for the puck isn't asking)
            var g = Fight;
            if (g.GrudgeBy < 0 && OldScore()) return;
            if (g.GrudgeBy < 0 || Stoppage == StoppageReason.InNet || InShootout) return;
            var him = _players[g.GrudgeBy];
            if (Tick - g.GrudgeTick > GrudgeTicks || Setup.Rules.Sliders.Fights <= 0)
            {
                g.Forget();
                return;
            }
            if (!him.OnIce || him.IsGoalie || him.DownTicks > 0) return; // next time he's out there
            var cause = g.Grudge;
            PlayerState? man = null;
            var sure = g.Answers >= 0 && _players[g.Answers].OnIce;
            if (sure) man = _players[g.Answers];
            else
            {
                var best = 0.3; // nobody goes over who isn't the sort
                foreach (var q in _players)
                {
                    if (!q.OnIce || q.IsGoalie || q.Side == him.Side || q.DownTicks > 0 || SaidNo(q, him) || q.Fights > 0) continue;
                    var keen = Fights.Willing(q) * (q.Index == g.GrudgeOver ? 1.2 : 1) / (1 + Vec2.Distance(q.Position, him.Position) / 14);
                    if (keen <= best) continue;
                    best = keen;
                    man = q;
                }
            }
            if (man == null)
            {
                g.Forget();
                return;
            }
            var over = g.GrudgeOver;
            g.Forget();
            g.Begin(man.Index, him.Index, cause, over, false);
            if (sure) (g.A.Says, g.B.Says) = (FightAnswer.Yes, FightAnswer.Yes);
        }

        /// <summary>Two men who have something to settle from the last time are both out there: he goes over and says so. Once a night.</summary>
        private bool OldScore()
        {
            if (Setup.BadBlood == null || Stoppage == StoppageReason.InNet || InShootout || Setup.Rules.Sliders.Fights <= 0) return false;
            for (var i = 0; i < Setup.BadBlood.Count && i < 31; i++)
            {
                if ((Fight.Raised & 1 << i) != 0) continue;
                PlayerState? by = null, on = null;
                foreach (var p in _players)
                {
                    if (!p.OnIce || p.IsGoalie || p.DownTicks > 0 || p.Fights > 0) continue;
                    if (p.Id == Setup.BadBlood[i].By) by = p;
                    else if (p.Id == Setup.BadBlood[i].On) on = p;
                }
                if (by == null || on == null || by.Side == on.Side || Person(by)) continue;
                Fight.Raised |= 1 << i;
                Fight.Begin(by.Index, on.Index, FightCause.LastTime, -1, false);
                return true;
            }
            return false;
        }

        // ------------------------------------------------------------------ asking

        /// <summary>He has already turned him down tonight, or been turned down by him.</summary>
        public bool SaidNo(PlayerState a, PlayerState b) => b.Index < 64 && (a.SaidNo & 1ul << b.Index) != 0;

        /// <summary>Who a man would be asking if he asked now, or -1: the one who has it coming, else the nearest in front of him.</summary>
        public int WouldAsk(PlayerState p)
        {
            if (Fight.On || Setup.Rules.Sliders.Fights <= 0 || p.IsGoalie || !p.OnIce || p.DownTicks > 0 || InShootout || Celebrating || Phase != MatchPhase.Stoppage && !(Phase == MatchPhase.Faceoff && !Draw.Dropped)) return -1;
            var best = AskWithin;
            var to = -1;
            var facing = Vec2.FromAngle(p.Facing);
            foreach (var q in _players)
            {
                if (!q.OnIce || q.IsGoalie || q.Side == p.Side || q.DownTicks > 0 || SaidNo(p, q)) continue;
                var way = q.Position - p.Position;
                if (way.Length > AskWithin) continue;
                var far = way.Length * (q.Index == Fight.GrudgeBy ? 0.3 : 1.25 - 0.4 * Vec2.Dot(way.Normalized(), facing));
                if (far >= best) continue;
                best = far;
                to = q.Index;
            }
            return to;
        }

        /// <summary>The man who has just told this one no, and can still be gone after (it costs the instigator), or -1.</summary>
        public int CouldJump(PlayerState p)
        {
            if (Fight.On || Fight.RefusedBy < 0 || Fight.Refused != p.Index || Tick - Fight.RefusedTick > 4 * CoreInfo.TickRate) return -1;
            var q = _players[Fight.RefusedBy];
            return q.OnIce && !Person(q) && (Phase == MatchPhase.Stoppage || Phase == MatchPhase.Faceoff && !Draw.Dropped) ? q.Index : -1;
        }

        /// <summary>A man holding the button at a whistle, or before a draw, wants to go with somebody.</summary>
        private void Asks()
        {
            foreach (var p in _players)
            {
                if (!p.OnIce || p.IsGoalie || !Person(p) || !p.Intent.Has(IntentButtons.CallForPuck))
                {
                    p.CallTicks = 0;
                    continue;
                }
                if (p.CallTicks < 0) continue; // held since before
                p.CallTicks++;
                if (p.CallTicks == HoldToJump && CouldJump(p) is var no && no >= 0)
                {
                    Fight.Begin(p.Index, no, Fight.Cause, Fight.Over, Phase == MatchPhase.Faceoff);
                    Fight.Jumped = true;
                    (Fight.A.Says, Fight.B.Says) = (FightAnswer.Yes, FightAnswer.No);
                    return;
                }
                if (p.CallTicks != HoldToAsk || CouldJump(p) >= 0) continue; // (held on, it's the man who said no he's after)
                var to = WouldAsk(p);
                if (to < 0) continue;
                var cause = to == Fight.GrudgeBy ? Fight.Grudge : FightCause.Asked;
                var over = to == Fight.GrudgeBy ? Fight.GrudgeOver : -1;
                if (to == Fight.GrudgeBy) Fight.Forget();
                Fight.Begin(p.Index, to, cause, over, Phase == MatchPhase.Faceoff);
                Fight.A.Says = FightAnswer.Yes;
                return;
            }
        }

        /// <summary>Would he, asked by that man over that? He goes for his own reasons: what sort he is, what he did, the score, and who's asking.</summary>
        public double Accepts(PlayerState him, PlayerState by, FightCause cause)
        {
            var will = Fights.Willing(him);
            var yes = cause == FightCause.Asked || cause == FightCause.None ? 0.95 * will : 0.12 + 0.88 * will; // he started it
            // Nobody with a lead to look after wants five minutes; a team that's losing could use it.
            var lead = Team(him.Side).Score - Opponent(him.Side).Score;
            if (Period >= Setup.Rules.Periods && lead > 0 && lead < 3) yes *= 0.45;
            else if (lead <= -2) yes *= 1.25;
            if (SkatersFor(him.Side) < SkatersFor(by.Side)) yes *= 0.6;
            var over = Fights.Strength(by) - Fights.Strength(him);
            if (over > 0.12) yes *= Math.Max(0.35, 1 - 2 * (over - 0.12));
            if (him.Fights > 0) yes *= 0.25;
            if (him.Energy < 40) yes *= 0.6;
            return Math.Min(0.97, yes);
        }

        /// <summary>One tick of whatever there is of a fight. While there is one the whistle's clock waits.</summary>
        private void FightTick()
        {
            if (!Fight.On) Asks();
            if (!Fight.On) return;
            var g = Fight;
            g.Ticks++;
            var (a, b) = (_players[g.A.Man], _players[g.B.Man]);
            switch (g.Stage)
            {
                case FightStage.Asking:
                    if (!a.OnIce || !b.OnIce) { g.Go(FightStage.None); break; }
                    if (g.Jumped) { Drop(a, b); break; }
                    if (Tick % 4 == 0 && Phase == MatchPhase.Stoppage && !Person(b) && b.Velocity.Length < 1) b.Facing = Turned(b.Facing, (a.Position - b.Position).Angle, 0.12);
                    Answer(ref g.A, a, b, 12);
                    Answer(ref g.B, b, a, 45);
                    if (g.A.Says == FightAnswer.No || g.B.Says == FightAnswer.No) Refuse(a, b);
                    else if (g.A.Says == FightAnswer.Yes && g.B.Says == FightAnswer.Yes) Drop(a, b);
                    break;
                case FightStage.Squaring:
                    Circle(a, b);
                    break;
                case FightStage.Fighting:
                    Trade(a, b);
                    break;
                case FightStage.Over:
                    Separate(a, b);
                    if (g.Ticks >= BreakTicks) Sentence(a, b);
                    break;
            }
        }

        private void Answer(ref Fighter f, PlayerState p, PlayerState by, int after)
        {
            if (f.Says != FightAnswer.None) return;
            if (Person(p))
            {
                var on = p.Intent.Has(IntentButtons.CallForPuck);
                if (on && f.Ready) f.Says = FightAnswer.Yes;
                else if (Fight.Ticks >= AskTicks) f.Says = FightAnswer.No;
                f.Ready |= !on;
            }
            else if (Fight.Ticks >= after) f.Says = f.Man == Fight.A.Man || FightRng("fight", p.Index).Chance(Accepts(p, by, Fight.Cause)) ? FightAnswer.Yes : FightAnswer.No;
        }

        private void Refuse(PlayerState a, PlayerState b)
        {
            var g = Fight;
            if (b.Index < 64) a.SaidNo |= 1ul << b.Index;
            if (a.Index < 64) b.SaidNo |= 1ul << a.Index;
            var no = g.A.Says != FightAnswer.No;
            (g.Refused, g.RefusedBy, g.RefusedTick) = no ? (a.Index, b.Index, Tick) : (-1, -1, Tick);
            g.Go(FightStage.None);
            Spend();
            // Time to say something about it, and then on with the game.
            _phaseTicks = Math.Min(_phaseTicks, Phase == MatchPhase.Faceoff ? 0 : StoppageTicks - 80);
            if (Phase == MatchPhase.Faceoff) Draw.Begin(FightRng("drop", a.Index).Int(DrawState.EarliestDrop, DrawState.LatestDrop));
        }

        // ------------------------------------------------------------------ the fight

        private void Drop(PlayerState a, PlayerState b)
        {
            Phase = MatchPhase.Stoppage; // (the draw waits)
            Fight.Go(FightStage.Squaring);
            foreach (var p in new[] { a, b })
            {
                ResetBody(p);
                p.Fights++;
            }
            Emit("fight", a.Side, a.Id, b.Id, at: (a.Position + b.Position) / 2, text: "Fighting, 5 minutes each");
        }

        /// <summary>Room to fight in: off the boards, and clear of the nets.</summary>
        private static Vec2 Room(Vec2 at)
        {
            at = RinkGeometry.ClampInside(at, 2.6);
            var x = RinkGeometry.GoalLineX - 2.4;
            return Math.Abs(at.Y) < 3 && Math.Abs(at.X) > x ? new Vec2(Math.Sign(at.X) * x, at.Y) : at;
        }

        /// <summary>Gloves down, and round each other, closing.</summary>
        private void Circle(PlayerState a, PlayerState b)
        {
            var t = Fight.Ticks;
            var middle = Room((a.Position + b.Position) / 2);
            var u = (b.Position - a.Position).Normalized();
            if (u.Length < 0.5) u = Vec2.FromAngle(a.Facing);
            var turn = u.Angle + 0.010 * Math.Min(1, t / 40.0) * (a.Hand + b.Hand >= 0 ? 1 : -1);
            u = Vec2.FromAngle(turn);
            var gap = Math.Max(Apart, 2.6 - Math.Max(0, t - 50) * 0.022);
            var near = true;
            foreach (var (p, to, look) in new[] { (a, middle - u * (gap / 2), u), (b, middle + u * (gap / 2), -u) })
            {
                var way = to - p.Position;
                var v = (way * 4).ClampLength(3.6);
                p.Velocity += (v - p.Velocity).ClampLength(9 * CoreInfo.Dt);
                p.Position += p.Velocity * CoreInfo.Dt;
                p.Facing = Turned(p.Facing, look.Angle, 0.09);
                near &= way.Length < 0.3;
            }
            if (near && gap <= Apart + 0.05 || t > 420) Fight.Go(FightStage.Fighting);
        }

        private static double Turned(double from, double to, double most)
        {
            var d = Physics.Skating.AngleBetween(Vec2.FromAngle(from), Vec2.FromAngle(to));
            return from + Math.Max(-most, Math.Min(most, d));
        }

        /// <summary>One tick of it: each man's hold, his pull, his punch and what it does.</summary>
        private void Trade(PlayerState a, PlayerState b)
        {
            var g = Fight;
            var u = (b.Position - a.Position).Normalized();
            if (u.Length < 0.5) u = Vec2.FromAngle(a.Facing);
            Hands(ref g.A, a, u);
            Hands(ref g.B, b, -u);
            Pull(ref g.A, a, g.B, b);
            Pull(ref g.B, b, g.A, a);
            Swings(ref g.A, a, ref g.B, b);
            Swings(ref g.B, b, ref g.A, a);

            // Where that takes them: whoever's stronger, with the better hold, walks the other about.
            var (sa, sb) = (Fights.Strength(a) * (0.35 + 0.65 * g.A.Grip), Fights.Strength(b) * (0.35 + 0.65 * g.B.Grip));
            var drift = u * ((g.A.Push * sa - g.B.Push * sb) * 0.75);
            var spin = (g.A.Turn * sa + g.B.Turn * sb) * 0.9;
            var held = Math.Max(g.A.Grip, g.B.Grip);
            var gap = Vec2.Distance(a.Position, b.Position);
            gap += Math.Max(-0.02, Math.Min(0.02, (Apart + (Close - Apart) * held - gap) * 0.12));
            var middle = Room((a.Position + b.Position) / 2 + drift * CoreInfo.Dt);
            u = Vec2.FromAngle(u.Angle + spin * CoreInfo.Dt);
            Stand(a, middle - u * (gap / 2), u);
            Stand(b, middle + u * (gap / 2), -u);

            Catches(ref g.A, a);
            Catches(ref g.B, b);
            if (g.A.Balance <= 0 || g.B.Balance <= 0) Finish(g.A.Balance <= g.B.Balance ? b : a, FightEnd.Down, u);
            else if (g.Ticks >= FightLimit) Finish(Better(a, b), FightEnd.Linesmen, u);
            else if (g.A.Wind < 0.07 && g.B.Wind < 0.07 && g.A.Punch == ActionKind.None && g.B.Punch == ActionKind.None) Finish(Better(a, b), FightEnd.Spent, u);
        }

        /// <summary>Bounce Up: the first time he'd go down, he doesn't.</summary>
        private static void Catches(ref Fighter f, PlayerState p)
        {
            if (f.Balance <= 0 && !f.Caught && p.Can(Skill.BounceUp)) (f.Balance, f.Caught) = (0.22, true);
        }

        private static void Stand(PlayerState p, Vec2 at, Vec2 look)
        {
            p.Velocity = ((at - p.Position) / CoreInfo.Dt).ClampLength(3);
            p.Position = at;
            p.Facing = Turned(p.Facing, look.Angle, 0.15);
        }

        /// <summary>Whoever had the better of it, if anybody clearly did.</summary>
        private PlayerState? Better(PlayerState a, PlayerState b)
        {
            var d = Fight.A.Landed + 4 * Fight.A.Balance - Fight.B.Landed - 4 * Fight.B.Balance;
            return Math.Abs(d) < 1.6 ? null : d > 0 ? a : b;
        }

        /// <summary>What he's doing with himself: his hold, his chin, and which way he's leaning.</summary>
        private static void Hands(ref Fighter f, PlayerState p, Vec2 toward)
        {
            var move = p.Intent.Move.ClampLength(1);
            var able = f.Rocked == 0;
            f.Push = able ? Vec2.Dot(move, toward) : 0;
            f.Turn = able ? toward.X * move.Y - toward.Y * move.X : 0;
            f.Lean = f.Push < -0.45 ? f.Lean + 1 : 0;
            if (f.Rocked > 0) f.Rocked--;
            var hold = p.Intent.Has(IntentButtons.Check);
            f.Grip = Math.Max(0, Math.Min(1, f.Grip + (hold ? able ? 0.07 : -0.01 : -0.12)));
            var tuck = p.Intent.Has(IntentButtons.Protect) && f.Punch == ActionKind.None;
            f.Tuck = Math.Max(0, Math.Min(1, f.Tuck + (tuck ? 0.12 : -0.16)));
            // Getting it back: tied up with somebody is the only rest there is.
            var lungs = 0.75 + 0.5 * ActionSpec.Scale(p.Ratings?.Endurance ?? 60);
            if (f.Punch == ActionKind.None) f.Wind = Math.Min(1, f.Wind + CoreInfo.Dt * 0.042 * lungs * (1 + f.Tuck));
            f.Wind = Math.Max(0, f.Wind - CoreInfo.Dt * 0.018 * move.Length);
            if (able) f.Balance = Math.Min(1, f.Balance + CoreInfo.Dt * 0.030 * (1 + f.Grip) * (f.Punch == ActionKind.None ? 1 : 0.3));
        }

        /// <summary>What the other man's pulling does to him: nothing much if he's going against it, plenty with an arm back.</summary>
        private static void Pull(ref Fighter f, PlayerState p, in Fighter by, PlayerState other)
        {
            // (Half of this is balance and timing: a strong man has less of an edge pulling than hitting.)
            static double Pulls(PlayerState q) => 0.45 + 0.55 * Fights.Strength(q);
            var hard = Math.Abs(by.Push) * by.Grip * Pulls(other);
            var braced = Math.Max(0, f.Push * Math.Sign(by.Push)) * Pulls(p);
            var over = Math.Max(0, hard - 1.1 * braced - 0.15);
            f.Balance -= over * CoreInfo.Dt * 0.17 * (f.Punch != ActionKind.None ? 2 : 1) * (1 - 0.35 * f.Tuck) / (1 + SolidEach * p.Level(Skill.Solid));
            // A man dragging hard on somebody loses his own hold of him a little.
            if (by.Push < -0.5 && f.Push > 0.2) f.Grip = Math.Max(0, f.Grip - 0.02);
        }

        private void Swings(ref Fighter f, PlayerState p, ref Fighter him, PlayerState other)
        {
            var ask = p.Intent.Action == ActionKind.Overhand || p.Intent.Action == ActionKind.Uppercut ? p.Intent.Action : ActionKind.None;
            if (ask != ActionKind.None && ask != f.Asked && f.Punch == ActionKind.None && f.Rocked == 0 && f.Wind > 0.03) (f.Punch, f.At, f.Spent) = (ask, 0, false);
            f.Asked = ask;
            if (f.Punch == ActionKind.None) return;
            var s = Swing(f.Punch);
            var heavy = 1 + 0.55 * (1 - f.Wind); // tired arms
            f.At += 1 / (f.At < 1 ? s.Back * heavy : f.At < 2 ? s.Through : s.Home * heavy);
            if (f.At >= 3)
            {
                (f.Punch, f.At, f.Spent) = (ActionKind.None, 0, false);
                return;
            }
            if (f.At < 1.5 || f.Spent) return;
            f.Spent = true;
            f.Thrown++;
            f.Wind = Math.Max(0, f.Wind - s.Costs);
            // He saw it and he's leaning away, or it went by: nothing holding him, and the puncher falls after it.
            var ducked = him.Lean > 0 && him.Lean <= 22;
            if (ducked && f.Grip < 0.6)
            {
                f.Balance -= 0.10;
                return;
            }
            var luck = FightRng("punch", p.Index).Range(0.65, 1.35);
            var hurts = s.Hurts * luck * (1 + 0.42 * (Fights.Strength(p) - Fights.Strength(other)) + 0.6 * (Fights.Arms(p) - Fights.Arms(other))) * (0.5 + 0.5 * f.Wind);
            if (f.Punch == ActionKind.Overhand) hurts *= 1 - 0.82 * him.Tuck;
            else hurts *= him.Tuck > 0.5 ? 1.35 : 0.9;
            if (him.Punch != ActionKind.None && him.At < 1) hurts *= 1.35; // wide open
            if (ducked) hurts *= 0.5;
            if (f.Grip < 0.5)
            {
                hurts *= 0.75;
                f.Balance -= 0.045; // nothing to hold on to
            }
            him.Balance -= hurts;
            if (hurts < 0.045) return; // off the shoulder, or the top of his head
            f.Landed++;
            him.Rocked = Math.Max(him.Rocked, (int)(hurts * 90));
            if (hurts > 0.10 && him.Punch != ActionKind.None && him.At < 1) (him.Punch, him.At, him.Spent) = (ActionKind.None, 0, false);
        }

        private void Finish(PlayerState? won, FightEnd end, Vec2 u)
        {
            var g = Fight;
            (g.Winner, g.End) = (won?.Index ?? -1, end);
            g.A.Punch = g.B.Punch = ActionKind.None;
            g.A.At = g.B.At = 0;
            var lost = won == null ? null : _players[g.Other(won.Index)];
            if (won != null && lost != null) Shaken(won, lost);
            if (end == FightEnd.Down && lost != null)
            {
                // Down he goes, the way he was sent.
                var way = lost.Index == g.B.Man ? u : -u;
                lost.DownTicks = BreakTicks + CoreInfo.TickRate;
                lost.Knock = new Knock { Kind = KnockKind.Fall, Push = way * 1.6, Force = 1.0 };
                lost.Velocity = way * 0.8;
                MayBeHurt(lost, ByFall, 0.02);
            }
            g.Go(FightStage.Over);
            var how = end == FightEnd.Down ? "puts him down" : end == FightEnd.Linesmen ? "the linesmen step in" : "neither has anything left";
            var first = won ?? _players[g.A.Man];
            Emit("fight-over", won?.Side, first.Id, _players[g.Other(first.Index)].Id, at: first.Position, text: won == null ? $"Even, {how}" : end == FightEnd.Down ? $"Wins it, {how}" : $"Gets the better of it, {how}");
        }

        /// <summary>The linesmen are between them: a step apart, and whoever's down stays there.</summary>
        private void Separate(PlayerState a, PlayerState b)
        {
            var u = (b.Position - a.Position).Normalized();
            if (u.Length < 0.5) u = Vec2.FromAngle(a.Facing);
            foreach (var (p, way) in new[] { (a, -u), (b, u) })
            {
                if (p.DownTicks > 0)
                {
                    p.DownTicks--;
                    p.Knock.Ticks++;
                    p.Velocity *= 0.95;
                }
                else
                {
                    var want = Vec2.Distance(a.Position, b.Position) < 2.4 && Fight.Ticks > 25 ? way * 0.8 : Vec2.Zero;
                    p.Velocity += (want - p.Velocity).ClampLength(2.5 * CoreInfo.Dt);
                }
                p.Position = RinkGeometry.ClampInside(p.Position + p.Velocity * CoreInfo.Dt, p.Radius);
            }
        }

        /// <summary>Five each, and more for a man who went at somebody who didn't want to. Then the benches have had something to shout about.</summary>
        private void Sentence(PlayerState a, PlayerState b)
        {
            var g = Fight;
            var edge = SkatersFor(Side.Home) - SkatersFor(Side.Away);
            var both = !g.Jumped || g.B.Thrown > 0;
            Assess(a, Infraction.Fighting, 5, counts: !both);
            if (both) Assess(b, Infraction.Fighting, 5, counts: false);
            if (g.Jumped)
            {
                Assess(a, Infraction.Instigating, 2, counts: both);
                Assess(a, Infraction.Misconduct, 10, counts: false);
                CountPowerPlay(edge);
                _faceoffSpot = EndDot(a.Side, _faceoffSpot.Y);
            }
            foreach (var f in new[] { a, b }) f.Energy = Math.Max(10, f.Energy - 30);
            foreach (var p in _players)
            {
                if (g.Has(p.Index) || p.IsGoalie) continue;
                p.Energy = Math.Min(100, p.Energy + (g.Winner < 0 ? BenchLift * 0.6 : p.Side == _players[g.Winner].Side ? BenchLift : BenchLift * 0.4));
            }
            g.Go(FightStage.None);
            Spend();
        }

        /// <summary>What a fight won gives everybody else on the bench (energy), for a shift or two.</summary>
        public const double BenchLift = 9;

        /// <summary>Everybody else keeps out of it.</summary>
        private void StandBack()
        {
            if (!Fight.Dropped) return;
            var middle = (_players[Fight.A.Man].Position + _players[Fight.B.Man].Position) / 2;
            foreach (var p in _players)
            {
                if (!p.OnIce || Fight.Has(p.Index)) continue;
                var way = p.Position - middle;
                var in_ = 5.0 - way.Length;
                if (in_ <= 0) continue;
                var out_ = way.Length < 0.1 ? new Vec2(1, 0) : way.Normalized();
                p.Position = RinkGeometry.ClampInside(p.Position + out_ * Math.Min(in_, 2.2 * CoreInfo.Dt), p.Radius);
                var into = Vec2.Dot(p.Velocity, out_);
                if (into < 0) p.Velocity -= out_ * into;
            }
        }
    }
}
