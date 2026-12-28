using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HockeyGM.Match.Contract;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Physics;
using HockeyGM.Match.Rink;

namespace HockeyGM.Match.Sim
{
    public enum MatchPhase : byte
    {
        /// <summary>Lined up for a faceoff; the clock is stopped.</summary>
        Faceoff = 0,
        /// <summary>Play is on and the clock runs.</summary>
        Play = 1,
        /// <summary>The game is over.</summary>
        Final = 2,
        /// <summary>Play has stopped (a whistle); a faceoff follows. The clock is stopped.</summary>
        Stoppage = 3,
        /// <summary>The shootout, one attempt at a time.</summary>
        Shootout = 4,
    }

    /// <summary>Why play last stopped.</summary>
    public enum StoppageReason : byte
    {
        None = 0,
        OutOfPlay = 1,
        InNet = 2,
        /// <summary>A goalie froze the puck.</summary>
        Frozen = 3,
        Offside = 4,
        Icing = 5,
        /// <summary>A penalty was called (at once, or a delayed one when the offending team touched the puck).</summary>
        Penalty = 6,
        /// <summary>The puck was pinned in a scrum, or sat dead with nobody near.</summary>
        Scrum = 7,
        /// <summary>Somebody knocked a goal off its pegs.</summary>
        NetOff = 8,
    }

    /// <summary>
    /// Settings for games that aren't a league game: practice in Unity, test scenarios. They aren't
    /// in recordings, so a recorded game always uses the defaults.
    /// </summary>
    public sealed class MatchOptions
    {
        public static readonly MatchOptions Default = new MatchOptions();

        /// <summary>No goalies: both nets are empty.</summary>
        public bool EmptyNets { get; set; }
        /// <summary>The starting units stay on all game.</summary>
        public bool NoShiftChanges { get; set; }
        /// <summary>The home side wins every faceoff.</summary>
        public bool HomeWinsFaceoffs { get; set; }
    }

    /// <summary>
    /// One game, advanced one fixed tick at a time. Everything that can change is in the state the
    /// snapshot writes, and every random draw comes from the match seed, so the same setup and the
    /// same inputs always give the same game.
    ///
    /// The clock, periods, overtime and the box score are here; the physics is in Match.Physics.cs,
    /// shots, saves and the goalie in Match.Shots.cs, the rules in Match.Rules.cs, the bench in
    /// Match.Bench.cs and the shootout in Match.Shootout.cs.
    /// </summary>
    public sealed partial class Match
    {
        /// <summary>Sudden-death overtime periods allowed before the game is declared stuck.</summary>
        public const int MaxSuddenDeathPeriods = 10;

        public MatchSetup Setup { get; }
        public MatchOptions Options { get; }
        private readonly Difficulty[] _level;
        /// <summary>How well this side thinks: from the setup, so a recording replays at the same level.</summary>
        public Difficulty Level(Side side) => _level[(int)side];
        public IReadOnlyList<PlayerState> Players => _players;
        public TeamState Home { get; }
        public TeamState Away { get; }
        public PuckState Puck { get; } = new PuckState();

        public MatchPhase Phase { get; private set; } = MatchPhase.Faceoff;
        /// <summary>Why play last stopped, until the next faceoff is dropped.</summary>
        public StoppageReason Stoppage { get; private set; }
        /// <summary>Ticks the clock stays stopped after the puck goes in a net or out of play, before the faceoff.</summary>
        public const int StoppageTicks = 90;
        /// <summary>After a goal there's time to enjoy it.</summary>
        public const int GoalTicks = 270;
        /// <summary>Play is stopped for a goal, and how many ticks ago it was scored.</summary>
        public bool Celebrating => Phase == MatchPhase.Stoppage && Stoppage == StoppageReason.InNet && _goals.Count > 0;
        public int SinceWhistle => _phaseTicks;
        /// <summary>Ticks since the match began, stoppages included.</summary>
        public int Tick { get; private set; }
        /// <summary>1-based; periods after the regulation ones are overtime.</summary>
        public int Period { get; private set; } = 1;
        /// <summary>Clock ticks played in the current period.</summary>
        public int PeriodTicks { get; private set; }
        public int PeriodLengthTicks { get; private set; }
        /// <summary>Clock ticks played in all earlier periods.</summary>
        public int ElapsedBeforePeriod { get; private set; }
        public bool IsOvertime => Period > Setup.Rules.Periods;
        public bool IsOver => Phase == MatchPhase.Final;
        /// <summary>The side that won the shootout, if there was one.</summary>
        public Side? ShootoutWinner { get; private set; }
        public IReadOnlyList<PlayEvent> Events => _events;
        public IReadOnlyList<GoalEvent> GoalEvents => _goals;

