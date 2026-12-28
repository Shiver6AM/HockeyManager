#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using HockeyGM.Match.Contract;
using UnityEngine;

namespace HockeyGM.Game
{
    /// <summary>
    /// The teams you can pick for an exhibition game: everyone in the setup files that come with the game.
    /// A league game brings its own setup and needs none of this.
    /// </summary>
    public sealed class Teams
    {
        private readonly List<string> _files = new List<string>();
        private readonly List<(int File, bool Home)> _where = new List<(int, bool)>();

        public List<TeamSetup> All { get; } = new List<TeamSetup>();

        public static Teams Load()
        {
            var t = new Teams();
            foreach (var (name, text) in Fixtures.All())
            {
                MatchSetup setup;
                try
                {
                    setup = ContractJson.ReadSetup(text);
                }
                catch (Exception e)
                {
                    Debug.LogWarning($"Skipping {name}: {e.Message}");
                    continue;
                }
                t._files.Add(text);
                foreach (var home in new[] { true, false })
                {
                    var team = home ? setup.Home : setup.Away;
                    if (t.All.Any(o => o.Abbr == team.Abbr)) continue;
                    t.All.Add(team);
                    Designs.Wear(team);
                    Looks.Wear(team);
                    t._where.Add((t._files.Count - 1, home));
                }
            }
            var order = Enumerable.Range(0, t.All.Count).OrderBy(i => t.All[i].City, StringComparer.Ordinal).ToList();
            var (teams, where) = (order.Select(i => t.All[i]).ToList(), order.Select(i => t._where[i]).ToList());
            t.All.Clear();
            t.All.AddRange(teams);
            t._where.Clear();
            t._where.AddRange(where);
            return t;
        }

        /// <summary>A league's team by itself, for the team editor: it needn't be one that comes with the game, and two of its men model what it wears.</summary>
        /// <param name="kept">For a league that keeps its teams' designs itself: what this one wears there, whether that's still to be sent, and what to do with a new one.</param>
        public Teams JustThis(HockeyGM.Season.TeamInfo team, (string Name, string Id) skater, (string Name, string Id) goalie, (TeamDesign? Worn, bool Unsent, Action<TeamDesign?> Keep)? kept = null)
        {
            // (There a design changes the team's colours, and it's to go back to the ones it had.)
            var colours = kept != null && HockeyGM.Season.Names.Franchises.FirstOrDefault(f => f.Abbr == team.Abbr) is { } first ? (first.Color1, first.Color2) : team.Colors;
            TeamSetup Make()
            {
                var t = Fresh(0);
                (t.Id, t.Abbr, t.City, t.Name, t.Colors, t.Design) = (team.Id, team.Abbr, team.City, team.Name, new List<string> { colours.Item1, colours.Item2 }, null);
                var men = new[] { (t.Players.Where(o => !o.IsGoalie).OrderByDescending(o => o.Overall).First(), skater), (t.Players.First(o => o.IsGoalie), goalie) };
                // (With no number of their own they get the one they wear on the ice, which comes from who they are.)
                foreach (var (man, (name, id)) in men) (man.LastName, man.Id, man.Number) = (name, id, null);
                return t;
            }
            var just = new Teams { _made = Make };
            just.All.Add(Make());
            if (kept is { } k) (just._keep, just.Unsent, just.All[0].Design) = (k.Keep, k.Unsent, k.Worn);
            else Designs.Wear(just.All[0]);
            return just;
        }

        private Action<TeamDesign?>? _keep;
        /// <summary>Its design never got to its league: it's to be sent again even if nothing is changed.</summary>
        public bool Unsent { get; private set; }
        /// <summary>Its league keeps its design, for everyone in it.</summary>
        public bool Shared => _keep != null;

        /// <summary>Keep a team's design, or null for what it started with.</summary>
        public void Keep(int i, TeamDesign? d)
        {
            if (_keep == null)
            {
                Designs.Save(All[i].Abbr, d);
                Dress(i);
                return;
            }
            _keep(d);
            All[i].Design = d;
        }

        private Func<TeamSetup>? _made;
        /// <summary>It's a league's team (<see cref="JustThis"/>): there are no others to turn to, and its players' faces are changed on their own pages.</summary>
        public bool Just => _made != null;

        /// <summary>A team as it comes with the game.</summary>
        private TeamSetup Fresh(int i)
        {
            if (_made != null) return _made();
            var s = ContractJson.ReadSetup(_files[_where[i].File]);
            return _where[i].Home ? s.Home : s.Away;
        }

        /// <summary>What a team wore before anyone changed it.</summary>
        public TeamDesign Original(int i) => Designs.For(Fresh(i));

        /// <summary>Its saved design has changed.</summary>
        public void Dress(int i)
        {
            var t = Fresh(i);
            Designs.Wear(t);
            (All[i].Design, All[i].Colors) = (t.Design, t.Colors);
        }

        public int IndexOf(string abbr) => All.FindIndex(t => t.Abbr == abbr);

        /// <summary>An exhibition between two of the teams, by the regular-season rules. Fresh copies: a match owns its setup.</summary>
        public MatchSetup Exhibition(int home, int away)
        {
            if (home == away) throw new ArgumentException("A team can't play itself");
            TeamSetup Copy(int i)
            {
                var t = Fresh(i);
                Designs.Wear(t);
                Looks.Wear(t);
                t.BackToBack = false;
                return t;
            }
            var setup = _files.Select(ContractJson.ReadSetup).OrderBy(s => s.Game.Playoff ? 1 : 0).First();
            setup.MatchId = $"exhibition-{All[away].Abbr}-{All[home].Abbr}";
            setup.Home = Copy(home);
            setup.Away = Copy(away);
            return setup;
        }

        /// <summary>A team's strength in one number: its lineup's average overall, goalie counted three times.</summary>
        public static int Overall(TeamSetup t)
        {
            var skaters = t.Players.Where(p => !p.IsGoalie).OrderByDescending(p => p.Overall).Take(18).Select(p => p.Overall);
            var goalie = t.Players.FirstOrDefault(p => p.Id == t.StartingGoalie)?.Overall ?? 50;
            return (int)Math.Round(skaters.Concat(new[] { goalie, goalie, goalie }).Average());
        }
    }
}
