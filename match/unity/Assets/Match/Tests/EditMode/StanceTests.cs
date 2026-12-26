#nullable enable
using NUnit.Framework;
using UnityEngine;

namespace HockeyGM.Game.Tests
{
    /// <summary>The man in the team editor stands easy: both arms hang, and his stick is out in front of him with its blade on the ice.</summary>
    public class StanceTests
    {
        /// <summary>Each part of a stick is its own material, so each can be somebody's choice; and the shaft's wide faces go with the blade's.</summary>
        [Test]
        public void ASticksPartsAreApartAndItsShaftFacesTheWayTheBladeDoes()
        {
            foreach (var goalie in new[] { false, true })
            {
                var root = new GameObject("stick");
                try
                {
                    var m = new PlayerModel(goalie, root.transform, false);
                    foreach (var part in new[] { "Stick", "StickTrim", "Blade", "Tape", "Grip" }) Assert.That(m.Piece(part), Is.Not.Null, part);
                    float wide = 0, thick = 0, toe = 0, end = goalie ? 1.18f : 1.36f;
                    foreach (var f in m.Stick.GetComponentsInChildren<MeshFilter>())
                        foreach (var v in f.sharedMesh.vertices)
                        {
                            var at = m.Stick.InverseTransformPoint(f.transform.TransformPoint(v));
                            if (at.z > end * 0.6f && at.z < end * 0.8f) (wide, thick) = (Mathf.Max(wide, Mathf.Abs(at.x)), Mathf.Max(thick, Mathf.Abs(at.y)));
                            toe = Mathf.Max(toe, -at.x);
                        }
                    Assert.That(wide, Is.GreaterThan(thick * 1.3f), "the wide faces");
                    Assert.That(toe, Is.InRange(0.18f, 0.33f), "how far out the toe is");
                }
                finally
                {
                    Object.DestroyImmediate(root);
                }
            }
        }

        [Test]
        public void HeStandsEasy([Values(1, -1)] int hand)
        {
            var holder = new GameObject("Stance");
            try
            {
                var man = new SkaterFigure("Skater", false, hand, 1.85f, 0.45f, holder.transform, null);
                man.Draw(Vector3.zero, 0, new MotionInput { Blade = new Vector3(0.55f, 0, 0), Dt = 1 / 60f });
                man.Motion.Stand(1);
                var m = man.Model;
                foreach (var (upper, fore, end) in new[] { (Bone.UpperArmL, Bone.ForearmL, Bone.HandL), (Bone.UpperArmR, Bone.ForearmR, Bone.HandR) })
                {
                    Assert.That(Vector3.Angle(m.At(end) - m.At(upper), Vector3.down), Is.LessThan(20), $"{end} hangs under his shoulder");
                    Assert.That(Vector3.Angle(m.At(fore) - m.At(upper), m.At(end) - m.At(fore)), Is.LessThan(35), $"{fore} is nearly straight");
                }
                foreach (var b in new[] { Bone.UpperArmL, Bone.UpperArmR, Bone.ForearmL, Bone.ForearmR, Bone.HandL, Bone.HandR })
                    Assert.That(m.Asked[(int)b], Is.LessThan(3), $"{b} goes no further than it can");
                // The shaft runs along the stick's own z, from the butt end to the heel.
                var heel = m.Stick.localPosition + m.Stick.localRotation * Vector3.forward * SkaterMotion.StickLength;
                Assert.That(heel.y, Is.EqualTo(0.045f).Within(0.01f), "the blade is on the ice");
                Assert.That(heel.z, Is.InRange(0.7f, 1.2f), "and out in front of him");
            }
            finally
            {
                Object.DestroyImmediate(holder);
            }
        }
    }
}
