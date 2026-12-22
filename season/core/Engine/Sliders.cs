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
            new Def("injuryLength", "Injury length", "Injuries", 0.25, 2, 0.05, "How long injured players are out."),
            new Def("scoring", "Scoring", "Game play", 0.7, 1.3, 0.05, "Shooting percentages: more or fewer goals on the same shots."),
            new Def("penalties", "Penalties", "Game play", 0.25, 2, 0.05, "Minor penalties called per game (and so power plays)."),
            new Def("fights", "Fighting", "Game play", 0, 3, 0.1, "How often fights break out. 0 means none."),
            new Def("homeIce", "Home-ice advantage", "Game play", 0, 2, 0.1, "How much playing at home helps. 0 means none."),
            new Def("randomness", "Night-to-night randomness", "Game play", 0.25, 2, 0.05, "How much players’ form swings from game to game: higher means more upsets."),
            new Def("development", "Young player development", "Players", 0.5, 2, 0.05, "How fast young players grow toward their potential, during the season and over the summer."),
            new Def("performance", "Season performance", "Players", 0, 2, 0.05, "How much a strong or poor season moves a player’s development that summer. 0 turns it off."),
            new Def("aging", "Veteran decline", "Players", 0.5, 2, 0.05, "How fast players decline in their 30s."),
            new Def("coaching", "Skills coaching effect", "Players", 0, 2, 0.1, "How much skills and goalie coaches improve players during the season."),
            new Def("retirement", "Retirements", "Players", 0.5, 2, 0.05, "How likely veterans are to retire each summer."),
            new Def("trades", "AI trade activity", "League", 0, 3, 0.1, "How often AI teams trade with each other during the season. 0 means never."),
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
