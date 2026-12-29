#nullable enable
using System;
using System.Linq;
using HockeyGM.Match.AI;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Sim;
using HockeyGM.Match.View;
using NUnit.Framework;
using UnityEngine;
using CoreMatch = HockeyGM.Match.Sim.Match;

namespace HockeyGM.Game.Tests
{
    /// <summary>Arms, legs and sticks as they're drawn stay out of other men (stage 15.25).</summary>
    public sealed class LimbTests
    {
        /// <summary>Half a minute of play: the share of frames with two men close enough to touch in which an arm, a shin or a stick of one is in the other.</summary>
        private static (float Arms, float Shins, float Sticks, int Frames) Watch(double contact)
        {
            var setup = GrayBoxTests.Setup();
            setup.Seed = 11;
            setup.Rules.Sliders.Contact = contact;
            var match = new CoreMatch(setup);
            var ai = new TeamAI(setup);
            var view = MatchView.Build(match);
            try
            {
                var input = new TickInput();
                int near = 0, arms = 0, shins = 0, sticks = 0;
                MatchFrame was = new MatchFrame(), now = new MatchFrame();
                now.Capture(match);
                for (var t = 0; t < 2700; t++)
                {
                    input.Clear();
                    ai.Produce(match, input);
                    was.CopyFrom(now);
                    match.Step(input);
                    now.Capture(match);
                    view.Apply(was, now, 1, dt: 1 / 60f);
                    if (match.Phase != MatchPhase.Play || t % 3 != 0) continue;
                    var men = match.Players.Where(p => p.OnIce && !p.IsGoalie && p.DownTicks == 0).ToList();
                    foreach (var p in men)
                        foreach (var q in men)
                        {
                            if (p == q || Vec2.Distance(p.Position, q.Position) > 1.2) continue;
                            near++;
                            var (him, other) = (view.Figure(p.Index).Model, view.Figure(q.Index).Model);
                            var posts = new Post[Post.EachMan];
                            var n = 0;
                            Post.Of(other, posts, ref n);
                            bool In(Vector3 at, bool shin, float by) => posts.Any(o => o.Shin == shin && o.Deep(at) > by);
                            if (new[] { (Bone.ForearmL, Bone.HandL), (Bone.ForearmR, Bone.HandR) }.Any(a => In(him.Where(a.Item1), false, 0.03f) || In(Vector3.Lerp(him.Where(a.Item1), him.Where(a.Item2), 0.5f), false, 0.03f))) arms++;
                            if (new[] { (Bone.ShinL, Bone.FootL), (Bone.ShinR, Bone.FootR) }.Any(l => Enumerable.Range(2, 7).Any(k => In(Vector3.Lerp(him.Where(l.Item1), him.Where(l.Item2), k / 8f), true, 0.02f)))) shins++;
                            var figure = view.Figure(p.Index);
                            var (hand, blade) = (him.Where(p.Hand > 0 ? Bone.HandR : Bone.HandL), figure.Root.TransformPoint(figure.Motion.BladeAt));
                            if (Enumerable.Range(4, 13).Any(k => { var at = Vector3.Lerp(hand, blade, k / 16f); return In(at, true, 0.02f) || In(at, false, 0.05f); })) sticks++;
                        }
                }
                return (arms / (float)Math.Max(1, near), shins / (float)Math.Max(1, near), sticks / (float)Math.Max(1, near), near);
            }
            finally { UnityEngine.Object.DestroyImmediate(view.gameObject); }
        }

        [Test]
        public void MenBesideEachOtherArentInEachOther()
        {
            var (off, on) = (Watch(0), Watch(1));
            Debug.Log($"in another man, of the times two are within reach. Off: arms {off.Arms:P1}, shins {off.Shins:P1}, sticks {off.Sticks:P1} ({off.Frames}). On: arms {on.Arms:P1}, shins {on.Shins:P1}, sticks {on.Sticks:P1} ({on.Frames})");
            Assert.That(on.Frames, Is.GreaterThan(100));
            Assert.That(on.Arms, Is.LessThan(0.015f));
            Assert.That(on.Shins, Is.LessThan(0.01f));
            // A shin going by at a sprint may still brush it for a frame or a few, a few centimetres deep. (3.3 % over six games
            // since the computer goes after loose pucks harder, 2.5 % before; one game like this one is 1 to 6 %.)
            Assert.That(on.Sticks, Is.LessThan(0.06f));
        }
    }
}
