using System;
using System.IO;
using System.Linq;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Rink;

namespace HockeyGM.Match.Sim
{
    /// <summary>
    /// What a man does with the draw (stage 15.11). Three ideas, each good against one and bad against another: a tie-up jams
    /// the stick of a man pulling it back, a pull is shorter and gets there before a sweep, and a sweep goes round a tie-up.
    /// </summary>
    public enum DrawMove : byte
    {
        None = 0,
        /// <summary>Straight back between his skates to a defenceman.</summary>
        Pull = 1,
        /// <summary>Through the other man's stick, and the puck pushed on ahead of him.</summary>
        TieUp = 2,
        /// <summary>Across to the wing on the rink's +y side...</summary>
        SweepLeft = 3,
        /// <summary>...or on its -y side.</summary>
        SweepRight = 4,
    }

    /// <summary>One man's side of a draw.</summary>
    public struct DrawSide
    {
        /// <summary>What he's going to do. He can change his mind until he goes for it.</summary>
        public DrawMove Pick;
        /// <summary>The tick of the faceoff at which he went for it, or -1.</summary>
        public int SwungAt;
        /// <summary>His button has been up since they lined up, so the next press is for this draw.</summary>
        public bool Ready;
        /// <summary>How well he timed it, 0 to 1 (set when the puck comes loose).</summary>
        public double Timing;

        internal void Write(BinaryWriter w)
        {
            w.Write((byte)Pick);
            w.Write(SwungAt);
            w.Write(Ready);
            w.Write(Timing);
        }

        internal static DrawSide Read(BinaryReader r) => new DrawSide { Pick = (DrawMove)r.ReadByte(), SwungAt = r.ReadInt32(), Ready = r.ReadBoolean(), Timing = r.ReadDouble() };
    }

    /// <summary>
    /// The faceoff being taken, or the last one: the puck leaves the linesman's hand at a moment nobody knows, falls to the
    /// ice, and each centre goes for it as it lands.
    /// </summary>
    public sealed partial class DrawState
    {
        /// <summary>How high the linesman holds the puck, and how long it takes to fall from there (ticks).</summary>
        public const double Hand = 1.0;
        public const int FallTicks = 27;
        /// <summary>He drops it this long after they've lined up, no sooner and no later (ticks).</summary>
        public const int EarliestDrop = 50, LatestDrop = 105;
        /// <summary>A man who hasn't gone for it this long after it lands has lost it.</summary>
        public const int LateTicks = 12;
        /// <summary>Within a tick of landing is perfect; this many ticks further off is worth nothing.</summary>
        public const double Window = 12;
        /// <summary>What the better pick is worth, against 1 for perfect timing over none.</summary>
        public const double Edge = 0.34;
        /// <summary>This many points of faceoff rating are worth the same as perfect timing over none.</summary>
        public const double RatingWorth = 160;
        /// <summary>Luck: a bounce, a skate, up to this much either way.</summary>
        public const double Luck = 0.22;
        /// <summary>Won by less than this it's a scramble: the puck squirts loose between them.</summary>
        public const double Scramble = 0.08;

        /// <summary>Ticks since they lined up.</summary>
        public int Ticks { get; internal set; }
        /// <summary>When the puck is let go. Not for the person playing to see before it happens.</summary>
        public int DropTick { get; internal set; }
        /// <summary>When it hits the ice: the moment to go.</summary>
        public int LandTick => DropTick + FallTicks;
        /// <summary>The puck is out of the linesman's hand.</summary>
        public bool Dropped => Ticks >= DropTick;
        public DrawSide Home = new DrawSide { SwungAt = -1 }, Away = new DrawSide { SwungAt = -1 };
        /// <summary>Who won it, how clearly (0 a scramble, 1 clean), and who the puck went to (-1 nobody): set when it comes loose.</summary>
        public Side? Winner { get; internal set; }
        public double Clean { get; internal set; }
        public int To { get; internal set; } = -1;
        /// <summary>The match's tick when it was won.</summary>
        public int WonTick { get; internal set; }

        public DrawSide Of(Side side) => side == Side.Home ? Home : Away;

        /// <summary>1 if this pick beats that one, -1 if it loses to it, 0 if neither.</summary>
        public static int Beats(DrawMove a, DrawMove b)
        {
            int Kind(DrawMove m) => m == DrawMove.None ? -1 : m == DrawMove.Pull ? 0 : m == DrawMove.TieUp ? 1 : 2;
            int x = Kind(a), y = Kind(b);
            if (x < 0 || y < 0) return x == y ? 0 : x < 0 ? -1 : 1; // no idea at all loses to any
            return x == y ? 0 : (x - y + 3) % 3 == 1 ? 1 : -1; // tie-up beats pull, sweep beats tie-up, pull beats sweep
        }

