#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HockeyGM.Match;
using HockeyGM.Match.Contract;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Physics;
using HockeyGM.Match.Sim;
using HockeyGM.Match.View;
using NUnit.Framework;
using UnityEngine;

namespace HockeyGM.Game.Tests
{
    /// <summary>How a stride runs: one movement with nothing in it that jumps, the arms and shoulders against the legs, stiller with the puck, and every man's his own.</summary>
    public class StrideTests
    {
        private const float Frame = 1 / 120f;
        private static readonly Bone[] Watched = { Bone.Hips, Bone.Chest, Bone.ShinL, Bone.ShinR, Bone.FootL, Bone.FootR, Bone.HandL, Bone.HandR };

        private sealed class Moment
        {
            public float Phase, Chest;
            public Vector3[] At = Array.Empty<Vector3>();
            public Vector3 Of(Bone b) => At[Array.IndexOf(Watched, b)] - new Vector3(At[0].x, 0, At[0].z);
        }

        private static MotionInput Doing(string what, float t)
        {
            var i = new MotionInput { Driving = true, Blade = new Vector3(-(float)Stick.ReadySide, 0, (float)Stick.ReadyAhead) * 1.6f, Watch = new Vector3(0, 0, 12), Dt = Frame };
            var (v, push) = (new Vector3(0, 0, 6), new Vector3(0, 0, 2.5f));
            switch (what)
            {
                case "easy": (v.z, push.z) = (5, 0.8f); break;
                case "all out": (v.z, i.Hustle, i.HandOff) = (9, true, 1); break;
                case "getting going": (v.z, push.z, i.Hustle) = (2.2f, 7, true); break;
                case "puck": (v.z, i.Carrying, i.Blade) = (7, true, new Vector3(-0.42f, 0, 1.12f)); break;
                case "crossing over": (push, i.Spin) = (new Vector3(6.5f, 0, 1), 6.5f / 6 * Mathf.Rad2Deg); break;
                case "backward": (v.z, push.z) = (-4, -1.5f); break;
                case "getting going backward": (v.z, push.z) = (-3, -4); break;
                case "crossing over backward": (v.z, push, i.Spin) = (-5, new Vector3(5.5f, 0, -0.5f), -5.5f / 5 * Mathf.Rad2Deg); break;
                case "stopping": // hard, turned side on to the way he's still going
                    v = new Vector3(0, 0, Mathf.Max(0.3f, 8 - 11 * Mathf.Max(0, t)));
                    if (t > 0) (v, push) = (Quaternion.Euler(0, Mathf.Min(180, 490 * t), 0) * v, Quaternion.Euler(0, Mathf.Min(180, 490 * t), 0) * new Vector3(0, 0, v.z > 0.31f ? -11 : 0));
                    break;
                case "turning round": // forward to backward, still going the same way
                    (v, push) = (Quaternion.Euler(0, Mathf.Clamp(490 * t, 0, 180), 0) * new Vector3(0, 0, 6.5f), Vector3.zero);
                    break;
                case "from a stop":
                    v.z = Mathf.Min(9, 5 * Mathf.Max(0, t));
                    (push.z, i.Driving, i.Hustle, i.HandOff) = (t > 0 ? Mathf.Lerp(8, 2.5f, v.z / 9) : 0, t > 0, t > 0, Mathf.Clamp01(3 * t - 3));
                    break;
            }
            if (i.Carrying) i.Watch = i.Blade;
            (i.Velocity, i.Push) = (v, push);
            return i;
        }

        private static List<Moment> Skate(string what, float seconds, string? who = null)
        {
            var root = new GameObject("Stride").transform;
            try
            {
                var fig = new SkaterFigure("Skater", false, 1, 1.85f, 0.4f, root, null);
                if (who != null) fig.Motion.Own(who);
                var o = new List<Moment>();
                for (var n = -240; n < seconds / Frame; n++)
                {
                    fig.Motion.Step(Doing(what, n * Frame));
                    if (n < 0) continue;
                    var m = fig.Model;
                    var ahead = Quaternion.Inverse(m.Root.rotation) * m.Facing(Bone.Chest) * Vector3.forward;
                    o.Add(new Moment { Phase = fig.Motion.Phase, Chest = Mathf.Atan2(ahead.x, ahead.z) * Mathf.Rad2Deg, At = Watched.Select(m.At).ToArray() });
                }
                return o;
            }
            finally { UnityEngine.Object.DestroyImmediate(root.gameObject); }
        }

