using System;
using HockeyGM.Match.Contract;

namespace HockeyGM.Match.Sim
{
    /// <summary>Which of a team's skaters get a person's sharp steering.</summary>
    public enum SharpMen
    {
        Nobody,
        /// <summary>The man going at the puck carrier.</summary>
        OnThePuck,
        /// <summary>Everyone, while the other team has the puck.</summary>
        Defending,
    }

    /// <summary>
    /// How well a team thinks (stage 12): how soon it reacts, how often it rethinks, how noisy its
    /// choices are, how fast it doubles a man who holds the puck, and how far its goalie reads a pass.
    /// Never abilities: skating, shots, passes and saves are the players' ratings at every level.
    ///
    /// Pro is the level the calibration is done at. It's what both teams play at in a game with no
    /// person in it unless its setup says otherwise, and what a person's own teammates play at in every game.
    /// </summary>
    public sealed class Difficulty
    {
        public string Name { get; private set; } = "pro";
        /// <summary>Times the time before a stick goes after a pass, and before a defender answers a shot being wound up.</summary>
        public double Reaction { get; private set; } = 0.7;
        /// <summary>
        /// Times the ticks between the team's decisions: who goes where. Not a defender's checks: trying
        /// one more often only takes him out of the play, which made the top level easier.
        /// </summary>
        public double Rethink { get; private set; } = 0.8;
        /// <summary>Times how long a man has the puck before he looks up and does something with it, and how long between one look and the next: how soon he sees an open man or an open shot.</summary>
        public double Snap { get; private set; } = 0.7;
        /// <summary>How well a team sees its way to the net and closes the other's (0 to 1): a rookie misses half the lanes he has, and nobody steps into the ones he gives up.</summary>
        public double Nose { get; private set; } = 1;
        /// <summary>Times how hard he passes it for the distance (never harder than he can): how a good team snaps it around.</summary>
        public double Zip { get; private set; } = 1.1;
        /// <summary>Times the randomness in the carrier's pick among his best options.</summary>
        public double Noise { get; private set; } = 1;
        /// <summary>A second man goes to a carrier who has held the puck this long (seconds).</summary>
        public double DoubleAfter { get; private set; } = 4;
        /// <summary>Times how far ahead of a pass the goalie plays.</summary>
        public double GoalieRead { get; private set; } = 1;
        /// <summary>Times how long what he sees takes to reach him. Only a slider changes it.</summary>
        public double GoalieLag { get; private set; } = 1;
        /// <summary>Times how far off the moment its centre goes for a faceoff.</summary>
        public double DrawTiming { get; private set; } = 1;
        /// <summary>How often its centre goes with his favourite draw: he's easier to read the higher it is (a third is never).</summary>
        public double DrawHabit { get; private set; } = 0.5;
        /// <summary>
        /// Who cuts and stops as sharply as a person's skater does (<see cref="IntentButtons.Direct"/>): it's
        /// his steering they get, no better. The rest leave him the edge.
        /// </summary>
        public SharpMen Sharp { get; private set; } = SharpMen.OnThePuck;

        public static readonly Difficulty Rookie = new Difficulty { Name = "rookie", Reaction = 1.8, Rethink = 1.8, Sharp = SharpMen.Nobody, Snap = 1.8, Zip = 1, Nose = 0.1, Noise = 7, DoubleAfter = 8, GoalieRead = 0.4, DrawTiming = 1.6, DrawHabit = 0.7 };
        public static readonly Difficulty Pro = new Difficulty();
        public static readonly Difficulty AllStar = new Difficulty { Name = "allstar", Reaction = 0.45, Rethink = 0.7, Snap = 0.45, Zip = 1.2, Noise = 0.5, DoubleAfter = 3, GoalieRead = 1.2, DrawTiming = 0.8, DrawHabit = 0.42, Sharp = SharpMen.Defending };
        public static readonly Difficulty Superstar = new Difficulty { Name = "superstar", Reaction = 0.2, Rethink = 0.55, Snap = 0.2, Zip = 1.35, Noise = 0.15, DoubleAfter = 2, GoalieRead = 1.5, DrawTiming = 0.62, DrawHabit = 0.36, Sharp = SharpMen.Defending };
        public static readonly Difficulty[] All = { Rookie, Pro, AllStar, Superstar };

        public static Difficulty Named(string name)
        {
            foreach (var d in All) if (d.Name == name) return d;
            throw new ArgumentException($"No such difficulty: {name}");
        }

        /// <summary>
        /// The level a side plays at: the setup's for the team against a person, pro for his own. With people on both
        /// sides, or nobody on either, both play at the setup's, so neither gets better teammates.
        /// </summary>
        public static Difficulty For(MatchSetup setup, Side side)
        {
            var other = side == Side.Home ? Side.Away : Side.Home;
            var (mine, his) = (HasPerson(setup, side), HasPerson(setup, other));
            var level = his || !mine ? Named(setup.Difficulty) : Pro;
            // The sliders are between a person and the computer: with people on both sides, or nobody, there's nothing to tip.
            if (mine == his) return level;
            var s = setup.Rules.Sliders;
            return his ? level.Tuned(s.Opponents ?? 1, s.OpponentGoalie ?? 1) : level.Tuned(s.Teammates ?? 1, s.Teammates ?? 1);
        }

        /// <summary>This level with its skaters this much quicker to react and think, and its goalie this much better at reading the play (0.5 to 2 each).</summary>
        public Difficulty Tuned(double skaters, double goalie)
        {
            (skaters, goalie) = (Math.Max(0.5, Math.Min(2, skaters)), Math.Max(0.5, Math.Min(2, goalie)));
            if (skaters == 1 && goalie == 1) return this;
            var d = (Difficulty)MemberwiseClone();
            (d.Reaction, d.Noise, d.DoubleAfter, d.DrawTiming) = (Reaction / skaters, Noise / skaters, DoubleAfter / skaters, DrawTiming / skaters);
            d.Snap = Snap / skaters;
            d.Rethink = Rethink * (0.5 + 0.5 / skaters); // (thinking all the time makes a team dither)
            (d.GoalieRead, d.GoalieLag) = (GoalieRead * goalie, GoalieLag / goalie);
            return d;
        }

        /// <summary>Somebody plays this side: by the list of people if there is one, else by the controlled side.</summary>
        public static bool HasPerson(MatchSetup setup, Side side)
        {
            var name = side == Side.Home ? "home" : "away";
            if (setup.People == null || setup.People.Count == 0) return setup.ControlledSide == name;
            foreach (var p in setup.People) if (p.Side == name) return true;
            return false;
        }

        /// <summary>A number of ticks with the puck on his stick, at how quick this level is with it, at least one.</summary>
        public int Quick(double ticks) => Math.Max(1, (int)Math.Round(ticks * Snap));

        /// <summary>A number of ticks at this level's rethink rate, at least one.</summary>
        public int Ticks(double ticks) => Math.Max(1, (int)Math.Round(ticks * Rethink));
    }
}
