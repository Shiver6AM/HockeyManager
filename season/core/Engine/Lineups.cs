using System;
using System.Collections.Generic;
using System.Linq;

namespace HockeyGM.Season
{
    public sealed partial class Lines
    {
        /// <summary>Another set of lines with the same units (the lists themselves are shared).</summary>
        internal Lines With() => new Lines
        {
            Forwards = Forwards, Defense = Defense, Goalies = Goalies, Pp = Pp, Pk = Pk, FourOnFour = FourOnFour, ThreeOnThree = ThreeOnThree,
            Pp4 = Pp4, Pk3 = Pk3, ExtraAttacker = ExtraAttacker, Shootout = Shootout,
        };

        /// <summary>The same lines, to change without changing these.</summary>
        public Lines Copy()
        {
            static List<List<string>>? All(List<List<string>>? units) => units?.Select(x => new List<string>(x)).ToList();
            static List<string>? One(List<string>? unit) => unit == null ? null : new List<string>(unit);
            return new Lines
            {
                Forwards = All(Forwards)!, Defense = All(Defense)!, Goalies = One(Goalies)!, Pp = All(Pp)!, Pk = All(Pk)!, FourOnFour = All(FourOnFour), ThreeOnThree = All(ThreeOnThree),
                Pp4 = One(Pp4), Pk3 = One(Pk3), ExtraAttacker = One(ExtraAttacker), Shootout = One(Shootout),
            };
        }

        /// <summary>The eighteen skaters, line by line and then pair by pair.</summary>
        public List<string> Skaters() => Forwards.Concat(Defense).SelectMany(x => x).ToList();
    }

    /// <summary>
    /// The depth chart: who plays where, from ratings and the team's systems, and the special units filled by role skill.
    /// The twin of sim-core's lines.ts.
    /// </summary>
    public static class Lineups
    {
        /// <summary>Keep forwards in forward slots and defensemen in defense slots when filling units.</summary>
        private static double Positional(Slot slot, Player p)
        {
            var isD = p.Pos == "D";
            if (slot.Label == "PK defense" || slot.Label == "Defense") return isD ? 0 : -25;
            if (slot.Label == "PK forward" || slot.Label == "Forward") return isD ? -25 : 0;
            return 0;
        }

        /// <summary>What the first forward spot (the center's) or the second (a winger's, either side) of a 4-on-4 or 3-on-3 unit costs him.</summary>
        private static double SpotCost(Player p, bool center) => center ? Positions.Cost(p, "C") : Math.Min(Positions.Cost(p, "LW"), Positions.Cost(p, "RW"));

        /// <summary>The same for 4-on-4: defensemen on defense, a center and a winger up front unless someone else is better by more than it costs.</summary>
        private static double FourPositional(Slot slot, Player p) =>
            Positional(slot, p) - (slot == Systems.FourSlots[0] ? SpotCost(p, true) : slot == Systems.FourSlots[1] ? SpotCost(p, false) : 0);

        /// <summary>Who joins the best, second and third best forward in overtime (by rank): the evenest split first.</summary>
        private static readonly int[][] Partners = { new[] { 5, 4, 3 }, new[] { 5, 3, 4 }, new[] { 4, 5, 3 }, new[] { 4, 3, 5 }, new[] { 3, 5, 4 }, new[] { 3, 4, 5 } };

        /// <summary>The lines or pairs a manager's placement allows.</summary>
        private static bool Allows(string pin, bool defense, int line) => pin switch
        {
            "L1" => !defense && line == 0,
            "L2" => !defense && line == 1,
            "L3" => !defense && line == 2,
            "L4" => !defense && line == 3,
            "top6" => !defense && line <= 1,
            "top9" => !defense && line <= 2,
            "bottom6" => !defense && line >= 2,
            "P1" => defense && line == 0,
            "P2" => defense && line == 1,
            "P3" => defense && line == 2,
            "top4" => defense && line <= 1,
            _ => true,
        };