        /// <summary>How good going for it at this tick is, 0 to 1. Before the puck is out of the linesman's hand it's nothing: he jumped.</summary>
        public double Timed(int at)
        {
            if (at < 0 || at < DropTick) return 0;
            return Math.Max(0, 1 - Math.Max(0, Math.Abs(at - LandTick) - 1) / Window);
        }

        /// <summary>The draw he likes best, as his opponent will have read on the bench: some men are easier to read than others.</summary>
        public static DrawMove Favourite(PlayerState p) => (Rng.HashString(p.Id) % 3) switch { 0 => DrawMove.Pull, 1 => DrawMove.TieUp, _ => DrawMove.SweepLeft };

        internal void Begin(int drop)
        {
            Ticks = 0;
            DropTick = drop;
            Home = Away = new DrawSide { SwungAt = -1 };
            Winner = null;
            Clean = 0;
            To = -1;
        }

        internal void Write(BinaryWriter w)
        {
            w.Write(Ticks);
            w.Write(DropTick);
            Home.Write(w);
            Away.Write(w);
            w.Write(Winner.HasValue ? (byte)(1 + (int)Winner.Value) : (byte)0);
            w.Write(Clean);
            w.Write(To);
            w.Write(WonTick);
        }

        internal void Read(BinaryReader r)
        {
            Ticks = r.ReadInt32();
            DropTick = r.ReadInt32();
            Home = DrawSide.Read(r);
            Away = DrawSide.Read(r);
            var won = r.ReadByte();
            Winner = won == 0 ? (Side?)null : (Side)(won - 1);
            Clean = r.ReadDouble();
            To = r.ReadInt32();
            WonTick = r.ReadInt32();
        }
    }

    public sealed partial class Match
    {
        /// <summary>The faceoff being taken, or the last one.</summary>
        public DrawState Draw { get; } = new DrawState();

        /// <summary>The man taking the faceoff for this side.</summary>
        public PlayerState DrawMan(Side side) => FaceoffTaker(Team(side));

        /// <summary>Which draw a push of the stick (rink directions) asks for: back toward his own net, at the other man, or across.</summary>
        public DrawMove DrawFrom(Side side, Vec2 stick)
        {
            if (stick.Length < 0.4) return DrawMove.None;
            var ahead = stick.X * AttackSign(side);
            if (Math.Abs(ahead) >= Math.Abs(stick.Y)) return ahead > 0 ? DrawMove.TieUp : DrawMove.Pull;
            return stick.Y > 0 ? DrawMove.SweepLeft : DrawMove.SweepRight;
        }

        /// <summary>The stick (rink directions) that asks for this draw.</summary>
        public Vec2 DrawStick(Side side, DrawMove move) => move switch
        {
            DrawMove.Pull => new Vec2(-AttackSign(side), 0),
            DrawMove.TieUp => new Vec2(AttackSign(side), 0),
            DrawMove.SweepLeft => new Vec2(0, 1),
            DrawMove.SweepRight => new Vec2(0, -1),
            _ => Vec2.Zero,
        };

        /// <summary>One tick of the faceoff: the two men, the puck, and who has it once both have gone for it.</summary>
        private void FaceoffTick()
        {
            HoldFaceoffPositions();
            var d = Draw;
            d.Ticks = ++_phaseTicks;
            Draws(Side.Home, ref d.Home);
            Draws(Side.Away, ref d.Away);
            var falling = Math.Max(0, d.Ticks - d.DropTick) * CoreInfo.Dt;
            Puck.Position = new Vec3(_faceoffSpot, Math.Max(0, DrawState.Hand - 0.5 * Physics.PuckPhysics.Gravity * falling * falling));
            if (d.Ticks >= d.LandTick && (d.Home.SwungAt >= 0 && d.Away.SwungAt >= 0 || d.Ticks >= d.LandTick + DrawState.LateTicks)) DropPuck();
        }

        private void Draws(Side side, ref DrawSide s)
        {
            var p = FaceoffTaker(Team(side));
            var going = p.Intent.Has(IntentButtons.Draw);
            if (s.SwungAt < 0)
            {
                var pick = DrawFrom(side, p.Intent.Move);
                if (pick != DrawMove.None) s.Pick = pick;
                if (going && s.Ready) s.SwungAt = Draw.Ticks;
                s.Ready |= !going;
            }
            // His blade waits just off the dot, and goes the way of the draw when he does.
            var ahead = new Vec2(AttackSign(side), 0);
            var blade = _faceoffSpot - ahead * 0.24;
            if (s.SwungAt >= 0)
            {
                var way = s.Pick == DrawMove.TieUp ? ahead * 0.45 : s.Pick == DrawMove.SweepLeft ? new Vec2(0, 0.55) - ahead * 0.1 : s.Pick == DrawMove.SweepRight ? new Vec2(0, -0.55) - ahead * 0.1 : ahead * -0.5;
                var k = Math.Min(1, (Draw.Ticks - s.SwungAt) / 9.0);
                // Onto the puck first, then away with it.
                blade += k < 0.35 ? ahead * (0.24 * k / 0.35) : ahead * 0.24 + way * ((k - 0.35) / 0.65);
            }
            p.Blade = blade;
        }

