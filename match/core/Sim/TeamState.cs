using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HockeyGM.Match.Contract;

namespace HockeyGM.Match.Sim
{
    /// <summary>One team in the game: its units (as player indices) and running totals.</summary>
    public sealed class TeamState
    {
        public Side Side { get; }
        public TeamSetup Setup { get; }
        /// <summary>Player indices of this team's dressed players, in setup order.</summary>
        public int[] Players { get; }
        public int Goalie { get; }
        /// <summary>Even-strength forward lines [LW, C, RW] and defence pairs, as player indices.</summary>
        public int[][] ForwardLines { get; }
        public int[][] DefencePairs { get; }
        /// <summary>3-on-3 overtime units [F, F, D] and 4-on-4 units [F, F, D, D].</summary>
        public int[][] ThreeOnThree { get; }
        public int[][] FourOnFour { get; }
        public int[] ShootoutOrder { get; }

        // ---- Changes during the game ----
        public int Score;
        public int Shots;
        public int ShotAttempts;
        public int FaceoffWins;
        public int[] PeriodGoals;
        /// <summary>Which unit is on (index into the current strength's unit list) and for how long.</summary>
        public int ForwardUnit, DefenceUnit;
        public int ForwardShiftTicks, DefenceShiftTicks;

        public TeamState(Side side, TeamSetup setup, Func<string, int> indexOf, int regulationPeriods)
        {
            Side = side;
            Setup = setup;
            Players = setup.Players.Select(p => indexOf(p.Id)).ToArray();
            Goalie = indexOf(setup.StartingGoalie);
            int[][] Units(List<List<string>> units) => units.Where(u => u.Count > 0).Select(u => u.Select(indexOf).ToArray()).ToArray();
            ForwardLines = Units(setup.Lines.Forwards);
            DefencePairs = Units(setup.Lines.Defense);
            ThreeOnThree = Units(setup.Lines.ThreeOnThree);
            FourOnFour = Units(setup.Lines.FourOnFour);
            if (ForwardLines.Length == 0 || DefencePairs.Length == 0) throw new ArgumentException($"{setup.Abbr} has no forward lines or defence pairs");
            if (ThreeOnThree.Length == 0) ThreeOnThree = new[] { new[] { ForwardLines[0][1], ForwardLines[0][0], DefencePairs[0][0] } };
            if (FourOnFour.Length == 0) FourOnFour = new[] { new[] { ForwardLines[0][1], ForwardLines[0][0], DefencePairs[0][0], DefencePairs[0][1] } };
            var order = setup.Lines.Shootout.Select(indexOf).ToList();
            foreach (var f in ForwardLines.SelectMany(l => l)) if (!order.Contains(f)) order.Add(f);
            ShootoutOrder = order.ToArray();
            PeriodGoals = new int[regulationPeriods];
        }

        public void Write(BinaryWriter w)
        {
            w.Write(Score);
            w.Write(Shots);
            w.Write(ShotAttempts);
            w.Write(FaceoffWins);
            foreach (var g in PeriodGoals) w.Write(g);
            w.Write(ForwardUnit);
            w.Write(DefenceUnit);
            w.Write(ForwardShiftTicks);
            w.Write(DefenceShiftTicks);
        }

        public void Read(BinaryReader r)
        {
            Score = r.ReadInt32();
            Shots = r.ReadInt32();
            ShotAttempts = r.ReadInt32();
            FaceoffWins = r.ReadInt32();
            for (var i = 0; i < PeriodGoals.Length; i++) PeriodGoals[i] = r.ReadInt32();
            ForwardUnit = r.ReadInt32();
            DefenceUnit = r.ReadInt32();
            ForwardShiftTicks = r.ReadInt32();
            DefenceShiftTicks = r.ReadInt32();
        }
    }
}
