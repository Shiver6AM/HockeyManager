using System;
using System.Collections.Generic;
using System.Linq;

namespace HockeyGM.Season
{
    /// <summary>
    /// A game, second by second: each second either team may get a shot attempt, a penalty, a hit or a whistle, as likely as
    /// the players on the ice make it. The twin of sim-core's game.ts, draw for draw: every sum and every call to the random
    /// numbers has to stay in the same order.
    /// </summary>
    public sealed partial class GameSim
    {
        // The tuning is sim-core's TUNING, and has to stay the same.
        /// <summary>How often the backup starts, and on the second of two nights running.</summary>
        internal const double BackupStart = 0.12, BackupStartBackToBack = 0.6;
        private const double DriveEffect = 0.13, BlockBase = 0.25, MissBase = 0.34, ShooterEffect = 0.13, SupportEffect = 0.1, GoalieEffect = 0.19,
            DefenseShotFactor = 0.62, ReboundChance = 0.07, ReboundBoost = 1.9, FreezeChance = 0.36, MissStoppage = 0.15, RandomStoppagesPer60 = 18,
            PenaltiesPer60 = 3.35, HitsPer60 = 21, FightsPerGame = 0.15, HomeIce = 1.1, ScoreEffect = 0.12,
            EmptyNetShot = 0.92;
        private const double DrainPerSec = 0.5, RecoverPerSec = 0.2, TiredBelow = 80, TiredPerPoint = 0.15, IntermissionRecovery = 35, BackToBackStart = 92, BackToBackDrain = 1.1;
        private const double SkaterInjuries = 0.32, GoalieInjuries = 0.012, SkaterForm = 3, GoalieForm = 4.5;
        private const int PullDown1 = 170, PullDown2 = 240;
        private static readonly double[] SeverityWeights = { 0.36, 0.33, 0.19, 0.08, 0.04 };
        private static readonly double[] AssistWeights = { 0.05, 0.2, 0.75 };

        private static readonly (string Name, double Weight)[] Infractions =
        {
            ("Tripping", 16), ("Hooking", 14), ("Slashing", 11), ("Holding", 10), ("Interference", 11), ("Roughing", 9), ("High-sticking", 10), ("Cross-checking", 7),
            ("Delay of game", 5), ("Too many men", 2), ("Holding the stick", 3), ("Unsportsmanlike conduct", 2),
        };
        private static readonly double[] InfractionWeights = Infractions.Select(x => x.Weight).ToArray();

        internal static readonly (string Severity, double Least, double Most, string[] Types)[] InjuryKinds =
        {
            ("day-to-day", 1, 4, new[] { "Upper-body", "Lower-body", "Illness", "Bruised foot" }),
            ("short-term", 5, 20, new[] { "Upper-body", "Lower-body", "Groin strain", "Ankle sprain", "Hand" }),
            ("medium-term", 21, 45, new[] { "Upper-body", "Lower-body", "Concussion", "Shoulder", "Knee sprain", "Broken finger" }),
            ("long-term", 46, 100, new[] { "Broken foot", "Knee", "Shoulder separation", "Broken wrist", "Concussion" }),
            ("season-ending", 120, 220, new[] { "Torn ACL", "Shoulder surgery", "Achilles tear", "Hip surgery" }),
        };

        public static (string Type, string Severity, double Days) SampleInjury(Rng rng)
        {
            var kind = InjuryKinds[rng.Weighted(SeverityWeights)];
            var days = rng.Int(kind.Least, kind.Most);
            return (rng.Pick(kind.Types), kind.Severity, days);
        }

        /// <summary>Shot attempts a team gets in 60 minutes, by its skaters and theirs.</summary>
        private static double AttemptsPer60(int mine, int theirs) => (mine * 10 + theirs) switch
        {
            44 => 60,
            33 => 110,
            54 => 92,
            45 => 13,
            53 => 130,
            35 => 10,
            43 => 110,
            34 => 14,
            65 => 95,
            56 => 30,
            64 => 120,
            46 => 12,
            _ => 52,
        };

        private enum Sit { EV, PP, SH }
        private enum After { Goal, Stoppage, Rebound, Play }

        /// <summary>What a player's traits do in a game.</summary>
        private sealed class Boosts
        {
            public readonly double Snipe, Pp, Clutch, Miss, Reb, Assist, Hit, Fight, Pk, Lead, Big, RebCtl;

            public Boosts(Player p)
            {
                double T(string id) => Traits.Tier(p, id);
                Snipe = 0.4 * T("sniper");
                Pp = 0.5 * T("ppSpecialist");
                Clutch = 1.0 * T("clutch");
                Miss = 1 - 0.035 * T("dangler");
                Reb = T("netFront");
                Assist = 1 + 0.06 * T("playmaker");
                Hit = 1 + 0.35 * T("enforcer");
                Fight = 1 + 0.8 * T("enforcer");
                Pk = 1.5 * T("pkSpecialist");
                Lead = 0.3 * T("leader");
                Big = 1.0 * T("bigGame");
                RebCtl = 1 - 0.12 * T("reboundControl");
            }
        }

        /// <summary>A player tonight, with tonight's form.</summary>
        private sealed class Skater
        {
            public string Id = "";
            public bool IsD;
            public double Off, Def, Shoot, Pass, Support, Check, Disc, Fo, Block, Gq, Endurance, Prone, Energy, DrainMult = 1;
            public int LastT;
            public bool On;
            public double[] Roles = null!;
            /// <summary>Rating points for the shift he's on (spot, chemistry, system), and how often his spot shoots.</summary>
            public double OB, DB, SlotShoot = 1;
            public SkaterGameLine Line = null!;
            public Boosts? Traits;
        }

        private sealed class Penalty
        {
            public string Id = "";
            public int Left;
            public bool Double;
        }

        /// <summary>What a unit is worth together.</summary>
        private sealed class UnitEffect
        {
            public SystemEffect Sys;
            public double[] OB = null!, DB = null!, SlotShoot = null!;
        }

        private sealed class Side
        {
            public string Key = "";
            public Side Other = null!;
            public double[] FShare = null!, DShare = null!;
            public Team Team = null!;
            /// <summary>The team's lines with every special unit filled in.</summary>
            public Lines Lines = null!;
            public Tactics Tactics = null!;
            public SystemEffect Sys = SystemEffect.Neutral;
            public string Goalie = "", Backup = "";
            public GoalieGameLine GoalieLine = null!;
            public bool GoalieIn = true, GoaliePulled;
            public List<Penalty> Box = new List<Penalty>();
            public int FIdx, DIdx, EsTime, PpClock;
            public double FLeft = 45, DLeft = 50;
            public readonly double[] FTime = new double[4], DTime = new double[3];
            public List<Skater> OnIce = new List<Skater>();
            public double Off, Def, Support, Block, Rate;
            public readonly TeamGameLine Line = new TeamGameLine { PeriodGoals = new List<double> { 0, 0, 0 } };
            /// <summary>Knocked out of the game.</summary>
            public readonly HashSet<string> Out = new HashSet<string>();
            public List<string> Dressed = null!;
            public readonly List<string>?[] EvUnits = new List<string>?[32];
            public readonly Dictionary<string, double> Chemistry = new Dictionary<string, double>();
            public readonly Dictionary<string, UnitEffect> Units = new Dictionary<string, UnitEffect>();
        }

