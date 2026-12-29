#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using HockeyGM.Match.Physics;
using HockeyGM.Match.Sim;
using NUnit.Framework;
using UnityEngine;

namespace HockeyGM.Game.Tests
{
    /// <summary>
    /// Nobody goes round with a frozen trunk. The other tests say how much a man may move; these say how much he has to: standing, gliding,
    /// striding, passing, reaching and blocking are all done with the whole body, and he shoots at what he's shooting at.
    /// </summary>
    public class AliveTests
    {
        private struct Pose
        {
            /// <summary>Seconds from when the puck goes (or the move bites).</summary>
            public float T;
            /// <summary>Degrees, in the world: round to the right, bent forward, tipped.</summary>
            public float Chest, Hips, Bend, Tip;
            public Vector3 At, FootL, FootR;
            public float Apart => new Vector2(FootL.x - FootR.x, FootL.z - FootR.z).magnitude;
        }

        private static Pose Look(PlayerModel m, float t)
        {
            var (c, h) = (m.Facing(Bone.Chest), m.Facing(Bone.Hips));
            var (cf, hf, up) = (c * Vector3.forward, h * Vector3.forward, c * Vector3.up);
            return new Pose
            {
                T = t, Chest = Mathf.Atan2(cf.x, cf.z) * Mathf.Rad2Deg, Hips = Mathf.Atan2(hf.x, hf.z) * Mathf.Rad2Deg, Bend = Vector3.Angle(up, Vector3.up),
                Tip = Mathf.Atan2(up.x, up.y) * Mathf.Rad2Deg, At = m.At(Bone.Hips), FootL = m.At(Bone.FootL), FootR = m.At(Bone.FootR),
            };
        }

        private static float Range(List<Pose> all, Func<Pose, float> of) => all.Max(of) - all.Min(of);

        /// <summary>A man skating, a right-hand top hand, for this long after he's settled into it.</summary>
        private static List<Pose> Skate(float seconds, Func<MotionInput, MotionInput> how)
        {
            var root = new GameObject("Alive").transform;
            try
            {
                var fig = new SkaterFigure("Skater", false, 1, 1.85f, 0.4f, root, null);
                var all = new List<Pose>();
                for (var n = -240; n < seconds * 60; n++)
                {
                    fig.Draw(Vector3.zero, Math.PI / 2, how(new MotionInput { Blade = new Vector3(-(float)Stick.ReadySide, 0, (float)Stick.ReadyAhead) * 1.6f, Watch = new Vector3(0, 0, 12), Dt = 1 / 60f }));
                    if (n >= 0) all.Add(Look(fig.Model, n / 60f));
                }
                return all;
            }
            finally { UnityEngine.Object.DestroyImmediate(root.gameObject); }
        }

        /// <summary>He does something with the stick, at a glide: from half a second before it to half a second after.</summary>
        /// <param name="toward">Where he's sending it, degrees round from the way he's skating.</param>
        /// <param name="held">Wound up and waiting this long (ticks).</param>
        private static List<Pose> Do(ActionKind kind, float? toward = null, int held = 0)
        {
            var root = new GameObject("Alive").transform;
            try
            {
                var fig = new SkaterFigure("Skater", false, 1, 1.85f, 0.4f, root, null);
                var spec = ActionSpec.Of(kind);
                var puck = kind is ActionKind.Backhand or ActionKind.BackhandPass ? new Vector3(0.67f, 0, 0.8f)
                    : spec.IsShot || spec.NeedsPuck ? new Vector3(-0.70f, 0, 0.78f) : new Vector3(-(float)Stick.ReadySide, 0, (float)Stick.ReadyAhead) * 1.6f;
                var all = new List<Pose>();
                for (var t = -120; t < spec.Total + held + 30; t++)
                {
                    var k = t <= spec.Windup / 2 ? t : Mathf.Max(spec.Windup / 2, t - held);
                    var i = new MotionInput { Velocity = new Vector3(0, 0, 5), Blade = puck, Dt = 1 / 60f, Watch = new Vector3(0, 0, 9), Carrying = spec.NeedsPuck && k < spec.Windup };
                    if (k >= 0 && k < spec.Total)
                    {
                        (i.Action, i.Struck) = (kind, k >= spec.Windup);
                        i.Progress = k < spec.Windup ? k / (float)spec.Windup : k < spec.Windup + spec.Release ? 1 + (k - spec.Windup) / (float)spec.Release : 2 + (k - spec.Windup - spec.Release) / (float)spec.Recovery;
                        if (toward is float a) i.Toward = Quaternion.Euler(0, a, 0) * Vector3.forward;
                    }
                    fig.Draw(Vector3.zero, Math.PI / 2, i);
                    if (t >= -30) all.Add(Look(fig.Model, (t - held - spec.Windup) / 60f));
                }
                return all;
            }
            finally { UnityEngine.Object.DestroyImmediate(root.gameObject); }
        }