        /// <summary>How suddenly anything changes the way it's going, in centimetres from one frame to the next.</summary>
        private static (float, string) Jolt(List<Moment> all)
        {
            var (most, where) = (0f, "");
            for (var n = 2; n < all.Count; n++)
                for (var b = 0; b < Watched.Length; b++)
                {
                    var by = 100 * (all[n].At[b] - 2 * all[n - 1].At[b] + all[n - 2].At[b]).magnitude;
                    if (by > most) (most, where) = (by, $"{Watched[b]} at {all[n].Phase:0.00}");
                }
            return (most, where);
        }

        [Test]
        public void NothingJumps([Values("easy", "all out", "getting going", "puck", "crossing over", "backward", "getting going backward", "crossing over backward", "from a stop", "stopping", "turning round")] string what)
        {
            var (most, where) = Jolt(Skate(what, 3, "Coleford7"));
            Assert.That(most, Is.LessThan(3.6f), where);
        }

        /// <summary>What a person tells him, a while after he has set off up the ice: which way (degrees), how hard, and which buttons.</summary>
        private static (float Way, float Push, IntentButtons Held) Told(string what, float t) => t < 0 ? (0, 1, what == "to forward" ? IntentButtons.Backskate : IntentButtons.None) : what switch
        {
            "stop" => (180, t > 0.75f ? 0 : 1, IntentButtons.None),
            "stop and go" => (180, 1, IntentButtons.None),
            "cut" => (90, 1, IntentButtons.None),
            "turn" => (Mathf.Min(180, 200 * t), 1, IntentButtons.None),
            "weave" => (60 * Mathf.Sin(4 * t), 1, IntentButtons.None),
            "to backward" => (0, 1, IntentButtons.Backskate),
            "coast" => (0, 0, IntentButtons.None),
            _ => (0, 1, IntentButtons.None),
        };

        /// <summary>
        /// Going from one thing to another, skated by the core as it is in a match: his feet and hands go there, they aren't suddenly
        /// there, and his hands stay on his stick. (A skate jumped 14 cm in a stop, and his top hand came 17 cm off the stick in a weave.)
        /// </summary>
        [Test]
        public void GoingFromOneThingToAnotherNothingJumps([Values("stop", "stop and go", "cut", "turn", "weave", "to backward", "to forward", "coast")] string what, [Values] bool puck)
        {
            const float before = 2, after = 1.6f;
            var match = new HockeyGM.Match.Sim.Match(ContractJson.ReadSetup(File.ReadAllText(Path.Combine(Fixtures.Dir, "game-243.setup.json"))));
            var p = match.Players.First(q => !q.IsGoalie && q.Hand == 1);
            (p.Position, p.Velocity, p.Facing, p.Energy) = (new Vec2(-24, 0), Vec2.Zero, 0, 100);
            p.Blade = Stick.Target(p);
            var root = new GameObject("Course").transform;
            try
            {
                var fig = new SkaterFigure("Skater", false, 1, 1.85f, 0.4f, root, null);
                var all = new List<Moment>();
                var off = 0f;
                for (var tick = 0; tick < 60 * (before + after); tick++)
                {
                    var t = tick / 60f - before;
                    var was = (p.Position, p.Velocity, p.Facing, p.Blade);
                    var (way, push, held) = Told(what, t);
                    p.Intent = SkaterIntent.Skate(Vec2.FromAngle(way * Mathf.Deg2Rad) * push, push, held | IntentButtons.Direct | IntentButtons.Person);
                    Skating.Step(p, 1, CoreInfo.Dt);
                    Stick.Step(p, CoreInfo.Dt, null, puck);
                    for (var half = 0.5f; half <= 1; half += 0.5f)
                    {
                        var blade = Coords.ToUnity(was.Blade + (p.Blade - was.Blade) * half, 0.015);
                        var facing = MatchFrame.LerpAngle(was.Facing, p.Facing, half);
                        fig.Draw(Coords.ToUnity(was.Position + (p.Position - was.Position) * half), facing, new MotionInput
                        {
                            Velocity = Coords.ToUnity(p.Velocity), Push = Coords.ToUnity(p.Velocity - was.Velocity) * 60, Driving = push > 0, Blade = blade, Dt = Frame,
                            HandOff = (float)p.HandOff, Carrying = puck, Watch = puck ? blade : new Vector3(20, 0, 5),
                        });
                        if (t < -0.1f) continue;
                        // (Turned with him, so that what's measured is how he moves over the ice.)
                        all.Add(new Moment { Phase = t, At = Watched.Select(b => fig.Model.Root.rotation * fig.Model.At(b)).ToArray() });
                        off = Mathf.Max(off, fig.Motion.HandGap);
                    }
                }
                var (most, where) = Jolt(all);
                Assert.That(most, Is.LessThan(5), where);
                Assert.That(off, Is.LessThan(0.04f), "his top hand is on the stick");
            }
            finally { UnityEngine.Object.DestroyImmediate(root.gameObject); }
        }

