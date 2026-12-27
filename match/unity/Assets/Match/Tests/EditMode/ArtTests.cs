#nullable enable
using System.Linq;
using HockeyGM.Game;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace HockeyGM.Game.Tests
{
    /// <summary>What stage 15.14 draws with: the game's own shaders, the building, and the light.</summary>
    public sealed class ArtTests
    {
        private GameObject _root = null!;

        [SetUp]
        public void Begin() => _root = new GameObject("Art");

        [TearDown]
        public void End() => Object.DestroyImmediate(_root);

        [Test]
        public void EveryShaderIsThereAndWorks()
        {
            foreach (var name in new[] { "Gear", "Ice", "Crowd", "Fans", "Rooms", "Glass", "Skin", "Eye", "Hair" })
            {
                var m = Mats.Of(name);
                Assert.That(m, Is.Not.Null, name);
                Assert.That(m!.shader.isSupported, Is.True, name);
                Assert.That(UnityEditor.ShaderUtil.ShaderHasError(m.shader), Is.False, name);
                Object.DestroyImmediate(m);
            }
        }

        /// <summary>The weave and folds are laid on where each point was at rest: without that they'd swim over him.</summary>
        [Test]
        public void TheModelsRememberTheirRestPose()
        {
            foreach (var name in new[] { "Skater", "Goalie" })
                foreach (var skin in Resources.Load<GameObject>("Players/" + name).GetComponentsInChildren<SkinnedMeshRenderer>())
                {
                    var rest = new System.Collections.Generic.List<Vector3>();
                    skin.sharedMesh.GetUVs(2, rest);
                    Assert.That(rest.Count, Is.EqualTo(skin.sharedMesh.vertexCount), skin.name);
                    Assert.That(rest.Max(p => p.y), Is.InRange(1.8f, 2.1f), "metres, standing up");
                    Assert.That(rest.Min(p => p.y), Is.InRange(-0.05f, 0.1f));
                }
        }

        [Test]
        public void EveryPieceIsMadeOfSomething()
        {
            foreach (var goalie in new[] { false, true })
            {
                var man = new PlayerModel(goalie, _root.transform);
                foreach (var piece in man.Pieces)
                    Assert.That(man.Piece(piece)!.shader.name, Is.EqualTo(piece == "Visor" ? "HockeyGM/Glass" : "HockeyGM/Gear"), piece);
                Assert.That(man.Piece("Jersey")!.GetFloat("_FoldDeep"), Is.GreaterThan(0));
                man.Face(Match.Design.Look.Of("Coleford"));
                var face = (man.Head.Look!.Hair, man.Head.Look.Beard, man.Head.Skin.GetColor("_BaseColor"));
                man.Face(Match.Design.Look.Of("Dunbury"));
                man.Face(Match.Design.Look.Of("Coleford"));
                Assert.That((man.Head.Look.Hair, man.Head.Look.Beard, man.Head.Skin.GetColor("_BaseColor")), Is.EqualTo(face), "a man keeps his face");
            }
        }

        [Test]
        public void TheBuildingIsFullAndTheBenchesAreManned()
        {
            var arena = ArenaView.Build(_root.transform);
            Assert.That(arena.People, Is.InRange(6000, 16000));
            var small = ArenaView.Build(_root.transform, small: true);
            Assert.That(small.People, Is.InRange(2000, 5000));
            Assert.That((small.transform.Find("Suites") == null, small.transform.Find("Walls") != null), Is.EqualTo((true, true)));
            var rafters = arena.transform.Find("Rafters");
            Assert.That(rafters.GetComponentsInChildren<Transform>().All(t => t.gameObject.layer == Layers.Rafters));
            var trim = RinkTrim.Build(_root.transform);
            foreach (var s in new[] { 0, 1 })
            {
                var bench = trim.transform.Find("Bench " + s).GetComponent<MeshRenderer>();
                // They sit behind the boards: heads above them, feet on the bench's floor.
                Assert.That(bench.bounds.max.y, Is.InRange(1.5f, 2.1f));
                Assert.That(bench.bounds.min.y, Is.GreaterThan(0.3f));
                Assert.That(bench.sharedMaterials.Any(m => m.name == "Jersey"));
            }
        }

        /// <summary>The mirror's camera is as far under the ice as the real one is above it, looking up at the same thing.</summary>
        [Test]
        public void TheIceIsFilmedFromBelow()
        {
            var cam = new GameObject("Camera").AddComponent<Camera>();
            cam.transform.SetParent(_root.transform);
            cam.transform.SetPositionAndRotation(new Vector3(3, 14, -28), Quaternion.LookRotation(new Vector3(-0.1f, -0.5f, 1)));
            var mirror = IceMirror.Build(_root.transform, cam);
            mirror.Follow();
            Assert.That(mirror.transform.position, Is.EqualTo(new Vector3(3, -14, -28)));
            var on = cam.WorldToViewportPoint(new Vector3(5, 0, 4));
            var under = mirror.GetComponent<Camera>().WorldToViewportPoint(new Vector3(5, 0, 4));
            Assert.That(under.x, Is.EqualTo(1 - on.x).Within(0.001f), "the same spot on the ice, the other way round");
            Assert.That(under.y, Is.EqualTo(on.y).Within(0.001f));
        }

        [Test]
        public void FromAboveTheRoofYouSeeThroughIt()
        {
            var cam = new GameObject("Camera").AddComponent<Camera>();
            cam.transform.SetParent(_root.transform);
            var lens = Lens.Build(_root.transform, cam, new GameObject("Lamp") { transform = { parent = _root.transform } }.AddComponent<Light>());
            cam.transform.position = new Vector3(0, 36, 0);
            lens.See();
            Assert.That(cam.cullingMask & 1 << Layers.Rafters, Is.Zero);
            cam.transform.position = new Vector3(0, 14, -28);
            lens.See();
            Assert.That(cam.cullingMask & 1 << Layers.Rafters, Is.Not.Zero);
        }

        [Test]
        public void TheLookIsAnAssetSoABuildKeepsIt()
        {
            var look = Resources.Load<VolumeProfile>("Look");
            Assert.That(look, Is.Not.Null);
            Assert.That(look.Has<Tonemapping>() && look.Has<Bloom>() && look.Has<ColorAdjustments>() && look.Has<DepthOfField>());
        }
    }
}
