using System;
using System.Collections.Generic;
using System.Linq;

namespace HockeyGM.Season
{
    /// <summary>The units of a team, in the order they're shown.</summary>
    public enum UnitKind { Line, Pair, Goalie, PowerPlay, PenaltyKill, FourOnFour, Overtime, PowerPlayFour, KillingThree, ExtraAttacker, Shootout }

    /// <summary>A spot on a unit: the second line's center is (Line, 1, 1).</summary>
    public readonly struct Spot : IEquatable<Spot>
    {
        public readonly UnitKind Kind;
        public readonly int Unit, At;
        public Spot(UnitKind kind, int unit, int at) => (Kind, Unit, At) = (kind, unit, at);
        /// <summary>Who's dressed, rather than who's used when.</summary>
        public bool Dresses => Kind <= UnitKind.Goalie;
        public bool Equals(Spot other) => Kind == other.Kind && Unit == other.Unit && At == other.At;
        public override bool Equals(object? other) => other is Spot s && Equals(s);
        public override int GetHashCode() => (int)Kind * 100 + Unit * 10 + At;
        public override string ToString() => $"{Kind} {Unit} {At}";
    }

    public sealed class LineupMan
    {
        public PlayerInfo Player = null!;
        /// <summary>His overall at left wing, center, right wing and on defense, less what it costs him not to be used to it. None for a goalie.</summary>
        public double[] As = Array.Empty<double>();
        /// <summary>What the coach has been told about him: "L2", "top6", "scratch", and "C". Null if nothing.</summary>
        public string? Placed, PlacedAt;
        /// <summary>He can play tonight.</summary>
        public bool Ready;
    }

    /// <summary>One way to play it.</summary>
    public sealed class SystemChoice
    {
        public string Id = "", Name = "", Note = "";
        /// <summary>How good the healthy skaters are at what it asks for, and roughly what choosing it is worth, in rating points.</summary>
        public double Fit, Worth;
        /// <summary>It's how they play now; and what the coach would pick.</summary>
        public bool On, Best;
        /// <summary>Even-strength minutes for each line or pair (ice time only).</summary>
        public double[] Minutes = Array.Empty<double>();
    }

    public sealed class SystemGroup
    {
        /// <summary>"forecheck", "offense", "pp", "pk", "forwards" or "defense".</summary>
        public string Id = "", Name = "";
        public List<SystemChoice> Choices = new List<SystemChoice>();
    }

    /// <summary>The player's own lines: who's where, how they suit each other and the spots they're in, and how the team plays.</summary>
    public sealed class LineupPage
    {
        public TeamInfo Team = null!;
        /// <summary>The coach sets the lines before each game.</summary>
        public bool Coach;
        public Lines Lines = null!;
        /// <summary>Everybody on the main roster, hurt or not, the best first.</summary>
        public List<LineupMan> Men = new List<LineupMan>();
        /// <summary>Games every two of them have been linemates or partners in their careers, by <see cref="Chemistry.UnitKey"/>.</summary>
        public Dictionary<string, double> Games = new Dictionary<string, double>();
        /// <summary>The forecheck, with the puck, the power play, the penalty kill.</summary>
        public List<SystemGroup> Systems = new List<SystemGroup>();
        /// <summary>For the forwards and for the defense.</summary>
        public List<SystemGroup> IceTime = new List<SystemGroup>();
        /// <summary>Healthy men the coach would dress who aren't, and what's wrong with the lines as they are, if anything.</summary>
        public List<PlayerRef> Better = new List<PlayerRef>();
        public string? Trouble;
        /// <summary>Healthy men sitting out who are clearly better than somebody who's dressed, each with the weakest of those. None while the coach sets the lines.</summary>
        public List<(LineupMan Out, LineupMan In)> SittingOut = new List<(LineupMan, LineupMan)>();
        /// <summary>Men on the farm team the coach has been told about: it still counts when they're back.</summary>
        public List<LineupMan> Away = new List<LineupMan>();
        public TeamStatsRow Numbers = null!;

        public string Formation => Systems[2].Choices.Find(c => c.On)!.Id;
        public LineupMan? Man(string? id) => id == null ? null : Men.Find(m => m.Player.Id == id);