        private static string Say(List<Pose> p) => $"chest {Range(p, q => q.Chest):0.0} bend {Range(p, q => q.Bend):0.0} ({p.Min(q => q.Bend):0}..{p.Max(q => q.Bend):0}) tip {Range(p, q => q.Tip):0.0} hips {Range(p, q => q.Hips):0.0}"
            + $" side {100 * Range(p, q => q.At.x):0.0} up {100 * Range(p, q => q.At.y):0.0} on {100 * Range(p, q => q.At.z):0.0} cm feet {100 * p.Min(q => q.Apart):0}..{100 * p.Max(q => q.Apart):0} cm";

        [Test]
        public void HeIsNeverAStatue([Values("standing", "standing with the puck", "gliding", "gliding with the puck")] string what)
        {
            var p = Skate(8, i =>
            {
                i.Velocity = new Vector3(0, 0, what.StartsWith("glid") ? 5 : 0);
                if (what.EndsWith("puck")) (i.Carrying, i.Blade, i.Watch) = (true, new Vector3(-0.42f, 0, 1.12f), new Vector3(-0.42f, 0, 1.12f));
                return i;
            });
            Debug.Log($"{what}: {Say(p)}");
            Assert.That(Range(p, q => q.Chest) + Range(p, q => q.Bend) + Range(p, q => q.Tip), Is.GreaterThan(3f), "his trunk is frozen: " + Say(p));
            Assert.That(100 * (Range(p, q => q.At.x) + Range(p, q => q.At.y)), Is.GreaterThan(1f), "his weight never shifts: " + Say(p));
        }

        [Test]
        public void HeSkatesWithHisWholeBody([Values(false, true)] bool allOut)
        {
            var p = Skate(4, i =>
            {
                (i.Driving, i.Velocity, i.Push) = (true, new Vector3(0, 0, allOut ? 9 : 6), new Vector3(0, 0, 2.5f));
                (i.Hustle, i.HandOff) = (allOut, allOut ? 1 : 0);
                return i;
            });
            Debug.Log($"{(allOut ? "all out" : "cruising")}: {Say(p)}");
            Assert.That(Range(p, q => q.Chest), Is.GreaterThan(allOut ? 14f : 8f), Say(p));
            Assert.That(Range(p, q => q.Tip), Is.GreaterThan(3f), Say(p));
            Assert.That(100 * Range(p, q => q.At.x), Is.GreaterThan(5f), "from one leg to the other: " + Say(p));
        }

        [Test]
        public void HePassesWithHisWholeBody([Values(ActionKind.ForehandPass, ActionKind.BackhandPass, ActionKind.SaucerPass)] ActionKind kind)
        {
            var all = Do(kind);
            var p = all.Where(q => q.T > -ActionSpec.Of(kind).Windup / 60f && q.T < 0.35f).ToList();
            Debug.Log($"{kind}: {Say(p)}");
            Assert.That(Range(p, q => q.Hips), Is.GreaterThan(20f), Say(p));
            Assert.That(Range(p, q => q.Chest), Is.GreaterThan(25f), Say(p));
            Assert.That(100 * Range(p, q => q.At.z), Is.GreaterThan(kind == ActionKind.BackhandPass ? 4f : 6f), "his weight goes into it: " + Say(p));
            Assert.That(p.Max(q => q.Bend), Is.LessThan(52f), Say(p));
            // Shoulders first, and all the way through it: at its fastest near the puck, not a turn, a stop and another turn.
            var turn = p.Zip(p.Skip(1), (a, b) => (b.T, V: Mathf.Abs(Mathf.DeltaAngle(a.Chest, b.Chest)))).ToList();
            Assert.That(turn.OrderByDescending(q => q.V).First().T, Is.InRange(-0.2f, 0.12f), "fastest at the puck");
        }

        [Test]
        public void HeReachesInWithHisLegsAndHisShoulders([Values(ActionKind.PokeCheck, ActionKind.StickLift)] ActionKind kind)
        {
            var p = Do(kind).Where(q => q.T > -ActionSpec.Of(kind).Windup / 60f && q.T < 0.4f).ToList();
            Debug.Log($"{kind}: {Say(p)}");
            Assert.That(Range(p, q => q.Chest), Is.GreaterThan(12f), Say(p));
            Assert.That(100 * (Range(p, q => q.At.z) + Range(p, q => q.At.y)), Is.GreaterThan(6f), Say(p));
        }