        private readonly League _league;
        private readonly Rng _rng;
        private readonly bool _playoff;
        private readonly double _injuryLength, _scoring, _homeIce, _penalties, _fights, _injuries, _random, _pace, _hits, _blocks, _powerPlay, _faceoffs, _fatigue, _chemistry;
        private readonly Dictionary<string, Skater> _players = new Dictionary<string, Skater>();
        private readonly List<Skater> _everyone = new List<Skater>();
        private readonly JsMap<SkaterGameLine> _skaters = new JsMap<SkaterGameLine>();
        private readonly JsMap<GoalieGameLine> _goalies = new JsMap<GoalieGameLine>();
        private readonly Side _home, _away;
        private readonly List<GoalEvent> _goals = new List<GoalEvent>();
        private readonly List<PenaltyEvent> _penaltyLog = new List<PenaltyEvent>();
        private readonly List<InjuryEvent> _injuryLog = new List<InjuryEvent>();
        /// <summary>Effects of units exactly as listed in the lines, by the lines' own lists (and the situation).</summary>
        private readonly Dictionary<List<string>, UnitEffect?[]> _listed = new Dictionary<List<string>, UnitEffect?[]>();
        private int _period = 1, _clock, _gameT;
        /// <summary>Overtime in the regular season is three against three; in the play-offs it's full strength.</summary>
        private bool _overtime, _threeOnThree;

        /// <summary>Play-by-play has a random stream of its own, so the game plays out the same with or without it.</summary>
        private readonly List<PlayEvent>? _rec;
        private readonly Rng? _spots;

        /// <param name="events">Record a play-by-play here.</param>
        public static GameSummary Play(League league, Team home, Team away, double seed, bool playoff = false, bool homeBackToBack = false, bool awayBackToBack = false, List<PlayEvent>? events = null) =>
            new GameSim(league, home, away, seed, playoff, homeBackToBack, awayBackToBack, events).Run();

        private GameSim(League league, Team home, Team away, double seed, bool playoff, bool homeBackToBack, bool awayBackToBack, List<PlayEvent>? events)
        {
            _league = league;
            _rng = new Rng(seed);
            _playoff = playoff;
            _rec = events;
            if (events != null) _spots = new Rng(Rng.DeriveSeed(seed, "pbp"));
            // Commissioner sliders (all 1 by default, which leaves every number untouched).
            _injuries = Sliders.Get(league, "injuryRate");
            _injuryLength = Sliders.Get(league, "injuryLength");
            _scoring = Sliders.Get(league, "scoring");
            _penalties = Sliders.Get(league, "penalties");
            _fights = Sliders.Get(league, "fights");
            _random = Sliders.Get(league, "randomness");
            _pace = Sliders.Get(league, "pace");
            _hits = Sliders.Get(league, "hitting");
            _blocks = Sliders.Get(league, "blocking");
            _powerPlay = Sliders.Get(league, "powerPlay");
            _faceoffs = Sliders.Get(league, "faceoffs");
            _fatigue = Sliders.Get(league, "fatigue");
            _chemistry = Sliders.Get(league, "chemistry");
            var ice = Sliders.Get(league, "homeIce");
            _homeIce = ice == 1 ? HomeIce : 1 + (HomeIce - 1) * ice;

            Prepare(home, homeBackToBack);
            Prepare(away, awayBackToBack);
            _home = MakeSide("home", home, homeBackToBack);
            _away = MakeSide("away", away, awayBackToBack);
            _home.Other = _away;
            _away.Other = _home;
        }

        private static readonly string[] Spots = { "LW", "C", "RW" };

        private void Prepare(Team team, bool backToBack)
        {
            var L = team.Lines;
            // Out of position on his even-strength line (a winger at center, a defenseman up front) costs him.
            var cost = new Dictionary<string, double>();
            foreach (var line in L.Forwards)
                for (var j = 0; j < line.Count; j++) cost[line[j]] = Positions.Cost(_league.Players[line[j]], j < 3 ? Spots[j] : "C");
            foreach (var pair in L.Defense)
                foreach (var id in pair) cost[id] = Positions.Cost(_league.Players[id], "D");
            var energy = backToBack ? BackToBackStart : 100;
            var drain = backToBack ? BackToBackDrain : 1;
            foreach (var id in L.Skaters())
            {
                var p = _league.Players[id];
                var s = p.Skater!;
                var form = _rng.Normal(0, SkaterForm * (1.4 - p.Hidden.Consistency) * _random) - cost[id];
                double T(string trait) => Traits.Tier(p, trait);
                var line = new SkaterGameLine();
                _skaters[id] = line;
                Add(new Skater
                {
                    Id = id,
                    IsD = p.Pos == "D",
                    Off = Ratings.OffensiveDrive(s) + form + 0.25 * T("speedster"),
                    Def = Ratings.DefensiveDrive(s) + form + 0.5 * T("shutdown"),
                    Shoot = s.Shooting + form,
                    Pass = s.Passing + form,
                    Support = (s.Passing + s.OffIQ) / 2 + form + 0.35 * T("playmaker"),
                    Check = s.Checking,
                    Disc = s.Discipline,
                    Fo = s.Faceoffs + form + 1.2 * T("faceoffAce"),
                    Block = 0.5 * s.DefIQ + 0.5 * s.Checking + 1.2 * T("shotBlocker"),
                    Endurance = s.Endurance,
                    Prone = p.Hidden.InjuryProneness * (1 - 0.15 * T("ironMan")),
                    Energy = energy,
                    DrainMult = drain * (1 - 0.06 * T("ironMan")) * _fatigue,
                    Roles = Systems.RoleSkills(p),
                    Line = line,
                    Traits = p.Traits == null ? null : new Boosts(p),
                });
            }
            foreach (var id in L.Goalies)
            {
                var p = _league.Players[id];
                var form = _rng.Normal(0, GoalieForm * (1.4 - p.Hidden.Consistency) * _random);
                Add(new Skater
                {
                    Id = id,
                    Gq = Ratings.GoalieQuality(p.Goalie!) + form - (backToBack ? 1.5 : 0) + 0.6 * Traits.Tier(p, "brickWall"),
                    Endurance = 100,
                    Energy = 100,
                    Traits = p.Traits == null ? null : new Boosts(p),
                });
            }
        }

