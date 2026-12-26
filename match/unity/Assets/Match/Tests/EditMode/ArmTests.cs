#nullable enable
using System;
using HockeyGM.Match.Sim;
using NUnit.Framework;
using UnityEngine;

namespace HockeyGM.Game.Tests
{
    /// <summary>Both arms on a stick stay arms: no forearm wrung round, no wrist folded over, no hand flipping (docs/hockey-motion-notes.md, "Hands and arms").</summary>
    public sealed class ArmTests
    {
        private struct Tally
        {
            public int Frames, Wrung, Folded, Locked;
            public float Turned, Gap, ShoulderFrom, ShoulderTo, TopOff, LowOff, ElbowUp, TopElbowUp, RollFrom, RollTo, HandFrom, HandTo;
        }

        /// <summary>
        /// How far round the shaft the top hand is from its own side of the stick, the stick from lying flat, and the low hand from
        /// its own side of the shaft whichever way the stick is turned, in degrees. At 180 a hand would have let go and taken
        /// hold of the other side.
        /// </summary>
        private static (float Top, float Roll, float Low) Round(PlayerModel m, int hand)
        {
            var stick = m.Stick.localRotation;
            var shaft = stick * Vector3.forward;
            Vector3 Knuckles(int side) => Quaternion.Inverse(m.Root.rotation) * m.Facing(side > 0 ? Bone.HandR : Bone.HandL) * new Vector3(side * 0.7071f, -0.7071f, 0);
            float From(Vector3 a, Vector3 b) => Vector3.SignedAngle(Vector3.ProjectOnPlane(a, shaft), Vector3.ProjectOnPlane(b, shaft), shaft);
            return (From(stick * Vector3.right, Knuckles(hand)), From(Vector3.down, stick * Vector3.right), From(Vector3.down, Knuckles(-hand)));
        }

        /// <summary>One man through a stretch of play, a sixtieth of a second at a time, the first bit of it to settle.</summary>
        private static Tally Watch(int hand, float pace, int frames, Func<int, MotionInput> play)
        {
            var root = new GameObject("Skater").transform;
            try
            {
                var fig = new SkaterFigure("Skater", false, hand, 1.85f, 0.4f, root, null);
                var t = new Tally { ShoulderFrom = float.MaxValue, ShoulderTo = float.MinValue, ElbowUp = float.MinValue, TopElbowUp = float.MinValue, RollFrom = 999, RollTo = -999, HandFrom = 999, HandTo = -999 };
                Quaternion top = default, low = default;
                var chest = Quaternion.identity;
                for (var k = -40; k < frames; k++)
                {
                    var i = play(k);
                    (i.Velocity, i.Dt, i.Watch) = (new Vector3(0, 0, pace), 1 / 60f, new Vector3(0, 0, 9));
                    fig.Draw(Vector3.zero, Math.PI / 2, i);
                    Quaternion a = fig.Model.Facing(hand > 0 ? Bone.HandR : Bone.HandL), b = fig.Model.Facing(hand > 0 ? Bone.HandL : Bone.HandR);
                    if (k >= 0)
                    {
                        t.Frames++;
                        foreach (var arm in new[] { fig.Motion.TopArm, fig.Motion.LowArm })
                        {
                            if (Mathf.Abs(arm.Twist) > 95) t.Wrung++;
                            if (arm.Wrist > 72) t.Folded++; // (the joints themselves stop at 65 toward the palm and 38 to the side: JointTests)
                        }
                        if (fig.Motion.LowArm.Elbow < 12) t.Locked++;
                        t.Turned = Mathf.Max(t.Turned, Mathf.Max(Quaternion.Angle(a, top), Quaternion.Angle(b, low)));
                        var round = Round(fig.Model, hand);
                        (t.TopOff, t.LowOff) = (Mathf.Max(t.TopOff, Mathf.Abs(round.Top)), Mathf.Max(t.LowOff, Mathf.Abs(round.Low)));
                        (t.RollFrom, t.RollTo) = (Mathf.Min(t.RollFrom, round.Roll), Mathf.Max(t.RollTo, round.Roll));
                        (t.HandFrom, t.HandTo) = (Mathf.Min(t.HandFrom, round.Low), Mathf.Max(t.HandTo, round.Low));
                        var elbow = fig.Model.At(hand > 0 ? Bone.ForearmL : Bone.ForearmR).y - fig.Model.At(hand > 0 ? Bone.UpperArmL : Bone.UpperArmR).y;
                        t.TopElbowUp = Mathf.Max(t.TopElbowUp, fig.Model.At(hand > 0 ? Bone.ForearmR : Bone.ForearmL).y - fig.Model.At(hand > 0 ? Bone.UpperArmR : Bone.UpperArmL).y);
                        if (play(k).Progress < 0.6f) t.ElbowUp = Mathf.Max(t.ElbowUp, elbow);
                        t.Gap = Mathf.Max(t.Gap, fig.Motion.HandGap);
                        var reach = (fig.Model.At(hand > 0 ? Bone.UpperArmL : Bone.UpperArmR) - fig.Model.At(Bone.Chest)).magnitude;
                        (t.ShoulderFrom, t.ShoulderTo) = (Mathf.Min(t.ShoulderFrom, reach), Mathf.Max(t.ShoulderTo, reach));
                    }
                    (top, low) = (a, b);
                }
                return t;
            }
            finally { UnityEngine.Object.DestroyImmediate(root.gameObject); }
        }