        private readonly List<PlayerState> _players = new List<PlayerState>();
        private readonly Dictionary<string, int> _indexOf = new Dictionary<string, int>();
        private readonly List<PlayEvent> _events = new List<PlayEvent>();
        private readonly List<GoalEvent> _goals = new List<GoalEvent>();
        private Rng _rng;
        private int _phaseTicks;

        public Match(MatchSetup setup, MatchOptions? options = null)
        {
            Setup = setup;
            Options = options ?? MatchOptions.Default;
            _level = new[] { Difficulty.For(setup, Side.Home), Difficulty.For(setup, Side.Away) };
            foreach (var (side, team) in new[] { (Side.Home, setup.Home), (Side.Away, setup.Away) })
            {
                foreach (var p in team.Players)
                {
                    if (_indexOf.ContainsKey(p.Id)) throw new ArgumentException($"Player {p.Id} is dressed twice");
                    _indexOf[p.Id] = _players.Count;
                    _players.Add(new PlayerState(_players.Count, side, p, team.BackToBack));
                }
            }
            int IndexOf(string id) => _indexOf.TryGetValue(id, out var i) ? i : throw new ArgumentException($"Lines name {id}, who isn't dressed");
            Home = new TeamState(Side.Home, setup.Home, IndexOf, setup.Rules.Periods, setup.Start?.Home.Out);
            Away = new TeamState(Side.Away, setup.Away, IndexOf, setup.Rules.Periods, setup.Start?.Away.Out);
            _rng = new Rng(Rng.DeriveSeed(setup.Seed, "match-core"));
            _skilled = _players.Where(p => p.Has != null).Select(p => p.Index).ToArray();
            Uplift();
            foreach (var p in _players) PutOnBench(p);
            if (setup.Start is GameStart start) TakeUp(start);
            else StartPeriod(1);
        }

        public TeamState Team(Side side) => side == Side.Home ? Home : Away;
        public TeamState Opponent(Side side) => side == Side.Home ? Away : Home;
        public int IndexOf(string playerId) => _indexOf.TryGetValue(playerId, out var i) ? i : -1;

        /// <summary>+1 if this side attacks the +x net this period, -1 if the -x net. Home attacks +x in odd periods.</summary>
        public int AttackSign(Side side) => (side == Side.Home) == (Period % 2 == 1) ? 1 : -1;

        /// <summary>Seconds on the game clock since the opening faceoff.</summary>
        public int GameSeconds => (ElapsedBeforePeriod + PeriodTicks) / CoreInfo.TickRate;

        public IEnumerable<PlayerState> OnIce(Side side) => _players.Where(p => p.OnIce && p.Side == side);

        // ------------------------------------------------------------------ stepping

        /// <summary>Advance one tick.</summary>
        public void Step(TickInput input)
        {
            if (IsOver) throw new InvalidOperationException("The game is over");
            foreach (var kv in input.Intents)
                if (kv.Key >= 0 && kv.Key < _players.Count) _players[kv.Key].Intent = _skilled.Length == 0 ? kv.Value : Heard(_players[kv.Key], kv.Value);
            Uplift();

            switch (Phase)
            {
                case MatchPhase.Faceoff:
                    FightTick();
                    if (Fight.On) HoldFaceoffPositions(); // he's asking, and the linesman waits
                    else FaceoffTick();
                    break;
                case MatchPhase.Play:
                    foreach (var e in input.Events)
                    {
                        ApplyScripted(e);
                        if (Phase != MatchPhase.Play) break;
                    }
                    if (Phase == MatchPhase.Play) PlayTick();
                    break;
                case MatchPhase.Stoppage:
                    StoppageTick();
                    Baits();
                    FightTick();
                    StandBack();
                    if (Fight.On) break;
                    if (++_phaseTicks < (Celebrating ? GoalTicks : StoppageTicks)) break;
                    // Sudden death: it's over once they've had their moment.
                    if (IsOvertime && Home.Score != Away.Score) Finish();
                    else StartFaceoff();
                    break;
                case MatchPhase.Shootout:
                    ShootoutTick();
                    break;
            }
            Tick++;
        }

