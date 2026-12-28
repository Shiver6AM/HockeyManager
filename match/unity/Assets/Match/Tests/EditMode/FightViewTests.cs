#nullable enable
using System;
using System.Linq;
using HockeyGM.Match;
using HockeyGM.Match.AI;
using HockeyGM.Match.Physics;
using HockeyGM.Match.Sim;
using HockeyGM.Match.View;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using CoreMatch = HockeyGM.Match.Sim.Match;

namespace HockeyGM.Game.Tests
{
    /// <summary>Fights as they're drawn (docs/fighting-plan.md): gloves and sticks down, bare hands, punches that get there when the match says so, and no arm that bends where it can't.</summary>
    public sealed class FightViewTests
    {
        private GameObject? _root;

        [TearDown]
        public void Gone()
        {
            if (_root != null) UnityEngine.Object.DestroyImmediate(_root);
        }

        private (CoreMatch M, MatchView View, Action Step) Bout(uint seed)
        {
            var s = GrayBoxTests.Setup();
            (s.Seed, s.ControlledSide) = (seed, null);
            var m = new CoreMatch(s);
            var ai = new TeamAI(m);
            var input = new TickInput();
            void Tick()
            {
                input.Clear();
                ai.Produce(m, input);
                m.Step(input);
            }
            while (m.Phase != MatchPhase.Stoppage || m.Stoppage == StoppageReason.InNet || m.Fight.On) Tick();
            PlayerState Man(Side side) => m.OnIce(side).Where(p => !p.IsGoalie).OrderByDescending(Fights.Willing).First();
            m.Fight.Begin(Man(Side.Home).Index, Man(Side.Away).Index, FightCause.BigHit, -1, false);
            (m.Fight.A.Says, m.Fight.B.Says) = (FightAnswer.Yes, FightAnswer.Yes);
            _root = new GameObject("view");
            var view = MatchView.Build(m, _root.transform);
            var (a, b) = (new MatchFrame(), new MatchFrame());
            b.Capture(m);
            return (m, view, () =>
            {
                Tick();
                (a, b) = (b, a);
                b.Capture(m);
                view.Apply(a, b, 1, dt: 1 / 60f);
            });
        }

        [Test]
        public void TwoMenFightAsMenDo([Values(5u, 7u)] uint seed)
        {
            var (m, view, step) = Bout(seed);
            var g = m.Fight;
            int landed = 0, near = 0;
            float quickest = 0;
            var was = new Vector3[2];
            while (g.On)
            {
                step();
                if (g.Stage < FightStage.Fighting) continue;
                var k = 0;
                foreach (var f in new[] { g.A, g.B })
                {
                    var (me, him) = (view.Figure(f.Man), view.Figure(g.Other(f.Man)));
                    Assert.That(me.Model.Stick.gameObject.activeSelf, Is.False, "his stick is still in his hands");
                    foreach (Bone bone in Enum.GetValues(typeof(Bone)))
                        Assert.That(me.Model.Past(bone), Is.LessThan(0.5f), $"{bone} at {g.Stage} {g.Ticks}: {me.Model.Joint(bone)}");
                    var fist = me.Model.Where(f.Man % 6 == 1 ? Bone.HandL : Bone.HandR);
                    if (g.Stage == FightStage.Fighting && g.Ticks > 5) quickest = Mathf.Max(quickest, (fist - was[k]).magnitude * 60);
                    was[k++] = fist;
                    if (f.Punch != ActionKind.Overhand || !f.Spent || f.At >= 1.75) continue;
                    landed++;
                    var face = him.Model.Where(Bone.Head) + Vector3.up * 0.07f;
                    if ((fist - face).magnitude < 0.38f) near++;
                }
                Assert.That(view.Down.Count, Is.EqualTo(6), "two men's gloves and sticks");
            }
            Debug.Log($"{landed} overhands, {near} at his face as they land; fastest fist {quickest:0.0} m/s");
            Assert.That(landed, Is.GreaterThan(3));
            Assert.That(near, Is.GreaterThan(landed * 0.7f));
            Assert.That(quickest, Is.LessThan(16));
            step();
            Assert.That(view.Down.Count, Is.EqualTo(0));
            Assert.That(view.Partner.Figure.Root.gameObject.activeSelf, Is.False);
        }