        /// <summary>The cheapest way to give each row a column of its own (rows no more than columns). The Hungarian method.</summary>
        public static int[] Assign(double[][] cost)
        {
            int n = cost.Length, m = n > 0 ? cost[0].Length : 0;
            if (n > m) throw new InvalidOperationException("More slots than players");
            double[] u = new double[n + 1], v = new double[m + 1];
            int[] p = new int[m + 1], way = new int[m + 1]; // p[j]: the row (from 1) holding column j
            for (var i = 1; i <= n; i++)
            {
                p[0] = i;
                var j0 = 0;
                var minv = new double[m + 1];
                Array.Fill(minv, double.PositiveInfinity);
                var done = new bool[m + 1];
                do
                {
                    done[j0] = true;
                    var i0 = p[j0];
                    var delta = double.PositiveInfinity;
                    var j1 = 0;
                    for (var j = 1; j <= m; j++)
                    {
                        if (done[j]) continue;
                        var cur = cost[i0 - 1][j - 1] - u[i0] - v[j];
                        if (cur < minv[j])
                        {
                            minv[j] = cur;
                            way[j] = j0;
                        }
                        if (minv[j] < delta)
                        {
                            delta = minv[j];
                            j1 = j;
                        }
                    }
                    for (var j = 0; j <= m; j++)
                    {
                        if (done[j])
                        {
                            u[p[j]] += delta;
                            v[j] -= delta;
                        }
                        else minv[j] -= delta;
                    }
                    j0 = j1;
                } while (p[j0] != 0);
                do
                {
                    var j1 = way[j0];
                    p[j0] = p[j1];
                    j0 = j1;
                } while (j0 != 0);
            }
            var columns = new int[n];
            for (var j = 1; j <= m; j++)
                if (p[j] != 0) columns[p[j] - 1] = j - 1;
            return columns;
        }

        /// <summary>
        /// What the coach thinks he brings in a slot: his rating there, less what playing out of position costs him. Coaches
        /// lean toward his main position, and move a forward back to defense (or the reverse) only when they must.
        /// </summary>
        public static double SlotValue(Player p, string pos)
        {
            if (p.Pos == pos) return Ratings.SkaterOverall(p.Skater!, pos);
            const double OffMain = 1, CrossGroup = 8;
            var cross = Ratings.IsForward(p.Pos) == Ratings.IsForward(pos) ? 0 : Positions.Plays(p, pos) ? CrossGroup / 2 : CrossGroup;
            return Ratings.SkaterOverall(p.Skater!, pos) - Positions.Cost(p, pos) - OffMain - cross;
        }

        /// <summary>Best first; equals by id.</summary>
        private static List<Player> ByOverall(IEnumerable<Player> players)
        {
            var rated = players.Select(p => (Player: p, Overall: Ratings.Overall(p))).ToList();
            return Js.Sort(rated, (a, b) => b.Overall != a.Overall ? b.Overall - a.Overall : Js.Compare(a.Player.Id, b.Player.Id)).Select(x => x.Player).ToList();
        }

        private static readonly string[] ForwardSpots = { "LW", "C", "RW" };

        /// <summary>A sensible depth chart from these players. AI teams use it every day; managers start from it.</summary>
        public static Lines Auto(List<Player> roster, Tactics? tactics, JsMap<LinePin>? pins = null)
        {
            tactics ??= Systems.DefaultTactics();
            var skaters = ByOverall(roster.Where(p => p.Pos != "G"));
            var goalies = ByOverall(roster.Where(p => p.Pos == "G"));
            if (skaters.Count < 18) throw new NotEnoughPlayers($"Not enough skaters to dress a lineup ({skaters.Count} of 18)");

            // Eighteen slots, each worth its share of the ice time, so the best players go where they play the most.
            const double PinBreak = 1e5, Scratch = 1e3;
            var fShare = Systems.ForwardShare(tactics);
            var dShare = Systems.DefenseShare(tactics);
            var slots = new List<(string Pos, int Line, bool Defense, double Weight)>();
            for (var i = 0; i < 4; i++)
                foreach (var pos in ForwardSpots) slots.Add((pos, i, false, fShare[i]));
            for (var i = 0; i < 3; i++)
                for (var k = 0; k < 2; k++) slots.Add(("D", i, true, dShare[i]));

            var pinOf = skaters.Select(p => pins != null && pins.TryGet(p.Id, out var pin) ? pin : null).ToArray();
            var cost = new List<double[]>();
            foreach (var slot in slots)
                cost.Add(skaters.Select((p, i) =>
                {
                    var pin = pinOf[i];
                    var c = -slot.Weight * SlotValue(p, slot.Pos);
                    if (pin?.Slot == "scratch") c += Scratch;
                    else if (pin?.Slot != null && !Allows(pin.Slot, slot.Defense, slot.Line)) c += PinBreak;
                    if (pin?.Pos != null && pin.Pos != slot.Pos) c += PinBreak;
                    return c;
                }).ToArray());
            // Everyone else sits; sitting someone the manager placed on a line breaks his placement too.
            for (var k = slots.Count; k < skaters.Count; k++)
                cost.Add(pinOf.Select(pin => pin?.Slot != null && pin.Slot != "scratch" ? PinBreak : 0).ToArray());
            var pick = Assign(cost.ToArray());
            string At(int i) => skaters[pick[i]].Id;
            if (goalies.Count < 2) throw new NotEnoughPlayers("Need two goalies");
            string? PinSlot(Player g) => pins != null && pins.TryGet(g.Id, out var pin) ? pin.Slot : null;
            var g1 = goalies.Find(g => PinSlot(g) == "G1") ?? goalies.Find(g => PinSlot(g) != "G2") ?? goalies[0];
            var lines = new Lines { Goalies = new List<string> { g1.Id, goalies.Find(g => g != g1)!.Id } };
            for (var i = 0; i < 4; i++) lines.Forwards.Add(new List<string> { At(i * 3), At(i * 3 + 1), At(i * 3 + 2) });
            for (var i = 0; i < 3; i++) lines.Defense.Add(new List<string> { At(12 + i * 2), At(12 + i * 2 + 1) });
            return Complete(lines, roster, tactics, true);
        }