        private void PlayTick()
        {
            Feats();
            foreach (var t in new[] { Home, Away })
            {
                if (!Options.NoShiftChanges)
                {
                    ShiftClocks(t);
                    Bench(t);
                }
                LateGoaliePull(t);
            }
            foreach (var p in _players)
            {
                if (p.IsGoalie) continue;
                if (p.OnIce)
                {
                    StepAction(p);
                    Skating.Step(p, SpeedScale(p), CoreInfo.Dt, Puck.Carrier == p.Index ? null : Puck.Position.XY);
                    Turn(p);
                    HoldAtTheLine(p);
                    p.IceTicks++;
                    if (Rests(p) is double rest) p.Energy = Math.Min(100, p.Energy + CoreInfo.Dt * rest);
                    else if (!InTheDraught(p)) p.Energy = Math.Max(0, p.Energy - CoreInfo.Dt * (1.3 - (p.Ratings?.Endurance ?? 60) / 200.0) * (Hustling(p) ? HustleDrain : EasyDrain) * p.Thrift * Tiring);
                }
                else p.Energy = Math.Min(100, p.Energy + CoreInfo.Dt * (Rests(p) ?? (p.Feats.Quick ? 2.0 : 1.0)) * BenchWind(p));
            }
            if (Phase != MatchPhase.Play) return; // a penalty called on a stick play
            foreach (var t in new[] { Home, Away })
            {
                var g = _players[t.Goalie];
                if (!g.OnIce) continue;
                if (t.GoaliePulled) GoalieToBench(g);
                else GoalieTick(g);
                if (Phase != MatchPhase.Play) return; // he froze it
                g.IceTicks++;
            }
            Collide();
            if (Phase != MatchPhase.Play) return; // a penalty on a hit
            PinTick();
            if (Phase != MatchPhase.Play) return; // pinned on it too long
            Vec2? loose = Puck.Carrier < 0 && !Puck.InNet && Puck.Position.Z < StickHeight ? Puck.Position.XY : (Vec2?)null;
            foreach (var p in _players)
            {
                if (!p.OnIce) continue;
                Grip.Step(this, p);
                Stick.Step(p, CoreInfo.Dt, p.IsGoalie || p.Index == Puck.ReleasedBy || StaysOff(p) || !Reacted(p) ? null : loose, Puck.Carrier == p.Index, Puck.Velocity.XY, ReadsAhead(p), Grip.InTheLane(this, p), Puck.Carrier == p.Index ? Busy(p) : 0);
                Sweep(p);
            }
            Limb();
            if (Phase != MatchPhase.Play) return; // a penalty for a trip
            if (!MovePuck()) return; // a stoppage: lined up for a faceoff
            Officiate();
            if (Phase != MatchPhase.Play) return;
            PenaltyClocks();

            PeriodTicks++;
            if (PeriodTicks >= PeriodLengthTicks) EndPeriod();
        }

        // ------------------------------------------------------------------ the bench (see Match.Bench.cs)

        private void PutOnBench(PlayerState p)
        {
            var (from, to) = p.Side == Side.Home ? RinkGeometry.HomeBench : RinkGeometry.AwayBench;
            p.OnIce = false;
            p.Changing = false;
            p.ChangeTicks = 0;
            p.Position = new Vec2((from + to) / 2, RinkGeometry.HalfWidth + 1.0);
            p.Velocity = Vec2.Zero;
            ResetBody(p);
            if (Puck.Carrier == p.Index) Puck.Carrier = -1;
        }

        // ------------------------------------------------------------------ faceoffs