        internal static LineupPage Of(League league, Team team)
        {
            var page = new LineupPage { Team = new TeamInfo(team), Coach = team.AutoLines == true, Lines = team.Lines.Copy(), Trouble = Wrong(league, team, team.Lines) };
            // (Whoever played last night and has gone back to the farm since is still on the lines until they're set again.)
            var here = Farm.NhlRoster(league, team);
            var gone = team.Lines.Skaters().Concat(team.Lines.Goalies).Where(id => !here.Exists(p => p.Id == id) && league.Players.Has(id)).Distinct().Select(id => league.Players[id]).ToList();
            foreach (var p in here.Concat(gone))
            {
                var man = new LineupMan { Player = PlayerInfo.Of(league, p, team), Ready = p.Injury == null && !gone.Contains(p) };
                if (p.Pos != "G") man.As = Wings.Select(pos => Ratings.SkaterOverall(p.Skater!, pos) - Positions.Cost(p, pos)).ToArray();
                if (team.LinePins != null && team.LinePins.TryGet(p.Id, out var pin)) (man.Placed, man.PlacedAt) = (pin.Slot, pin.Pos);
                page.Men.Add(man);
            }
            page.Men = page.Men.OrderByDescending(m => m.Player.Overall).ThenBy(m => m.Player.Id, StringComparer.Ordinal).ToList();
            foreach (var e in team.LinePins?.Entries() ?? Enumerable.Empty<KeyValuePair<string, LinePin>>())
                if (page.Man(e.Key) == null && league.Players.TryGet(e.Key, out var p) && p.TeamId == team.Id) page.Away.Add(new LineupMan { Player = PlayerInfo.Of(league, p, team), Placed = e.Value.Slot, PlacedAt = e.Value.Pos });
            if (!page.Coach) page.SittingOut = Sitting(page.Men, team.Lines);
            page.Games = Chemistry.PairGames(league, page.Men.Select(m => m.Player.Id));
            var skaters = Farm.ActiveRoster(league, team).Where(p => p.Pos != "G").ToList();
            var tactics = team.Tactics ?? Season.Systems.DefaultTactics();
            var fits = Season.Systems.SystemFits(skaters);
            var best = Season.Systems.Suggest(skaters);
            var (now, picks, all) = (Ids(tactics), Ids(best), new[] { fits.Forecheck, fits.Offense, fits.Pp, fits.Pk });
            for (var n = 0; n < Ways.Length; n++)
            {
                var (id, name, ways) = Ways[n];
                var worth = Season.Systems.Worth(all[n], n);
                page.Systems.Add(new SystemGroup { Id = id, Name = name, Choices = ways.Select((w, i) => new SystemChoice { Id = w.Id, Name = w.Name, Note = w.Note, Fit = all[n][i], Worth = worth[i], On = w.Id == now[n], Best = w.Id == picks[n] }).ToList() });
            }
            // (About 48 of the 60 minutes are five on five.)
            SystemGroup Time(string id, string name, string? now, Func<Tactics, double[]> share, params (string Id, string Name, string Note)[] plans) => new SystemGroup
            {
                Id = id, Name = name,
                Choices = plans.Select(x => new SystemChoice { Id = x.Id, Name = x.Name, Note = x.Note, On = x.Id == (now ?? "balanced"), Minutes = share(new Tactics { FUsage = x.Id, DUsage = x.Id }).Select(m => m * 48).ToArray() }).ToList(),
            };
            page.IceTime.Add(Time("forwards", "Forwards", tactics.FUsage, Season.Systems.ForwardShare,
                ("balanced", "Standard", "The usual split: the top two lines play the most, the fourth line the least."), ("top-heavy", "Ride the top line", "Your best line plays a lot more. Big minutes wear it down late in games."),
                ("top6", "Top six", "Lean on the top two lines; the bottom six get less."), ("top9", "Top nine", "Three scoring lines share the load; the fourth line plays sparingly."), ("roll4", "Roll four lines", "Nearly even minutes: fresh legs all game, less time for the stars.")));
            page.IceTime.Add(Time("defense", "Defense", tactics.DUsage, Season.Systems.DefenseShare,
                ("balanced", "Standard", "The top pair plays the most, the third pair the least."), ("top2", "Lean on the top pair", "Your top pair plays big minutes. It tires late in games."), ("top4", "Top four", "The top two pairs split most of the time; the third pair is sheltered."),
                ("roll3", "Roll three pairs", "Even minutes for all six.")));
            page.Numbers = TeamStatsRow.All(league).Find(r => r.Record.Team.Id == team.Id)!;
            try
            {
                var dressed = new HashSet<string>(team.Lines.Skaters().Concat(team.Lines.Goalies));
                var coach = Rosters.CoachLines(league, team);
                page.Better = coach.Skaters().Concat(coach.Goalies).Where(id => !dressed.Contains(id)).Select(id => HomePage.Named(league, id)).ToList();
            }
            catch (NotEnoughPlayers)
            {
                // (Short of men until somebody is called up on game day.)
            }
            return page;
        }