        private void Add(Skater x)
        {
            _players[x.Id] = x;
            _everyone.Add(x);
        }

        private Side MakeSide(string key, Team team, bool backToBack)
        {
            var backupStarts = !_playoff && _rng.Chance(backToBack ? BackupStartBackToBack : BackupStart);
            var tactics = team.Tactics ?? Systems.DefaultTactics();
            var lines = Lineups.Complete(team.Lines, team.Lines.Skaters().Select(id => _league.Players[id]).ToList(), tactics);
            var s = new Side
            {
                Key = key,
                Team = team,
                Lines = lines,
                Tactics = tactics,
                FShare = Systems.ForwardShare(tactics),
                DShare = Systems.DefenseShare(tactics),
                Goalie = team.Lines.Goalies[backupStarts ? 1 : 0],
                Backup = team.Lines.Goalies[backupStarts ? 0 : 1],
                Dressed = lines.Skaters(),
            };
            s.GoalieLine = _goalies[s.Goalie] = new GoalieGameLine();
            return s;
        }

        /// <summary>The backup takes over (and the starter could come back).</summary>
        private void SwapGoalies(Side s)
        {
            (s.Goalie, s.Backup) = (s.Backup, s.Goalie);
            if (!_goalies.TryGet(s.Goalie, out var line)) _goalies[s.Goalie] = line = new GoalieGameLine();
            s.GoalieLine = line;
        }

        // ---- Play-by-play ----

        private PlayEvent Event(string type, string? side)
        {
            var e = new PlayEvent
            {
                Type = type,
                Side = side,
                T = _gameT,
                Period = _period,
                Clock = _clock,
                HomeScore = _home.Line.Goals,
                AwayScore = _away.Line.Goals,
                HomeShots = _home.Line.Shots,
                AwayShots = _away.Line.Shots,
                Pulled = _home.GoaliePulled ? "home" : _away.GoaliePulled ? "away" : null,
            };
            if (_home.Box.Count > 0 || _away.Box.Count > 0)
                e.Box = new PlayEventBox { Home = _home.Box.Select(b => (double)b.Left).ToList(), Away = _away.Box.Select(b => (double)b.Left).ToList() };
            _rec!.Add(e);
            return e;
        }

        private enum Shot { Rebound, Shot, Goal, Empty }

        /// <summary>Where a shot came from: defensemen from the point, rebounds from the crease, the rest mostly from the slot.</summary>
        private (double X, double Y) Spot(Side s, Skater shooter, Shot kind)
        {
            var r = _spots!;
            double dist, spread;
            if (kind == Shot.Empty)
            {
                dist = 25 + r.Next() * 90;
                spread = 0.5;
            }
            else if (kind == Shot.Rebound)
            {
                dist = 4 + r.Next() * 10;
                spread = 0.9;
            }
            else if (shooter.IsD && r.Chance(0.8))
            {
                dist = 42 + r.Next() * 20;
                spread = 0.75;
            }
            else
            {
                dist = 8 + JsMath.Pow(r.Next(), 1.4) * (kind == Shot.Goal ? 30 : 45);
                spread = 1.05;
            }
            var a = (r.Next() * 2 - 1) * spread;
            var x = Js.Clamp(89 - dist * JsMath.Cos(a), -95, 86);
            var y = Js.Clamp(dist * JsMath.Sin(a), -38, 38);
            // Teams change ends every period: home attacks the right-hand net in periods 1, 3 and 5.
            var right = s == _home == (_period % 2 == 1);
            return (Js.Round((right ? x : -x) * 10) / 10, Js.Round((right ? y : -y) * 10) / 10);
        }

        private void ShotEvent(string type, Side s, Skater shooter, (double X, double Y) spot, string? other = null, bool? rebound = null, string? text = null)
        {
            var e = Event(type, s.Key);
            e.Player = shooter.Id;
            e.Other = other;
            e.Rebound = rebound;
            (e.X, e.Y) = (spot.X, spot.Y);
            e.Text = text;
        }

        private void GoalPlay(Side s, Skater scorer, bool rebound, (double X, double Y) spot)
        {
            var g = _goals[_goals.Count - 1];
            var e = Event("goal", s.Key);
            e.Player = scorer.Id;
            e.Other = s.Other.GoalieIn ? s.Other.Goalie : null;
            e.Assists = g.Assists;
            e.Strength = g.Strength;
            e.Rebound = rebound;
            (e.X, e.Y) = (spot.X, spot.Y);
        }

        // ---- Fatigue: worked out only when someone asks ----

        private void Touch(Skater p)
        {
            var dt = _gameT - p.LastT;
            if (dt <= 0) return;
            if (p.On) p.Energy -= DrainPerSec * (1.5 - p.Endurance / 100) * p.DrainMult * dt;
            else p.Energy += RecoverPerSec * dt;
            p.Energy = Js.Clamp(p.Energy, 0, 100);
            p.LastT = _gameT;
        }

        /// <summary>Rating points he's lost to it.</summary>
        private double Tired(Skater p)
        {
            Touch(p);
            return Math.Max(0, TiredBelow - p.Energy) * TiredPerPoint;
        }

        // ---- Who's on the ice ----

        private int SkaterCount(Side s)
        {
            var n = _threeOnThree ? 3 + Math.Min(2, s.Other.Box.Count) : 5 - Math.Min(2, s.Box.Count);
            if (_threeOnThree && s.Box.Count > 0) n = 3;
            return s.GoaliePulled ? n + 1 : n;
        }

        private int BaseCount(Side s) => SkaterCount(s) - (s.GoaliePulled ? 1 : 0);

        private Sit Situation(Side s)
        {
            int mine = BaseCount(s), theirs = BaseCount(s.Other);
            return mine > theirs ? Sit.PP : mine < theirs ? Sit.SH : Sit.EV;
        }

        /// <summary>The line that's furthest behind its share of the ice time (never the one that's on).</summary>
        private static int NextLine(double[] times, double[] shares, int current, double total)
        {
            var best = -1;
            var most = double.NegativeInfinity;
            for (var i = 0; i < times.Length; i++)
            {
                if (i == current) continue;
                var deficit = shares[i] * (total + 60) - times[i];
                if (!(deficit > most)) continue;
                most = deficit;
                best = i;
            }
            return best;
        }

        private static double Average(List<Skater> xs, Role r)
        {
            double sum = 0;
            foreach (var p in xs) sum += p.Roles[(int)r];
            return sum / Math.Max(1, xs.Count);
        }

