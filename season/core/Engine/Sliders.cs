using System;
using System.Collections.Generic;

namespace HockeyGM.Season
{
    /// <summary>
    /// Commissioner sliders: multipliers on parts of the simulation, in the league's settings. 1 is the calibrated default.
    /// The twin of sim-core's sliders.ts.
    /// </summary>
    public static class Sliders
    {
        public readonly struct Def
        {
            public readonly string Key, Label, Group, Help;
            public readonly double Min, Max, Step;

            public Def(string key, string label, string group, double min, double max, double step, string help)
            {
                (Key, Label, Group, Help) = (key, label, group, help);
                (Min, Max, Step) = (min, max, step);
            }
        }

        public static readonly IReadOnlyList<Def> All = new[]
        {
            new Def("injuryRate", "Injury frequency", "Injuries", 0, 3, 0.1, "How often players get hurt in games. 0 turns injuries off."),
            new Def("matchInjuries", "Injuries in played games", "Injuries", 0, 3, 0.1, "The same for games you play or watch, on top of the frequency. 0 turns them off."),
            new Def("injuryLength", "Injury length", "Injuries", 0.25, 2, 0.05, "How long injured players are out."),
            new Def("scoring", "Scoring", "Game play", 0.7, 1.3, 0.05, "Shooting percentages: more or fewer goals on the same shots."),
            new Def("penalties", "Penalties", "Game play", 0.25, 2, 0.05, "Minor penalties called per game (and so power plays)."),
            new Def("fights", "Fighting", "Game play", 0, 3, 0.1, "How often fights break out. 0 means none."),
            new Def("homeIce", "Home-ice advantage", "Game play", 0, 2, 0.1, "How much playing at home helps. 0 means none."),
            new Def("randomness", "Night-to-night randomness", "Game play", 0.25, 2, 0.05, "How much players’ form swings from game to game: higher means more upsets."),
            new Def("pace", "Pace of play", "Game play", 0.8, 1.2, 0.05, "How fast the game is: more shots at both ends, and faster skating in played games."),
            new Def("hitting", "Hitting", "Game play", 0, 2, 0.1, "How physical it is: more hits, and harder ones in played games."),
            new Def("blocking", "Shot blocking", "Game play", 0.5, 1.5, 0.05, "How many shots are blocked before they get to the net."),
            new Def("powerPlay", "Power-play strength", "Game play", 0.5, 1.5, 0.05, "How well teams score with a man advantage."),
            new Def("faceoffs", "Faceoff skill", "Game play", 0, 3, 0.1, "How much faceoff ratings decide who wins the draw. 0 leaves it to chance."),
            new Def("fatigue", "Fatigue", "Game play", 0, 2, 0.1, "How fast players tire on a shift. 0 means they never do."),
            new Def("chemistry", "Line chemistry", "Game play", 0, 3, 0.1, "How much lines that suit and know each other gain, in simulated games. 0 turns it off."),
            new Def("nets", "Nets coming off", "Played games", 0, 3, 0.1, "How easily a player knocks a net off its pegs. 0 means never."),
            new Def("contact", "Stick and limb contact", "Played games", 0, 2, 0.1, "How much sticks, arms and legs get in each other’s way. 0 lets them pass through."),
            new Def("shotPower", "Shot speed", "Played games", 0.7, 1.3, 0.05, "How hard shots leave the stick."),
            new Def("bounce", "Lively boards", "Played games", 0, 2, 0.1, "How hard the puck comes off the boards and glass."),
            new Def("glide", "Puck slide", "Played games", 0.5, 2, 0.1, "How far a loose puck slides on the ice."),
            new Def("development", "Young player development", "Players", 0.5, 2, 0.05, "How fast young players grow toward their potential, during the season and over the summer."),
            new Def("performance", "Season performance", "Players", 0, 2, 0.05, "How much a strong or poor season moves a player’s development that summer. 0 turns it off."),
            new Def("aging", "Veteran decline", "Players", 0.5, 2, 0.05, "How fast players decline in their 30s."),
            new Def("coaching", "Skills coaching effect", "Players", 0, 2, 0.1, "How much skills and goalie coaches improve players during the season."),
            new Def("retirement", "Retirements", "Players", 0.5, 2, 0.05, "How likely veterans are to retire each summer."),
            new Def("surprises", "Breakouts and busts", "Players", 0, 3, 0.1, "How often a young player takes off or falls away over a summer. 0 means never."),
            new Def("draftDepth", "Draft class strength", "Players", 0.2, 3, 0.1, "How many future stars and regulars are in each draft class. Counts from the next class made."),
            new Def("scoutErrors", "Scouting errors", "Players", 0, 2, 0.1, "How far off scouts are about a player’s ceiling. 0 means they see it exactly."),
            new Def("trades", "AI trade activity", "League", 0, 3, 0.1, "How often AI teams trade with each other during the season. 0 means never."),
            new Def("tradeCalls", "Trade calls to managers", "League", 0, 3, 0.1, "How often AI teams call managers with an offer, on top of trade activity. 0 means never."),
            new Def("tradePrice", "Trade difficulty", "League", 0.8, 1.5, 0.05, "How much more than they give AI teams want back from a manager."),
            new Def("asking", "Contract demands", "League", 0.7, 1.3, 0.05, "How much players ask for when they re-sign or hit free agency."),
            new Def("capGrowth", "Salary-cap growth", "League", 0, 4, 0.1, "How fast the salary cap rises each summer: 1 is 2.5% a year, 0 keeps it where it is."),
            new Def("waiverClaims", "Waiver claims", "League", 0, 2, 0.1, "How keen AI teams are to claim players off waivers. 0 means they never do."),
        };

        public static double Get(League league, string key)
        {
            var v = league.Settings.Sim?.Or(key, 1) ?? 1;
            return double.IsNaN(v) || double.IsInfinity(v) ? 1 : v;
        }

        /// <summary>Values within their ranges, on their steps, and none that are 1 anyway.</summary>
        public static JsMap<double> Clean(JsMap<double> input)
        {
            var clean = new JsMap<double>();
            foreach (var def in All)
            {
                if (!input.TryGet(def.Key, out var v) || double.IsNaN(v) || double.IsInfinity(v)) continue;
                var c = Math.Min(def.Max, Math.Max(def.Min, Js.Round(v / def.Step) * def.Step));
                var r = Js.Round(c * 100) / 100;
                if (r != 1) clean[def.Key] = r;
            }
            return clean;
        }
    }
}