        /// <summary>The twin of lineup-check.ts's betterScratches.</summary>
        private static List<(LineupMan, LineupMan)> Sitting(List<LineupMan> men, Lines lines)
        {
            static char Group(LineupMan m) => m.Player.Pos switch { "G" => 'G', "D" => 'D', _ => 'F' };
            var dressed = new HashSet<string>(lines.Skaters().Concat(lines.Goalies));
            var (all, used) = (new List<(LineupMan, LineupMan)>(), new HashSet<string>());
            foreach (var m in men.Where(m => m.Ready && !dressed.Contains(m.Player.Id)))
            {
                var weakest = men.Where(x => x.Ready && dressed.Contains(x.Player.Id) && Group(x) == Group(m) && !used.Contains(x.Player.Id)).OrderBy(x => x.Player.Overall).FirstOrDefault();
                if (weakest == null || m.Player.Overall - weakest.Player.Overall < 5) continue;
                all.Add((m, weakest));
                used.Add(weakest.Player.Id);
            }
            return all;
        }

        /// <summary>The ways to play, in the order the engine has them (<see cref="Season.Systems.Forechecks"/> and so on).</summary>
        private static readonly (string Id, string Name, (string Id, string Name, string Note)[] Ways)[] Ways =
        {
            ("forecheck", "Forecheck", new[]
            {
                ("aggressive", "Aggressive (2-1-2)", "Two forwards hunt the puck deep: more time in their end, but beaten forecheckers give up odd-man rushes."),
                ("balanced", "Balanced (1-2-2)", "One forward pressures, two stay above the puck. Solid everywhere, special nowhere."),
                ("trap", "Neutral-zone trap (1-3-1)", "Clog the neutral zone: fewer chances both ways. Suits disciplined, positional teams."),
            }),
            ("offense", "With the puck", new[]
            {
                ("cycle", "Cycle", "Grind it low, work the puck along the boards. Steady pressure for strong, patient puck handlers."),
                ("crash", "Crash the net", "Get pucks and bodies to the net: fewer shots, more rebounds and tips. Needs net-front players."),
                ("perimeter", "Shoot from the point", "Volume from the outside: many attempts, lower quality, defensemen shoot more. Needs a point shot."),
                ("rush", "Rush / transition", "Attack before the defense sets: fewer, better chances. Needs speed and hands."),
            }),
            ("pp", "Power play", new[]
            {
                ("umbrella", "Umbrella (1-2-2)", "A quarterback up top feeding two flanks, two players low. Point shots and one-timers."),
                ("1-3-1", "1-3-1", "A playmaker on the half wall, a one-timer on the far flank, a bumper in the middle. The best chances."),
                ("overload", "Overload", "Flood one side, two defensemen up top, work it low to the net. Rebounds and tips."),
            }),
            ("pk", "Short-handed", new[]
            {
                ("box", "Passive box", "Protect the house and block shots: gives up the outside, kills the inside."),
                ("diamond", "Diamond", "One high, one low, two wide: takes away the seams. Best against the 1-3-1."),
                ("aggressive", "Aggressive pressure", "Chase the puck carrier: fewer shots against and short-handed chances, but open looks when it fails."),
            }),
        };

        private static string[] Ids(Tactics t) => new[] { t.Forecheck, t.Offense, t.Pp, t.Pk };

        /// <summary>How a team plays, in words.</summary>
        /// <summary>How a team plays: each group of systems with the one it uses.</summary>
        internal static List<SystemGroup> Used(Tactics t) => Ways.Select((g, i) =>
        {
            var way = g.Ways.First(w => w.Id == Ids(t)[i]);
            return new SystemGroup { Id = g.Id, Name = g.Name, Choices = { new SystemChoice { Id = way.Id, Name = way.Name, Note = way.Note, On = true } } };
        }).ToList();