        private void StartFaceoff()
        {
            Phase = MatchPhase.Faceoff;
            _phaseTicks = 0;
            Draw.Begin(_rng.Int(DrawState.EarliestDrop, DrawState.LatestDrop));
            ResetPuck(new Vec3(_faceoffSpot, DrawState.Hand));
            Shot.Active = false;
            ClearTouches();
            _icingSide = -1;
            _delayedOffside = -1;
            _cleanRelease = -1;
            NetsBack();
            foreach (var p in _players)
            {
                ResetBody(p);
                p.Track = _faceoffSpot;
            }
            foreach (var t in new[] { Home, Away }) LineUp(t);
            foreach (var t in new[] { Home, Away }) _puckInZone[(int)t.Side] = _faceoffSpot.X * AttackSign(t.Side) > ZoneEdge;
            HoldFaceoffPositions();
        }

        // ------------------------------------------------------------------ periods

        private void StartPeriod(int period)
        {
            ElapsedBeforePeriod += PeriodTicks;
            Period = period;
            PeriodTicks = 0;
            var rules = Setup.Rules;
            PeriodLengthTicks = (IsOvertime ? rules.Overtime.PeriodSeconds : rules.PeriodSeconds) * CoreInfo.TickRate;
            foreach (var t in new[] { Home, Away })
            {
                t.ForwardUnit = 0;
                t.DefenceUnit = 0;
                t.ForwardShiftTicks = 0;
                t.DefenceShiftTicks = 0;
                t.ForwardShiftLength = ShiftLength(false);
                t.DefenceShiftLength = ShiftLength(true);
            }
            _faceoffSpot = RinkGeometry.CentreDot;
            Emit("period-start", null);
            if (period > 1 && period == Setup.Rules.Periods)
                foreach (var t in new[] { Home, Away }) PullStarter(t);
            StartFaceoff();
        }

        private void EndPeriod()
        {
            Emit("period-end", null);
            var rules = Setup.Rules;
            if (Period < rules.Periods)
            {
                StartPeriod(Period + 1);
                return;
            }
            if (Home.Score != Away.Score)
            {
                Finish();
                return;
            }
            var otPlayed = Period - rules.Periods;
            var otAllowed = rules.Overtime.MaxPeriods ?? MaxSuddenDeathPeriods;
            if (otPlayed < otAllowed)
            {
                StartPeriod(Period + 1);
                return;
            }
            if (rules.Shootout)
            {
                StartShootout();
                return;
            }
            throw new InvalidOperationException($"Still tied after {otPlayed} overtime periods");
        }

        private void Finish()
        {
            Phase = MatchPhase.Final;
            Puck.Carrier = -1;
            Emit("final", null);
        }

        // ------------------------------------------------------------------ scripted shots and goals

        private void ApplyScripted(ScriptedEvent e)
        {
            var team = Team(e.Side);
            var opp = Opponent(e.Side);
            if (e.Shooter < 0 || e.Shooter >= _players.Count) return;
            var shooter = _players[e.Shooter];
            if (shooter.Side != e.Side || !shooter.OnIce || shooter.IsGoalie) return;
            var goalie = _players[opp.Goalie];
            var spot = shooter.Position;

            team.ShotAttempts++;
            shooter.Attempts++;
            if (e.Kind == ScriptedEventKind.Miss)
            {
                Emit("miss", e.Side, shooter.Id, rebound: false, at: spot);
                var outlet = _players.LastOrDefault(q => q.OnIce && !q.IsGoalie && q.Side == opp.Side);
                TakePuck(outlet ?? goalie);
                return;
            }

            team.Shots++;
            shooter.ShotsOnGoal++;
            goalie.ShotsAgainst++;
            if (e.Kind == ScriptedEventKind.Shot)
            {
                Emit("shot", e.Side, shooter.Id, goalie.Id, rebound: false, at: spot);
                TakePuck(goalie);
                return;
            }

            // A goal.
            goalie.GoalsAgainst++;
            var helpers = new List<PlayerState>();
            foreach (var a in new[] { e.Assist1, e.Assist2 })
            {
                if (a < 0 || a >= _players.Count || a == e.Shooter) continue;
                var ap = _players[a];
                if (ap.Side == e.Side && ap.OnIce) helpers.Add(ap);
            }
            BookGoal(e.Side, shooter, helpers, spot, goalie.Id, rebound: false);
            if (IsOvertime)
            {
                // Sudden death.
                Emit("period-end", null);
                Finish();
                return;
            }
            _faceoffSpot = RinkGeometry.CentreDot;
            StartFaceoff();
        }

        // ------------------------------------------------------------------ events

