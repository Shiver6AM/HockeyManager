using System;
using System.Collections.Generic;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Physics;
using HockeyGM.Match.Sim;

namespace HockeyGM.Match.View
{
    /// <summary>One skater or goalie as drawn: where he is, which way he faces, where his blade is, what he's doing.</summary>
    public struct PlayerFrame
    {
        public Vec2 Position;
        public Vec2 Velocity;
        public double Facing;
        public Vec2 Blade;
        public bool OnIce;
        public bool Down;
        /// <summary>Ticks until he's up again, and until he has his balance back.</summary>
        public int DownTicks, StumbleTicks;
        /// <summary>The last knock he took.</summary>
        public Knock Knock;
        public ActionKind Action;
        public ActionPhase ActionPhase;
        /// <summary>Ticks into that phase.</summary>
        public int ActionTicks;
        /// <summary>Where he's braced for somebody, on the ice (a reverse hit), or which way he's sending the puck.</summary>
        public Vec2 Aim;
        /// <summary>Ticks the puck has been drawn back for a shot.</summary>
        public int Drawback;
        /// <summary>He's winding up a slap shot: the stick goes up as the drawback grows.</summary>
        public bool Winding;
        public Vec2 Move;
        /// <summary>How far his second hand is off the stick, 0 to 1.</summary>
        public float HandOff;
        /// <summary>He has a hand up at a puck in the air.</summary>
        public bool Glove;
        /// <summary>He's skating all out.</summary>
        public bool Hustle;
        /// <summary>His stick is held out in one hand for the puck, not just carried.</summary>
        public bool Reaching;
        /// <summary>Stick up behind him, waiting for a pass to hit first time.</summary>
        public bool Cocked;
        /// <summary>He's pulling the puck in with the toe of the blade.</summary>
        public bool Toe;
        /// <summary>His shot has met the puck: a one-timer's swing waits for it.</summary>
        public bool Struck;
        /// <summary>He's shielding the puck.</summary>
        public bool Protecting;
        /// <summary>His stick has been lifted off the ice: 1 as it goes, down to 0 as he gets it back.</summary>
        public float Lifted;
        /// <summary>He's pinned on the boards, or he's the one doing it.</summary>
        public bool Pinned, Pinning;
        /// <summary>Goalies: stance, hands and edges.</summary>
        public GoalieBody Keeper;
    }

    /// <summary>
    /// What a viewer needs to draw one tick, copied out of the match so it can draw between two
    /// ticks (the match only ever holds the latest). Plain data: Unity reads it, never the match.
    /// </summary>
    public sealed class MatchFrame
    {
        public int Tick;
        public MatchPhase Phase;
        public StoppageReason Stoppage;
        public int Period;
        /// <summary>Seconds left in the period.</summary>
        public int ClockLeft;
        public int HomeScore, AwayScore;
        public Vec3 Puck;
        public int Carrier = -1;
        public bool PuckInNet;
        /// <summary>How far each net (-x, +x) has been knocked from its place.</summary>
        public Vec2 NetMinus, NetPlus;
        /// <summary>A shot on net in the air, for the goalie it's going at: how he'll stop it (or try to), and where it crosses the line.</summary>
        public bool ShotOnNet;
        public Side ShotSide;
        public SaveKind ShotSave;
        public double ShotY, ShotZ;
        /// <summary>Just after a goal, who scored it; -1 otherwise.</summary>
        public int Scorer = -1;
        /// <summary>The faceoff spot, the men taking it (-1 when nobody is), how long they've been lined up, and when the puck falls.</summary>
        public Vec2 Spot;
        public int HomeTaker = -1, AwayTaker = -1;
        public int DrawTicks, DropTick;
        /// <summary>When each went for it (ticks since they lined up), or -1.</summary>
        public int HomeSwung = -1, AwaySwung = -1;
        /// <summary>The fight there is (<see cref="FightState"/>): how far it has got, who's in it and what each is doing, and who won it.</summary>
        public FightStage Fight;
        public int FightTicks, FightWinner = -1;
        public Fighter FightA, FightB;
        public PlayerFrame[] Players = Array.Empty<PlayerFrame>();

        public bool Fights(int player) => Fight >= FightStage.Squaring && (FightA.Man == player || FightB.Man == player);