        private UnitEffect Effect(Side s, Sit sit, int count, List<string> chosen, IReadOnlyList<Slot>? slots)
        {
            var n = chosen.Count;
            var unit = chosen.Select(id => _players[id]).ToList();
            var forwards = unit.Where(p => !p.IsD).ToList();
            var defense = unit.Where(p => p.IsD).ToList();
            Slot? SlotOf(int i) => slots != null && i < slots.Count ? slots[i] : null;
            double SlotFit()
            {
                double sum = 0;
                for (var i = 0; i < n; i++) sum += SlotOf(i) is Slot sl ? unit[i].Roles[(int)sl.Role] : 60;
                return sum / n;
            }

            SystemEffect sys;
            if (sit == Sit.PP) sys = Systems.PowerPlay(s.Tactics.Pp, SlotFit(), count >= 5 ? Systems.PowerPlayRelativeFit(unit.Select(p => p.Roles).ToList(), s.Tactics.Pp) : (double?)null);
            else if (sit == Sit.SH)
            {
                var rel = Systems.PenaltyKillRelativeFit(Average(forwards.Count > 0 ? forwards : unit, Role.PkForward), Average(defense.Count > 0 ? defense : unit, Role.PkDefense), s.Tactics.Pk);
                sys = Systems.PenaltyKill(s.Tactics.Pk, SlotFit(), s.Other.Tactics.Pp, rel);
            }
            else
                sys = Systems.EvenStrength(s.Tactics, r =>
                {
                    var pool = r == Role.Point ? defense : forwards;
                    return Average(pool.Count > 0 ? pool : unit, r);
                });

            var e = new UnitEffect { Sys = sys, OB = new double[n], DB = new double[n], SlotShoot = new double[n] };
            for (var i = 0; i < n; i++)
            {
                e.OB[i] = sys.OffAdj;
                e.DB[i] = sys.DefAdj;
                e.SlotShoot[i] = 1;
                if (!(SlotOf(i) is Slot slot)) continue;
                e.SlotShoot[i] = slot.Shoot;
                var b = Chemistry.SlotBonus(unit[i].Roles, slot, sit == Sit.PP ? Chemistry.Situation.Pp : sit == Sit.SH ? Chemistry.Situation.Pk : Chemistry.Situation.Ev);
                if (sit == Sit.SH) e.DB[i] += b;
                else e.OB[i] += b;
            }
            // Traits: penalty killers dig in short-handed; a leader lifts everyone on the ice with him.
            double lead = 0;
            for (var i = 0; i < n; i++)
            {
                var t = unit[i].Traits;
                if (t == null) continue;
                if (sit == Sit.SH) e.DB[i] += t.Pk;
                lead = Math.Max(lead, t.Lead);
            }
            if (lead != 0)
                for (var i = 0; i < n; i++)
                {
                    e.OB[i] += lead;
                    e.DB[i] += lead;
                }
            if (slots == null && sit == Sit.EV && count >= 5 && !s.GoaliePulled)
            {
                Together(s, e, chosen, s.Lines.Forwards[s.FIdx], false);
                Together(s, e, chosen, s.Lines.Defense[s.DIdx], true);
            }
            return e;
        }

        /// <summary>A line's chemistry, if all of it is on the ice.</summary>
        private void Together(Side s, UnitEffect e, List<string> chosen, List<string> line, bool defense)
        {
            if (!line.All(chosen.Contains)) return;
            // Line chemistry doesn't change during a game.
            var key = string.Join("|", line);
            if (!s.Chemistry.TryGetValue(key, out var c)) s.Chemistry[key] = c = Chemistry.Of(_league, line.Select(id => _league.Players[id]).ToList(), defense).Total * _chemistry;
            foreach (var id in line)
            {
                var i = chosen.IndexOf(id);
                e.OB[i] += c;
                e.DB[i] += c;
            }
        }

        private static bool Distinct(List<string> ids)
        {
            for (var i = 1; i < ids.Count; i++)
                for (var j = 0; j < i; j++)
                    if (ids[i] == ids[j]) return false;
            return true;
        }

        private static readonly IReadOnlyList<Slot> FiveAttackers = Systems.ExtraAttackerSlots.Take(5).ToArray();

        private void SetOnIce(Side s)
        {
            var L = s.Lines;
            var sit = Situation(s);
            var count = BaseCount(s);
            List<string> ids;
            IReadOnlyList<Slot>? slots = null;
            if (sit == Sit.PP)
            {
                ids = count >= 5 ? L.Pp[s.PpClock < 70 ? 0 : 1] : L.Pp4!;
                slots = count >= 5 ? Systems.PowerPlaySlots(s.Tactics.Pp) : Systems.Pp4Slots;
            }
            else if (sit == Sit.SH)
            {
                ids = count >= 4 ? L.Pk[s.PpClock < 60 ? 0 : 1] : L.Pk3!;
                slots = count >= 4 ? Systems.PkSlots : Systems.Pk3Slots;
            }
            else if (count >= 5)
            {
                if (s.GoaliePulled)
                {
                    ids = L.ExtraAttacker!.Take(5).ToList();
                    slots = FiveAttackers;
                }
                else ids = s.EvUnits[s.FIdx * 8 + s.DIdx] ??= L.Forwards[s.FIdx].Concat(L.Defense[s.DIdx]).ToList();
            }
            else if (count == 4)
            {
                ids = L.FourOnFour![s.FIdx % 2];
                slots = Systems.FourSlots;
            }
            else
            {
                ids = L.ThreeOnThree![s.FIdx % 3];
                slots = Systems.ThreeSlots;
            }

            // Anyone in the box or hurt is replaced by the next available skater of the same kind.
            var asListed = !s.GoaliePulled && s.Box.Count == 0 && s.Out.Count == 0 && Distinct(ids);
            var chosen = asListed ? ids : Substitute(s, ids);

            foreach (var p in s.OnIce)
            {
                Touch(p);
                p.On = false;
            }

            // How well this unit fits the team's systems, its players' spots and its chemistry: the same every time it goes out.
            var small = ((int)sit * 8 + count) * 2 + (s.GoaliePulled ? 1 : 0);
            UnitEffect? e;
            if (asListed)
            {
                if (!_listed.TryGetValue(ids, out var by)) _listed[ids] = by = new UnitEffect?[48];
                e = by[small] ??= Effect(s, sit, count, chosen, slots);
            }
            else
            {
                var key = $"{small}|{string.Join(",", chosen)}";
                if (!s.Units.TryGetValue(key, out e)) s.Units[key] = e = Effect(s, sit, count, chosen, slots);
            }
            s.Sys = e.Sys;
            s.OnIce = new List<Skater>(chosen.Count);
            for (var i = 0; i < chosen.Count; i++)
            {
                var p = _players[chosen[i]];
                p.OB = e.OB[i];
                p.DB = e.DB[i];
                p.SlotShoot = e.SlotShoot[i];
                s.OnIce.Add(p);
            }
            RefreshFatigue(s);
        }