        internal static List<(string What, string How)> Playing(Tactics t) => Ways.Select((g, i) => (g.Name, g.Ways.First(w => w.Id == Ids(t)[i]).Name)).ToList();

        /// <summary>Where <see cref="LineupMan.As"/> is about.</summary>
        public static readonly IReadOnlyList<string> Wings = new[] { "LW", "C", "RW", "D" };

        // ---- The units, and what a spot is ----

        /// <summary>The men on a unit, in their spots. Null if it has never been set.</summary>
        public static List<string>? Unit(Lines lines, UnitKind kind, int unit)
        {
            static List<string>? At(List<List<string>>? units, int i) => units != null && i < units.Count ? units[i] : null;
            return kind switch
            {
                UnitKind.Line => At(lines.Forwards, unit), UnitKind.Pair => At(lines.Defense, unit), UnitKind.Goalie => lines.Goalies, UnitKind.PowerPlay => At(lines.Pp, unit), UnitKind.PenaltyKill => At(lines.Pk, unit),
                UnitKind.FourOnFour => At(lines.FourOnFour, unit), UnitKind.Overtime => At(lines.ThreeOnThree, unit), UnitKind.PowerPlayFour => lines.Pp4, UnitKind.KillingThree => lines.Pk3, UnitKind.ExtraAttacker => lines.ExtraAttacker, _ => lines.Shootout,
            };
        }

        /// <summary>How many of a kind of unit there are.</summary>
        public static int Units(UnitKind kind) => kind switch { UnitKind.Line => 4, UnitKind.Pair or UnitKind.Overtime => 3, UnitKind.PowerPlay or UnitKind.PenaltyKill or UnitKind.FourOnFour => 2, _ => 1 };

        public static string? At(Lines lines, Spot spot) => Unit(lines, spot.Kind, spot.Unit) is { } u && spot.At < u.Count ? u[spot.At] : null;

        /// <summary>The spots of a special unit, with what each asks for. Null for the lines, the pairs and the goalies.</summary>
        public IReadOnlyList<Slot>? Slots(UnitKind kind) => kind switch
        {
            UnitKind.PowerPlay => Season.Systems.PowerPlaySlots(Formation), UnitKind.PenaltyKill => Season.Systems.PkSlots, UnitKind.FourOnFour => Season.Systems.FourSlots, UnitKind.Overtime => Season.Systems.ThreeSlots,
            UnitKind.PowerPlayFour => Season.Systems.Pp4Slots, UnitKind.KillingThree => Season.Systems.Pk3Slots, UnitKind.ExtraAttacker => Season.Systems.ExtraAttackerSlots, UnitKind.Shootout => Shooters, _ => null,
        };
        private static readonly Slot[] Shooters = new[] { "First", "Second", "Third", "Fourth", "Fifth" }.Select(x => new Slot(x, Role.Shootout, 1)).ToArray();

        /// <summary>His skill at what the spot asks for: his overall there on a line, at the job on a special unit.</summary>
        public double Skill(LineupMan man, Spot spot) => spot.Kind switch
        {
            UnitKind.Goalie => man.Player.Overall, UnitKind.Line => man.As[spot.At], UnitKind.Pair => man.As[3], _ => man.Player.Roles[(int)Slots(spot.Kind)![spot.At].Role],
        };

        /// <summary>What a spot on a special unit does for him, in rating points: above zero, it suits him better than his other jobs would. Null where nothing is gained by it.</summary>
        public double? Fit(LineupMan man, Spot spot) => spot.Dresses || spot.Kind == UnitKind.Shootout ? (double?)null
            : Chemistry.SlotBonus(man.Player.Roles, Slots(spot.Kind)![spot.At], spot.Kind switch
            {
                UnitKind.PowerPlay or UnitKind.PowerPlayFour => Chemistry.Situation.Pp, UnitKind.PenaltyKill or UnitKind.KillingThree => Chemistry.Situation.Pk, _ => Chemistry.Situation.Ev,
            });