        /// <summary>
        /// Fill in special units: all of them to <paramref name="rebuild"/>, otherwise the ones that are missing or have
        /// someone who isn't dressed.
        /// </summary>
        public static Lines Complete(Lines lines, List<Player> roster, Tactics? tactics, bool rebuild = false)
        {
            tactics ??= Systems.DefaultTactics();
            var byId = new Dictionary<string, Player>();
            foreach (var p in roster) byId[p.Id] = p;
            var dressedIds = lines.Skaters();
            var dressed = dressedIds.Where(byId.ContainsKey).Select(id => byId[id]).ToList();
            var dressedSet = new HashSet<string>(dressedIds);
            bool Ok(List<string>? unit, int n) => unit != null && unit.Count == n && new HashSet<string>(unit).Count == n && unit.All(dressedSet.Contains);
            bool AllOk(List<List<string>>? units, int count, int n) => units != null && units.Count == count && units.All(x => Ok(x, n));
            List<Player> Without(params string?[] ids) => dressed.Where(p => Array.IndexOf(ids, p.Id) < 0).ToList();
            List<string> Arrange(string?[] ids, IReadOnlyList<Slot> slots, Chemistry.Situation situation, Func<Slot, Player, double>? prefer = null) =>
                Chemistry.Arrange(ids.Where(id => id != null).Select(id => byId[id!]).ToList(), slots, situation, prefer).Select(p => p.Id).ToList();
            var filled = lines.With();

            if (rebuild || !AllOk(lines.Pp, 2, 5))
            {
                var slots = Systems.PowerPlaySlots(tactics.Pp);
                var first = PowerPlayUnit(slots, dressed);
                filled.Pp = new List<List<string>> { first, PowerPlayUnit(slots, Without(first.ToArray())) };
            }
            // Coaches spread the load: first-unit power-play players kill penalties only if clearly the best option.
            var pp1 = new HashSet<string>(filled.Pp.Count > 0 ? filled.Pp[0] : new List<string>());
            double Spread(Slot slot, Player p) => Positional(slot, p) - (pp1.Contains(p.Id) ? 6 : 0);
            if (rebuild || !AllOk(lines.Pk, 2, 4))
            {
                var first = Systems.FillSlots(Systems.PkSlots, dressed, Spread);
                var second = Systems.FillSlots(Systems.PkSlots, Without(first), Spread);
                filled.Pk = new List<List<string>> { Arrange(first, Systems.PkSlots, Chemistry.Situation.Pk, Positional), Arrange(second, Systems.PkSlots, Chemistry.Situation.Pk, Positional) };
            }
            if (rebuild || !AllOk(lines.FourOnFour, 2, 4))
            {
                var first = Systems.FillSlots(Systems.FourSlots, dressed, FourPositional);
                var second = Systems.FillSlots(Systems.FourSlots, Without(first), FourPositional);
                filled.FourOnFour = new List<List<string>> { Arrange(first, Systems.FourSlots, Chemistry.Situation.Ev, FourPositional), Arrange(second, Systems.FourSlots, Chemistry.Situation.Ev, FourPositional) };
            }
            if (rebuild || !AllOk(lines.ThreeOnThree, 3, 3))
            {
                // Deal the best 3-on-3 players across units so each has one threat, and a center and a winger where possible.
                List<Player> ByTransition(IEnumerable<Player> xs) => Js.Sort(xs.ToList(), (a, b) => Systems.RoleSkill(b, Role.Transition) - Systems.RoleSkill(a, Role.Transition));
                var fw = ByTransition(dressed.Where(p => p.Pos != "D"));
                var dm = ByTransition(dressed.Where(p => p.Pos == "D"));
                static double Straight(Player a, Player b) => SpotCost(a, true) + SpotCost(b, false);
                static double PairCost(Player a, Player b) => Math.Min(Straight(a, b), Straight(b, a));
                var partners = Partners[0];
                var least = double.PositiveInfinity;
                foreach (var x in Partners)
                {
                    var c = PairCost(fw[0], fw[x[0]]) + PairCost(fw[1], fw[x[1]]) + PairCost(fw[2], fw[x[2]]);
                    if (c < least - 1e-9)
                    {
                        least = c;
                        partners = x;
                    }
                }
                List<string> Unit(int i)
                {
                    var (a, b) = (fw[i], fw[partners[i]]);
                    if (Straight(b, a) < Straight(a, b)) (a, b) = (b, a);
                    return new List<string> { a.Id, b.Id, (i < dm.Count ? dm[i] : fw[6 + i]).Id };
                }
                filled.ThreeOnThree = new List<List<string>> { Unit(0), Unit(1), Unit(2) };
            }
            if (rebuild || !Ok(lines.Pp4, 4)) filled.Pp4 = Arrange(Systems.FillSlots(Systems.Pp4Slots, dressed), Systems.Pp4Slots, Chemistry.Situation.Pp);
            if (rebuild || !Ok(lines.Pk3, 3)) filled.Pk3 = Arrange(Systems.FillSlots(Systems.Pk3Slots, dressed, Positional), Systems.Pk3Slots, Chemistry.Situation.Pk, Positional);
            if (rebuild || !Ok(lines.ExtraAttacker, 6)) filled.ExtraAttacker = Arrange(Systems.FillSlots(Systems.ExtraAttackerSlots, dressed), Systems.ExtraAttackerSlots, Chemistry.Situation.Ev);
            if (rebuild || !Ok(lines.Shootout, 5))
                filled.Shootout = Js.Sort(new List<Player>(dressed), (a, b) => Systems.RoleSkill(b, Role.Shootout) - Systems.RoleSkill(a, Role.Shootout)).Take(5).Select(p => p.Id).ToList();
            return filled;
        }