        private List<string> Substitute(Side s, List<string> ids)
        {
            var L = s.Lines;
            var unavailable = new HashSet<string>(s.Out);
            foreach (var b in s.Box) unavailable.Add(b.Id);
            if (s.GoaliePulled)
            {
                var extra = L.ExtraAttacker!.Concat(L.Forwards[0]).Concat(L.Forwards[1]).FirstOrDefault(id => !ids.Contains(id) && !unavailable.Contains(id));
                if (extra != null) ids = new List<string>(ids) { extra };
            }
            var chosen = new List<string>();
            foreach (var id in ids)
            {
                if (!unavailable.Contains(id) && !chosen.Contains(id))
                {
                    chosen.Add(id);
                    continue;
                }
                var isD = _players[id].IsD;
                bool Free(string x) => !unavailable.Contains(x) && !chosen.Contains(x) && !ids.Contains(x);
                var sub = s.Dressed.Find(x => Free(x) && _players[x].IsD == isD) ?? s.Dressed.Find(Free) ?? s.Dressed.Find(x => !unavailable.Contains(x) && !chosen.Contains(x));
                if (sub != null) chosen.Add(sub);
            }
            return chosen;
        }

        /// <summary>The unit's totals, with the fatigue it has now.</summary>
        private void RefreshFatigue(Side s)
        {
            double off = 0, def = 0, support = 0, block = 0;
            foreach (var p in s.OnIce)
            {
                Touch(p);
                p.On = true;
                var f = Tired(p);
                off += p.Off + p.OB - f;
                def += p.Def + p.DB - f;
                support += p.Support + p.OB - f;
                block += p.Block + p.DB - f;
            }
            double k = s.OnIce.Count;
            s.Off = off / k;
            s.Def = def / k;
            s.Support = support / k;
            s.Block = block / k;
        }

        private void SetRates()
        {
            _home.Rate = AttemptRate(_home);
            _away.Rate = AttemptRate(_away);
        }

        private void RefreshBoth()
        {
            SetOnIce(_home);
            SetOnIce(_away);
            SetRates();
        }

        private double AttemptRate(Side s)
        {
            var o = s.Other;
            var r = AttemptsPer60(SkaterCount(s), SkaterCount(o)) / 3600 * JsMath.Exp(DriveEffect * (s.Off - o.Def) / 10) * s.Sys.Att * o.Sys.OppAtt;
            if (s == _home) r *= _homeIce;
            r *= _pace;
            if (_period >= 2 && _period <= 3) r *= 1 - ScoreEffect * Js.Clamp(s.Line.Goals - o.Line.Goals, -2, 2);
            if (!o.GoalieIn) r *= 0.55; // the leading team is protecting, not attacking, the empty net
            return r;
        }

        // ---- What happens ----

        private Skater PickWeighted(List<Skater> from, Func<Skater, double> weight)
        {
            var w = new double[from.Count];
            for (var i = 0; i < w.Length; i++) w[i] = weight(from[i]);
            return from[_rng.Weighted(w)];
        }

        private static Skater BestAtFaceoffs(Side s)
        {
            var best = s.OnIce[0];
            foreach (var p in s.OnIce)
                if (p.Fo > best.Fo) best = p;
            return best;
        }

        private void Faceoff()
        {
            Skater h = BestAtFaceoffs(_home), a = BestAtFaceoffs(_away);
            var homeWins = _rng.Chance(Js.Clamp(0.5 + (h.Fo - a.Fo) * 0.005 * _faceoffs, 0.3, 0.7));
            (homeWins ? h : a).Line.Fow++;
            (homeWins ? a : h).Line.Fol++;
            (homeWins ? _home : _away).Line.Fow++;
        }

        private void CreditGoal(Side s, Skater scorer, bool rebound)
        {
            var o = s.Other;
            var strength = !o.GoalieIn ? "EN" : Situation(s).ToString();
            var assists = new List<string>();
            var n = _rng.Weighted(AssistWeights);
            var pool = s.OnIce.Where(p => p != scorer).ToList();
            for (var i = 0; i < n && pool.Count > 0; i++)
            {
                var first = i == 0;
                var a = PickWeighted(pool, p => JsMath.Exp((0.6 * p.Pass + 0.4 * p.Off - 70) / 12) * (p.IsD ? 0.8 : 1) * (rebound && first ? 1.3 : 1) * (p.Traits?.Assist ?? 1));
                assists.Add(a.Id);
                a.Line.A++;
                if (strength == "PP") a.Line.Ppa++;
                pool.Remove(a);
            }
            scorer.Line.G++;
            if (strength == "PP") scorer.Line.Ppg++;
            if (strength == "SH") scorer.Line.Shg++;
            if (strength != "PP")
            {
                foreach (var p in s.OnIce) p.Line.Pm++;
                foreach (var p in o.OnIce) p.Line.Pm--;
            }
            s.Line.Goals++;
            if (_period <= 3) s.Line.PeriodGoals[_period - 1]++;
            if (strength == "PP")
            {
                s.Line.PpGoals++;
                // A power-play goal ends the shortest remaining minor.
                Penalty? minor = null;
                foreach (var b in o.Box)
                    if ((!b.Double || b.Left <= 120) && (minor == null || b.Left < minor.Left)) minor = b;
                if (minor != null) o.Box.Remove(minor);
            }
            if (o.GoalieIn) o.GoalieLine.Ga++;
            _goals.Add(new GoalEvent { Period = _period, Time = _clock, TeamId = s.Team.Id, Scorer = scorer.Id, Assists = assists, Strength = strength });
        }

