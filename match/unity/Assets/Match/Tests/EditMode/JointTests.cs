#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Physics;
using HockeyGM.Match.Sim;
using HockeyGM.Match.View;
using NUnit.Framework;
using UnityEngine;
using CoreMatch = HockeyGM.Match.Sim.Match;

namespace HockeyGM.Game.Tests
{
    /// <summary>The owner's rule: no joint of anybody ever goes where a body's doesn't, whatever he's doing (Joints; docs/hockey-motion-notes.md, "What a body can do").</summary>
    public sealed class JointTests
    {
        private static readonly Bone[] Bones = (Bone[])Enum.GetValues(typeof(Bone));

        /// <summary>The worst joint of a man as he's drawn, and by how much.</summary>
        private static (float Past, Bone At) Worst(PlayerModel m)
        {
            var worst = (0f, Bone.Hips);
            foreach (var b in Bones)
            {
                var past = m.Past(b);
                if (past > worst.Item1) worst = (past, b);
            }
            return worst;
        }

        /// <summary>Whatever a joint is told, what comes back is something it can do, and what it can do it's left alone with.</summary>
        [Test]
        public void EveryJointStaysInItsRange([Values(false, true)] bool goalie)
        {
            var root = new GameObject("Man").transform;
            try
            {
                var m = new PlayerModel(goalie, root, false);
                var any = new System.Random(5);
                float R() => (float)(any.NextDouble() * 2 - 1);
                foreach (var b in Bones.Where(b => b != Bone.Hips))
                    for (var k = 0; k < 400; k++)
                    {
                        m.Turn(Joints.Parent(b), Quaternion.identity);
                        m.Turn(b, new Quaternion(R(), R(), R(), R()).normalized);
                        Assert.That(m.Past(b), Is.LessThan(0.5f), $"{b}: {m.Joint(b)}");
                        var held = Quaternion.Inverse(m.Root.rotation) * m.Facing(b);
                        m.Turn(b, held);
                        Assert.That(Quaternion.Angle(held, Quaternion.Inverse(m.Root.rotation) * m.Facing(b)), Is.LessThan(0.5f), $"{b} moved when asked to stay");
                    }
            }
            finally { UnityEngine.Object.DestroyImmediate(root.gameObject); }
        }

        /// <summary>The figures against the tables they're from, so nobody loosens one to get a pose to work.</summary>
        [Test]
        public void TheRangesAreABodys()
        {
            Assert.That(Joints.Elbow, Is.InRange(135, 155));
            Assert.That(Joints.Forearm, Is.InRange(70, 90));
            Assert.That(Joints.WristBend, Is.InRange(60, 80));
            Assert.That(Joints.WristThumb, Is.InRange(15, 25));
            Assert.That(Joints.WristLittle, Is.InRange(30, 45));
            Assert.That(Joints.ArmBack, Is.InRange(40, 60));
            Assert.That(Joints.ArmAcross, Is.InRange(40, 50));
            Assert.That(Joints.ArmUp, Is.InRange(140, 180));
            Assert.That(Joints.HipForward, Is.InRange(110, 130));
            Assert.That(Joints.HipBack, Is.InRange(15, 30));
            Assert.That(Joints.HipOut, Is.InRange(40, 50));
            Assert.That(Joints.HipTurnedIn, Is.InRange(35, 45));
            Assert.That(Joints.Knee, Is.InRange(135, 155));
            Assert.That(Joints.NeckTurn, Is.InRange(60, 85));
        }

        private static readonly ActionKind[] Actions = ((ActionKind[])Enum.GetValues(typeof(ActionKind))).Where(a => a != ActionKind.None).ToArray();

