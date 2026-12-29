using System;
using HockeyGM.Match.Contract;

namespace HockeyGM.Match.Sim
{
    /// <summary>Everything a skater can do with the stick or body, each with timed phases.</summary>
    public enum ActionKind : byte
    {
        None = 0,
        WristShot = 1,
        SnapShot = 2,
        SlapShot = 3,
        /// <summary>A slap or snap swing at a puck arriving on the blade, without settling it first.</summary>
        OneTimer = 4,
        Backhand = 5,
        ForehandPass = 6,
        BackhandPass = 7,
        /// <summary>A pass lifted over sticks, landing flat.</summary>
        SaucerPass = 8,
        /// <summary>Shoot it deep: hard and high, off the glass or around the boards.</summary>
        Dump = 9,
        /// <summary>A short lob past a defender or off the boards.</summary>
        Chip = 10,
        PokeCheck = 11,
        StickLift = 12,
        BodyCheck = 13,
        /// <summary>Drop down in the shooting lane.</summary>
        ShotBlock = 14,
        /// <summary>Nothing he does with his stick: he's calling something (<see cref="Sim.Call"/>). The match takes it out before anybody moves.</summary>
        Call = 15,
        // Four a career's skills give him (Match.Moves.cs).
        /// <summary>A slap shot, all but the shot: the goalie plays it like one, and it's for a stick beside the net.</summary>
        SlapPass = 16,
        /// <summary>Braced into the man coming to hit him.</summary>
        ReverseHit = 17,
        /// <summary>Rolling off a man who's come at him from the side, with the puck.</summary>
        Spin = 18,
        /// <summary>A shot with one hand on the stick, the other arm holding a man off.</summary>
        OneHand = 19,
        /// <summary>Flipped up over everybody to come down flat ahead of them, and skid on from there: soft hands' way of getting it deep, or out.</summary>
        FlipDump = 20,
        /// <summary>A fight's two punches (<see cref="Match"/>, Match.Fight.cs): over the top, and from underneath. Nothing outside one.</summary>
        Overhand = 21,
        Uppercut = 22,
    }

    public enum ActionPhase : byte
    {
        Windup = 0,
        /// <summary>The puck leaves the stick, or the poke / lift / hit / block is live.</summary>
        Release = 1,
        Recovery = 2,
    }

    /// <summary>
    /// Timing and power of each action. Windup, release and recovery are in ticks, so Unity's
    /// animations can be cut to line up with them and the AI can read a windup and react.
    /// </summary>
    public sealed class ActionSpec
    {
        public ActionKind Kind { get; }
        public int Windup { get; }
        public int Release { get; }
        public int Recovery { get; }
        /// <summary>Needs the puck on the stick to start (one-timers swing at a loose puck instead).</summary>
        public bool NeedsPuck { get; }
        /// <summary>Puck speed range in m/s, low rating to high (passes, dumps and chips are also scaled by the aim's length).</summary>
        public double MinSpeed { get; }
        public double MaxSpeed { get; }
        /// <summary>Launch angle at full loft, radians, and the least a lofted action uses.</summary>
        public double MaxLift { get; }
        public double MinLift { get; }
        /// <summary>Aim error (radians, one standard-ish deviation) for the worst rating; the best gets a fifth of it.</summary>
        public double Spread { get; }
        public bool IsShot { get; }
        public bool IsPass { get; }

        public int Total => Windup + Release + Recovery;

        /// <summary>The swing itself, in ticks: with the puck already drawn back, this much of the windup is still to come.</summary>
        public int Swing => Kind == ActionKind.SlapShot || Kind == ActionKind.SlapPass ? SlapSwing : 4;
        private const int SlapSwing = 8;

        /// <summary>Ticks from the start of this action to the puck leaving, with the puck drawn back for that long already.</summary>
        public int Until(int drawback) => !DrawnBack ? Windup : Swing == SlapSwing && drawback >= SlapFrom ? Swing : Math.Max(Swing, Windup - drawback);

        /// <summary>
        /// A slap shot wound up by hand: drawn back this many ticks the stick is up and pushing forward only brings it down; by the second it's
        /// as high as it goes. In between he gets less into it, down to <see cref="ShortSlap"/> of the speed.
        /// </summary>
        public const int SlapFrom = 8, SlapFull = 24;
        public const double ShortSlap = 0.80;

        /// <summary>How far up the stick is after being drawn back this long, 0 to 1.</summary>
        public static double Wound(int drawback) => Math.Max(0, Math.Min(1, drawback / (double)SlapFull));

        /// <summary>The share of its speed a slap shot has, by how far it was wound up. One not wound up by hand has its whole windup to come.</summary>
        public static double SlapPower(int drawback) => drawback <= 0 ? 1 : ShortSlap + (1 - ShortSlap) * Math.Max(0, Math.Min(1, (drawback - SlapFrom) / (double)(SlapFull - SlapFrom)));

        /// <summary>It starts from a puck drawn back, if it has been.</summary>
        public bool DrawnBack => NeedsPuck && (IsShot || Kind == ActionKind.SlapPass);

        private ActionSpec(ActionKind kind, int windup, int release, int recovery, bool needsPuck = false, double minSpeed = 0, double maxSpeed = 0,
            double maxLift = 0, double minLift = 0, double spread = 0, bool shot = false, bool pass = false)
        {
            Kind = kind;
            Windup = windup;
            Release = release;
            Recovery = recovery;
            NeedsPuck = needsPuck;
            MinSpeed = minSpeed;
            MaxSpeed = maxSpeed;
            MaxLift = maxLift;
            MinLift = minLift;
            Spread = spread;
            IsShot = shot;
            IsPass = pass;
        }

