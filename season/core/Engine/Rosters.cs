using System;
using System.Collections.Generic;
using System.Linq;

namespace HockeyGM.Season
{
    /// <summary>
    /// Game-day rosters: every team can dress 12 forwards, 6 defensemen and 2 goalies despite injuries. AI teams make their
    /// lines anew every game; a manager's lines only have the injured swapped out. The twin of sim-core's roster.ts.
    /// </summary>
    public static class Rosters
    {
        /// <summary>Unsigned, not a prospect, not retired, not in a class that hasn't been drafted yet.</summary>
        public static bool IsFreeAgent(League league, Player p)
        {
            // (A draft class of season 0 doesn't exist, so "has one" is enough.)
            if (p.TeamId != null || !string.IsNullOrEmpty(p.ProspectOf) || p.DraftClass != null || p.InFantasyPool == true || league.Retired != null && league.Retired.Has(p.Id)) return false;
            var d = league.Offseason?.Draft;
            return d == null || !(d.Current < d.Picks.Count) || !d.ClassIds.Contains(p.Id);
        }

        public static List<Player> FreeAgents(League league) => league.Players.Values().Where(p => IsFreeAgent(league, p) && !Careers.Is(league, p.Id)).ToList();

        private static void EmergencyCallUp(League league, Team team, char need)
        {
            // The farm team first.
            var farmer = Farm.BestOnFarm(league, team, need);
            if (farmer != null)
            {
                Farm.CallUp(league, team, farmer, " to cover for injuries");
                farmer.InjuryCallUp = true;
                return;
            }
            var best = Farm.Best(league.Players.Values().Where(p => Ratings.Group(p) == need && p.Injury == null && IsFreeAgent(league, p)));
            if (best == null)
            {
                // Nobody left: a replacement-level player from the minors.
                var n = league.Transactions.Count(t => t.Type == "call-up");
                var rng = new Rng(Rng.DeriveSeed(league.Seed, $"minors:{Js.Text(league.Season)}:{Js.Text(league.Day)}:{team.Id}:{n}"));
                var pos = need == 'F' ? rng.Pick(new[] { "C", "LW", "RW" }) : need.ToString();
                best = Generator.Player(rng, pos, rng.Normal(57, 3), league.Season);
                best.Id = $"m{Js.Text(league.Season)}-{Js.Text(league.Day)}-{team.Id}-{n}";
                league.Players[best.Id] = best;
            }
            best.TeamId = team.Id;
            best.Farm = null;
            best.InjuryCallUp = true;
            best.RecalledOn = new PlayerRecalledOn { Season = league.Season, Day = league.Day };
            best.Contract = new Contract { Salary = Contracts.MinSalary, YearsLeft = 1, Kind = "standard", ExpiresAs = league.Season - best.BirthYear + 1 >= 27 ? "UFA" : "RFA", TwoWay = true, MinorSalary = 100_000 };
            team.Roster.Add(best.Id);
            Farm.Log(league, "call-up", team, best, $"Emergency call-up: {best.FirstName} {best.LastName} ({best.Pos}, {Js.Text(Ratings.Overall(best))} OVR), 1 yr / league minimum");
        }

        /// <summary>Call players up until the team can dress a lineup.</summary>
        public static void EnsureBodies(League league, Team team)
        {
            for (var guard = 0; guard < 30; guard++)
            {
                int f = 0, d = 0, g = 0;
                foreach (var p in Farm.ActiveRoster(league, team))
                    switch (Ratings.Group(p))
                    {
                        case 'F': f++; break;
                        case 'D': d++; break;
                        default: g++; break;
                    }
                if (g < 2) EmergencyCallUp(league, team, 'G');
                else if (d < 6) EmergencyCallUp(league, team, 'D');
                else if (f < 12) EmergencyCallUp(league, team, 'F');
                else return;
            }
            throw new NotEnoughPlayers($"{team.Id} could not dress a legal lineup");
        }