        /// <summary>
        /// The owner's rule. The top hand has the stick fast, and turns it. The low one is a loose ring that steers it: the stick
        /// turns inside it, and that hand stays on its own side of the shaft. Neither ever lets go to take it from the other side.
        /// </summary>
        private static void TheGripNeverChanges(in Tally t, float play = 20)
        {
            Assert.That(t.TopOff, Is.LessThan(play), "the stick slips in his top hand");
            Assert.That(t.LowOff, Is.LessThan(90), "his low hand goes round to the other side of the stick");
        }

        /// <summary>How much further the stick turns than the low hand round it does.</summary>
        private static float Spun(in Tally t) => t.RollTo - t.RollFrom - (t.HandTo - t.HandFrom);

        [TestCase(1)]
        [TestCase(-1)]
        public void AToeDragTurnsInsideTheLowHand(int hand)
        {
            var t = Watch(hand, 4, 60, k => new MotionInput { Carrying = true, Toe = k is > 5 and < 35, Blade = new Vector3(-hand * Mathf.Lerp(1.2f, 0.4f, k / 15f), 0, 0.6f) });
            TheGripNeverChanges(t, 30); // (rolled right over, his fingers give a little)
            Assert.That(Spun(t), Is.GreaterThan(45), "his low hand turns over with the stick");
        }

        [TestCase(ActionKind.ForehandPass, 1)]
        [TestCase(ActionKind.BackhandPass, -1)]
        [TestCase(ActionKind.SaucerPass, 1)]
        public void PassingDoesntChangeHisGrip(ActionKind kind, int hand)
        {
            var spec = ActionSpec.Of(kind);
            var t = Watch(hand, 3, spec.Total + 20, k =>
            {
                var i = new MotionInput { Blade = new Vector3((kind == ActionKind.BackhandPass ? 0.45f : -0.5f) * hand, 0, 0.9f), Carrying = k < spec.Windup };
                if (k < 0 || k >= spec.Total) return i;
                i.Action = kind;
                i.Struck = k >= spec.Windup;
                i.Progress = k < spec.Windup ? k / (float)spec.Windup : k < spec.Windup + spec.Release ? 1 + (k - spec.Windup) / (float)spec.Release : 2 + (k - spec.Windup - spec.Release) / (float)spec.Recovery;
                return i;
            });
            TheGripNeverChanges(t);
        }

        [TestCase(1, 0, 0.32f)]
        [TestCase(-1, 0, 0.32f)]
        [TestCase(1, 0, 0.80f)]
        [TestCase(-1, 7, 0.32f)]
        public void HandlingThePuckHisArmsStayWithinWhatAnArmCanDo(int hand, float pace, float width)
        {
            var t = Watch(hand, pace, 180, k =>
            {
                var across = Mathf.Sin(k / 60f * (width > 0.5f ? 5 : 9));
                return new MotionInput { Carrying = true, Blade = new Vector3(-hand * 0.22f + width * across, 0, 0.98f - (width > 0.5f ? 0.3f * Mathf.Abs(across) : 0)) };
            });
            Assert.That(t.Wrung, Is.Zero, "a forearm turned further than one goes");
            Assert.That(t.Folded, Is.Zero, "a wrist bent further than one goes");
            Assert.That(t.Locked, Is.LessThan(t.Frames / 10), "the low arm locked out straight");
            Assert.That(t.Turned, Is.LessThan(20), "a hand flips over in a frame");
            Assert.That(t.Gap, Is.LessThan(0.03f), "both hands on the stick");
            TheGripNeverChanges(t);
            Assert.That(Spun(t), Is.GreaterThan(15), "cupping the puck, his low hand turns over with the stick");
        }

        [TestCase(1, 0)]
        [TestCase(-1, 3)]
        public void WaitingForAPassHisHandsAreEasy(int hand, float pace)
        {
            var t = Watch(hand, pace, 60, k => new MotionInput { Blade = new Vector3(-hand * 0.67f, 0, 1.15f) });
            Assert.That(t.Wrung, Is.Zero, "a forearm turned further than one goes");
            Assert.That(t.Folded, Is.Zero, "a wrist folded over against his belly");
            Assert.That(t.Gap, Is.LessThan(0.03f), "both hands on the stick");
            TheGripNeverChanges(t);
        }

