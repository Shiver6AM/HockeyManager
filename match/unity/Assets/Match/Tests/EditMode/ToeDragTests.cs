#nullable enable
using System;
using System.Collections.Generic;
using HockeyGM.Match.Sim;
using NUnit.Framework;
using UnityEngine;

namespace HockeyGM.Game.Tests
{
    /// <summary>Stage 15.17: a toe drag looks like one. The wrists roll over, the toe comes round the puck with the heel up, and it's pulled in.</summary>
    public sealed class ToeDragTests
    {
        private const int Pull = 4, Across = 30;

        private sealed class Seen
        {
            public int T;
            public float Gap;
            public Vector3 Puck, Blade, Along, Face, TopHand, LowHand, Hips;
        }

        /// <summary>Out wide, pulled in to his feet, held there, then taken across (or let go at the net), a sixtieth of a second at a time.</summary>
        private static List<Seen> Take(int hand, bool drag, bool shoot)
        {
            var man = new GameObject("Dragger").transform;
            try
            {
                var fig = new SkaterFigure("Dragger", false, hand, 1.85f, 0.4f, man, null);
                var spec = ActionSpec.Of(ActionKind.SnapShot);
                Vector3 wide = new Vector3(-1.28f * hand, 0, 0.58f), feet = new Vector3(-0.36f * hand, 0, 0.62f), over = new Vector3(0.9f * hand, 0, 0.7f);
                var at = wide;
                var seen = new List<Seen>();
                for (var t = -40; t < 80; t++)
                {
                    at = Vector3.MoveTowards(at, t < Pull ? wide : t < Across || shoot ? feet : over, (t < Across ? 6 : 8) / 60f);
                    var i = new MotionInput { Blade = at, Dt = 1 / 60f, Carrying = true, Toe = drag && t >= Pull && t < Across, Velocity = new Vector3(0, 0, 4), Watch = new Vector3(0, 0, 9) };
                    if (shoot && t >= Across && t - Across < spec.Total)
                    {
                        var n = t - Across;
                        i.Action = ActionKind.SnapShot;
                        i.Progress = n < spec.Windup ? n / (float)spec.Windup : n < spec.Windup + spec.Release ? 1 + (n - spec.Windup) / (float)spec.Release : 2 + (n - spec.Windup - spec.Release) / (float)spec.Recovery;
                        i.Struck = n >= spec.Windup;
                        i.Carrying = n < spec.Windup;
                    }
                    fig.Draw(Vector3.zero, Math.PI / 2, i);
                    var turn = fig.Model.Stick.localRotation;
                    // Out from the forehand side of the blade, the side the puck is on.
                    var face = Vector3.Cross(turn * Vector3.left, turn * Vector3.forward) * hand;
                    seen.Add(new Seen
                    {
                        T = t, Gap = fig.Motion.HandGap, Puck = at, Blade = fig.Motion.BladeAt, Along = (turn * new Vector3(-1, 0, 1)).normalized, Face = face, Hips = fig.Model.At(Bone.Hips),
                        TopHand = fig.Model.At(hand > 0 ? Bone.HandR : Bone.HandL), LowHand = fig.Model.At(hand > 0 ? Bone.HandL : Bone.HandR),
                    });
                }
                return seen;
            }
            finally { UnityEngine.Object.DestroyImmediate(man.gameObject); }
        }

        [TestCase(1)]
        [TestCase(-1)]
        public void TheToeComesRoundThePuckWithTheHeelUp(int hand)
        {
            var (with, without) = (Take(hand, true, false), Take(hand, false, false));
            for (var k = 0; k < with.Count; k++)
            {
                var (x, plain) = (with[k], without[k]);
                if (x.T < Pull + 12 || x.T >= Across) continue;
                // The face of the blade looks out at the net with the puck just carried; rolled over, it looks in across him.
                Assert.That(plain.Face.z, Is.GreaterThan(0.4f), $"facing the net without it at {x.T}");
                Assert.That(x.Face.z, Is.LessThan(0.1f), $"turned right round to pull it in at {x.T}"); // (as far as a real arm rolls it: JointTests)
                Assert.That(x.Face.x * hand, Is.GreaterThan(0.3f), $"and in across him at {x.T}");
                Assert.That(x.Along.y, Is.LessThan(-0.25f), $"on its toe at {x.T}");
                Assert.That(Vector3.Distance(x.Blade, x.Puck), Is.LessThan(0.12f), $"the blade is on the puck at {x.T}");
                Assert.That(x.TopHand.y, Is.GreaterThan(plain.TopHand.y), $"his top hand comes up at {x.T}");
                Assert.That(x.TopHand.z, Is.GreaterThan(x.Hips.z + 0.15f), $"and out in front of him at {x.T}");
            }
        }

        [TestCase(1, false)]
        [TestCase(-1, false)]
        [TestCase(1, true)]
        [TestCase(-1, true)]
        public void BothHandsStayOnAndNothingJumps(int hand, bool shoot)
        {
            var s = Take(hand, true, shoot);
            for (var k = 30; k < s.Count; k++)
            {
                Assert.That(s[k].Gap, Is.LessThan(shoot ? 0.13f : 0.08f), $"both hands on the stick at {s[k].T}"); // (straight from the drag into a shot, his palm is a moment behind)
                Assert.That((s[k].TopHand - s[k - 1].TopHand).magnitude * 60, Is.LessThan(15), $"his top hand jumps at {s[k].T}");
                Assert.That((s[k].LowHand - s[k - 1].LowHand).magnitude * 60, Is.LessThan(15), $"his low hand jumps at {s[k].T}");
            }
        }
    }
}
