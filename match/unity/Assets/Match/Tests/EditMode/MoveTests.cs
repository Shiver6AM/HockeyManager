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
    /// <summary>The animation studio: movements as a file, every joint moved and turned by hand, and goalies' saves made for where the puck comes.</summary>
    public sealed class MoveTests
    {
        private Transform _root = null!;
        private PlayerModel _man = null!, _goalie = null!;
        private int _kept;

        [SetUp]
        public void Begin()
        {
            _root = new GameObject("Studio").transform;
            (_man, _goalie) = (new PlayerModel(false, _root, false), new PlayerModel(true, _root, false));
            _kept = 0;
        }

        [TearDown]
        public void End()
        {
            MoveSheet.Now = MoveSheet.Built();
            UnityEngine.Object.DestroyImmediate(_root.gameObject);
        }

        private MoveDesk Desk(MoveSheet? sheet = null) => new MoveDesk(_man, _goalie, sheet ?? new MoveSheet(), _ => _kept++);

        private static IEnumerable<(MoveGroup, string, int, float)> Everything()
        {
            foreach (var hand in new[] { 1, -1 })
            {
                foreach (var k in MoveDesk.ShotKinds) yield return (MoveGroup.Shot, k.Name, hand, 0);
                foreach (var k in MoveSheet.Passes) yield return (MoveGroup.Pass, k.Name, hand, 7);
                foreach (var k in MoveSheet.Skating) yield return (MoveGroup.Skate, k, hand, 0);
            }
        }

        [Test]
        public void TheFileReadsBackAsItWasWritten()
        {
            var built = MoveSheet.Built();
            Assert.That(MoveSheet.Read(built.Write()).Write(), Is.EqualTo(built.Write()));
            Assert.That(built.Changed().All, Is.Empty, "nothing of the game's own is kept as if it had been changed");
            Assert.That(built.Saves.Count(), Is.GreaterThanOrEqualTo(8));
        }

        [Test]
        public void AFileThatIsWrongIsRefused()
        {
            foreach (var bad in new[] { "0 | Hips 0 0 0 0 0 0", "move Shot", "move Shot | Slap\n0 | Hips 0 0", "move Shot | Slap\n0 | Tail 0 0 0 0 0 0", "move Shot | Slap\n0 | Hips 0 0 0 0 0 x",
                "move Shot | Slap\n0.2 | Slide 0.1\n0.1 | Slide 0", "move Skate | Striding\n1.2 | Slide 0", "move Save | One | aim 0 1 | with Glove\n0 | Down 1" })
                Assert.Throws<FormatException>(() => MoveSheet.Read(bad), bad);
        }

        [Test]
        public void PutOnHimWithNothingChangedHeStaysAsHeWas()
        {
            var bones = (Bone[])Enum.GetValues(typeof(Bone));
            var (worst, where) = (0f, "");
            var desk = Desk();
            foreach (var (group, name, hand, pace) in Everything())
            {
                desk.Open(group, name, hand, pace);
                for (var n = 0; n < 5; n++)
                {
                    desk.Go(Mathf.Lerp(desk.From, desk.To, n / 5f));
                    var was = bones.Select(b => _man.At(b)).ToArray();
                    var (blade, stick) = (desk.Rig.Motion.BladeAt, _man.Stick.localPosition);
                    new Posing(_man).Apply(new MovePose(), hand, ref blade, SkaterMotion.StickLength, desk.Rig.Motion.BothHands ? 0 : 1);
                    for (var b = 0; b < bones.Length; b++)
                        if ((_man.At(bones[b]) - was[b]).magnitude is var off && off > worst) (worst, where) = (off, $"{name} {bones[b]} at {desk.At:0.00}, shooting {(hand > 0 ? "left" : "right")}");
                    Assert.That((_man.Stick.localPosition - stick).magnitude, Is.LessThan(0.002f), name + ": the stick");
                }
            }
            Assert.That(worst, Is.LessThan(0.03f), where);
        }

        [TestCase(1)]
        [TestCase(-1)]
        public void EveryJointGoesWhereItsPutAndTheRestStaysPut(int hand)
        {
            var desk = Desk();
            var tried = 0;
            foreach (var (name, at) in new[] { ("Wrist", -0.1f), ("Wrist", -0.15f), ("Slap", 0.1f) })
                foreach (var node in new[] { Node.LeftSkate, Node.RightSkate, Node.TopHand, Node.Blade, Node.Stick, Node.Hips, Node.LeftKnee, Node.Chest })
                    for (var axis = 0; axis < 3; axis++)
                    {
                        desk = Desk();
                        desk.Open(MoveGroup.Shot, name, hand);
                        desk.Go(at);
                        var by = Vector3.zero;
                        by[axis] = 0.04f;
                        if (node == Node.Chest && axis == 1 || node == Node.Blade || node == Node.LeftKnee) continue;
                        var was = ((Node[])Enum.GetValues(typeof(Node))).ToDictionary(n => n, n => desk.Place(n));
                        desk.Hold("");
                        desk.Put(node, by);
                        desk.Release();
                        if (desk.Trouble() != "") continue; // that's as far as a joint goes, and he says so
                        tried++;
                        var went = desk.Place(node) - was[node];
                        Assert.That((went - by).magnitude, Is.LessThan(node == Node.Chest ? 0.03f : 0.02f), $"{name}: {node} by {by}, went {went}, short {desk.Trouble()}");
                        foreach (var still in new[] { Node.LeftSkate, Node.RightSkate })
                            if (still != node) Assert.That((desk.Place(still) - was[still]).magnitude, Is.LessThan(0.02f), $"{name}: {still} stays when {node} goes by {by}");
                    }
            Assert.That(tried, Is.GreaterThanOrEqualTo(33), "most of them can go that far");
        }

        [Test]
        public void AChangeShowsAtEveryFrameOfAShotOrAPass()
        {
            foreach (var (group, name, hand, pace) in Everything().Where(e => e.Item1 != MoveGroup.Skate))
            {
                var desk = Desk();
                desk.Open(group, name, hand, pace);
                for (var at = desk.From + 4 * desk.Frame; at < desk.To - 9 * desk.Frame; at += 5 * desk.Frame)
                {
                    desk = Desk();
                    desk.Open(group, name, hand, pace);
                    desk.Go(at);
                    var was = desk.Place(Node.Hips);
                    desk.Put(Node.Hips, new Vector3(0, -0.05f, 0));
                    Assert.That(desk.Place(Node.Hips).y - was.y, Is.EqualTo(-0.05f).Within(0.012f), $"{name} at {at:0.00}");
                }
            }
        }

        [TestCase(1)]
        [TestCase(-1)]
        public void TheLowHandGoesUpAndDownTheStickAndStaysOnIt(int hand)
        {
            var desk = Desk();
            desk.Open(MoveGroup.Skate, "Standing", hand, puck: true);
            float Along() => Vector3.Dot(desk.Place(Node.LowHand) - desk.Place(Node.TopHand), desk.Shaft);
            float Out() => Vector3.ProjectOnPlane(desk.Place(Node.LowHand) - _man.Stick.localPosition, desk.Shaft).magnitude;
            var (along, out_) = (Along(), Out());
            foreach (var by in new[] { -0.12f, 0.08f })
            {
                desk.Set(MovePose.Slide, by);
                Assert.That(Along() - along, Is.EqualTo(by).Within(0.03f));
                Assert.That(Out(), Is.EqualTo(out_).Within(0.03f), "still on the shaft");
            }
            desk.Set(MovePose.Slide, 0);
            var blade = desk.Place(Node.Blade);
            var hands = desk.Place(Node.TopHand);
            desk.Turn(Node.Stick, new Vector3(0, 0, 40));
            Assert.That((desk.Place(Node.TopHand) - hands).magnitude, Is.LessThan(0.04f), "rolled, the stick is still in his hand");
            Assert.That((desk.Place(Node.Blade) - blade).magnitude, Is.InRange(0.01f, 0.25f), "and the blade has turned over");
        }

        [Test]
        public void OneMomentIsChangedAndNotTheOthers()
        {
            var desk = Desk();
            desk.Open(MoveGroup.Pass, "Forehand pass");
            Assert.That(desk.Original);
            desk.Go(0);
            desk.Hold("");
            desk.Put(Node.Hips, new Vector3(0, -0.05f, 0));
            desk.Release();
            Assert.That(desk.Moment, Is.GreaterThanOrEqualTo(0));
            Assert.That(desk.Move.Moments.Count(m => m.Pose.Any(Node.Hips)), Is.EqualTo(1));
            Assert.That(_kept, Is.EqualTo(1));
            desk.Whole = true;
            desk.Hold("");
            desk.Put(Node.Hips, new Vector3(0, -0.08f, 0));
            desk.Release();
            Assert.That(desk.Move.Moments.Min(m => Mathf.Abs(m.Pose.Move(Node.Hips).y)), Is.EqualTo(0.03f).Within(0.001f), "all of it goes down by as much");
            desk.Undo();
            Assert.That(desk.Move.Moments.Count(m => m.Pose.Any(Node.Hips)), Is.EqualTo(1));
            desk.Undo();
            Assert.That(desk.Original && !desk.CanUndo);
            desk.Redo();
            Assert.That(desk.Original, Is.False);
            desk.Reset();
            Assert.That(desk.Original);
        }

        [Test]
        public void ARightShotIsALeftShotSeenInAMirror()
        {
            var desk = Desk();
            desk.Open(MoveGroup.Shot, "Slap", 1);
            desk.Go(-0.2f);
            desk.Put(Node.LeftSkate, new Vector3(-0.10f, 0, 0));
            desk.Turn(Node.Chest, new Vector3(0, 12, 0));
            var (skate, chest) = (desk.Place(Node.LeftSkate), desk.Place(Node.TopShoulder));
            desk.Open(MoveGroup.Shot, "Slap", -1);
            Assert.That(desk.Moved(Node.RightSkate).x, Is.EqualTo(0.10f).Within(1e-4f), "the other foot, out the other way");
            Assert.That(desk.Turned(Node.Chest).y, Is.EqualTo(-12).Within(1e-3f));
            Assert.That((Vector3.Scale(desk.Place(Node.RightSkate), new Vector3(-1, 1, 1)) - skate).magnitude, Is.LessThan(0.02f));
            Assert.That((Vector3.Scale(desk.Place(Node.TopShoulder), new Vector3(-1, 1, 1)) - chest).magnitude, Is.LessThan(0.03f));
        }

        [Test]
        public void EveryMovementCanBeSteppedThroughAndGoesTheWholeWay()
        {
            var desk = Desk(MoveSheet.Built());
            foreach (var (group, name, hand, pace) in Everything().Concat(MoveSheet.Built().Saves.Select(s => (MoveGroup.Save, s.Name, 1, 0f))))
            {
                desk.Open(group, name, hand, pace);
                desk.Go(desk.From);
                Assert.That(desk.On, Is.LessThanOrEqualTo(1), name);
                var was = desk.At;
                for (var k = 0; k < 5; k++) desk.Step(1);
                Assert.That(desk.On, Is.InRange(4, 7), name);
                desk.Step(-1);
                Assert.That(desk.At, Is.GreaterThan(was), name);
                desk.Go(desk.To);
                Assert.That(desk.On, Is.GreaterThanOrEqualTo(desk.Frames - 2), name);
            }
        }

        // ------------------------------------------------------------------ saves

        [Test]
        public void ANewSavePutsWhatStopsItWhereThePuckIs()
        {
            var desk = Desk();
            foreach (var (aim, with) in new[] { (new Vector2(-0.75f, 1.05f), StopWith.Glove), (new Vector2(0.72f, 0.9f), StopWith.Blocker), (new Vector2(-0.8f, 0.15f), StopWith.LeftPad), (new Vector2(0.8f, 0.15f), StopWith.RightPad), (new Vector2(0.05f, 0.8f), StopWith.Body), (new Vector2(0.1f, 0), StopWith.Stick) })
            {
                var save = desk.New(aim, false);
                Assert.That(save.With, Is.EqualTo(with), aim.ToString());
                desk.Go(0);
                var at = desk.Place(with switch { StopWith.Glove => Node.LowHand, StopWith.Blocker => Node.TopHand, StopWith.LeftPad => Node.LeftPad, StopWith.RightPad => Node.RightPad, StopWith.Stick => Node.Blade, _ => Node.Chest });
                var pad = with == StopWith.LeftPad || with == StopWith.RightPad;
                Assert.That(Mathf.Abs(at.x - aim.x), Is.LessThan(pad ? 0.45f : 0.22f), $"{with} across for {aim}: {at}");
                if (with != StopWith.Body) Assert.That(Mathf.Abs(at.y - aim.y), Is.LessThan(0.22f), $"{with} up for {aim}: {at}");
            }
            Assert.That(desk.Sheet.Saves.Count(), Is.EqualTo(6));
            desk.Remove();
            Assert.That(desk.Sheet.Saves.Count(), Is.EqualTo(5));
            desk.Undo();
            Assert.That(desk.Sheet.Saves.Count(), Is.EqualTo(6));
        }

        private static MotionInput Facing(Vector3? coming, float blade = 0.5f)
        {
            var k = new GoalieBody();
            k.Reset();
            (k.Glove, k.Blocker) = GoalieGear.Hands(GoalieStance.Stand, 0);
            return new MotionInput { Keeper = k, Blade = new Vector3(0, 0, blade), Watch = new Vector3(0, 0, 10), Dt = 1 / 60f, Coming = coming };
        }

        [Test]
        public void HeMakesTheSaveThatWasMadeForAPuckThere()
        {
            var sheet = new MoveSheet();
            var high = MoveDesk.Begun("High glove", new Vector2(-0.7f, 1.1f), false);
            var low = MoveDesk.Begun("Low blocker side", new Vector2(0.8f, 0.12f), false);
            sheet.All.AddRange(new[] { high, low });
            MoveSheet.Now = sheet;
            foreach (var (at, want) in new[] { (new Vector2(-0.62f, 1.02f), high), (new Vector2(0.7f, 0.15f), low), (new Vector2(0.05f, 0.7f), null) })
            {
                var man = new SkaterMotion(_goalie, 1);
                man.Reset();
                for (var k = 0; k < 20; k++) man.Step(Facing(null));
                for (var t = 0.38f; t > 0; t -= 1 / 60f) man.Step(Facing(new Vector3(at.x, at.y, t)));
                Assert.That(man.Save, Is.SameAs(want), at.ToString());
                if (want == null) continue;
                Assert.That(man.SaveWeight, Is.GreaterThan(0.95f));
                if (want == high)
                {
                    var glove = Posing.Where(_goalie, 1, Node.LowHand, man.BladeAt);
                    Assert.That(new Vector2(glove.x - at.x, glove.y - at.y).magnitude, Is.LessThan(0.20f), $"the glove goes to this puck, not to the one it was made for: {glove}");
                }
                for (var k = 0; k < 90; k++) man.Step(Facing(null));
                Assert.That(man.Save, Is.Null, "and then he's himself again");
            }
        }

        [Test]
        public void AShotThatNeverGetsToHimIsLetGo()
        {
            MoveSheet.Now = new MoveSheet();
            MoveSheet.Now.All.Add(MoveDesk.Begun("High glove", new Vector2(-0.7f, 1.1f), false));
            var man = new SkaterMotion(_goalie, 1);
            man.Reset();
            for (var t = 0.38f; t > 0.18f; t -= 1 / 60f) man.Step(Facing(new Vector3(-0.7f, 1.1f, t)));
            Assert.That(man.Save, Is.Not.Null);
            for (var k = 0; k < 20; k++) man.Step(Facing(null));
            Assert.That(man.Save, Is.Null);
        }

        [Test]
        public void HisEdgesHoldTheIceWhenHeTurnsToStaySquare()
        {
            var edges = new GoalieEdges();
            const float dt = 1 / 60f;
            // Turning on the spot, 60 degrees in half a second: one skate at a time, and the one that's down stays where it is.
            var (moved, both, most) = (0f, 0, 0f);
            for (var t = 0; t < 30; t++)
            {
                var was = new[] { edges.At(0), edges.At(1) };
                edges.Step(Vector3.zero, 120, false, dt);
                if (t > 0)
                    for (var k = 0; k < 2; k++)
                        if (edges.Bites(k)) moved = Mathf.Max(moved, (Quaternion.Euler(0, 120 * dt, 0) * edges.At(k) - was[k]).magnitude);
                if (!edges.Bites(0) && !edges.Bites(1)) both++;
                most = Mathf.Max(most, Mathf.Abs(edges.Behind));
            }
            Assert.That(moved, Is.LessThan(0.012f), "a skate with his weight on it slides");
            Assert.That(both, Is.LessThan(4), "he's off both of them");
            Assert.That(most, Is.InRange(4, 24), "his feet come round after his shoulders, not with them");
            for (var t = 0; t < 40; t++) edges.Step(Vector3.zero, 0, false, dt);
            for (var k = 0; k < 2; k++) Assert.That(Mathf.Abs(Mathf.DeltaAngle(edges.Yaw(k), (k == 0 ? -1 : 1) * GoalieEdges.Out)), Is.LessThan(6), "square again");
            // A push across: the front skate turns to where he's going, and back to stop him.
            var opened = 0f;
            for (var t = 0; t < 52; t++)
            {
                var v = t < 10 ? 0.45f * t : t < 26 ? 4.5f : Mathf.Max(0, 4.5f - 0.5f * (t - 26));
                edges.Step(new Vector3(v, 0, 0), 0, true, dt);
                opened = Mathf.Max(opened, edges.Yaw(1));
            }
            Assert.That(opened, Is.GreaterThan(45));
            Assert.That(edges.Yaw(1), Is.LessThan(25), "he stops across it");
        }
    }
}