        private void Emit(string type, Side? side, string? player = null, string? other = null, List<string>? assists = null,
            string? strength = null, bool? rebound = null, Vec2? at = null, string? text = null)
        {
            if (InShootout && type != "shootout" && type != "final") return; // shootout shots aren't in the log
            _events.Add(new PlayEvent
            {
                T = GameSeconds,
                Period = Period,
                Clock = PeriodTicks / CoreInfo.TickRate,
                Type = type,
                Side = side == null ? null : side == Side.Home ? "home" : "away",
                Player = player,
                Other = other,
                Assists = assists == null ? null : new List<string>(assists),
                Strength = strength,
                Rebound = rebound,
                // The + 0.0 turns a negative zero into zero, which JSON writers disagree on.
                X = at == null ? (double?)null : Math.Round(at.Value.X / RinkGeometry.Feet * 10) / 10 + 0.0,
                Y = at == null ? (double?)null : Math.Round(at.Value.Y / RinkGeometry.Feet * 10) / 10 + 0.0,
                Text = text,
                HomeScore = Home.Score,
                AwayScore = Away.Score,
                HomeShots = Home.Shots,
                AwayShots = Away.Shots,
            });
        }

        // ------------------------------------------------------------------ snapshots

        /// <summary>
        /// Write everything that can change. The event log is append-only, so only its length is
        /// written; the rest restores exactly with <see cref="ReadSnapshot"/>.
        /// </summary>
        public void WriteSnapshot(BinaryWriter w)
        {
            WriteShots(w);
            WriteRules(w);
            WriteShootout(w);
            w.Write(Tick);
            w.Write((byte)Phase);
            w.Write((byte)Stoppage);
            w.Write(_phaseTicks);
            w.Write(Period);
            w.Write(PeriodTicks);
            w.Write(PeriodLengthTicks);
            w.Write(ElapsedBeforePeriod);
            w.Write(_rng.State);
            w.Write(ShootoutWinner.HasValue ? (byte)(1 + (int)ShootoutWinner.Value) : (byte)0);
            w.Write(_events.Count);
            w.Write(_goals.Count);
            Draw.Write(w);
            Puck.Write(w);
            Home.Write(w);
            Away.Write(w);
            foreach (var p in _players) p.Write(w);
            WriteSkills(w);
        }

        /// <summary>Restore what <see cref="WriteSnapshot"/> wrote, onto a match built from the same setup.</summary>
        public void ReadSnapshot(BinaryReader r)
        {
            ReadShots(r);
            ReadRules(r);
            ReadShootout(r);
            Tick = r.ReadInt32();
            Phase = (MatchPhase)r.ReadByte();
            Stoppage = (StoppageReason)r.ReadByte();
            _phaseTicks = r.ReadInt32();
            Period = r.ReadInt32();
            PeriodTicks = r.ReadInt32();
            PeriodLengthTicks = r.ReadInt32();
            ElapsedBeforePeriod = r.ReadInt32();
            _rng = Rng.FromState(r.ReadUInt32());
            var so = r.ReadByte();
            ShootoutWinner = so == 0 ? (Side?)null : (Side)(so - 1);
            var events = r.ReadInt32();
            var goals = r.ReadInt32();
            if (events > _events.Count || goals > _goals.Count)
                throw new InvalidOperationException("A snapshot can only be restored onto a match that has reached it (the event log isn't in snapshots)");
            _events.RemoveRange(events, _events.Count - events);
            _goals.RemoveRange(goals, _goals.Count - goals);
            Draw.Read(r);
            Puck.Read(r);
            Home.Read(r);
            Away.Read(r);
            foreach (var p in _players) p.Read(r);
            ReadSkills(r);
        }

        private readonly MemoryStream _hashBuffer = new MemoryStream(4096);

        /// <summary>A 64-bit hash of the snapshot: equal hashes on two runs mean the same state.</summary>
        public ulong StateHash()
        {
            _hashBuffer.SetLength(0);
            using (var w = new BinaryWriter(_hashBuffer, System.Text.Encoding.UTF8, leaveOpen: true)) WriteSnapshot(w);
            return Fnv64.Hash(_hashBuffer.GetBuffer(), (int)_hashBuffer.Length);
        }
    }
}
