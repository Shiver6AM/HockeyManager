#nullable enable
using System;
using System.Collections.Generic;
using HockeyGM.Match.Sim;
using NUnit.Framework;
using UnityEngine;

namespace HockeyGM.Game.Tests
{
    /// <summary>A shot has the shape real ones have on video (docs/hockey-motion-notes.md, "Shots, frame by frame").</summary>
    public sealed class ShotTests
    {
        private sealed class Seen
        {
            public float At, HipTurn, ChestTurn, Gap;
            public Vector3 Blade, Front, Back, Hips, Knob, Shaft, Toe, LowOver, TopOver;
        }

        private static readonly Vector3 PuckAt = new Vector3(-0.78f, 0, 0.72f);

        /// <summary>One shot by a left shot facing the net, a sixtieth of a second at a time, from before it to well after.</summary>
        private static List<Seen> Take(ActionKind kind, float pace, int after = 40, int hand = 1)
        {
            var puck = new Vector3(PuckAt.x * hand, 0, PuckAt.z);
            var man = new GameObject("Shooter").transform;
            try
            {
                var fig = new SkaterFigure("Shooter", false, hand, 1.85f, 0.4f, man, null);
                var spec = ActionSpec.Of(kind);
                var seen = new List<Seen>();
                float Turn(Bone b) => -Mathf.DeltaAngle(0, (Quaternion.Inverse(fig.Model.Root.rotation) * fig.Model.Facing(b)).eulerAngles.y);
                for (var t = -40; t < spec.Total + after; t++)
                {
                    var i = new MotionInput { Velocity = new Vector3(0, 0, pace), Blade = puck, Dt = 1 / 60f, Cocked = kind == ActionKind.OneTimer && t < 0, Carrying = kind != ActionKind.OneTimer && t < spec.Windup, Watch = new Vector3(0, 0, 9) };
                    if (t >= 0 && t < spec.Total)
                    {
                        i.Action = kind;
                        i.Progress = t < spec.Windup ? t / (float)spec.Windup : t < spec.Windup + spec.Release ? 1 + (t - spec.Windup) / (float)spec.Release : 2 + (t - spec.Windup - spec.Release) / (float)spec.Recovery;
                        i.Struck = t >= spec.Windup;
                    }
                    fig.Draw(Vector3.zero, Math.PI / 2, i);
                    var stick = fig.Model.Stick;
                    var shaft = stick.localRotation * Vector3.forward;
                    // From the shaft to a wrist: up when that hand is over the stick.
                    Vector3 Over(Bone b) => Vector3.ProjectOnPlane(fig.Model.At(b) - stick.localPosition, shaft);
                    seen.Add(new Seen
                    {
                        Shaft = shaft, Toe = stick.localRotation * Vector3.left, LowOver = Over(hand > 0 ? Bone.HandL : Bone.HandR), TopOver = Over(hand > 0 ? Bone.HandR : Bone.HandL),
                        At = (t - spec.Windup) / 60f, HipTurn = Turn(Bone.Hips), ChestTurn = Turn(Bone.Chest), Gap = fig.Motion.HandGap, Blade = fig.Motion.BladeAt,
                        Front = fig.Model.At(Bone.FootR), Back = fig.Model.At(Bone.FootL), Hips = fig.Model.At(Bone.Hips), Knob = fig.Model.At(Bone.HandR),
                    });
                }
                return seen;
            }
            finally { UnityEngine.Object.DestroyImmediate(man.gameObject); }
        }

        private static Seen When(List<Seen> s, float at) => s[s.FindIndex(x => x.At >= at - 1e-4f)];

        [TestCase(ActionKind.SlapShot)]
        [TestCase(ActionKind.OneTimer)]
        [TestCase(ActionKind.WristShot)]
        [TestCase(ActionKind.SnapShot)]
        public void HeWindsUpSideOnAndComesThroughOntoHisFrontFoot(ActionKind kind)
        {
            var s = Take(kind, 0);
            var most = 0f;
            foreach (var x in s) if (x.At < 0) most = Mathf.Max(most, x.ChestTurn);
            var (hit, end) = (When(s, 0), When(s, 0.2f));
            Assert.That(most, Is.GreaterThan(kind == ActionKind.SnapShot ? 32 : 47), "side on to the net first");
            Assert.That(hit.ChestTurn, Is.GreaterThan(hit.HipTurn + 3), "his hips open before his shoulders");
            Assert.That(end.ChestTurn, Is.LessThan(-12), "and his shoulders go on through");
            Assert.That(hit.Front.z - hit.Back.z, Is.GreaterThan(0.5f), "a stride at the net");
            Assert.That(end.Hips.z, Is.GreaterThan(When(s, -0.1f).Hips.z + 0.12f), "his weight goes forward");
            Assert.That(end.Back.y, Is.GreaterThan(end.Front.y + 0.05f), "the back skate comes up behind him");
            Assert.That(end.Blade.z, Is.GreaterThan(end.Hips.z + 0.5f), "the stick finishes out in front of him");
            Assert.That(end.Blade.y, Is.GreaterThan(kind == ActionKind.SnapShot ? 0.8f : 1.4f), "and up");
        }