        [Test]
        public void HisGlovesGoBackOn()
        {
            _root = new GameObject("man");
            var man = new PlayerModel(false, _root.transform, false);
            var with = man.Skin!.sharedMesh;
            int Triangles(Mesh x) => Enumerable.Range(0, x.subMeshCount).Sum(s => (int)x.GetIndexCount(s)) / 3;
            var glove = man.Glove(0)!;
            var one = Triangles(glove.GetComponent<MeshFilter>().sharedMesh);
            man.Gloves(false);
            Assert.That(Triangles(man.Skin.sharedMesh), Is.EqualTo(Triangles(with) - 2 * one));
            foreach (var hand in new[] { Bone.HandL, Bone.HandR })
            {
                var fist = man[hand].GetComponentsInChildren<MeshRenderer>().First(r => r.name.StartsWith("Fist"));
                Assert.That(Vector3.Distance(fist.bounds.center, man.Where(hand)), Is.LessThan(0.12f), "a fist belongs on his wrist");
            }
            man.Gloves(true);
            Assert.That(man.Skin.sharedMesh, Is.SameAs(with));
            Assert.That(man.Stick.gameObject.activeSelf, Is.True);
        }

        /// <summary>Asked to fight, the screen says who, what over and what to press; once they're at it, how each is doing.</summary>
        [Test]
        public void TheScreenSaysWhatToPress()
        {
            var s = GrayBoxTests.Setup();
            var m = new CoreMatch(s);
            var hud = new FightHud(new VisualElement());
            var (his, mine) = (m.OnIce(Side.Away).First(p => !p.IsGoalie), m.OnIce(Side.Home).First(p => !p.IsGoalie));
            Assert.That(hud.Update(m, mine.Index, true), Is.Null);
            Assert.That(hud.Up, Is.False);
            m.Fight.Begin(his.Index, mine.Index, FightCause.BigHit, his.Index, false);
            hud.Update(m, mine.Index, true);
            Assert.That(hud.Title, Is.EqualTo($"{his.Setup.LastName} wants to go"));
            hud.Update(m, his.Index, true);
            Assert.That(hud.Title, Is.EqualTo($"You're asking {mine.Setup.LastName}"));
            m.Fight.Go(FightStage.Fighting);
            hud.Update(m, -1, true);
            Assert.That(hud.Title, Is.EqualTo("Fighting"));
            hud.Update(m, -1, false);
            Assert.That(hud.Up, Is.False);
        }

        [Test]
        public void TheCameraComesRoundToSeeItSideOn([Values(GameView.Overhead, GameView.Broadcast)] GameView view, [Values(0f, 60f, 90f, 150f)] float line, [Values(-11f, 0f, 11f)] float z)
        {
            var holder = new GameObject("fight camera", typeof(Camera));
            try
            {
                var game = holder.AddComponent<GameCamera>();
                game.View = view;
                var middle = new Vector3(8, 0, z);
                game.Snap(middle);
                game.Track(middle, 10, 1 / 60f);
                var (before, looked) = (holder.transform.position, holder.transform.rotation);
                (game.Near, game.Line) = (1, Quaternion.Euler(0, line, 0) * Vector3.forward);
                for (var i = 0; i < 300; i++) game.Track(middle, 10, 1 / 60f);
                var way = holder.transform.forward;
                way.y = 0;
                Assert.Less(Mathf.Abs(Vector3.Dot(way.normalized, game.Line)), 0.1f, "side on");
                Assert.Less(Mathf.Abs(holder.transform.position.z), 13, "in the rink, not in the seats");
                Assert.That(Vector3.Distance(holder.transform.position, middle), Is.InRange(7f, 10f));
                game.Near = 0;
                for (var i = 0; i < 600; i++) game.Track(middle, 10, 1 / 60f);
                Assert.Less(Vector3.Distance(holder.transform.position, before), 0.3f, "and back to where it was");
                Assert.Less(Quaternion.Angle(holder.transform.rotation, looked), 1);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(holder);
            }
        }
    }
}