        /// <summary>Offensive talent, for choosing who plays the power play.</summary>
        private static double Offense(Player p) => p.Skater!.Shooting * 0.35 + p.Skater.OffIQ * 0.35 + p.Skater.Passing * 0.2 + p.Skater.Handling * 0.1;

        /// <summary>The most dangerous players for the formation (as many defensemen as it has point spots), each where he suits best.</summary>
        public static List<string> PowerPlayUnit(IReadOnlyList<Slot> slots, List<Player> pool)
        {
            var points = slots.Count(sl => sl.Role == Role.Point);
            static List<Player> ByOffense(IEnumerable<Player> xs) => Js.Sort(xs.ToList(), (a, b) => Offense(b) - Offense(a));
            var defense = ByOffense(pool.Where(p => p.Pos == "D")).Take(points).ToList();
            var group = ByOffense(pool.Where(p => p.Pos != "D")).Take(slots.Count - defense.Count).ToList();
            group.AddRange(defense);
            foreach (var p in ByOffense(pool))
                if (group.Count < slots.Count && !group.Contains(p)) group.Add(p);
            return Chemistry.Arrange(group, slots, Chemistry.Situation.Pp).Select(p => p.Id).ToList();
        }
    }

    /// <summary>A team can't dress a lineup.</summary>
    public sealed class NotEnoughPlayers : InvalidOperationException
    {
        public NotEnoughPlayers(string message) : base(message) { }
    }
}
