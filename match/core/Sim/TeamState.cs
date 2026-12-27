using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HockeyGM.Match.Contract;

namespace HockeyGM.Match.Sim
{
    /// <summary>A position in the lines, in their order: forwards [LW, C, RW], then pairs [LD, RD].</summary>
    public enum LineSlot
    {
        LW,
        C,
        RW,
        LD,
        RD,
    }

    /// <summary>A penalty being served (or waiting to start behind two others).</summary>
    public sealed partial class Penalty
    {
        public int Player;
        public int TicksLeft;
        public int Minutes;
        /// <summary>Whether it puts the team a man short (fighting majors offset, so they don't).</summary>
        public bool Counts;
        public byte Infraction;

        public void Write(BinaryWriter w)
        {
            w.Write(Player);
            w.Write(TicksLeft);
            w.Write(Minutes);
            w.Write(Counts);
            w.Write(Infraction);
        }

        public static Penalty Read(BinaryReader r) => new Penalty
        {
            Player = r.ReadInt32(),
            TicksLeft = r.ReadInt32(),
            Minutes = r.ReadInt32(),
            Counts = r.ReadBoolean(),
            Infraction = r.ReadByte(),
        };
    }

    /// <summary>One team in the game: its units (as player indices) and running totals.</summary>
    public sealed partial class TeamState
    {
        public Side Side { get; }
        public TeamSetup Setup { get; }
        /// <summary>Player indices of this team's dressed players, in setup order.</summary>
        public int[] Players { get; }
        /// <summary>Who's in goal: the starter, until he's hurt or pulled for the backup.</summary>
        public int Goalie { get; internal set; }
        /// <summary>Even-strength forward lines [LW, C, RW] and defence pairs, as player indices.</summary>
        public int[][] ForwardLines { get; }
        public int[][] DefencePairs { get; }
        /// <summary>3-on-3 overtime units [F, F, D] and 4-on-4 units [F, F, D, D].</summary>
        public int[][] ThreeOnThree { get; }
        public int[][] FourOnFour { get; }
        /// <summary>Power-play units (5 skaters), penalty-kill units [F, F, D, D], the 4-on-3 and 3-man units.</summary>
        public int[][] PowerPlay { get; }
        public int[][] PenaltyKill { get; }
        public int[] PowerPlay4 { get; }
        public int[] PenaltyKill3 { get; }
        /// <summary>Who goes on for the goalie, best first.</summary>
        public int[] ExtraAttacker { get; }
        public int[] ShootoutOrder { get; }
        /// <summary>Which of <see cref="Players"/> are hurt, in this or before it took the game up: they don't play again.</summary>
        private readonly bool[] _hurt;
        /// <summary>Every skater, lines first: who fills in when a unit is short.</summary>
        public int[] Depth { get; }
        /// <summary>Share of even-strength time for each forward line and defence pair (from the usage tactics).</summary>
        public double[] ForwardShare { get; }
        public double[] DefenceShare { get; }

        private readonly Dictionary<int, LineSlot> _slots = new Dictionary<int, LineSlot>();

        /// <summary>The position this skater plays: his place on the first line or pair he's on, or his own if he's on none.</summary>
        public LineSlot SlotOf(PlayerState p) => _slots.TryGetValue(p.Index, out var s) ? s
            : p.Setup.Pos == "D" ? LineSlot.LD : p.Setup.Pos == "LW" ? LineSlot.LW : p.Setup.Pos == "RW" ? LineSlot.RW : LineSlot.C;

        // ---- Changes during the game ----
        public int Score;
        public int Shots;
        public int ShotAttempts;
        public int FaceoffWins;
        public int[] PeriodGoals;
        /// <summary>Which unit is on (index into the current strength's unit list) and for how long.</summary>
        public int ForwardUnit, DefenceUnit;
        public int ForwardShiftTicks, DefenceShiftTicks;
        /// <summary>How long the current forward and defence shifts are meant to run.</summary>
        public int ForwardShiftLength, DefenceShiftLength;
        /// <summary>Even-strength ticks each forward line and pair has played, for the usage shares.</summary>
        public int[] ForwardTime, DefenceTime;
        public int EvenTicks;
        /// <summary>Power-play or penalty-kill unit on, and its time.</summary>
        public int SpecialUnit, SpecialTicks;
        /// <summary>Penalties in the box, in the order they're served.</summary>
        public readonly List<Penalty> Box = new List<Penalty>();
        /// <summary>The goalie is off for an extra attacker: late in a game, or on a delayed penalty.</summary>
        public bool GoaliePulled;
        /// <summary>Iced the puck: no change at the next faceoff.</summary>
        public bool NoChange;
        public int Pim, PpGoals, PpOpps, Offsides, Icings, Penalties;