        /// <summary>Injured players out of a manager's lineup without moving anyone else. Null if nobody can step in.</summary>
        private static Lines? Repair(League league, Team team, Lines lines)
        {
            var roster = Farm.ActiveRoster(league, team);
            var healthy = new HashSet<string>(roster.Select(p => p.Id));
            var dressed = new HashSet<string>(lines.Skaters().Concat(lines.Goalies));
            var scratches = Js.Sort(roster.Where(p => !dressed.Contains(p.Id)).ToList(), (a, b) => Ratings.Overall(b) - Ratings.Overall(a));
            var replacements = new Dictionary<string, string>();
            string? Replace(string id)
            {
                if (healthy.Contains(id)) return id;
                if (replacements.TryGetValue(id, out var already)) return already;
                var hurt = league.Players[id];
                var i = scratches.FindIndex(p => Ratings.Group(p) == Ratings.Group(hurt));
                if (i < 0) i = scratches.FindIndex(p => p.Pos != "G" && hurt.Pos != "G");
                if (i < 0) return null;
                var sub = scratches[i].Id;
                scratches.RemoveAt(i);
                return replacements[id] = sub;
            }
            // (Everyone is replaced, in this order, before looking at what couldn't be.)
            List<string?>? One(List<string>? unit) => unit?.Select(Replace).ToList();
            List<List<string?>>? All(List<List<string>>? units) => units?.Select(x => One(x)!).ToList();
            static List<string>? Whole(List<string?>? unit) => unit == null || unit.Contains(null) ? null : unit.Select(x => x!).ToList();
            static List<List<string>>? AllWhole(List<List<string?>>? units) => units == null || units.Any(x => x.Contains(null)) ? null : units.Select(x => Whole(x)!).ToList();
            var forwards = AllWhole(All(lines.Forwards));
            var defense = AllWhole(All(lines.Defense));
            var goalies = Whole(One(lines.Goalies));
            var pp = AllWhole(All(lines.Pp));
            var pk = AllWhole(All(lines.Pk));
            // Special units keep their shape; one that couldn't be repaired is dropped and filled again.
            var next = new Lines
            {
                FourOnFour = AllWhole(All(lines.FourOnFour)),
                ThreeOnThree = AllWhole(All(lines.ThreeOnThree)),
                Pp4 = Whole(One(lines.Pp4)),
                Pk3 = Whole(One(lines.Pk3)),
                ExtraAttacker = Whole(One(lines.ExtraAttacker)),
                Shootout = Whole(One(lines.Shootout)),
            };
            if (forwards == null || defense == null || goalies == null || pp == null || pk == null) return null;
            (next.Forwards, next.Defense, next.Goalies, next.Pp, next.Pk) = (forwards, defense, goalies, pp, pk);
            return next;
        }

        private static bool Valid(League league, Team team, Lines lines)
        {
            var healthy = new HashSet<string>(Farm.ActiveRoster(league, team).Select(p => p.Id));
            return lines.Skaters().Concat(lines.Goalies).Concat(lines.Pp.Concat(lines.Pk).SelectMany(x => x)).All(healthy.Contains);
        }

        /// <summary>The assistant coach's lines: best players up, systems filled, and the manager's placements honored.</summary>
        public static Lines CoachLines(League league, Team team)
        {
            var pins = team.Controller.Kind == "human" ? team.LinePins : Careers.Pins(league, team);
            var healthy = Farm.ActiveRoster(league, team);
            try
            {
                return Lineups.Auto(healthy, team.Tactics, pins);
            }
            catch (NotEnoughPlayers)
            {
                // Short of healthy bodies between games (call-ups come on game day): fill in with injured players there.
                var hurt = Js.Sort(Farm.NhlRoster(league, team).Where(p => p.Injury != null).ToList(), (a, b) => Ratings.Overall(b) - Ratings.Overall(a));
                var roster = new List<Player>(healthy);
                foreach (var (goalies, need) in new[] { (false, 18), (true, 2) })
                {
                    var missing = need - healthy.Count(p => p.Pos == "G" == goalies);
                    foreach (var p in hurt)
                        if (p.Pos == "G" == goalies && missing-- > 0) roster.Add(p);
                }
                if (roster.Count == healthy.Count) throw;
                return Lineups.Auto(roster, team.Tactics, pins);
            }
        }

