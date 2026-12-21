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
        /// <summary>Play has stopped (the puck is in a net or over the glass); a faceoff follows. The clock is stopped.</summary>
        Stoppage = 3,
    }

    /// <summary>Why play last stopped.</summary>
    public enum StoppageReason : byte
    {
        None = 0,
        OutOfPlay = 1,
        InNet = 2,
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
    /// The clock, periods, overtime, the shootout, units and shift changes, faceoffs and the box
    /// score are the real structure; skating, bodies, sticks, the puck and actions are the stage 3
    /// physics (Match.Physics.cs). Goalies just hold their crease until stage 6, the bench rotates
    /// units on a timer until stage 7, and shots and goals that count come in as
    /// <see cref="ScriptedEvent"/>s until stage 6.
    /// </summary>
    public sealed partial class Match
    {
        /// <summary>The clock stays stopped this long while teams line up for a faceoff.</summary>
        public const int FaceoffPauseTicks = CoreInfo.TickRate;
        /// <summary>Placeholder shift lengths (stage 7 replaces them with the bench's decisions).</summary>
        public const int ForwardShiftTicks = 45 * CoreInfo.TickRate;
        public const int DefenceShiftTicks = 50 * CoreInfo.TickRate;
        public const int OvertimeShiftTicks = 40 * CoreInfo.TickRate;
        /// <summary>Sudden-death overtime periods allowed before the game is declared stuck.</summary>
        public const int MaxSuddenDeathPeriods = 10;

        public MatchSetup Setup { get; }
        public MatchOptions Options { get; }
        public IReadOnlyList<PlayerState> Players => _players;
        public TeamState Home { get; }
        public TeamState Away { get; }
        public PuckState Puck { get; } = new PuckState();

        public MatchPhase Phase { get; private set; } = MatchPhase.Faceoff;
        /// <summary>Why play last stopped, until the next faceoff is dropped.</summary>
        public StoppageReason Stoppage { get; private set; }
        /// <summary>Ticks the clock stays stopped after the puck goes in a net or out of play, before the faceoff.</summary>
        public const int StoppageTicks = 90;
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
            Home = new TeamState(Side.Home, setup.Home, IndexOf, setup.Rules.Periods);
            Away = new TeamState(Side.Away, setup.Away, IndexOf, setup.Rules.Periods);
            _rng = new Rng(Rng.DeriveSeed(setup.Seed, "match-core"));
            foreach (var p in _players) PutOnBench(p);
            StartPeriod(1);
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
                if (kv.Key >= 0 && kv.Key < _players.Count) _players[kv.Key].Intent = kv.Value;

            switch (Phase)
            {
                case MatchPhase.Faceoff:
                    HoldFaceoffPositions();
                    if (++_phaseTicks >= FaceoffPauseTicks) DropPuck();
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
                    if (++_phaseTicks >= StoppageTicks) StartFaceoff();
                    break;
            }
            Tick++;
        }

        private void PlayTick()
        {
            if (!Options.NoShiftChanges)
            {
                ChangeShifts(Home);
                ChangeShifts(Away);
            }
            foreach (var p in _players)
            {
                if (p.IsGoalie) continue;
                if (p.OnIce)
                {
                    StepAction(p);
                    Skating.Step(p, SpeedScale(p), CoreInfo.Dt);
                    p.IceTicks++;
                    p.Energy = Math.Max(0, p.Energy - CoreInfo.Dt * (1.3 - (p.Setup.Skater?.Endurance ?? 60) / 200.0));
                }
                else p.Energy = Math.Min(100, p.Energy + CoreInfo.Dt * 1.0);
            }
            if (!Options.EmptyNets)
            {
                HoldCrease(_players[Home.Goalie]);
                HoldCrease(_players[Away.Goalie]);
                _players[Home.Goalie].IceTicks++;
                _players[Away.Goalie].IceTicks++;
            }
            Collide();
            foreach (var p in _players) if (p.OnIce) Stick.Step(p, CoreInfo.Dt);
            if (!MovePuck()) return; // a stoppage: lined up for a faceoff

            PeriodTicks++;
            if (PeriodTicks >= PeriodLengthTicks) EndPeriod();
        }

        /// <summary>Placeholder goalie: stays in the crease, sliding across with the puck.</summary>
        private void HoldCrease(PlayerState g)
        {
            var sign = -AttackSign(g.Side);
            var target = new Vec2(sign * (RinkGeometry.GoalLineX - 1.0), Math.Max(-0.6, Math.Min(0.6, Puck.Position.Y * 0.1)));
            g.Velocity = (target - g.Position) / CoreInfo.Dt;
            g.Velocity = g.Velocity.ClampLength(3.0);
            g.Position += g.Velocity * CoreInfo.Dt;
            g.Facing = sign > 0 ? Math.PI : 0;
            g.OnIce = true;
        }

        // ------------------------------------------------------------------ units and shifts

        private int[][] ForwardUnits(TeamState t) =>
            IsOvertime && Setup.Rules.Overtime.Skaters == 3 ? t.ThreeOnThree
            : IsOvertime && Setup.Rules.Overtime.Skaters == 4 ? t.FourOnFour
            : t.ForwardLines;

        /// <summary>In 3-on-3 and 4-on-4 the whole unit changes together, so there are no separate defence pairs.</summary>
        private bool SingleUnit => IsOvertime && Setup.Rules.Overtime.Skaters < 5;

        private int[] CurrentUnit(TeamState t)
        {
            var f = ForwardUnits(t);
            var fu = f[t.ForwardUnit % f.Length];
            return SingleUnit ? fu : fu.Concat(t.DefencePairs[t.DefenceUnit % t.DefencePairs.Length]).ToArray();
        }

        private void ChangeShifts(TeamState t)
        {
            t.ForwardShiftTicks++;
            t.DefenceShiftTicks++;
            var fLimit = SingleUnit ? OvertimeShiftTicks : ForwardShiftTicks;
            if (t.ForwardShiftTicks >= fLimit)
            {
                var f = ForwardUnits(t);
                var leaving = f[t.ForwardUnit % f.Length];
                t.ForwardUnit = (t.ForwardUnit + 1) % f.Length;
                t.ForwardShiftTicks = 0;
                ChangeUnit(t, leaving, f[t.ForwardUnit]);
            }
            if (!SingleUnit && t.DefenceShiftTicks >= DefenceShiftTicks)
            {
                var leaving = t.DefencePairs[t.DefenceUnit % t.DefencePairs.Length];
                t.DefenceUnit = (t.DefenceUnit + 1) % t.DefencePairs.Length;
                t.DefenceShiftTicks = 0;
                ChangeUnit(t, leaving, t.DefencePairs[t.DefenceUnit]);
            }
        }

        /// <summary>Players leave through the bench door and the new ones come on there.</summary>
        private void ChangeUnit(TeamState t, int[] leaving, int[] coming)
        {
            foreach (var i in leaving) if (!coming.Contains(i)) PutOnBench(_players[i]);
            var (from, to) = t.Side == Side.Home ? RinkGeometry.HomeBench : RinkGeometry.AwayBench;
            var k = 0;
            foreach (var i in coming)
            {
                var p = _players[i];
                if (p.OnIce) continue;
                p.OnIce = true;
                p.Position = new Vec2(from + (to - from) * (0.25 + 0.25 * k++), RinkGeometry.HalfWidth - 1.0);
                p.Velocity = Vec2.Zero;
                p.Facing = -Math.PI / 2;
                ResetBody(p);
                p.Blade = Stick.Target(p);
            }
        }

        private void PutOnBench(PlayerState p)
        {
            var (from, to) = p.Side == Side.Home ? RinkGeometry.HomeBench : RinkGeometry.AwayBench;
            p.OnIce = false;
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
            ResetPuck(new Vec3(RinkGeometry.CentreDot, 0));
            foreach (var p in _players) ResetBody(p);
            foreach (var t in new[] { Home, Away })
            {
                var unit = CurrentUnit(t);
                foreach (var i in t.Players) if (!unit.Contains(i) && i != t.Goalie) PutOnBench(_players[i]);
                foreach (var i in unit) _players[i].OnIce = true;
                if (Options.EmptyNets) PutOnBench(_players[t.Goalie]);
                else _players[t.Goalie].OnIce = true;
            }
            HoldFaceoffPositions();
        }

        /// <summary>Line up at centre ice: centres at the dot, wingers wide, defence back, goalies in their creases.</summary>
        private void HoldFaceoffPositions()
        {
            foreach (var t in new[] { Home, Away })
            {
                double d = AttackSign(t.Side);
                var unit = CurrentUnit(t);
                for (var k = 0; k < unit.Length; k++)
                {
                    var p = _players[unit[k]];
                    var role = FaceoffRole(unit.Length, k);
                    var spot = role switch
                    {
                        0 => new Vec2(-d * 0.9, 0),
                        1 => new Vec2(-d * 1.8, d * 5.5),
                        2 => new Vec2(-d * 1.8, -d * 5.5),
                        3 => new Vec2(-d * 11, d * 6),
                        _ => new Vec2(-d * 11, -d * 6),
                    };
                    p.Position = RinkGeometry.ClampInside(spot, p.Radius);
                    p.Velocity = Vec2.Zero;
                    p.Facing = d > 0 ? 0 : Math.PI;
                    p.Blade = Stick.Target(p);
                }
                var g = _players[t.Goalie];
                if (Options.EmptyNets) continue;
                g.Position = new Vec2(-d * (RinkGeometry.GoalLineX - 1.0), 0);
                g.Velocity = Vec2.Zero;
                g.Facing = d > 0 ? 0 : Math.PI;
                g.Blade = Stick.Target(g);
            }
        }

        /// <summary>0 centre, 1 left wing, 2 right wing, 3 left D, 4 right D, from a unit's slot.</summary>
        private static int FaceoffRole(int unitSize, int slot)
        {
            switch (unitSize)
            {
                case 3: return slot == 0 ? 0 : slot == 1 ? 1 : 3; // [F, F, D]
                case 4: return slot == 0 ? 0 : slot == 1 ? 1 : slot == 2 ? 3 : 4; // [F, F, D, D]
                default: return slot == 0 ? 1 : slot == 1 ? 0 : slot == 2 ? 2 : slot == 3 ? 3 : 4; // [LW, C, RW, D, D]
            }
        }

        private PlayerState FaceoffTaker(TeamState t)
        {
            var unit = CurrentUnit(t);
            for (var k = 0; k < unit.Length; k++) if (FaceoffRole(unit.Length, k) == 0) return _players[unit[k]];
            return _players[unit[0]];
        }

        private void DropPuck()
        {
            var h = FaceoffTaker(Home);
            var a = FaceoffTaker(Away);
            var p = Math.Max(0.2, Math.Min(0.8, 0.5 + ((h.Setup.Skater?.Faceoffs ?? 50) - (a.Setup.Skater?.Faceoffs ?? 50)) / 200.0));
            var homeWins = _rng.Chance(p) || Options.HomeWinsFaceoffs;
            var (win, lose) = homeWins ? (h, a) : (a, h);
            win.FaceoffsWon++;
            lose.FaceoffsLost++;
            Team(win.Side).FaceoffWins++;
            TakePuck(win);
            Phase = MatchPhase.Play;
            _phaseTicks = 0;
            Stoppage = StoppageReason.None;
            Emit("faceoff", win.Side, win.Id, lose.Id);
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
            }
            Emit("period-start", null);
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
                RunShootout();
                Finish();
                return;
            }
            throw new InvalidOperationException($"Still tied after {otPlayed} overtime periods");
        }

        /// <summary>
        /// Placeholder shootout (stage 7 plays it out): three rounds, then sudden death, each attempt
        /// a draw from the shooter's shooting against the goalie's reflexes.
        /// </summary>
        private void RunShootout()
        {
            var made = new int[2];
            var taken = new int[2];
            for (var round = 0; round < 30; round++)
            {
                foreach (var t in new[] { Home, Away })
                {
                    var shooter = _players[t.ShootoutOrder[round % t.ShootoutOrder.Length]];
                    var goalie = _players[Opponent(t.Side).Goalie];
                    var p = 0.33 + ((shooter.Setup.Skater?.Shooting ?? 60) - (goalie.Setup.Goalie?.Reflexes ?? 70)) / 200.0;
                    if (_rng.Chance(Math.Max(0.15, Math.Min(0.55, p)))) made[(int)t.Side]++;
                    taken[(int)t.Side]++;
                }
                if (round >= 2 && made[0] != made[1]) break;
            }
            var winner = made[0] > made[1] ? Side.Home : made[1] > made[0] ? Side.Away : (_rng.Chance(0.5) ? Side.Home : Side.Away);
            ShootoutWinner = winner;
            Team(winner).Score++;
            Emit("shootout", winner, text: "wins the shootout");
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
                var outlet = CurrentUnit(opp).LastOrDefault();
                TakePuck(_players[outlet].OnIce ? _players[outlet] : goalie);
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
            team.Score++;
            goalie.GoalsAgainst++;
            shooter.Goals++;
            var assists = new List<string>();
            foreach (var a in new[] { e.Assist1, e.Assist2 })
            {
                if (a < 0 || a >= _players.Count || a == e.Shooter) continue;
                var ap = _players[a];
                if (ap.Side != e.Side || !ap.OnIce || assists.Contains(ap.Id)) continue;
                ap.Assists++;
                assists.Add(ap.Id);
            }
            foreach (var p in OnIce(e.Side)) if (!p.IsGoalie) p.PlusMinus++;
            foreach (var p in OnIce(opp.Side)) if (!p.IsGoalie) p.PlusMinus--;
            if (!IsOvertime) team.PeriodGoals[Period - 1]++;
            _goals.Add(new GoalEvent
            {
                Period = Period,
                Time = PeriodTicks / CoreInfo.TickRate,
                TeamId = team.Setup.Id,
                Scorer = shooter.Id,
                Assists = assists,
                Strength = "EV",
            });
            Emit("goal", e.Side, shooter.Id, goalie.Id, assists: assists, strength: "EV", at: spot);
            if (IsOvertime)
            {
                // Sudden death.
                Emit("period-end", null);
                Finish();
                return;
            }
            StartFaceoff();
        }

        // ------------------------------------------------------------------ events

        private void Emit(string type, Side? side, string? player = null, string? other = null, List<string>? assists = null,
            string? strength = null, bool? rebound = null, Vec2? at = null, string? text = null)
        {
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
                X = at == null ? (double?)null : Math.Round(at.Value.X / RinkGeometry.Feet * 10) / 10,
                Y = at == null ? (double?)null : Math.Round(at.Value.Y / RinkGeometry.Feet * 10) / 10,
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
            Puck.Write(w);
            Home.Write(w);
            Away.Write(w);
            foreach (var p in _players) p.Write(w);
        }

        /// <summary>Restore what <see cref="WriteSnapshot"/> wrote, onto a match built from the same setup.</summary>
        public void ReadSnapshot(BinaryReader r)
        {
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
            Puck.Read(r);
            Home.Read(r);
            Away.Read(r);
            foreach (var p in _players) p.Read(r);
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