        /// <summary>How a line or pair goes together, in rating points for all of them. Null if it isn't whole.</summary>
        public Chemistry.Unit? Together(Lines lines, UnitKind kind, int unit)
        {
            var ids = Unit(lines, kind, unit)!;
            var men = ids.Select(Man).ToList();
            if (kind > UnitKind.Pair || men.Any(m => m == null || m.Player.Goalie)) return null;
            return Chemistry.Of(men.Select(m => m!.Player.Roles).ToList(), Chemistry.Familiarity(ids, GamesTogether), kind == UnitKind.Pair);
        }

        /// <summary>Games two men have been linemates or partners in their careers.</summary>
        public double GamesTogether(string a, string b) => Games.TryGetValue(Chemistry.UnitKey(new List<string> { a, b }), out var n) ? n : 0;

        /// <summary>The same for a line or pair: the average of every two on it.</summary>
        public double GamesTogether(Lines lines, UnitKind kind, int unit) => Chemistry.PairsOf(Unit(lines, kind, unit)!).Select(p => GamesTogether(p.A, p.B)).DefaultIfEmpty(0).Average();

        /// <summary>The average of the men on a line or pair, where they play.</summary>
        public double Overall(Lines lines, UnitKind kind, int unit)
        {
            var men = Unit(lines, kind, unit)!.Select((id, i) => (Man: Man(id), At: i)).Where(x => x.Man != null).ToList();
            return men.Count == 0 ? 0 : men.Average(x => Skill(x.Man!, new Spot(kind, unit, x.At)));
        }

        /// <summary>The average of what a special unit's spots do for its men.</summary>
        public double Suits(Lines lines, UnitKind kind, int unit)
        {
            var men = (Unit(lines, kind, unit) ?? new List<string>()).Select((id, i) => (Man: Man(id), At: i)).Where(x => x.Man is { Player: { Goalie: false } }).ToList();
            return men.Count == 0 ? 0 : men.Average(x => Fit(x.Man!, new Spot(kind, unit, x.At)) ?? 0);
        }

        /// <summary>The spot he has on a kind of unit, or where he's dressed.</summary>
        public static Spot? Where(Lines lines, string id, UnitKind kind)
        {
            var kinds = kind <= UnitKind.Goalie ? new[] { UnitKind.Line, UnitKind.Pair, UnitKind.Goalie } : new[] { kind };
            foreach (var k in kinds)
                for (var i = 0; i < Units(k); i++)
                    if (Unit(lines, k, i)?.IndexOf(id) is int at && at >= 0) return new Spot(k, i, at);
            return null;
        }

        /// <summary>Those who could take a spot: goalies in goal, anybody on the main roster on a line, and whoever is dressed on a special unit. The best first.</summary>
        public List<LineupMan> For(Lines lines, Spot spot)
        {
            var dressed = new HashSet<string>(lines.Skaters());
            var men = Men.Where(m => m.Player.Goalie == (spot.Kind == UnitKind.Goalie) && (spot.Dresses || dressed.Contains(m.Player.Id)));
            return men.OrderByDescending(m => Fit(m, spot) ?? Skill(m, spot)).ThenByDescending(m => Skill(m, spot)).ToList();
        }

        /// <summary>
        /// The lines with him in that spot. Whoever is there takes his, if he had one of that kind; otherwise he sits, and what he
        /// did on the special units is done by the man who came in for him.
        /// </summary>
        public static Lines Put(Lines lines, Spot spot, string id)
        {
            var next = lines.Copy();
            var unit = Unit(next, spot.Kind, spot.Unit);
            if (unit == null || spot.At >= unit.Count || unit[spot.At] == id) return next;
            var old = unit[spot.At];
            var from = Where(next, id, spot.Kind);
            // (On another unit of that kind, he may be somewhere the other man already is.)
            if (from is { } f && unit.Contains(id)) f = new Spot(spot.Kind, spot.Unit, unit.IndexOf(id));
            else f = from ?? spot;
            unit[spot.At] = id;
            if (from != null)
            {
                var his = Unit(next, f.Kind, f.Unit)!;
                if (ReferenceEquals(his, unit) || !his.Contains(old)) his[f.At] = old;
            }
            else if (spot.Dresses)
                foreach (var special in next.Specials())
                    if (special.IndexOf(old) is var at && at >= 0 && !special.Contains(id)) special[at] = id;
            return next;
        }