        private After ShotAttempt(Side s, bool rebound)
        {
            var o = s.Other;
            var sit = Situation(s);
            // Rebounds go to whoever is at the net; special-teams slots decide who shoots.
            Skater shooter;
            if (rebound)
            {
                var forwards = s.OnIce.Where(p => !p.IsD).ToList();
                shooter = PickWeighted(forwards.Count > 0 ? forwards : s.OnIce,
                    p => JsMath.Exp((p.Shoot - 70) / 30) * JsMath.Exp((p.Roles[(int)Role.NetFront] - 70) / 45) * (1 + 0.3 * (p.Traits?.Reb ?? 0)));
            }
            else shooter = PickWeighted(s.OnIce, p => JsMath.Exp((0.6 * p.Shoot + 0.4 * p.Off - 70) / 36) * (p.IsD ? 0.62 * s.Sys.DShare : 1) * p.SlotShoot);
            shooter.Line.Att++;
            s.Line.Attempts++;
            var emptyNet = !o.GoalieIn;
            var t = shooter.Traits;

            if (!rebound && !emptyNet)
            {
                var pBlock = Js.Clamp(BlockBase * JsMath.Exp(0.2 * (o.Block - 70) / 10) * (sit == Sit.PP ? 0.9 : 1) * (t?.Miss ?? 1), 0.1, 0.4) * _blocks;
                if (_rng.Chance(pBlock))
                {
                    var blocker = PickWeighted(o.OnIce, p => (p.IsD ? 1.8 : 1) * JsMath.Exp((p.Block - 70) / 15));
                    blocker.Line.Blk++;
                    o.Line.Blocks++;
                    if (_rec != null) ShotEvent("block", s, shooter, Spot(s, shooter, Shot.Shot), blocker.Id);
                    return After.Play;
                }
            }
            var pMiss = Js.Clamp(MissBase * JsMath.Exp(-0.2 * (shooter.Shoot - 70) / 10) * (emptyNet ? 1.3 : 1) * (t?.Miss ?? 1), 0.1, 0.5);
            if (_rng.Chance(pMiss))
            {
                if (_rec != null) ShotEvent("miss", s, shooter, Spot(s, shooter, emptyNet ? Shot.Empty : rebound ? Shot.Rebound : Shot.Shot), rebound: rebound);
                return _rng.Chance(MissStoppage) ? After.Stoppage : After.Play;
            }

            // On goal.
            shooter.Line.Sog++;
            s.Line.Shots++;
            if (emptyNet)
            {
                if (_rng.Chance(EmptyNetShot))
                {
                    CreditGoal(s, shooter, false);
                    if (_rec != null) GoalPlay(s, shooter, false, Spot(s, shooter, Shot.Empty));
                    return After.Goal;
                }
                if (_rec != null) ShotEvent("shot", s, shooter, Spot(s, shooter, Shot.Empty), text: "wide of the empty net");
                return After.Play;
            }
            o.GoalieLine.Sa++;
            var shPct = _threeOnThree && sit == Sit.EV ? 0.1 : sit == Sit.PP ? 0.118 : sit == Sit.SH ? 0.09 : 0.089;
            var support = shooter.Support;
            if (s.OnIce.Count > 1)
            {
                double sum = 0;
                foreach (var p in s.OnIce)
                    if (p != shooter) sum += p.Support;
                support = sum / (s.OnIce.Count - 1);
            }
            var g = _players[o.Goalie];
            // Traits: a sniper's finish, power-play and clutch shooters, a big-game goalie.
            var close = (_period >= 3 || _overtime) && Math.Abs(s.Line.Goals - o.Line.Goals) <= 1;
            var shotBonus = t != null ? t.Snipe + (sit == Sit.PP ? t.Pp : 0) + (close ? t.Clutch : 0) : 0;
            var goalieBonus = g.Traits != null && _playoff && close ? g.Traits.Big : 0;
            var pGoal = shPct
                * JsMath.Exp(ShooterEffect * (shooter.Shoot + shooter.OB + shotBonus - Tired(shooter) - 72) / 10)
                * JsMath.Exp(SupportEffect * (support - o.Def) / 10)
                * JsMath.Exp(-GoalieEffect * (g.Gq + goalieBonus - 76) / 10);
            if (shooter.IsD) pGoal *= DefenseShotFactor;
            if (rebound) pGoal *= ReboundBoost * (1 + 0.06 * (t?.Reb ?? 0));
            pGoal *= s.Sys.Shq * o.Sys.OppShq;
            pGoal *= _scoring;
            if (sit == Sit.PP) pGoal *= _powerPlay;
            pGoal = Js.Clamp(pGoal, 0.01, 0.6);
            if (_rng.Chance(pGoal))
            {
                CreditGoal(s, shooter, rebound);
                if (_rec != null) GoalPlay(s, shooter, rebound, Spot(s, shooter, rebound ? Shot.Rebound : Shot.Goal));
                return After.Goal;
            }
            var spot = _rec != null ? Spot(s, shooter, rebound ? Shot.Rebound : Shot.Shot) : default;
            if (!rebound && _rng.Chance(ReboundChance * s.Sys.Rebound * (g.Traits?.RebCtl ?? 1)))
            {
                if (_rec != null) ShotEvent("shot", s, shooter, spot, o.Goalie, false, "rebound");
                return After.Rebound;
            }
            var frozen = _rng.Chance(FreezeChance);
            if (_rec != null) ShotEvent("shot", s, shooter, spot, o.Goalie, rebound, frozen ? "covered" : null);
            return frozen ? After.Stoppage : After.Play;
        }

        private void TakePenalty(Side s)
        {
            var offender = PickWeighted(s.OnIce, p => JsMath.Exp(-(p.Disc - 72) / 12) * (0.8 + p.Check / 250));
            var infraction = Infractions[_rng.Weighted(InfractionWeights)].Name;
            var twice = infraction == "High-sticking" && _rng.Chance(0.25);
            var minutes = twice ? 4 : 2;
            var o = s.Other;
            var hadAdvantage = BaseCount(o) > BaseCount(s);
            s.Box.Add(new Penalty { Id = offender.Id, Left = minutes * 60, Double = twice });
            offender.Line.Pim += minutes;
            s.Line.Pim += minutes;
            if (!hadAdvantage) o.Line.PpOpps++;
            o.PpClock = 0;
            s.PpClock = 0;
            Log(s, offender, minutes, infraction);
            if (_rec == null) return;
            var e = Event("penalty", s.Key);
            e.Player = offender.Id;
            e.Text = $"{infraction}, {minutes} minutes";
        }

        private void Log(Side s, Skater p, int minutes, string infraction) =>
            _penaltyLog.Add(new PenaltyEvent { Period = _period, Time = _clock, TeamId = s.Team.Id, PlayerId = p.Id, Minutes = minutes, Infraction = infraction });

        /// <summary>Fighting majors cancel out: five minutes each and no power play.</summary>
        private void Fight()
        {
            Skater Pick(Side s) => PickWeighted(s.OnIce, p => JsMath.Exp((p.Check - 70) / 6) * JsMath.Exp(-(p.Disc - 72) / 15) * (p.Traits?.Fight ?? 1));
            Skater h = Pick(_home), a = Pick(_away);
            foreach (var (s, p) in new[] { (_home, h), (_away, a) })
            {
                p.Line.Pim += 5;
                s.Line.Pim += 5;
                Log(s, p, 5, "Fighting");
            }
            if (_rec == null) return;
            var e = Event("fight", "home");
            e.Player = h.Id;
            e.Other = a.Id;
            e.Text = "Fighting, 5 minutes each";
        }

        private void Hit(Side s)
        {
            var h = PickWeighted(s.OnIce, p => JsMath.Exp((p.Check - 70) / 10) * (p.Traits?.Hit ?? 1));
            h.Line.Hits++;
            s.Line.Hits++;
            if (_rec == null) return;
            var e = Event("hit", s.Key);
            e.Player = h.Id;
            e.Other = _spots!.Pick(s.Other.OnIce).Id;
        }