        [TestCase(ActionKind.SlapShot, 0)]
        [TestCase(ActionKind.SlapShot, 6)]
        [TestCase(ActionKind.OneTimer, 0)]
        [TestCase(ActionKind.WristShot, 0)]
        [TestCase(ActionKind.WristShot, 7)]
        [TestCase(ActionKind.SnapShot, 0)]
        [TestCase(ActionKind.SnapShot, 7)]
        public void TheBladeIsAtThePuckWhenItGoesAndNothingJumps(ActionKind kind, float pace)
        {
            var s = Take(kind, pace);
            Assert.That(Vector3.Distance(When(s, 0).Blade, PuckAt), Is.LessThan(kind == ActionKind.OneTimer ? 0.25f : 0.2f), "the blade is on the puck as it leaves");
            for (var k = 30; k < s.Count; k++)
            {
                Assert.That(s[k].Gap, Is.LessThan(0.08f), $"both hands on the stick at {s[k].At:0.00} s");
                Assert.That((s[k].Hips - s[k - 1].Hips).magnitude * 60, Is.LessThan(5.2f), $"his hips jump at {s[k].At:0.00} s");
                Assert.That((s[k].Knob - s[k - 1].Knob).magnitude * 60, Is.LessThan(15), $"his top hand jumps at {s[k].At:0.00} s");
                Assert.That(Mathf.Abs(s[k].ChestTurn - s[k - 1].ChestTurn) * 60, Is.LessThan(1500), $"his chest snaps round at {s[k].At:0.00} s");
            }
        }

        /// <summary>The owner's own slap shot, on video: the stick level at his waist going back, over it to hit it, and high after.</summary>
        [Test]
        public void ASlapShotGoesBackLevelAtHisWaistAndFinishesHigh()
        {
            var s = Take(ActionKind.SlapShot, 0);
            var (top, hit, end) = (When(s, -0.2f), When(s, 0), When(s, 0.25f));
            Assert.That(top.Blade.y, Is.InRange(0.8f, 1.4f), "no higher than his chest");
            Assert.That(Mathf.Abs(top.Shaft.y), Is.LessThan(0.3f), "the stick level");
            Assert.That(top.Blade.z, Is.LessThan(-0.4f), "behind him");
            Assert.That(hit.Knob.y, Is.GreaterThan(top.Knob.y + 0.03f), "his top hand comes up over the puck");
            Assert.That(hit.Knob.x, Is.GreaterThan(hit.Hips.x + 0.15f), "and out from his body");
            Assert.That(end.Blade.y, Is.GreaterThan(1.9f), "the blade over his head");
            Assert.That(end.Knob.y, Is.GreaterThan(1.15f), "his hands up with it");
            Assert.That(Vector3.Distance(end.Blade, When(s, 0.4f).Blade), Is.LessThan(0.25f), "he holds his finish");
            Assert.That(s[s.Count - 1].Blade.y, Is.LessThan(0.25f), "then the stick comes back down to the ice");
        }