        [Test]
        public void TakingItBackForAOneTimerHisLowHandStaysClearOfHisFace()
        {
            var root = new GameObject("Skater").transform;
            try
            {
                var fig = new SkaterFigure("Skater", false, 1, 1.85f, 0.4f, root, null);
                for (var k = -40; k < 40; k++)
                {
                    fig.Draw(Vector3.zero, Math.PI / 2, new MotionInput { Blade = new Vector3(-0.78f, 0, 0.72f), Cocked = k >= 0, Watch = new Vector3(0, 0, 9), Dt = 1 / 60f });
                    var (low, face) = (fig.Model.At(Bone.HandL), fig.Model.At(Bone.Head));
                    Assert.That((low - face).magnitude, Is.GreaterThan(0.26f), $"his glove is in his face at {k}");
                }
                Assert.That(fig.Motion.BladeAt.y, Is.InRange(0.8f, 1.4f), "and it's back level at his waist, waiting");
            }
            finally { UnityEngine.Object.DestroyImmediate(root.gameObject); }
        }

        [Test]
        public void HisShoulderGoesWithAReach()
        {
            var t = Watch(1, 0, 150, k => new MotionInput { Carrying = true, Blade = new Vector3(-0.22f + 0.8f * Mathf.Sin(k / 12f), 0, 0.85f) });
            Assert.That(t.ShoulderTo - t.ShoulderFrom, Is.GreaterThan(0.005f), "his shoulder comes forward with a long reach");
        }

        [TestCase(ActionKind.WristShot, 1)]
        [TestCase(ActionKind.SnapShot, -1)]
        [TestCase(ActionKind.SlapShot, 1)]
        [TestCase(ActionKind.SlapShot, -1)]
        [TestCase(ActionKind.OneTimer, 1)]
        [TestCase(ActionKind.OneTimer, -1)]
        [TestCase(ActionKind.Backhand, 1)]
        [TestCase(ActionKind.Backhand, -1)]
        public void AShotIsMadeWithRealArms(ActionKind kind, int hand)
        {
            var spec = ActionSpec.Of(kind);
            var puck = kind == ActionKind.Backhand ? new Vector3(hand * 0.72f, 0, 0.80f) : new Vector3(-hand * 0.78f, 0, 0.72f);
            var t = Watch(hand, 0, spec.Total + 30, k =>
            {
                var i = new MotionInput { Blade = puck, Carrying = k < spec.Windup && kind != ActionKind.OneTimer, Cocked = kind == ActionKind.OneTimer && k < 0 && k > -25 };
                if (k < 0 || k >= spec.Total) return i;
                i.Action = kind;
                i.Progress = k < spec.Windup ? k / (float)spec.Windup : k < spec.Windup + spec.Release ? 1 + (k - spec.Windup) / (float)spec.Release : 2 + (k - spec.Windup - spec.Release) / (float)spec.Recovery;
                i.Struck = k >= spec.Windup;
                return i;
            });
            // Whipping through the puck an arm is at its limit for a moment, never for long.
            Assert.That(t.Wrung, Is.LessThan(8), "a forearm turned further than one goes");
            Assert.That(t.Folded, Is.LessThan(12), "a wrist bent further than one goes");
            Assert.That(t.Turned, Is.LessThan(55), "a hand flips over in a frame");
            Assert.That(t.Gap, Is.LessThan(0.08f), "both hands on the stick");
            if (kind == ActionKind.Backhand) Assert.That(Mathf.Max(t.TopElbowUp, t.ElbowUp), Is.LessThan(0.145f), "on his backhand an elbow rides up over his shoulder");
            if (Shots.Swung(kind)) Assert.That(t.ElbowUp, Is.LessThan(0.07f), "taking it back, his low elbow comes up over the stick");
            TheGripNeverChanges(t);
        }
    
        /// <summary>The owner's third look: the low arm went through his sweater taking the stick back. Measured on the model as it's drawn.</summary>
        [Test]
        public void HisArmsStayOutOfHisBody([Values(ActionKind.SlapShot, ActionKind.OneTimer, ActionKind.WristShot, ActionKind.SnapShot, ActionKind.Backhand)] ActionKind kind, [Values(1, -1)] int hand, [Values(0f, 7f)] float pace)
        {
            var root = new GameObject("Shooter").transform;
            try
            {
                var m = new PlayerModel(false, root, false);
                var (rig, check) = (new ShotRig(m, hand), new ArmCheck(m));
                rig.Take(kind, pace);
                var wrong = "";
                for (var t = -0.48f; t < 0.46f; t += 0.034f)
                {
                    rig.Go(t);
                    foreach (var side in new[] { 1, -1 })
                    {
                        // An upper arm lies against his ribs, and that's how a sleeve looks; a forearm has no business in there.
                        var (deep, where) = check.Look(side);
                        if (deep > (where < 0.95f ? 0.165f : 0.08f)) wrong += $"{(side == hand ? "top" : "low")} arm {deep * 100:0} cm in at {rig.At:0.00} s ({where:0.0}); ";
                    }
                }
                Assert.That(wrong, Is.Empty);
            }
            finally { UnityEngine.Object.DestroyImmediate(root.gameObject); }
        }
    }
}
