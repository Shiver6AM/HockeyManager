#nullable enable
using System.Linq;
using HockeyGM.Game;
using HockeyGM.Match.Design;
using NUnit.Framework;
using UnityEngine;

namespace HockeyGM.Game.Tests
{
    /// <summary>Heads, hair and beards.</summary>
    public sealed class PeopleTests
    {
        private GameObject _root = null!;

        [SetUp]
        public void Begin() => _root = new GameObject("People");

        [TearDown]
        public void End() => Object.DestroyImmediate(_root);

        [Test]
        public void EveryHairAndBeardHasItsModel()
        {
            // Cropped hair may not show under a helmet at all; bare-headed, every style must be there.
            foreach (var (name, model) in Look.Hairs) if (model != "") Assert.That(People.Has("Hair" + model), name);
            foreach (var (name, model) in Look.Beards) if (model != "") Assert.That(People.Has("Beard" + model) && People.Has("Beard" + model + "Mask"), name);
        }

        [Test]
        public void EveryFaceShapeIsOnTheHead()
        {
            var man = new PlayerModel(false, _root.transform);
            var face = _root.GetComponentsInChildren<SkinnedMeshRenderer>(true).First(r => r.name == "Face");
            foreach (var shape in Look.Shapes.Append("Blink")) Assert.That(face.sharedMesh.GetBlendShapeIndex(shape), Is.GreaterThanOrEqualTo(0), shape);
            man.Head.Blink(1);
            Assert.That(face.GetBlendShapeWeight(face.sharedMesh.GetBlendShapeIndex("Blink")), Is.EqualTo(100));
        }

        /// <summary>A goalie's beard stays inside his mask, and a big one comes out below it.</summary>
        [Test]
        public void AGoaliesBeardStaysInsideHisMask()
        {
            var man = new PlayerModel(true, _root.transform);
            Bounds Mask()
            {
                var skin = man.Skin!;
                var k = System.Array.FindIndex(skin.sharedMaterials, m => m.name == "Mask");
                var v = skin.sharedMesh.vertices;
                var rest = new System.Collections.Generic.List<Vector3>();
                skin.sharedMesh.GetUVs(2, rest);
                var b = new Bounds(rest[skin.sharedMesh.GetTriangles(k)[0]], Vector3.zero);
                foreach (var i in skin.sharedMesh.GetTriangles(k)) b.Encapsulate(rest[i]);
                return b;
            }
            var mask = Mask();
            foreach (var (name, model) in Look.Beards)
            {
                if (model == "") continue;
                man.Face(new Look { Beard = Look.Find(Look.Beards, name) });
                var beard = _root.GetComponentsInChildren<SkinnedMeshRenderer>().First(r => r.name.StartsWith("Beard")).sharedMesh.vertices;
                // In front of his face, above the chin of the mask, none of it is further out than the mask is.
                var chin = mask.min.y + 0.05f;
                Assert.That(beard.Where(p => p.y > chin).Max(p => p.z), Is.LessThan(mask.max.z), name);
                if (name == "Mountain man") Assert.That(beard.Min(p => p.y), Is.LessThan(mask.min.y - 0.08f), "it hangs out below");
            }
        }

        [Test]
        public void TheMenOnTheBenchHaveHeads()
        {
            var trim = RinkTrim.Build(_root.transform);
            foreach (var s in new[] { 0, 1 }) Assert.That(trim.transform.Find("Bench " + s).GetComponentsInChildren<MeshRenderer>().Count(r => r.name == "Faces"), Is.GreaterThan(4));
            Assert.That(trim.GetComponentsInChildren<MeshRenderer>().Count(r => r.name == "Face"), Is.GreaterThanOrEqualTo(6), "and so have their coaches");
        }

        /// <summary>The crowd is drawn as finely as it's near, nobody behind the camera is, and everyone in view is.</summary>
        [Test]
        public void TheCrowdIsDrawnForWhoeverLooks()
        {
            var room = new GameObject("Room");
            try
            {
                var fans = new GameObject("Fans").AddComponent<Fans>();
                fans.transform.SetParent(room.transform);
                var rng = new System.Random(4);
                for (var i = 0; i < 400; i++) fans.Seat(new Vector3(i % 20 - 10, 0, 6 + i / 20 * 4), Vector3.back, rng);
                fans.Ready(0.5f);
                var cam = new GameObject("Camera").AddComponent<Camera>();
                cam.transform.SetParent(room.transform);
                cam.transform.position = new Vector3(0, 1.5f, 1);
                cam.fieldOfView = 60;
                cam.aspect = 1.8f;
                fans.Draw(cam);
                Assert.That(fans.Count, Is.EqualTo(400));
                Assert.That(fans.Drawn.Sum(), Is.InRange(250, 400));
                Assert.That(fans.Drawn[0], Is.InRange(5, 60), "the nearest few");
                Assert.That(fans.Drawn[2], Is.GreaterThan(fans.Drawn[0]), "most are far away");
                cam.transform.rotation = Quaternion.LookRotation(Vector3.back);
                fans.Draw(cam);
                Assert.That(fans.Drawn.Sum(), Is.Zero, "nobody's behind him");
            }
            finally { Object.DestroyImmediate(room); }
        }
    }
}
