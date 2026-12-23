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
            public float Turned, Gap, ShoulderFrom, ShoulderTo;
        }

        /// <summary>One man through a stretch of play, a sixtieth of a second at a time, the first bit of it to settle.</summary>
        private static Tally Watch(int hand, float pace, int frames, Func<int, MotionInput> play)
        {
            var root = new GameObject("Skater").transform;
            try
            {
                var fig = new SkaterFigure("Skater", false, hand, 1.85f, 0.4f, root, null);
                var t = new Tally { ShoulderFrom = float.MaxValue, ShoulderTo = float.MinValue };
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
                            if (arm.Wrist > 62) t.Folded++;
                        }
                        if (fig.Motion.LowArm.Elbow < 12) t.Locked++;
                        t.Turned = Mathf.Max(t.Turned, Mathf.Max(Quaternion.Angle(a, top), Quaternion.Angle(b, low)));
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
        }

        [TestCase(1, 0)]
        [TestCase(-1, 3)]
        public void WaitingForAPassHisHandsAreEasy(int hand, float pace)
        {
            var t = Watch(hand, pace, 60, k => new MotionInput { Blade = new Vector3(-hand * 0.67f, 0, 1.15f) });
            Assert.That(t.Wrung, Is.Zero, "a forearm turned further than one goes");
            Assert.That(t.Folded, Is.Zero, "a wrist folded over against his belly");
            Assert.That(t.Gap, Is.LessThan(0.03f), "both hands on the stick");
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
                Assert.That(fig.Motion.BladeAt.y, Is.GreaterThan(1.5f), "and it's up at the top, waiting");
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
        public void AShotIsMadeWithRealArms(ActionKind kind, int hand)
        {
            var spec = ActionSpec.Of(kind);
            var puck = kind == ActionKind.Backhand ? new Vector3(hand * 0.55f, 0, 0.80f) : new Vector3(-hand * 0.78f, 0, 0.72f);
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
        }
    }
}