        /// <summary>
        /// The puck is down and they've both gone for it (or run out of time). Timing decides most draws; the better pick and
        /// the better man are worth something, and there's a little luck. The winner puts it where he meant to: cleanly if he
        /// won it cleanly, and a near thing is a scramble.
        /// </summary>
        private void DropPuck()
        {
            var h = FaceoffTaker(Home);
            var a = FaceoffTaker(Away);
            var d = Draw;
            d.Home.Timing = d.Timed(d.Home.SwungAt);
            d.Away.Timing = d.Timed(d.Away.SwungAt);
            var by = d.Home.Timing - d.Away.Timing + DrawState.Edge * DrawState.Beats(d.Home.Pick, d.Away.Pick)
                + ((h.Ratings?.Faceoffs ?? 50) - (a.Ratings?.Faceoffs ?? 50)) / DrawState.RatingWorth * Within(Setup.Rules.Sliders.Faceoffs, 0, 3) + _rng.Range(-DrawState.Luck, DrawState.Luck);
            var homeWins = by >= 0 || Options.HomeWinsFaceoffs;
            if (by < 0 && homeWins) by = 0.5;
            var (win, lose) = homeWins ? (h, a) : (a, h);
            win.FaceoffsWon++;
            lose.FaceoffsLost++;
            Team(win.Side).FaceoffWins++;
            d.Winner = win.Side;
            d.WonTick = Tick;
            d.Clean = Math.Max(0, Math.Min(1, (Math.Abs(by) - DrawState.Scramble) / 0.5));
            PlayDraw(win, lose, d.Of(win.Side).Pick, Math.Abs(by) < DrawState.Scramble);
            Phase = MatchPhase.Play;
            _phaseTicks = 0;
            Stoppage = StoppageReason.None;
            Emit("faceoff", win.Side, win.Id, lose.Id);
        }

        /// <summary>Where the puck goes: back to a defenceman, across to a wing, on ahead of him, or anywhere at all.</summary>
        private void PlayDraw(PlayerState win, PlayerState lose, DrawMove pick, bool scramble)
        {
            var d = Draw;
            var ahead = new Vec2(AttackSign(win.Side), 0);
            Puck.Position = new Vec3(_faceoffSpot, 0);
            Puck.Carrier = -1;
            Puck.LooseTicks = 0;
            Puck.LastTouch = win.Index;
            Touched(win);
            if (Options.HomeWinsFaceoffs && pick == DrawMove.None)
            {
                // Practice: he just has it.
                Puck.ReleasedBy = -1;
                TakePuck(win);
                d.To = win.Index;
                return;
            }
            if (scramble)
            {
                Puck.Velocity = new Vec3(Vec2.FromAngle(_rng.Range(0, 2 * Math.PI)) * _rng.Range(1.5, 3.5), 0);
                Puck.ReleasedBy = -1;
                Puck.ReleaseTicks = 0;
                return;
            }
            // Beaten, his stick is in the wrong place for a moment.
            lose.LiftedTicks = 10 + (int)(14 * d.Clean);
            Puck.ReleasedBy = win.Index;
            if (pick == DrawMove.TieUp)
            {
                // He leans through the man and goes after it.
                Puck.ReleaseTicks = 8;
                lose.StumbleTicks = 10 + (int)(20 * d.Clean);
                Puck.Velocity = new Vec3(ahead * _rng.Range(3.2, 4.2) + new Vec2(0, _rng.Range(-1.6, 1.6)), 0);
                d.To = win.Index;
                return;
            }
            var toward = pick == DrawMove.SweepLeft ? _faceoffSpot + new Vec2(0, 5) - ahead * 1.8
                : pick == DrawMove.SweepRight ? _faceoffSpot + new Vec2(0, -5) - ahead * 1.8
                : _faceoffSpot - ahead * 7;
            var to = _players.Where(p => p.OnIce && !p.IsGoalie && p.Side == win.Side && p != win).OrderBy(p => Vec2.Distance(p.Position, toward)).ThenBy(p => p.Index).FirstOrDefault();
            to = DrawnTo(win) ?? to;
            if (to == null)
            {
                Puck.ReleasedBy = -1;
                TakePuck(win);
                d.To = win.Index;
                return;
            }
            // Clean, it's on his tape; less so, it's near him, slower.
            var line = to.Blade - _faceoffSpot;
            var off = _rng.Range(-1, 1) * (0.03 + 0.3 * (1 - d.Clean));
            var way = Vec2.FromAngle(DetMath.Atan2(line.Y, line.X) + off);
            Puck.ReleaseTicks = 24;
            Puck.Velocity = new Vec3(way * (6.5 + 3.5 * d.Clean + 0.25 * line.Length), 0);
            d.To = to.Index;
        }
    }
}