        [Test]
        public void NothingASkaterDoesBreaksAJoint([ValueSource(nameof(Actions))] ActionKind kind, [Values(1, -1)] int hand, [Values(0f, 8f)] float pace)
        {
            var root = new GameObject("Skater").transform;
            try
            {
                var fig = new SkaterFigure("Skater", false, hand, 1.85f, 0.4f, root, null);
                var spec = ActionSpec.Of(kind);
                foreach (var side in new[] { -0.8f, 0, 0.9f })
                    for (var k = -30; k < spec.Total + 20; k++)
                    {
                        var i = new MotionInput { Blade = new Vector3(side * hand, 0, 0.8f), Velocity = new Vector3(0, 0, pace), Carrying = k < spec.Windup, Driving = pace > 0, Watch = new Vector3(3 * side, 0, 4), Dt = 1 / 60f };
                        if (k >= 0 && k < spec.Total)
                        {
                            i.Action = kind;
                            i.Struck = k >= spec.Windup;
                            i.Progress = k < spec.Windup ? k / (float)Math.Max(1, spec.Windup) : k < spec.Windup + spec.Release ? 1 + (k - spec.Windup) / (float)spec.Release : 2 + (k - spec.Windup - spec.Release) / (float)Math.Max(1, spec.Recovery);
                        }
                        fig.Draw(Vector3.zero, Math.PI / 2, i);
                        var (past, at) = Worst(fig.Model);
                        Assert.That(past, Is.LessThan(0.5f), $"{at} at tick {k}, the blade {side}: {fig.Model.Joint(at)}");
                    }
            }
            finally { UnityEngine.Object.DestroyImmediate(root.gameObject); }
        }