        [Test]
        public void DownInFrontOfAShotHeGetsLowAndStaysAlive()
        {
            var p = Do(ActionKind.ShotBlock);
            var spec = ActionSpec.Of(ActionKind.ShotBlock);
            var down = p.Where(q => q.T > 0.05f && q.T < (spec.Release + spec.Recovery / 2) / 60f).ToList();
            Debug.Log($"block: {Say(p)}; down: {Say(down)}");
            Assert.That(100 * Range(p, q => q.At.y), Is.GreaterThan(25f), Say(p));
            Assert.That(Range(down, q => q.Bend) + Range(down, q => q.Chest), Is.GreaterThan(2f), "he's a statue once he's down: " + Say(down));
        }

        [Test]
        public void HoldingASlapShotHisFeetAreTogetherAndTheStepComesWithTheSwing()
        {
            var p = Do(ActionKind.SlapShot, held: 45);
            var spec = ActionSpec.Of(ActionKind.SlapShot);
            var waits = p.Where(q => q.T > -(spec.Windup + 45) / 60f + 0.35f && q.T < -(spec.Windup / 2) / 60f).ToList();
            var hits = p.Where(q => q.T > -0.02f && q.T < 0.1f).ToList();
            Debug.Log($"waiting: {Say(waits)}; hitting it: {Say(hits)}");
            Assert.That(waits.Max(q => q.Apart), Is.LessThan(0.52f), Say(waits));
            Assert.That(hits.Max(q => q.Apart), Is.GreaterThan(waits.Max(q => q.Apart) + 0.2f), Say(hits));
        }

        [Test]
        public void HeTurnsToWhatHesShootingAt([Values(ActionKind.WristShot, ActionKind.SnapShot, ActionKind.SlapShot)] ActionKind kind)
        {
            float Faces(float toward) => Do(kind, toward).OrderBy(q => Mathf.Abs(q.T)).First().Chest;
            var (ahead, left, right) = (Faces(0), Faces(-45), Faces(45)); // he has the puck on his left
            Debug.Log($"{kind}: faces {left:0} for 45 left, {ahead:0} straight ahead, {right:0} for 45 right");
            Assert.That(right - ahead, Is.GreaterThan(25f), "off to the side he isn't playing it from he opens right up");
            Assert.That(ahead - left, Is.GreaterThan(kind == ActionKind.WristShot ? -1f : 8f), "the other way as far as the puck lets him, and he drags a wrist shot from beside him");
            // And back to the way he's skating, without a spin on the way.
            var after = Do(kind, 45);
            Assert.That(Mathf.Abs(after.Last().Chest - Do(kind, 0).Last().Chest), Is.LessThan(12f));
            Assert.That(after.Zip(after.Skip(1), (a, b) => Mathf.Abs(Mathf.DeltaAngle(a.Hips, b.Hips))).Max(), Is.LessThan(12f), "degrees in a frame");
        }

        [Test]
        public void AGoaliesShouldersGoToTheSideHesSaving()
        {
            var root = new GameObject("Alive").transform;
            try
            {
                MoveSheet.Now = MoveSheet.Built();
                var fig = new SkaterFigure("Goalie", true, 1, 1.88f, 0.4f, root, null);
                var seen = 0;
                foreach (var save in MoveSheet.Now.Saves.ToList())
                {
                    var rig = new SaveRig(fig.Model, save);
                    rig.Go(rig.From);
                    var p = new List<Pose>();
                    var xs = 0f;
                    for (var n = 0; n < rig.Length * 60; n++, rig.Step())
                    {
                        p.Add(Look(fig.Model, rig.At));
                        if (Mathf.Abs(rig.At) < 0.02f) xs = rig.Puck.x;
                    }
                    var before = p.First().Chest;
                    var most = p.Where(q => q.T > -0.1f && q.T < 0.3f).Select(q => Mathf.DeltaAngle(before, q.Chest)).OrderByDescending(Mathf.Abs).First();
                    Debug.Log($"{save.Name}: puck {xs:0.00} turns {most:0} ({Say(p)})");
                    if (Mathf.Abs(xs) < 0.6f) continue; // in close he shuts up round it instead
                    seen++;
                    Assert.That(most * Mathf.Sign(xs), Is.InRange(8f, 45f), $"{save.Name}: his shoulders go to it, not away from it");
                }
                Assert.That(seen, Is.GreaterThan(6));
            }
            finally { UnityEngine.Object.DestroyImmediate(root.gameObject); }
        }
    }
}
