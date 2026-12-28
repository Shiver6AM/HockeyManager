using System;
using System.IO;
using HockeyGM.Match.Contract;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Physics;

namespace HockeyGM.Match.Sim
{
    /// <summary>One dressed player: fixed facts from the setup, plus everything that changes during the game.</summary>
    public sealed partial class PlayerState
    {
        // ---- Fixed for the game ----
        public int Index { get; }
        public Side Side { get; }
        public PlayerSetup Setup { get; }
        public bool IsGoalie { get; }
        /// <summary>Body radius on the ice (metres).</summary>
        public double Radius { get; }
        /// <summary>Kilograms, body plus equipment.</summary>
        public double Mass { get; }
        /// <summary>Stick reach from the body centre (metres) and the blade side (+1 left shot, -1 right).</summary>
        public double Reach => _reach + (Feats.StickAs == 3 ? Match.LongerStick : 0);
        private readonly double _reach;
        public int Hand { get; }
        /// <summary>Body height (metres), for the puck hitting him.</summary>
        public double BodyHeight { get; }
        public SkatingLimits Skating { get; }

        // ---- Changes every tick ----
        public Vec2 Position;
        public Vec2 Velocity;
        /// <summary>Direction the body faces, radians.</summary>
        public double Facing;
        public bool OnIce;
        /// <summary>0..100; fatigue lowers speed.</summary>
        public double Energy;
        public SkaterIntent Intent;
        /// <summary>Stick blade on the ice.</summary>
        public Vec2 Blade;
        /// <summary>The blade's velocity relative to the body (his hands), m/s.</summary>
        public Vec2 BladeVelocity;
        /// <summary>Handling the puck: how far through the side-to-side he is (radians), and how wide it is (metres).</summary>
        public double Cradle, CradleWidth;
        /// <summary>
        /// Ticks the puck has been drawn back on the blade (the skill stick pulled back, or the shoot
        /// button held): a shot taken now skips that much of its windup.
        /// </summary>
        public int Drawback;
        /// <summary>Ticks left in which a stroke forward still counts the drawback.</summary>
        public int DrawbackGrace;
        /// <summary>The action under way, its phase and ticks into that phase.</summary>
        public ActionKind Action;
        public ActionPhase ActionPhase;
        public int ActionTicks;
        /// <summary>Aim and loft taken when the action started.</summary>
        public Vec2 ActionAim;
        public double ActionLoft;
        /// <summary>A defensive action has already landed (one poke, lift or hit per action).</summary>
        public bool ActionLanded;
        /// <summary>The action request seen last tick: actions start on a change.</summary>
        public ActionKind LastRequest;
        /// <summary>Knocked down: no skating or stick until this runs out.</summary>
        public int DownTicks;
        /// <summary>Knocked off balance: slow, and no use with his stick, until this runs out.</summary>
        public int StumbleTicks;
        /// <summary>The last knock he took.</summary>
        public Knock Knock;
        /// <summary>How rocked he is from the last bump or two, 0 (steady) to 1: slower off the mark, easier to knock over and wilder with his shot.</summary>
        public double Rocked;
        /// <summary>How much his hands still feel a knock on his stick, 0 to 1: wilder with it, and slower to a puck.</summary>
        public double Jarred;
        /// <summary>Ticks before his stick, and his legs, can be caught again.</summary>
        public int StickWait, LegWait;
        /// <summary>How fast he went into the boards this tick, m/s, or 0.</summary>
        public double WallHit;
        /// <summary>Stick lifted: can't touch the puck until this runs out.</summary>
        public int LiftedTicks;
        /// <summary>The tick he last had the puck on his stick: a man who has only just let it go can still be hit.</summary>
        public int HadIt = -100000;
        /// <summary>Who has him pinned on the boards, or -1; for how long, how long the puck has been gone from him, and how near he is to free (1).</summary>
        public int PinnedBy = -1, PinTicks, PinLost;
        public double PinFree;
        /// <summary>Ticks before he can be pinned, or pin anybody, again.</summary>
        public int PinWait;
        /// <summary>How far his second hand is off the stick, 0 (both on it) to <see cref="Grip.HandTicks"/>, and how long he has wanted it off.</summary>
        public int HandOff, GripWait;
        /// <summary>Ticks before he can sweep at the carrier's puck again.</summary>
        public int SweepWait;
        /// <summary>His hand is up at a puck in the air for this many more ticks, and he can't try for another for this many.</summary>
        public int GloveTicks, GloveWait;
        /// <summary>Fights he has been in, the men he has said no to or who have said it to him (by index), and how long he has been holding the button that asks (-1: since before the whistle).</summary>
        public int Fights;
        public ulong SaidNo;
        public int CallTicks;
        /// <summary>Goalies: where he believes the puck is (it lags the puck by his reaction time).</summary>
        public Vec2 Track;
        /// <summary>Goalies: out of the crease to play a puck behind the net (stage 10).</summary>
        public bool GoalieOut;
        /// <summary>Goalies: his stance, hands and edges.</summary>
        public GoalieBody Keeper;
        /// <summary>Heading to the bench for a change on the fly (stage 7). The AI skates him there; the bench swaps him at the door.</summary>
        public bool Changing;
        public int ChangeTicks;