        /// <summary>A skater (or occasionally a goalie) gets hurt and leaves the game.</summary>
        private bool Injure(Side s, bool goalie)
        {
            string victim;
            if (goalie)
            {
                if (!s.GoalieIn || s.Out.Contains(s.Backup)) return false;
                victim = s.Goalie;
                SwapGoalies(s);
            }
            else
            {
                if (s.Dressed.Count - s.Out.Count <= 14) return false; // keep enough bodies to finish
                victim = PickWeighted(s.OnIce, p => 0.4 + p.Prone * 2).Id;
            }
            s.Out.Add(victim);
            var (type, severity, days) = SampleInjury(_rng);
            if (_injuryLength != 1) days = Math.Max(1, Js.Round(days * _injuryLength));
            _injuryLog.Add(new InjuryEvent { Period = _period, Time = _clock, TeamId = s.Team.Id, PlayerId = victim, Type = type, Severity = severity, Days = days });
            if (_rec != null)
            {
                var e = Event("injury", s.Key);
                e.Player = victim;
                e.Other = goalie ? s.Goalie : null;
                e.Text = $"{type} injury";
            }
            return true;
        }

        private bool UpdateGoaliePull(Side s)
        {
            var deficit = s.Other.Line.Goals - s.Line.Goals;
            var left = 1200 - _clock;
            var pull = _period == 3 && s.Box.Count == 0 && (deficit == 1 && left <= PullDown1 || deficit == 2 && left <= PullDown2);
            if (pull == s.GoaliePulled) return false;
            s.GoaliePulled = pull;
            s.GoalieIn = !pull;
            if (_rec != null) Event(pull ? "goalie-pulled" : "goalie-back", s.Key).Player = s.Goalie;
            return true;
        }

        /// <summary>Change shifts on time; special-teams units by how long the power play has lasted.</summary>
        private bool TickShifts(Side s)
        {
            var changed = false;
            s.FLeft--;
            s.DLeft--;
            var sit = Situation(s);
            if (sit == Sit.EV && !_threeOnThree)
            {
                s.EsTime++;
                s.FTime[s.FIdx]++;
                s.DTime[s.DIdx]++;
            }
            if (s.FLeft <= 0)
            {
                s.FIdx = NextLine(s.FTime, s.FShare, s.FIdx, s.EsTime);
                s.FLeft = Js.Clamp(_rng.Normal(_threeOnThree ? 38 : 44, 8), 22, 75);
                changed = true;
            }
            if (s.DLeft <= 0)
            {
                s.DIdx = NextLine(s.DTime, s.DShare, s.DIdx, s.EsTime);
                s.DLeft = Js.Clamp(_rng.Normal(_threeOnThree ? 42 : 50, 9), 25, 85);
                changed = true;
            }
            if (sit != Sit.EV)
            {
                s.PpClock++;
                if (s.PpClock == 70 || s.PpClock == 60) changed = true;
            }
            return changed;
        }

        private bool TickBox(Side s)
        {
            if (s.Box.Count == 0) return false;
            // Only the first two penalties run at once.
            for (var i = 0; i < Math.Min(2, s.Box.Count); i++) s.Box[i].Left--;
            if (s.Box.RemoveAll(b => b.Left <= 0) == 0) return false;
            if (_rec != null) Event("penalty-over", s.Key);
            return true;
        }

        private void PlayPeriod()
        {
            _clock = 0;
            Side? rebound = null;
            if (_period > 1)
                foreach (var p in _everyone)
                {
                    Touch(p);
                    p.Energy = Math.Min(100, p.Energy + IntermissionRecovery);
                }
            for (var i = 0; i < 2; i++)
            {
                var s = i == 0 ? _home : _away;
                s.FIdx = 0;
                s.DIdx = 0;
                s.FLeft = Js.Clamp(_rng.Normal(44, 8), 25, 70);
                s.DLeft = Js.Clamp(_rng.Normal(50, 9), 25, 80);
            }
            RefreshBoth();
            if (_rec != null) Event("period-start", null);
            Faceoff();
            var length = _period <= 3 || _playoff ? 1200 : 300;
            // Rates that stay the same through the period.
            var penalty = PenaltiesPer60 * _penalties / 3600 * (_overtime ? 0.5 : 1);
            var injury = SkaterInjuries * _injuries / 3600;
            var goalieInjury = GoalieInjuries * _injuries / 3600;
            var hit = HitsPer60 * _hits / 3600;
            const double stop = RandomStoppagesPer60 / 3600;
            var fight = _overtime ? 0 : FightsPerGame * _fights / 3600;
            var others = penalty + penalty + 2 * hit + stop + fight + 2 * injury + 2 * goalieInjury;
            while (_clock < length)
            {
                if (_gameT >= _until)
                {
                    _stopped = true;
                    return;
                }
                _clock++;
                _gameT++;
                Clock(_home);
                Clock(_away);
                // A side picks its unit again when its own line changes, or when either side's strength does; otherwise the
                // same players stay out and only get more tired.
                bool boxH = TickBox(_home), shiftH = TickShifts(_home), pullH = UpdateGoaliePull(_home);
                bool boxA = TickBox(_away), shiftA = TickShifts(_away), pullA = UpdateGoaliePull(_away);
                var strength = boxH || pullH || boxA || pullA;
                if (strength || shiftH || shiftA)
                {
                    if (strength || shiftH) SetOnIce(_home);
                    else RefreshFatigue(_home);
                    if (strength || shiftA) SetOnIce(_away);
                    else RefreshFatigue(_away);
                    SetRates();
                }
                else if (_gameT % 15 == 0)
                {
                    RefreshFatigue(_home);
                    RefreshFatigue(_away);
                    SetRates();
                }

                Side? shooting = null;
                var again = false;
                double u = 0;
                if (rebound != null)
                {
                    (shooting, rebound, again) = (rebound, null, true);
                }
                else
                {
                    // One thing a second at most.
                    double h = _home.Rate, a = _away.Rate;
                    u = _rng.Next();
                    if (u >= h + a + others) continue;
                    if (u < h) shooting = _home;
                    else if (u < h + a) shooting = _away;
                    u -= h + a;
                }
                if (shooting != null)
                {
                    var after = ShotAttempt(shooting, again);
                    if (after == After.Goal)
                    {
                        if (_overtime) break;
                        RefreshBoth();
                        Faceoff();
                    }
                    else if (after == After.Rebound) rebound = shooting;
                    else if (after == After.Stoppage) Faceoff();
                }
                else if ((u -= penalty) < 0)
                {
                    TakePenalty(_home);
                    RefreshBoth();
                    Faceoff();
                }
                else if ((u -= penalty) < 0)
                {
                    TakePenalty(_away);
                    RefreshBoth();
                    Faceoff();
                }
                else if ((u -= hit) < 0) Hit(_home);
                else if ((u -= hit) < 0) Hit(_away);
                else if ((u -= fight) < 0)
                {
                    Fight();
                    Faceoff();
                }
                else if ((u -= injury) < 0)
                {
                    if (Injure(_home, false)) RefreshBoth();
                }
                else if ((u -= injury) < 0)
                {
                    if (Injure(_away, false)) RefreshBoth();
                }
                else if ((u -= goalieInjury) < 0) Injure(_home, true);
                else if ((u -= goalieInjury) < 0) Injure(_away, true);
                else Faceoff();
            }
            if (_rec != null) Event("period-end", null);
        }