        [Test]
        public void NothingAGoalieDoesBreaksAJoint([Values(GoalieStance.Stand, GoalieStance.Butterfly, GoalieStance.Rvh, GoalieStance.Vh)] GoalieStance stance, [Values(HoldKind.None, HoldKind.Body, HoldKind.Cover)] HoldKind hold)
        {
            var root = new GameObject("Goalie").transform;
            try
            {
                var fig = new SkaterFigure("Goalie", true, 1, 1.85f, 0.4f, root, null);
                var any = new System.Random(9);
                var body = new GoalieBody();
                body.Reset();
                (body.Stance, body.Hold, body.Side, body.Down) = (stance, hold, stance is GoalieStance.Rvh or GoalieStance.Vh ? 1 : 0, stance == GoalieStance.Stand ? 0 : 1);
                for (var k = 0; k < 400; k++)
                {
                    if (k % 20 == 0)
                    {
                        // Anywhere a glove can go.
                        body.Glove = new Vec3(0.15 + 0.45 * any.NextDouble(), 0.05 + 0.75 * any.NextDouble(), 0.1 + 1.2 * any.NextDouble());
                        body.Blocker = new Vec3(0.15 + 0.35 * any.NextDouble(), -0.15 - 0.6 * any.NextDouble(), 0.2 + 0.9 * any.NextDouble());
                        body.Kick = any.NextDouble() * 0.5 - 0.25;
                        body.Move = (GoalieMove)any.Next(Enum.GetValues(typeof(GoalieMove)).Length);
                    }
                    fig.Draw(Vector3.zero, Math.PI / 2, new MotionInput { Keeper = body, Blade = new Vector3(0, 0, 0.55f), Watch = new Vector3(6 * Mathf.Sin(k / 20f), 0, 8 * Mathf.Cos(k / 20f)), Velocity = new Vector3(2 * Mathf.Sin(k / 15f), 0, 0), Dt = 1 / 60f });
                    var (past, at) = Worst(fig.Model);
                    Assert.That(past, Is.LessThan(0.5f), $"{at} at {k}: {fig.Model.Joint(at)}");
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(root.gameObject); }
        }

        /// <summary>
        /// He closes the ice by driving his knees into it: whatever pad lies flat, the knee behind it is down on its stack, not sticking up over
        /// the top edge or out through the face, and the skate is out behind the toe of it.
        /// </summary>
        [Test]
        public void HisKneesAreDownWhenHisPadsAre([Values(GoalieStance.Butterfly, GoalieStance.Rvh, GoalieStance.Vh)] GoalieStance stance, [Values(0f, 1.5f, -1.5f)] float slide)
        {
            var root = new GameObject("Goalie").transform;
            try
            {
                var fig = new SkaterFigure("Goalie", true, 1, 1.85f, 0.4f, root, null);
                var body = new GoalieBody();
                body.Reset();
                (body.Stance, body.Side, body.Down) = (stance, stance == GoalieStance.Butterfly ? 0 : 1, 1);
                (body.Glove, body.Blocker) = GoalieGear.Hands(stance, body.Side);
                for (var k = 0; k < 90; k++) fig.Draw(Vector3.zero, Math.PI / 2, new MotionInput { Keeper = body, Blade = new Vector3(0, 0, 0.55f), Watch = new Vector3(0, 0, 8), Velocity = new Vector3(slide, 0, 0), Dt = 1 / 60f });
                for (var k = 0; k < 2; k++)
                {
                    if (stance == GoalieStance.Rvh && k == 1 || stance == GoalieStance.Vh && k == 0) continue; // that leg's up
                    var (middle, turn) = fig.Model.PadAt(k);
                    var knee = fig.Model.At(k == 0 ? Bone.ShinL : Bone.ShinR);
                    var ankle = fig.Model.At(k == 0 ? Bone.FootL : Bone.FootR);
                    Assert.That(Mathf.Abs((turn * Vector3.up).y), Is.LessThan(0.15f), "the pad lies flat");
                    Assert.That(knee.y, Is.LessThan(0.19f), $"knee {k}, {knee}: the top edge of the pad is at 0.28");
                    var behind = Quaternion.Inverse(turn) * (knee - middle);
                    Assert.That(behind.z, Is.LessThan(-0.03f), $"knee {k} is behind the pad: {behind}");
                    Assert.That(Mathf.Abs(ankle.x), Is.GreaterThan(Mathf.Abs(knee.x) + 0.15f), $"the skate's out past the knee: {ankle}, {knee}");
                    Assert.That(ankle.z, Is.LessThan(knee.z), "and behind it");
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(root.gameObject); }
        }

        /// <summary>
        /// A minute of AI hockey, with its hits and falls and saves: no joint of anybody is ever out of range, and it isn't only because
        /// they were stopped there: the animation seldom asks for more, and it doesn't cost him his hold of the stick.
        /// </summary>
        [Test]
        public void NobodyIsEverBentOutOfShapeInAGame()
        {
            var setup = GrayBoxTests.Setup();
            var m = new CoreMatch(setup);
            var ai = new HockeyGM.Match.AI.TeamAI(setup);
            var view = MatchView.Build(m);
            try
            {
                MatchFrame a = new MatchFrame(), b = new MatchFrame();
                b.Capture(m);
                var asked = new Dictionary<(bool, Bone), int>();
                int skaters = 0, goalies = 0, loose = 0;
                var worst = (0f, "");
                for (var t = 0; t < 60 * 60; t++)
                {
                    var input = new TickInput();
                    ai.Produce(m, input);
                    a.CopyFrom(b);
                    m.Step(input);
                    b.Capture(m);
                    view.Apply(a, b, 1, dt: 1 / 60f);
                    foreach (var p in m.Players)
                    {
                        if (!p.OnIce) continue;
                        var f = view.Figure(p.Index);
                        if (p.IsGoalie) goalies++;
                        else skaters++;
                        var (past, at) = Worst(f.Model);
                        if (past > worst.Item1) worst = (past, $"{at} of {p.Setup.Pos} doing {p.Action} at tick {t}, down {p.DownTicks}: {f.Model.Joint(at)}");
                        foreach (var j in Bones) if (f.Model.Asked[(int)j] > 15) asked[(p.IsGoalie, j)] = asked.TryGetValue((p.IsGoalie, j), out var n) ? n + 1 : 1;
                        if (!p.IsGoalie && p.DownTicks == 0 && f.Motion.HandGap > 0.03f) loose++;
                    }
                }
                Debug.Log($"JOINTS worst {worst.Item1:0.00} {worst.Item2}; asked over 15 past: {string.Join(", ", asked.OrderByDescending(x => x.Value).Take(8).Select(x => $"{(x.Key.Item1 ? "goalie" : "skater")} {x.Key.Item2} {100f * x.Value / (x.Key.Item1 ? goalies : skaters):0.0}%"))}; hands off the stick {100f * loose / skaters:0.0}%");
                Assert.That(worst.Item1, Is.LessThan(0.5f), worst.Item2);
                // (From one minute of hockey to another the right hand goes from 1.5% to 2.4%, nearly all of it plain skating.)
                foreach (var ((goalie, bone), n) in asked) Assert.That(n, Is.LessThan((goalie ? goalies : skaters) * 0.028f), $"{bone} is asked for more than it can do");
                Assert.That(loose, Is.LessThan(skaters * 0.02f), "hands off the stick");
            }
            finally { UnityEngine.Object.DestroyImmediate(view.gameObject); }
        }
    }
}