        public TeamState(Side side, TeamSetup setup, Func<string, int> indexOf, int regulationPeriods, List<string>? hurt = null)
        {
            Side = side;
            Setup = setup;
            Players = setup.Players.Select(p => indexOf(p.Id)).ToArray();
            _hurt = setup.Players.Select(p => hurt != null && hurt.Contains(p.Id)).ToArray();
            Goalie = indexOf(setup.StartingGoalie);
            int[][] Units(List<List<string>> units) => units.Where(u => u.Count > 0).Select(u => u.Select(indexOf).ToArray()).ToArray();
            ForwardLines = Units(setup.Lines.Forwards);
            DefencePairs = Units(setup.Lines.Defense);
            ThreeOnThree = Units(setup.Lines.ThreeOnThree);
            FourOnFour = Units(setup.Lines.FourOnFour);
            if (ForwardLines.Length == 0 || DefencePairs.Length == 0) throw new ArgumentException($"{setup.Abbr} has no forward lines or defence pairs");
            if (ThreeOnThree.Length == 0) ThreeOnThree = new[] { new[] { ForwardLines[0][1], ForwardLines[0][0], DefencePairs[0][0] } };
            if (FourOnFour.Length == 0) FourOnFour = new[] { new[] { ForwardLines[0][1], ForwardLines[0][0], DefencePairs[0][0], DefencePairs[0][1] } };
            PowerPlay = Units(setup.Lines.Pp).Where(u => u.Length == 5).ToArray();
            if (PowerPlay.Length == 0) PowerPlay = new[] { ForwardLines[0].Concat(DefencePairs[0]).ToArray() };
            PenaltyKill = Units(setup.Lines.Pk).Where(u => u.Length == 4).ToArray();
            if (PenaltyKill.Length == 0) PenaltyKill = FourOnFour;
            PowerPlay4 = setup.Lines.Pp4.Count == 4 ? setup.Lines.Pp4.Select(indexOf).ToArray() : FourOnFour[0];
            PenaltyKill3 = setup.Lines.Pk3.Count == 3 ? setup.Lines.Pk3.Select(indexOf).ToArray()
                : new[] { PenaltyKill[0][0], PenaltyKill[0][2], PenaltyKill[0][3] };
            var depth = ForwardLines.SelectMany(l => l).Concat(DefencePairs.SelectMany(l => l)).ToList();
            foreach (var p in setup.Players) if (!p.IsGoalie && !depth.Contains(indexOf(p.Id))) depth.Add(indexOf(p.Id));
            Depth = depth.Distinct().ToArray();
            var extra = setup.Lines.ExtraAttacker.Select(indexOf).ToList();
            foreach (var f in ForwardLines.SelectMany(l => l)) if (!extra.Contains(f)) extra.Add(f);
            ExtraAttacker = extra.ToArray();
            var order = setup.Lines.Shootout.Select(indexOf).ToList();
            foreach (var f in ForwardLines.SelectMany(l => l)) if (!order.Contains(f)) order.Add(f);
            ShootoutOrder = order.ToArray();
            foreach (var line in ForwardLines) for (var i = 0; i < line.Length && i < 3; i++) _slots.TryAdd(line[i], (LineSlot)i);
            foreach (var pair in DefencePairs) for (var i = 0; i < pair.Length && i < 2; i++) _slots.TryAdd(pair[i], LineSlot.LD + i);
            PeriodGoals = new int[regulationPeriods];
            ForwardShare = Shares(ForwardUsage(setup.Tactics.FUsage), ForwardLines.Length);
            DefenceShare = Shares(DefenceUsage(setup.Tactics.DUsage), DefencePairs.Length);
            ForwardTime = new int[ForwardLines.Length];
            DefenceTime = new int[DefencePairs.Length];
        }

        /// <summary>The usage tactics' shares of even-strength time, as the stat sim has them (sim-core systems.ts).</summary>
        public static double[] ForwardUsage(string usage) => usage switch
        {
            "top-heavy" => new[] { 0.34, 0.28, 0.22, 0.16 },
            "top6" => new[] { 0.31, 0.3, 0.22, 0.17 },
            "top9" => new[] { 0.28, 0.27, 0.26, 0.19 },
            "roll4" => new[] { 0.255, 0.25, 0.25, 0.245 },
            _ => new[] { 0.285, 0.275, 0.245, 0.195 },
        };