        private static void Clock(Side s)
        {
            foreach (var p in s.OnIce) p.Line.Toi++;
            if (s.GoalieIn) s.GoalieLine.Toi++;
        }

        private GameSummary Run()
        {
            for (_period = 1; _period <= 3; _period++)
            {
                // Pull a struggling starter after two periods.
                if (_period == 3)
                    for (var i = 0; i < 2; i++)
                    {
                        var s = i == 0 ? _home : _away;
                        var ga = s.GoalieLine.Ga;
                        if (s.Out.Contains(s.Backup) || !(ga >= 5 || ga >= 4 && s.GoalieLine.Sa <= 22 && _rng.Chance(0.5))) continue;
                        SwapGoalies(s);
                        if (_rec == null) continue;
                        var e = Event("goalie-change", s.Key);
                        e.Player = s.Backup;
                        e.Other = s.Goalie;
                    }
                PlayPeriod();
                if (_stopped) return null!;
            }
            _period = 3;
            var shootout = false;
            if (_home.Line.Goals == _away.Line.Goals)
            {
                _overtime = true;
                _threeOnThree = !_playoff;
                _home.GoaliePulled = _away.GoaliePulled = false;
                _home.GoalieIn = _away.GoalieIn = true;
                // In the play-offs, 20-minute periods until someone scores.
                var last = _playoff ? 13 : 4;
                for (_period = 4; _period <= last && _home.Line.Goals == _away.Line.Goals; _period++)
                {
                    PlayPeriod();
                    if (_stopped) return null!;
                }
                _period = Math.Min(_period, last);
                if (_home.Line.Goals == _away.Line.Goals)
                {
                    shootout = true;
                    var winner = Shootout() ? _home : _away;
                    winner.Line.Goals++;
                    if (_rec != null) Event("shootout", winner.Key).Text = "wins the shootout";
                }
            }
            var win = _home.Line.Goals > _away.Line.Goals ? _home : _away;
            if (_rec != null) Event("final", win.Key);
            return Summary(win, shootout);
        }

        private GameSummary Summary(Side win, bool shootout)
        {
            var lose = win.Other;
            GoalieGameLine MainGoalie(Side s)
            {
                GoalieGameLine? main = null;
                foreach (var id in s.Team.Lines.Goalies)
                    if (_goalies.TryGet(id, out var l) && (main == null || l.Toi > main.Toi)) main = l;
                return main!;
            }
            MainGoalie(win).Decision = "W";
            MainGoalie(lose).Decision = _overtime && !_playoff ? "OTL" : "L";

            string? gwg = null;
            if (!shootout) gwg = _goals.Where(g => g.TeamId == win.Team.Id).ElementAtOrDefault((int)lose.Line.Goals)?.Scorer;

            var stars = new List<(string Id, double Score)>();
            foreach (var x in _skaters.Entries())
            {
                var l = x.Value;
                stars.Add((x.Key, l.G * 3 + l.A * 2 + l.Sog * 0.15 + l.Blk * 0.1 + l.Pm * 0.3));
            }
            foreach (var x in _goalies.Entries())
            {
                var l = x.Value;
                stars.Add((x.Key, (l.Sa - l.Ga) * 0.14 - l.Ga * 0.6 + (l.Decision == "W" ? 1.5 : 0) + (l.Ga == 0 && l.Toi > 3000 ? 3 : 0)));
            }
            Js.Sort(stars, (a, b) => b.Score - a.Score);

            static List<string> Roster(Lines l) => l.Skaters().Concat(l.Goalies).ToList();
            return new GameSummary
            {
                HomeScore = _home.Line.Goals,
                AwayScore = _away.Line.Goals,
                Overtime = _overtime,
                Shootout = shootout,
                Box = new BoxScore
                {
                    Home = _home.Line,
                    Away = _away.Line,
                    Overtime = _overtime,
                    Shootout = shootout,
                    Goals = _goals,
                    Penalties = _penaltyLog,
                    Injuries = _injuryLog,
                    Rosters = new BoxScoreRosters { Home = Roster(_home.Team.Lines), Away = Roster(_away.Team.Lines) },
                    Skaters = _skaters,
                    Goalies = _goalies,
                    Gwg = gwg,
                    Stars = stars.Take(3).Select(x => x.Id).ToList(),
                },
            };
        }

        /// <summary>Three rounds, then one each until it's settled. True if home wins.</summary>
        private bool Shootout()
        {
            // The coach's order first, then everyone else by shootout skill.
            List<Player> Shooters(Lines l)
            {
                var first = l.Shootout ?? new List<string>();
                var rest = Js.Sort(l.Skaters().Where(id => !first.Contains(id)).Select(id => _league.Players[id]).ToList(), (a, b) => Systems.RoleSkill(b, Role.Shootout) - Systems.RoleSkill(a, Role.Shootout));
                return first.Where(_league.Players.Has).Select(id => _league.Players[id]).Concat(rest).ToList();
            }
            List<Player> hs = Shooters(_home.Lines), aws = Shooters(_away.Lines);
            // (Whether he gives up shootout goals goes by the team's first goalie, whoever is in.)
            Player hg = _league.Players[_home.Lines.Goalies[0]], ag = _league.Players[_away.Lines.Goalies[0]];
            double homeGq = _players[_home.Goalie].Gq, awayGq = _players[_away.Goalie].Gq;
            // Shootout Artist shooters score more; Rebound Control goalies give up fewer.
            bool Scores(Player p, Player goalie, double gq)
            {
                var bonus = 0.03 * Traits.Tier(p, "shootoutArtist") - 0.02 * Traits.Tier(goalie, "reboundControl");
                return _rng.Chance(Js.Clamp(0.32 + (Systems.RoleSkill(p, Role.Shootout) - 78) * 0.008 - (gq - 76) * 0.008 + bonus, 0.12, 0.65));
            }
            int h = 0, a = 0, round = 0;
            for (; round < 3; round++)
            {
                if (Scores(hs[round], ag, awayGq)) h++;
                if (h > a + (3 - round)) return true;
                if (Scores(aws[round], hg, homeGq)) a++;
                if (a > h + (2 - round)) return false;
                if (h > a + (2 - round)) return true;
            }
            while (h == a)
            {
                var homeScored = Scores(hs[round % hs.Count], ag, awayGq);
                var awayScored = Scores(aws[round % aws.Count], hg, homeGq);
                if (homeScored != awayScored) return homeScored;
                round++;
            }
            return h > a;
        }
    }
}