        // ---- Game stats ----
        public int Goals, Assists, PlusMinus, ShotsOnGoal, Attempts, FaceoffsWon, FaceoffsLost, Hits, Blocks;
        public int IceTicks;
        /// <summary>Times he came onto the ice (shifts), and penalty minutes and special-teams points (stage 7).</summary>
        public int Shifts, Pim, Ppg, Ppa, Shg;
        public int ShotsAgainst, GoalsAgainst;

        public PlayerState(int index, Side side, PlayerSetup setup, bool backToBack)
        {
            Index = index;
            Side = side;
            Setup = setup;
            IsGoalie = setup.Pos == "G";
            // Shoulder width plus pads, a little more for bigger bodies.
            Radius = 0.35 + Math.Max(0, setup.WeightLb - 180) * 0.0008;
            Mass = (setup.WeightLb > 0 ? setup.WeightLb : 200) * 0.4536 + (IsGoalie ? 20 : 9);
            _reach = Stick.Reach(setup);
            Hand = Stick.Hand(setup);
            BodyHeight = (setup.HeightIn > 0 ? setup.HeightIn : 73) * 0.0254 + 0.08;
            Skating = new SkatingLimits(setup);
            Energy = backToBack ? 90 : 100;
            Has = SkillSet.Of(setup);
            Keeper.Reset();
        }

        public string Id => Setup.Id;

        /// <summary>Everything that changes, for snapshots. Fixed facts aren't written.</summary>
        public void Write(BinaryWriter w)
        {
            w.Write(Position.X);
            w.Write(Position.Y);
            w.Write(Velocity.X);
            w.Write(Velocity.Y);
            w.Write(Facing);
            w.Write(OnIce);
            w.Write(Energy);
            Intent.Write(w);
            w.Write(Blade.X);
            w.Write(Blade.Y);
            w.Write(BladeVelocity.X);
            w.Write(BladeVelocity.Y);
            w.Write(Cradle);
            w.Write(CradleWidth);
            w.Write(Drawback);
            w.Write(DrawbackGrace);
            w.Write((byte)Action);
            w.Write((byte)ActionPhase);
            w.Write(ActionTicks);
            w.Write(ActionAim.X);
            w.Write(ActionAim.Y);
            w.Write(ActionLoft);
            w.Write(ActionLanded);
            w.Write((byte)LastRequest);
            w.Write(DownTicks);
            w.Write(StumbleTicks);
            Knock.Write(w);
            w.Write(Rocked);
            w.Write(WallHit);
            w.Write(Jarred);
            w.Write(StickWait);
            w.Write(LegWait);
            w.Write(LiftedTicks);
            w.Write(HadIt);
            w.Write(PinnedBy);
            w.Write(PinTicks);
            w.Write(PinLost);
            w.Write(PinFree);
            w.Write(PinWait);
            w.Write(HandOff);
            w.Write(GripWait);
            w.Write(SweepWait);
            w.Write(GloveTicks);
            w.Write(GloveWait);
            w.Write(Fights);
            w.Write(SaidNo);
            w.Write(CallTicks);
            w.Write(Track.X);
            w.Write(Track.Y);
            w.Write(GoalieOut);
            if (IsGoalie) Keeper.Write(w);
            w.Write(Changing);
            w.Write(ChangeTicks);
            w.Write(Shifts);
            w.Write(Pim);
            w.Write(Ppg);
            w.Write(Ppa);
            w.Write(Shg);
            w.Write(Goals);
            w.Write(Assists);
            w.Write(PlusMinus);
            w.Write(ShotsOnGoal);
            w.Write(Attempts);
            w.Write(FaceoffsWon);
            w.Write(FaceoffsLost);
            w.Write(Hits);
            w.Write(Blocks);
            w.Write(IceTicks);
            w.Write(ShotsAgainst);
            w.Write(GoalsAgainst);
            if (Has != null) Feats.Write(w);
        }