        /// <summary>
        /// The assistant coach rebuilds the lines now, calling players up first if he's short, as he would on game day.
        /// Returns the lines and who came up.
        /// </summary>
        public static (Lines Lines, List<string> CalledUp) RebuildLines(League league, Team team)
        {
            try
            {
                return (CoachLines(league, team), new List<string>());
            }
            catch (NotEnoughPlayers)
            {
                var before = new HashSet<string>(Farm.ActiveRoster(league, team).Select(p => p.Id));
                EnsureBodies(league, team);
                var up = Farm.ActiveRoster(league, team).Select(p => p.Id).Where(id => !before.Contains(id)).ToList();
                return (CoachLines(league, team), up);
            }
        }

        /// <summary>Call before a team's game.</summary>
        public static void PrepareForGame(League league, Team team)
        {
            Chemistry.SplitLines(team);
            EnsureBodies(league, team);
            // Back to 23 healthy: when injured players return, the extra bodies go to the farm.
            Farm.Balance(league, team);
            if (team.Controller.Kind == "ai")
            {
                // The AI coach looks at his systems again every few weeks as the roster changes.
                if (team.Tactics == null || league.Day % 20 == 0) team.Tactics = Systems.Suggest(Farm.ActiveRoster(league, team).Where(p => p.Pos != "G").ToList());
                team.Lines = CoachLines(league, team);
                return;
            }
            if (team.AutoLines == true)
            {
                team.Lines = CoachLines(league, team);
                return;
            }
            if (!Valid(league, team, team.Lines)) team.Lines = Repair(league, team, team.Lines) ?? CoachLines(league, team);
            // Special units that are missing or list someone not dressed are filled again.
            team.Lines = Lineups.Complete(team.Lines, Farm.ActiveRoster(league, team), team.Tactics);
        }

        /// <summary>
        /// AI teams call up farm players who've outgrown the minors, while the best one at a position is clearly better than
        /// the weakest on the big team. At camp and weekly during the season.
        /// </summary>
        public static void AiMoves(League league, Team team, double margin = 2)
        {
            if (team.Controller.Kind != "ai") return;
            for (var guard = 0; guard < 8; guard++)
            {
                var swapped = false;
                foreach (var g in new[] { 'F', 'D', 'G' })
                {
                    var up = Farm.Best(Farm.FarmRoster(league, team).Where(p => p.Injury == null && Ratings.Group(p) == g && !Careers.Is(league, p.Id))); // (when a career goes up is a scene)
                    var down = Farm.Worst(Farm.ActiveRoster(league, team).Where(p => Ratings.Group(p) == g && !Careers.Is(league, p.Id)));
                    if (up == null || down == null || Ratings.Overall(up) < Ratings.Overall(down) + margin) continue;
                    if (Waivers.Needs(league, down))
                    {
                        // Can he be afforded with the veteran's full salary still on the books until he clears?
                        if (Contracts.CapRoom(league, team) - ((up.Contract?.Salary ?? 0) - Farm.CapHit(up)) < 0) continue;
                        Waivers.AssignToFarm(league, team, down);
                        // (A swap: he takes the waived player's place, so the 23-man check doesn't apply.)
                        Farm.CallUp(league, team, up, " (roster move)");
                        league.Transactions.RemoveAt(league.Transactions.Count - 1);
                    }
                    else
                    {
                        Farm.SendDown(league, team, down);
                        up.Farm = false;
                        if (Contracts.CapRoom(league, team) < 0)
                        {
                            // Can't afford him up top: undo.
                            up.Farm = true;
                            down.Farm = false;
                            league.Transactions.RemoveAt(league.Transactions.Count - 1);
                            continue;
                        }
                        up.RecalledOn = new PlayerRecalledOn { Season = league.Season, Day = league.Day };
                    }
                    Farm.Log(league, "call-up", team, up, $"{up.FirstName} {up.LastName} earns a call-up ({down.FirstName} {down.LastName} goes down)");
                    swapped = true;
                }
                if (!swapped) break;
            }
        }
    }
}