        public void Capture(Sim.Match m)
        {
            Tick = m.Tick;
            Phase = m.Phase;
            Stoppage = m.Stoppage;
            Period = m.Period;
            ClockLeft = Math.Max(0, (m.PeriodLengthTicks - m.PeriodTicks + CoreInfo.TickRate - 1) / CoreInfo.TickRate);
            HomeScore = m.Home.Score;
            AwayScore = m.Away.Score;
            Puck = m.Puck.Position;
            Carrier = m.Puck.Carrier;
            PuckInNet = m.Puck.InNet;
            (NetMinus, NetPlus) = (m.NetKnocked[0], m.NetKnocked[1]);
            (ShotOnNet, ShotSide, ShotSave, ShotY, ShotZ) = (m.Shot.Active && m.Shot.OnNet, m.Shot.Side, m.Shot.Save, m.Shot.TargetY, m.Shot.TargetZ);
            Scorer = m.Phase != MatchPhase.Play && m.Phase != MatchPhase.Faceoff && m.Phase != MatchPhase.Shootout && m.Puck.InNet && m.GoalEvents.Count > 0 ? m.IndexOf(m.GoalEvents[m.GoalEvents.Count - 1].Scorer) : -1;
            var facing = m.Phase == MatchPhase.Faceoff;
            Spot = m.FaceoffSpot;
            (HomeTaker, AwayTaker) = facing ? (m.DrawMan(Side.Home).Index, m.DrawMan(Side.Away).Index) : (-1, -1);
            (DrawTicks, DropTick, HomeSwung, AwaySwung) = (m.Draw.Ticks, m.Draw.DropTick, m.Draw.Home.SwungAt, m.Draw.Away.SwungAt);
            (Fight, FightTicks, FightWinner, FightA, FightB) = (m.Fight.Stage, m.Fight.Ticks, m.Fight.Winner, m.Fight.A, m.Fight.B);
            if (Players.Length != m.Players.Count) Players = new PlayerFrame[m.Players.Count];
            for (var i = 0; i < Players.Length; i++)
            {
                var p = m.Players[i];
                Players[i] = new PlayerFrame
                {
                    Position = p.Position,
                    Velocity = p.Velocity,
                    Facing = p.Facing,
                    Blade = p.Blade,
                    OnIce = p.OnIce,
                    Down = p.DownTicks > 0,
                    DownTicks = p.DownTicks,
                    StumbleTicks = p.StumbleTicks,
                    Knock = p.Knock,
                    Action = p.Action,
                    ActionPhase = p.ActionPhase,
                    ActionTicks = p.ActionTicks,
                    Aim = p.Action == ActionKind.ReverseHit || p.Action != ActionKind.None && (ActionSpec.Of(p.Action).IsShot || ActionSpec.Of(p.Action).NeedsPuck) ? p.ActionAim : Vec2.Zero,
                    Drawback = p.Drawback,
                    Winding = Physics.Stick.Winding(p, m.Puck.Carrier == i),
                    Struck = p.Action != ActionKind.None && p.ActionLanded,
                    Move = p.Intent.Move,
                    Lifted = p.LiftedTicks / (float)Sim.Match.LiftedTicks, Pinned = p.PinnedBy >= 0, Pinning = p.Intent.Has(IntentButtons.Check) && m.Holds(p) != null,
                    HandOff = p.HandOff / (float)Grip.HandTicks,
                    Glove = p.GloveTicks > 0,
                    Protecting = m.Puck.Carrier == i && p.Intent.Has(IntentButtons.Protect),
                    Keeper = p.Keeper,
                    Hustle = Sim.Match.Hustling(p),
                    Cocked = p.Action == ActionKind.None && p.DownTicks == 0 && p.Intent.Has(IntentButtons.Cocked),
                    Toe = Physics.Stick.Dragging(p, m.Puck.Carrier == i),
                    Reaching = p.Intent.Has(IntentButtons.Reach) || Grip.InTheLane(m, p) != null,
                };
            }
        }

        public void CopyFrom(MatchFrame o)
        {
            Tick = o.Tick;
            Phase = o.Phase;
            Stoppage = o.Stoppage;
            Period = o.Period;
            ClockLeft = o.ClockLeft;
            HomeScore = o.HomeScore;
            AwayScore = o.AwayScore;
            Puck = o.Puck;
            Carrier = o.Carrier;
            PuckInNet = o.PuckInNet;
            (NetMinus, NetPlus) = (o.NetMinus, o.NetPlus);
            (ShotOnNet, ShotSide, ShotSave, ShotY, ShotZ) = (o.ShotOnNet, o.ShotSide, o.ShotSave, o.ShotY, o.ShotZ);
            Scorer = o.Scorer;
            (Spot, HomeTaker, AwayTaker) = (o.Spot, o.HomeTaker, o.AwayTaker);
            (DrawTicks, DropTick, HomeSwung, AwaySwung) = (o.DrawTicks, o.DropTick, o.HomeSwung, o.AwaySwung);
            if (Players.Length != o.Players.Length) Players = new PlayerFrame[o.Players.Length];
            Array.Copy(o.Players, Players, Players.Length);
        }

        /// <summary>
        /// A player's position between two frames. Someone who left or came onto the ice (or was
        /// moved for a faceoff) jumps rather than sliding across the rink.
        /// </summary>
        public static Vec2 Lerp(in PlayerFrame a, in PlayerFrame b, double t) =>
            Vec2.Distance(a.Position, b.Position) > 2 || a.OnIce != b.OnIce ? b.Position : a.Position + (b.Position - a.Position) * t;

        public static double LerpAngle(double a, double b, double t) => a + Skating.Normalize(b - a) * t;

        public static Vec3 LerpPuck(MatchFrame a, MatchFrame b, double t)
        {
            var d = b.Puck - a.Puck;
            return d.Length > 3 ? b.Puck : a.Puck + d * t;
        }
    }

    /// <summary>A label for one player in the debug overlay. The AI (stage 5 on) fills these in.</summary>
    public struct DebugNote
    {
        public string? Role;
        public Vec2? Target;
        public string? Decision;
    }

    /// <summary>An input source that can explain itself to the debug overlay.</summary>
    public interface IDebugSource
    {
        bool Describe(Sim.Match match, int player, out DebugNote note);
    }

    public static class PuckPrediction
    {
        /// <summary>Where a loose puck will go over the next ticks if nothing touches it (bodies ignored).</summary>
        public static void Predict(Vec3 pos, Vec3 vel, bool inNet, int ticks, List<Vec3> into, int every = 3, PuckFeel feel = default)
        {
            into.Clear();
            into.Add(pos);
            for (var t = 1; t <= ticks; t++)
            {
                var c = PuckPhysics.Step(ref pos, ref vel, ref inNet, CoreInfo.Dt, feel);
                if (t % every == 0 || (c & (PuckContact.OutOfPlay | PuckContact.EnteredNet)) != 0) into.Add(pos);
                if ((c & PuckContact.OutOfPlay) != 0 || inNet || vel.Length < 0.05) break;
            }
        }
    }
}