        public void Read(BinaryReader r)
        {
            Position = new Vec2(r.ReadDouble(), r.ReadDouble());
            Velocity = new Vec2(r.ReadDouble(), r.ReadDouble());
            Facing = r.ReadDouble();
            OnIce = r.ReadBoolean();
            Energy = r.ReadDouble();
            Intent = SkaterIntent.Read(r);
            Blade = new Vec2(r.ReadDouble(), r.ReadDouble());
            BladeVelocity = new Vec2(r.ReadDouble(), r.ReadDouble());
            Cradle = r.ReadDouble();
            CradleWidth = r.ReadDouble();
            Drawback = r.ReadInt32();
            DrawbackGrace = r.ReadInt32();
            Action = (ActionKind)r.ReadByte();
            ActionPhase = (ActionPhase)r.ReadByte();
            ActionTicks = r.ReadInt32();
            ActionAim = new Vec2(r.ReadDouble(), r.ReadDouble());
            ActionLoft = r.ReadDouble();
            ActionLanded = r.ReadBoolean();
            LastRequest = (ActionKind)r.ReadByte();
            DownTicks = r.ReadInt32();
            StumbleTicks = r.ReadInt32();
            Knock = Knock.Read(r);
            Rocked = r.ReadDouble();
            WallHit = r.ReadDouble();
            Jarred = r.ReadDouble();
            StickWait = r.ReadInt32();
            LegWait = r.ReadInt32();
            LiftedTicks = r.ReadInt32();
            HadIt = r.ReadInt32();
            PinnedBy = r.ReadInt32();
            PinTicks = r.ReadInt32();
            PinLost = r.ReadInt32();
            PinFree = r.ReadDouble();
            PinWait = r.ReadInt32();
            HandOff = r.ReadInt32();
            GripWait = r.ReadInt32();
            SweepWait = r.ReadInt32();
            GloveTicks = r.ReadInt32();
            GloveWait = r.ReadInt32();
            Fights = r.ReadInt32();
            SaidNo = r.ReadUInt64();
            CallTicks = r.ReadInt32();
            Track = new Vec2(r.ReadDouble(), r.ReadDouble());
            GoalieOut = r.ReadBoolean();
            if (IsGoalie) Keeper = GoalieBody.Read(r);
            Changing = r.ReadBoolean();
            ChangeTicks = r.ReadInt32();
            Shifts = r.ReadInt32();
            Pim = r.ReadInt32();
            Ppg = r.ReadInt32();
            Ppa = r.ReadInt32();
            Shg = r.ReadInt32();
            Goals = r.ReadInt32();
            Assists = r.ReadInt32();
            PlusMinus = r.ReadInt32();
            ShotsOnGoal = r.ReadInt32();
            Attempts = r.ReadInt32();
            FaceoffsWon = r.ReadInt32();
            FaceoffsLost = r.ReadInt32();
            Hits = r.ReadInt32();
            Blocks = r.ReadInt32();
            IceTicks = r.ReadInt32();
            ShotsAgainst = r.ReadInt32();
            GoalsAgainst = r.ReadInt32();
            if (Has != null) Feats = SkillState.Read(r);
        }
    }

    /// <summary>The puck: full 3D position and velocity, who has it, and how it's carried.</summary>
    public sealed partial class PuckState
    {
        public const double Radius = 1.5 * Rink.RinkGeometry.Inches;
        public const double Thickness = 1 * Rink.RinkGeometry.Inches;

        public Vec3 Position;
        public Vec3 Velocity;
        /// <summary>Index of the player carrying it, or -1 when it's loose.</summary>
        public int Carrier = -1;
        /// <summary>Inside a goal, held by the mesh.</summary>
        public bool InNet;
        /// <summary>The last player to touch it, or -1.</summary>
        public int LastTouch = -1;
        /// <summary>Who just released it can't touch it (or be hit by it) for this many ticks.</summary>
        public int ReleasedBy = -1;
        public int ReleaseTicks;
        /// <summary>Ticks the current carrier has had it, and the phase of his wobble.</summary>
        public int CarryTicks;
        public double WobblePhase;
        /// <summary>Ticks since anyone had it: the other team's sticks take a moment to react to a pass.</summary>
        public int LooseTicks;
        /// <summary>Flipped, and not down yet: it lands tumbling, on its edge, and most of its way dies there.</summary>
        public bool Flipped;

        public void Write(BinaryWriter w)
        {
            w.Write(Position.X);
            w.Write(Position.Y);
            w.Write(Position.Z);
            w.Write(Velocity.X);
            w.Write(Velocity.Y);
            w.Write(Velocity.Z);
            w.Write(Carrier);
            w.Write(InNet);
            w.Write(LastTouch);
            w.Write(ReleasedBy);
            w.Write(ReleaseTicks);
            w.Write(CarryTicks);
            w.Write(WobblePhase);
            w.Write(LooseTicks);
            w.Write(Flipped);
        }

        public void Read(BinaryReader r)
        {
            Position = new Vec3(r.ReadDouble(), r.ReadDouble(), r.ReadDouble());
            Velocity = new Vec3(r.ReadDouble(), r.ReadDouble(), r.ReadDouble());
            Carrier = r.ReadInt32();
            InNet = r.ReadBoolean();
            LastTouch = r.ReadInt32();
            ReleasedBy = r.ReadInt32();
            ReleaseTicks = r.ReadInt32();
            CarryTicks = r.ReadInt32();
            WobblePhase = r.ReadDouble();
            LooseTicks = r.ReadInt32();
            Flipped = r.ReadBoolean();
        }
    }
}