        /// <summary>
        /// Can somebody go to a spot? From another spot, or with none, from the scratches. Goalies go in goal and nobody else does,
        /// and a special unit is for skaters who are dressed.
        /// </summary>
        public bool Can(Spot? from, string id, Spot to)
        {
            if (Man(id) is not { } man || from is { } f && f.Equals(to)) return false;
            if (to.Dresses) return man.Player.Goalie == (to.Kind == UnitKind.Goalie) && (from is not { } at || at.Dresses);
            return from != null && !man.Player.Goalie;
        }

        /// <summary>
        /// The lines with him moved from one spot to another, as the website does it: on the lines the two swap. On a special unit he
        /// swaps with the other man if he's on it too, or came from another special unit; from the lines he just takes the place.
        /// </summary>
        public static Lines Move(Lines lines, Spot? from, Spot to, string id)
        {
            if (to.Dresses) return Put(lines, to, id);
            var next = lines.Copy();
            var unit = Unit(next, to.Kind, to.Unit);
            if (unit == null || to.At >= unit.Count) return next;
            var (old, at) = (unit[to.At], unit.IndexOf(id));
            if (at >= 0) unit[at] = old;
            unit[to.At] = id;
            if (at < 0 && from is { Dresses: false } f && Unit(next, f.Kind, f.Unit) is { } his && !his.Contains(old)) his[f.At] = old;
            return next;
        }

        /// <summary>They're the same lines, man for man.</summary>
        public static bool Same(Lines a, Lines b) => All(a).SequenceEqual(All(b));
        private static IEnumerable<string> All(Lines x) => x.Skaters().Concat(x.Goalies).Concat(x.Specials().SelectMany(u => u.Append("/")));

        /// <summary>Why a team can't play these lines; null if it can. The twin of data.ts's validateLines.</summary>
        internal static string? Wrong(League league, Team team, Lines lines)
        {
            string Name(string id) => league.Players.TryGet(id, out var p) ? $"{p.FirstName} {p.LastName}" : "Somebody";
            if (lines.Forwards.Count != 4 || lines.Forwards.Any(x => x.Count != 3) || lines.Defense.Count != 3 || lines.Defense.Any(x => x.Count != 2) || lines.Goalies.Count != 2) return "The lines aren't full";
            var skaters = lines.Skaters();
            var dressed = skaters.Concat(lines.Goalies).ToList();
            var inLineup = new HashSet<string>(dressed);
            var roster = new HashSet<string>(team.Roster);
            foreach (var id in dressed)
            {
                if (!roster.Contains(id)) return $"{Name(id)} is not on your roster";
                var p = league.Players[id];
                if (p.Farm == true) return $"{Name(id)} is with the farm team";
                if (p.OnWaivers == true) return $"{Name(id)} is on waivers";
                // (A hurt player may hold a spot only when nobody healthy is left to take it: somebody is called up on game day.)
                if (p.Injury == null) continue;
                var sub = Farm.ActiveRoster(league, team).Find(x => !inLineup.Contains(x.Id) && Ratings.Group(x) == Ratings.Group(p));
                if (sub != null) return $"{Name(id)} is hurt, and {Name(sub.Id)} is healthy and sitting out";
            }
            foreach (var id in skaters)
                if (league.Players[id].Pos == "G") return $"{Name(id)} is a goalie";
            foreach (var id in lines.Goalies)
                if (league.Players[id].Pos != "G") return $"{Name(id)} is not a goalie";
            if (inLineup.Count != dressed.Count) return "Somebody is on the lines twice";
            var out18 = new HashSet<string>(skaters);
            foreach (var unit in lines.Specials())
            {
                if (new HashSet<string>(unit).Count != unit.Count) return "Somebody is on a special unit twice";
                foreach (var id in unit)
                    if (!out18.Contains(id)) return $"{Name(id)} is on a special unit but isn't dressed";
            }
            return null;
        }
    }

    public sealed partial class Lines
    {
        /// <summary>Every special unit there is.</summary>
        internal List<List<string>> Specials()
        {
            var all = Pp.Concat(Pk).Concat(FourOnFour ?? new List<List<string>>()).Concat(ThreeOnThree ?? new List<List<string>>()).ToList();
            foreach (var one in new[] { Pp4, Pk3, ExtraAttacker, Shootout })
                if (one != null) all.Add(one);
            return all;
        }
    }
}