        private const double Mph = 0.44704;

        private static readonly ActionSpec[] Table =
        {
            new ActionSpec(ActionKind.None, 0, 0, 0),
            // Shots: what NHL ones do in games, not in a skills contest: wrist about 58-78 mph, slap 78-102.
            new ActionSpec(ActionKind.WristShot, 12, 2, 12, needsPuck: true, minSpeed: 58 * Mph, maxSpeed: 78 * Mph, maxLift: 0.45, spread: 0.13, shot: true),
            new ActionSpec(ActionKind.SnapShot, 8, 2, 14, needsPuck: true, minSpeed: 62 * Mph, maxSpeed: 83 * Mph, maxLift: 0.40, spread: 0.15, shot: true),
            new ActionSpec(ActionKind.SlapShot, 30, 2, 24, needsPuck: true, minSpeed: 78 * Mph, maxSpeed: 102 * Mph, maxLift: 0.35, spread: 0.19, shot: true),
            new ActionSpec(ActionKind.OneTimer, 6, 8, 18, needsPuck: false, minSpeed: 70 * Mph, maxSpeed: 95 * Mph, maxLift: 0.35, spread: 0.29, shot: true),
            new ActionSpec(ActionKind.Backhand, 14, 2, 14, needsPuck: true, minSpeed: 42 * Mph, maxSpeed: 58 * Mph, maxLift: 0.50, spread: 0.18, shot: true),
            // Passes: speed from the aim's length, capped by passing.
            new ActionSpec(ActionKind.ForehandPass, 8, 2, 10, needsPuck: true, minSpeed: 6, maxSpeed: 28, maxLift: 0.10, spread: 0.08, pass: true),
            new ActionSpec(ActionKind.BackhandPass, 12, 2, 12, needsPuck: true, minSpeed: 5, maxSpeed: 20, maxLift: 0.10, spread: 0.12, pass: true),
            new ActionSpec(ActionKind.SaucerPass, 12, 2, 12, needsPuck: true, minSpeed: 6, maxSpeed: 22, maxLift: 0.35, minLift: 0.12, spread: 0.10, pass: true),
            new ActionSpec(ActionKind.Dump, 10, 2, 12, needsPuck: true, minSpeed: 14, maxSpeed: 30, maxLift: 0.60, minLift: 0.15, spread: 0.15),
            new ActionSpec(ActionKind.Chip, 6, 2, 8, needsPuck: true, minSpeed: 5, maxSpeed: 14, maxLift: 0.80, minLift: 0.35, spread: 0.15),
            // Defence: release is the time the poke / lift / hit / block is live.
            new ActionSpec(ActionKind.PokeCheck, 6, 6, 18),
            new ActionSpec(ActionKind.StickLift, 6, 4, 14),
            new ActionSpec(ActionKind.BodyCheck, 10, 10, 20),
            new ActionSpec(ActionKind.ShotBlock, 12, 60, 30),
            new ActionSpec(ActionKind.Call, 0, 0, 0),
            new ActionSpec(ActionKind.SlapPass, 30, 2, 24, needsPuck: true, minSpeed: 14, maxSpeed: 32, maxLift: 0.05, spread: 0.08, pass: true),
            new ActionSpec(ActionKind.ReverseHit, 3, 24, 14),
            new ActionSpec(ActionKind.Spin, 0, 28, 6),
            new ActionSpec(ActionKind.OneHand, 9, 2, 12, needsPuck: true, minSpeed: 46 * Mph, maxSpeed: 63 * Mph, maxLift: 0.42, spread: 0.16, shot: true),
            new ActionSpec(ActionKind.FlipDump, 10, 2, 14, needsPuck: true, minSpeed: 8, maxSpeed: 20, maxLift: 1.15, minLift: 0.60, spread: 0.09),
            new ActionSpec(ActionKind.Overhand, 0, 0, 0),
            new ActionSpec(ActionKind.Uppercut, 0, 0, 0),
        };

        public static ActionSpec Of(ActionKind kind) => (int)kind < Table.Length ? Table[(int)kind] : Table[0];

        /// <summary>0..1 from a 40..99 rating.</summary>
        public static double Scale(double rating) => Math.Max(0, Math.Min(1, (rating - 40) / 59));

        /// <summary>
        /// The puck's speed off the stick for a shot, from the shooter's ratings and energy. Slap
        /// shots and one-timers get some of their power from strength (checking). Always inside
        /// [MinSpeed, MaxSpeed].
        /// </summary>
        public double ShotSpeed(SkaterRatings? r, double energy)
        {
            var shooting = r?.Shooting ?? 50;
            var power = Kind == ActionKind.SlapShot || Kind == ActionKind.OneTimer ? 0.8 * shooting + 0.2 * (r?.Checking ?? 50) : shooting;
            var tired = 0.92 + 0.08 * Math.Max(0, Math.Min(100, energy)) / 100;
            return MinSpeed + (MaxSpeed - MinSpeed) * Scale(power) * tired;
        }

        /// <summary>Pass, dump and chip speed: the aim's length (0..1) times what passing allows.</summary>
        public double PassSpeed(SkaterRatings? r, double power)
        {
            var top = MinSpeed + (MaxSpeed - MinSpeed) * (0.6 + 0.4 * Scale(r?.Passing ?? 50));
            return MinSpeed + (top - MinSpeed) * Math.Max(0, Math.Min(1, power));
        }

        /// <summary>Aim error scale (radians) for this rating: the full spread at 40, a fifth of it at 99.</summary>
        public double Error(double rating) => Spread * (1 - 0.8 * Scale(rating));
    }
}