        /// <summary>Wound up by hand (the skill stick pulled back): the stick goes up with the pull, and the push only brings it down.</summary>
        [TestCase(9, 0)]
        [TestCase(16, 0)]
        [TestCase(24, 0)]
        [TestCase(50, 0)]
        [TestCase(24, 6)]
        public void WoundUpByHandThePushOnlySwings(int pulled, float pace)
        {
            var man = new GameObject("Shooter").transform;
            try
            {
                var fig = new SkaterFigure("Shooter", false, 1, 1.85f, 0.4f, man, null);
                var spec = ActionSpec.Of(ActionKind.SlapShot);
                var from = spec.Windup - spec.Until(pulled);
                var high = new List<float>();
                Vector3 hips = default, knob = default;
                float chest = 0, top = 0;
                for (var t = -40; t < pulled + spec.Swing + 45; t++)
                {
                    var i = new MotionInput { Velocity = new Vector3(0, 0, pace), Blade = PuckAt, Dt = 1 / 60f, Watch = new Vector3(0, 0, 9), Carrying = t < pulled + spec.Swing };
                    var k = from + t - pulled;
                    if (t >= 0 && t < pulled) (i.Winding, i.Drawback, i.Wound) = (true, Mathf.Clamp01(t / 20f), (float)ActionSpec.Wound(t + 1));
                    else if (t >= pulled && k < spec.Total)
                    {
                        i.Action = ActionKind.SlapShot;
                        i.Struck = k >= spec.Windup;
                        i.Progress = k < spec.Windup ? k / (float)spec.Windup : k < spec.Windup + spec.Release ? 1 + (k - spec.Windup) / (float)spec.Release : 2 + (k - spec.Windup - spec.Release) / (float)spec.Recovery;
                    }
                    fig.Draw(Vector3.zero, Math.PI / 2, i);
                    var (h, n) = (fig.Model.At(Bone.Hips), fig.Model.At(Bone.HandR));
                    var c = fig.Model.Facing(Bone.Chest).eulerAngles.y;
                    if (t > -10)
                    {
                        Assert.That((h - hips).magnitude * 60, Is.LessThan(5.2f), $"his hips jump at {t}");
                        Assert.That((n - knob).magnitude * 60, Is.LessThan(15), $"his top hand jumps at {t}");
                        Assert.That(Mathf.Abs(Mathf.DeltaAngle(c, chest)) * 60, Is.LessThan(1500), $"his chest snaps round at {t}");
                    }
                    (hips, knob, chest) = (h, n, c);
                    var y = fig.Motion.BladeAt.y;
                    if (t < pulled) top = Mathf.Max(top, y);
                    else if (t <= pulled + spec.Swing) high.Add(y);
                }
                TestContext.WriteLine($"up to {top:0.00}, then " + string.Join(" ", high.ConvertAll(y => y.ToString("0.00"))));
                if (pulled >= 24) Assert.That(top, Is.GreaterThan(0.8f), "the stick is up behind him while he holds it back");
                Assert.That(Mathf.Max(high.ToArray()), Is.LessThan(top + 0.12f), "it doesn't go back up when he pushes forward");
                Assert.That(high[high.Count - 1], Is.LessThan(0.2f), "and it's down at the puck as it goes");
            }
            finally { UnityEngine.Object.DestroyImmediate(man.gameObject); }
        }

        [TestCase(ActionKind.SlapShot, 1)]
        [TestCase(ActionKind.SlapShot, -1)]
        [TestCase(ActionKind.OneTimer, 1)]
        [TestCase(ActionKind.OneTimer, -1)]
        public void HeDoesntTurnTheStickOverInHisHands(ActionKind kind, int hand)
        {
            var s = Take(kind, 0, hand: hand);
            for (var k = 4; k < s.Count; k++) // he's only just been put on the ice before that
            {
                var (was, now) = (s[k - 1], s[k]);
                // How far the blade turns about the shaft, apart from going where the shaft goes.
                var roll = Vector3.Angle(Quaternion.FromToRotation(was.Shaft, now.Shaft) * was.Toe, now.Toe);
                Assert.That(roll, Is.LessThan(now.At < -0.1f ? 20 : 45), $"the blade turns over at {now.At:0.00} s");
                // The narrow edge his thumbs lie along stays the top one, from the ice to over his head and through to the net.
                Assert.That(now.Toe.y, Is.GreaterThan(0), $"the stick is upside down at {now.At:0.00} s");
            }
        }

        [Test]
        public void TheBackhandGoesTheOtherWaySideOn()
        {
            var poses = (Before: Shots.Pose(ActionKind.Backhand, -0.12f, 0), After: Shots.Pose(ActionKind.Backhand, 0.14f, 0));
            // His chest is over the puck to the end: it comes round toward the net, never square to it.
            Assert.That(poses.Before.ChestTurn, Is.LessThan(-50));
            Assert.That(poses.After.ChestTurn, Is.InRange(-55, -25));
            Assert.That(poses.After.Hips.z, Is.GreaterThan(poses.Before.Hips.z + 0.35f), "on to his front foot");
            var end = Shots.Pose(ActionKind.Backhand, 0.28f, 0);
            Assert.That(end.Blade.y - end.Hand.y, Is.GreaterThan(0.4f), "the blade goes up past his other shoulder");
            Assert.That(end.Hand.y, Is.LessThan(1.1f), "round the top hand, still at his hip");
        }
    }
}