        [Test]
        public void HisArmsAndShouldersGoAgainstHisLegs()
        {
            foreach (var what in new[] { "easy", "all out" })
            {
                var all = Skate(what, 4);
                // Where in the stride his free hand and his left skate are furthest forward: half a stride apart, more or less.
                var skate = all.OrderBy(m => m.Of(Bone.FootL).z).First();
                var hand = all.OrderByDescending(m => m.Of(Bone.HandL).z).First();
                Assert.That(Mathf.Abs(Mathf.DeltaAngle(360 * skate.Phase, 360 * hand.Phase)), Is.LessThan(50), $"{what}: that arm is forward as that leg is back");
                var turned = all.OrderByDescending(m => m.Chest).First();
                Assert.That(Mathf.Abs(Mathf.DeltaAngle(360 * skate.Phase, 360 * turned.Phase)), Is.LessThan(50), $"{what}: and that shoulder");
                Assert.That(all.Min(m => m.Of(Bone.HandL).x) < -0.24f && all.Max(m => m.Of(Bone.HandL).x) < -0.10f, $"{what}: it doesn't cross his middle");
            }
            float Swing(List<Moment> a) => a.Max(m => m.Of(Bone.HandL).z) - a.Min(m => m.Of(Bone.HandL).z);
            Assert.That(Swing(Skate("all out", 3)), Is.InRange(0.45f, 0.80f));
            Assert.That(Swing(Skate("easy", 4)), Is.InRange(0.18f, 0.45f));
        }

        [Test]
        public void BackwardHeSitsDownToGetGoingAndComesUpAgain()
        {
            List<Moment> easy = Skate("backward", 3), hard = Skate("getting going backward", 3);
            Assert.That(easy.Average(m => m.Of(Bone.Hips).y) - hard.Average(m => m.Of(Bone.Hips).y), Is.GreaterThan(0.04f), "lower, pushing");
            float Wide(List<Moment> a) => a.Max(m => m.Of(Bone.FootR).x) - a.Min(m => m.Of(Bone.FootL).x);
            Assert.That(Wide(hard), Is.GreaterThan(Wide(easy) + 0.05f), "and he cuts wider");
        }

        [Test]
        public void HisOutsideSkateCrossesInFrontOfTheOther([Values("crossing over", "crossing over backward")] string what)
        {
            var all = Skate(what, 4);
            // (Turning to his right, his left skate is the outside one.)
            var over = all.Where(m => m.Of(Bone.FootL).x > m.Of(Bone.FootR).x + 0.05f).ToList();
            Assert.That(over, Is.Not.Empty, "his feet cross");
            Assert.That(over.Min(m => m.Of(Bone.FootL).z - m.Of(Bone.FootR).z), Is.GreaterThan(0.10f), "clear of each other, the outside one in front");
            Assert.That(all.Count(m => m.Of(Bone.FootR).x > m.Of(Bone.FootL).x + 0.30f), Is.GreaterThan(all.Count / 4), "and come apart again");
        }

        [Test]
        public void WithThePuckHisLegsSkateAndTheRestOfHimIsStill()
        {
            float Turns(List<Moment> a) => a.Max(m => m.Chest) - a.Min(m => m.Chest);
            Assert.That(Turns(Skate("puck", 3)), Is.LessThan(0.5f * Turns(Skate("easy", 4))));
        }

        [Test]
        public void NoTwoMenSkateAlike()
        {
            float Reach(string who) => Skate("all out", 3, who).Max(m => -m.Of(Bone.FootL).z);
            var men = new[] { "Coleford7", "Haight12", "Moreau3", "Lindqvist41", "Petrov88" };
            var all = men.Select(Reach).ToList();
            Assert.That(all.Max() - all.Min(), Is.GreaterThan(0.02f));
            Assert.That(Reach(men[0]), Is.EqualTo(all[0]), "but a man's stride is his own");
            // And nor are his own all one length.
            var one = Skate("all out", 6, men[1]);
            var strides = new List<float> { 0 };
            for (var n = 1; n < one.Count; n++)
            {
                if (one[n].Phase < one[n - 1].Phase) strides.Add(0);
                strides[^1] = Mathf.Max(strides[^1], -one[n].Of(Bone.FootL).z);
            }
            var whole = strides.Skip(1).Take(strides.Count - 2).ToList();
            Assert.That(whole.Max() - whole.Min(), Is.GreaterThan(0.008f));
        }
    }
}