        public static double[] DefenceUsage(string usage) => usage switch
        {
            "top2" => new[] { 0.43, 0.32, 0.25 },
            "top4" => new[] { 0.39, 0.37, 0.24 },
            "roll3" => new[] { 0.34, 0.335, 0.325 },
            _ => new[] { 0.37, 0.34, 0.29 },
        };

        private static double[] Shares(double[] table, int units)
        {
            var s = new double[units];
            for (var i = 0; i < units; i++) s[i] = i < table.Length ? table[i] : table[table.Length - 1];
            var sum = s.Sum();
            for (var i = 0; i < units; i++) s[i] /= sum;
            return s;
        }

        /// <summary>Is this player serving (or waiting to serve) a penalty?</summary>
        public bool InBox(int player)
        {
            foreach (var b in Box) if (b.Player == player) return true;
            return false;
        }

        /// <summary>He can be sent on: not in the box, and not hurt.</summary>
        public bool CanPlay(int player) => !InBox(player) && !IsHurt(player);

        public bool IsHurt(int player)
        {
            var i = Array.IndexOf(Players, player);
            return i >= 0 && _hurt[i];
        }

        internal void SetHurt(int player) => _hurt[Array.IndexOf(Players, player)] = true;

        /// <summary>Penalties putting the team a man short right now: only the first two that count run at once.</summary>
        public int ShortBy
        {
            get
            {
                var n = 0;
                foreach (var b in Box) if (b.Counts && ++n == 2) break;
                return n;
            }
        }

        public void Write(BinaryWriter w)
        {
            foreach (var h in _hurt) w.Write(h);
            w.Write(Goalie);
            w.Write(Score);
            w.Write(Shots);
            w.Write(ShotAttempts);
            w.Write(FaceoffWins);
            foreach (var g in PeriodGoals) w.Write(g);
            w.Write(ForwardUnit);
            w.Write(DefenceUnit);
            w.Write(ForwardShiftTicks);
            w.Write(DefenceShiftTicks);
            w.Write(ForwardShiftLength);
            w.Write(DefenceShiftLength);
            foreach (var x in ForwardTime) w.Write(x);
            foreach (var x in DefenceTime) w.Write(x);
            w.Write(EvenTicks);
            w.Write(SpecialUnit);
            w.Write(SpecialTicks);
            w.Write(Box.Count);
            foreach (var b in Box) b.Write(w);
            w.Write(GoaliePulled);
            w.Write(NoChange);
            w.Write(Pim);
            w.Write(PpGoals);
            w.Write(PpOpps);
            w.Write(Offsides);
            w.Write(Icings);
            w.Write(Penalties);
        }

        public void Read(BinaryReader r)
        {
            for (var i = 0; i < _hurt.Length; i++) _hurt[i] = r.ReadBoolean();
            Goalie = r.ReadInt32();
            Score = r.ReadInt32();
            Shots = r.ReadInt32();
            ShotAttempts = r.ReadInt32();
            FaceoffWins = r.ReadInt32();
            for (var i = 0; i < PeriodGoals.Length; i++) PeriodGoals[i] = r.ReadInt32();
            ForwardUnit = r.ReadInt32();
            DefenceUnit = r.ReadInt32();
            ForwardShiftTicks = r.ReadInt32();
            DefenceShiftTicks = r.ReadInt32();
            ForwardShiftLength = r.ReadInt32();
            DefenceShiftLength = r.ReadInt32();
            for (var i = 0; i < ForwardTime.Length; i++) ForwardTime[i] = r.ReadInt32();
            for (var i = 0; i < DefenceTime.Length; i++) DefenceTime[i] = r.ReadInt32();
            EvenTicks = r.ReadInt32();
            SpecialUnit = r.ReadInt32();
            SpecialTicks = r.ReadInt32();
            Box.Clear();
            var n = r.ReadInt32();
            for (var i = 0; i < n; i++) Box.Add(Penalty.Read(r));
            GoaliePulled = r.ReadBoolean();
            NoChange = r.ReadBoolean();
            Pim = r.ReadInt32();
            PpGoals = r.ReadInt32();
            PpOpps = r.ReadInt32();
            Offsides = r.ReadInt32();
            Icings = r.ReadInt32();
            Penalties = r.ReadInt32();
        }
    }
}
