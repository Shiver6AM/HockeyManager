#nullable enable
using System;
using System.IO;
using System.Linq;
using HockeyGM.Match.Sim;
using NUnit.Framework;
using UnityEngine;

namespace HockeyGM.Game.Tests
{
    /// <summary>The shots' poses as a file, and changing them a frame at a time.</summary>
    public sealed class ShotStudioTests
    {
        private Transform _root = null!;
        private PlayerModel _man = null!;
        private int _kept;

        [SetUp]
        public void Begin()
        {
            _root = new GameObject("Studio").transform;
            _man = new PlayerModel(false, _root, false);
            _kept = 0;
        }

        [TearDown]
        public void End()
        {
            Shots.Sheet = Shots.Built();
            UnityEngine.Object.DestroyImmediate(_root.gameObject);
        }

        private ShotDesk Desk(int hand = 1) => new ShotDesk(_man, hand, Shots.Built(), _ => _kept++);

        [Test]
        public void TheFileReadsBackAsItWasWritten()
        {
            var made = Shots.Built();
            Assert.That(ShotSheet.Read(made.Write()).Write(), Is.EqualTo(made.Write()));
            foreach (var name in Shots.Names) Assert.That(made[name].Moments.Any(m => m[0] == 0), $"{name} has a moment when the puck leaves");
        }

        [Test]
        public void AFileThatIsWrongIsRefused()
        {
            var good = Shots.Built().Write();
            Assert.Throws<FormatException>(() => ShotSheet.Read(good.Replace("shot Snap", "shot Other")));
            Assert.Throws<FormatException>(() => ShotSheet.Read(good.Replace(" | ", " | x ")));
            Assert.Throws<FormatException>(() => ShotSheet.Read("0 1 2"));
        }

        [TestCase(1)]
        [TestCase(-1)]
        public void AHandGoesWhereItsDragged(int hand)
        {
            var desk = Desk(hand);
            foreach (var at in new[] { -0.28f, -0.21f, 0.11f, 0.25f })
            {
                desk.Go(at);
                var was = desk.Place(ShotDesk.Grab.TopHand);
                var by = new Vector3(-hand * 0.02f, 0.04f, 0.04f);
                desk.Hold();
                desk.Drag(ShotDesk.Grab.TopHand, by);
                for (var k = 0; k < 20 && desk.Closer(); k++) { }
                desk.Release();
                Assert.That((desk.Place(ShotDesk.Grab.TopHand) - was - by).magnitude, Is.LessThan(0.015f), $"at {at:0.00} s");
                Assert.That(desk.Moment, Is.GreaterThanOrEqualTo(0), "the frame it was done at is a moment now");
            }
            Assert.That(_kept, Is.EqualTo(4), "kept each time");
        }

        [Test]
        public void AFrameBetweenMomentsBecomesOneAndNothingElseMoves()
        {
            var desk = Desk();
            desk.Go(-0.35f);
            Assert.That(desk.Moment, Is.EqualTo(-1));
            var count = desk.Shot.Moments.Count;
            var others = desk.Shot.Moments.Select(m => string.Join(" ", m)).ToList();
            desk.Set(ShotDesk.Settings.First(s => s.Name == "Top hand up"), 110);
            Assert.That(desk.Shot.Moments.Count, Is.EqualTo(count + 1));
            Assert.That(desk.Now()[ShotSheet.Hand + 1], Is.EqualTo(1.1f).Within(0.002f));
            Assert.That(desk.Shot.Moments.Select(m => string.Join(" ", m)).Intersect(others).Count(), Is.EqualTo(count), "the moments either side are as they were");
            Assert.That(desk.CanDrop);
            desk.Drop();
            Assert.That(desk.Original, "taking the moment out is as it was");
        }

        [Test]
        public void ItCanAllBeUndoneAndPutBack()
        {
            var desk = Desk();
            desk.Go(0.11f);
            var up = ShotDesk.Settings.First(s => s.Name == "Top hand up");
            desk.Set(up, 120);
            desk.Set(up, 125); // the same dial, still turning: one step
            desk.Hop(1);
            desk.Set(ShotDesk.Settings.First(s => s.Name == "Chest turn"), 5);
            Assert.That(desk.Original, Is.False);
            desk.Undo();
            desk.Undo();
            Assert.That(desk.Original && !desk.CanUndo);
            desk.Redo();
            Assert.That(desk.Original, Is.False);
            desk.Reset();
            Assert.That(desk.Original && desk.AllOriginal);
            desk.Undo();
            Assert.That(desk.Original, Is.False, "putting it back can be undone too");
        }

        [Test]
        public void TheWholeShotCanBeMovedAtOnce()
        {
            var desk = Desk();
            desk.Hop(1);
            desk.Whole = true;
            var up = ShotDesk.Settings.First(s => s.Name == "Hips up");
            var was = desk.Shot.Moments.Select(m => m[up.Index]).ToList();
            desk.Set(up, desk.Now()[up.Index] * 100 + 3);
            for (var k = 0; k < was.Count; k++) Assert.That(desk.Shot.Moments[k][up.Index], Is.EqualTo(was[k] + 0.03f).Within(0.002f));
        }

        [Test]
        public void HeSaysWhenAnArmIsInHisBody()
        {
            var desk = Desk();
            desk.Hop(1);
            desk.Hop(1);
            Assert.That(desk.Trouble(), Is.Empty);
            // The stick held in against his side, as the owner found it.
            void To(string name, float v) => desk.Set(ShotDesk.Settings.First(s => s.Name == name), v);
            To("Chest turn", 82);
            To("Top hand ahead", 45);
            To("Top hand out", 0);
            To("Blade out", 0);
            Assert.That(desk.Trouble(), Does.Contain("into his body"));
        }

        [Test]
        public void EveryShotOpensForBothHandsStandingAndAtSpeed()
        {
            var desk = Desk();
            foreach (var kind in new[] { ActionKind.SlapShot, ActionKind.WristShot, ActionKind.SnapShot, ActionKind.Backhand })
                foreach (var hand in new[] { 1, -1 })
                    foreach (var pace in new[] { 0f, 7f })
                    {
                        desk.Open(kind, hand, pace);
                        for (var k = 0; k < 40; k++) desk.Hop(1);
                        Assert.That(desk.At, Is.EqualTo(desk.To).Within(0.02f));
                        desk.Go(0);
                        Assert.That(desk.OnPuck, $"{kind}: the blade is on the puck as it leaves");
                    }
        }
    }
}
