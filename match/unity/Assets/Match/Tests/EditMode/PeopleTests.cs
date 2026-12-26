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

        private SkinnedMeshRenderer Part(string name) => _root.GetComponentsInChildren<SkinnedMeshRenderer>().Single(r => r.name == name);

        /// <summary>Every slider, and every one of the faces to start from, makes another man of him.</summary>
        [Test]
        public void EveryShapeAndFaceChangesHim()
        {
            var man = new PlayerModel(false, _root.transform);
            Vector3[] With(Look l)
            {
                man.Face(l, People.Hat.None);
                return Part("Face").sharedMesh.vertices;
            }
            var plain = With(new Look());
            float Off(Vector3[] v) => v.Select((p, i) => (p - plain[i]).magnitude).Max();
            for (var i = 0; i < Look.Shapes.Length; i++)
            {
                var look = new Look();
                look.Face[i] = 1;
                Assert.That(Off(With(look)), Is.InRange(0.001f, 0.03f), Look.Shapes[i]);
            }
            for (var i = 1; i < Look.Faces; i++) Assert.That(Off(With(new Look { From = i })), Is.InRange(0.003f, 0.06f), "face " + i);
            // Half of each of two is between them.
            var (one, two, half) = (With(new Look { From = 3 }), With(new Look { From = 9 }), With(new Look { From = 3, Toward = 9, Blend = 0.5 }));
            Assert.That(half.Select((p, i) => (p - (one[i] + two[i]) / 2).magnitude).Max(), Is.LessThan(1e-4f));
        }

        [Test]
        public void HisFaceMovesAndIsPlainerFromAfar()
        {
            var man = new PlayerModel(false, _root.transform);
            var face = Part("Face");
            foreach (var (name, act) in new (string, System.Action<float>)[] { ("Blink", man.Head.Blink), ("Smile", man.Head.Smile), ("Scowl", man.Head.Scowl) })
            {
                act(1);
                Assert.That(face.GetBlendShapeWeight(face.sharedMesh.GetBlendShapeIndex(name)), Is.EqualTo(100), name);
            }
            long Size(string part) => Part(part).sharedMesh.GetIndexCount(0) / 3;
            Assert.That(Size("Face"), Is.InRange(12000, 22000));
            Assert.That(Size("Face middle"), Is.InRange(3500, 7000));
            Assert.That(Size("Face far"), Is.InRange(400, 900));
            foreach (var (name, model) in Look.Beards)
            {
                if (model == "") continue;
                man.Face(new Look { Beard = Look.Find(Look.Beards, name) });
                Assert.That(Size("Beard" + model + " far"), Is.LessThan(7000), name);
            }
        }

        /// <summary>However big a head somebody gives him, it and his hair fit in his helmet.</summary>
        [Test]
        public void TheBiggestHeadFitsItsHelmet()
        {
            var man = new PlayerModel(false, _root.transform);
            var skin = man.Skin!;
            var rest = new System.Collections.Generic.List<Vector3>();
            skin.sharedMesh.GetUVs(2, rest);
            // How far out the shell is, by the way round (ten degrees at a time) and the height (a centimetre).
            (int, int) Place(Vector3 p) => (Mathf.RoundToInt(Mathf.Atan2(p.x, p.z - 0.015f) * Mathf.Rad2Deg / 10), Mathf.RoundToInt(p.y * 100));
            float Out(Vector3 p) => new Vector2(p.x, p.z - 0.015f).magnitude;
            var shell = skin.sharedMesh.GetTriangles(System.Array.FindIndex(skin.sharedMaterials, m => m.name == "Helmet")).Select(i => rest[i]).GroupBy(Place).ToDictionary(g => g.Key, g => g.Max(Out));
            foreach (var hair in new[] { "Shaved", "Curls", "Wild" })
            {
                var look = new Look { Hair = Look.Find(Look.Hairs, hair), From = 1 };
                foreach (var shape in new[] { "Long", "Wide", "Full", "Slope", "Brow" }) look.Face[System.Array.IndexOf(Look.Shapes, shape)] = 1;
                man.Face(look);
                var under = _root.GetComponentsInChildren<SkinnedMeshRenderer>().Where(r => r.name == "Face" || r.name.StartsWith("Hair") && !r.name.Contains(' '))
                    .SelectMany(r => r.sharedMesh.vertices).Where(p => p.y > 1.80f && shell.ContainsKey(Place(p))).ToList();
                Assert.That(under.Count, Is.GreaterThan(50), hair);
                Assert.That(under.Max(p => Out(p) - shell[Place(p)]), Is.LessThan(0), hair);
            }
        }

        /// <summary>Whatever happens to him, his hair and beard bend and never stretch, and come back to rest.</summary>
        [Test]
        public void HairSwingsAndNeverStretches()
        {
            var man = new PlayerModel(false, _root.transform);
            man.Face(new Look { Hair = Look.Find(Look.Hairs, "Long"), Beard = Look.Find(Look.Beards, "Mountain man") }, People.Hat.None);
            var links = _root.GetComponentsInChildren<Transform>().Where(t => t.name.EndsWith(" lock")).ToList();
            Assert.That(links.Count, Is.EqualTo((5 + 3) * 3));
            var pairs = Enumerable.Range(0, links.Count - 1).Where(i => i % 3 != 2).ToList();
            float[] Long() => pairs.Select(i => (links[i + 1].position - links[i].position).magnitude).ToArray();
            void For(float seconds)
            {
                for (var t = 0f; t < seconds; t += 1 / 60f) man.Head.Swing(1 / 60f, unseen: true);
            }
            For(2);
            var (rest, still) = (Long(), links.Select(t => man.Root.InverseTransformPoint(t.position)).ToArray());
            var rng = new System.Random(3);
            float R() => (float)rng.NextDouble() * 2 - 1;
            var moved = 0f;
            for (var i = 0; i < 240; i++)
            {
                man.Root.position += new Vector3(R(), 0.3f * R(), R()) * 0.35f;
                man.Root.rotation = Quaternion.Euler(20 * R(), 60 * R(), 20 * R()) * man.Root.rotation;
                man.Head.Swing(1 / 60f, unseen: true);
                var now = Long();
                for (var k = 0; k < now.Length; k++) Assert.That(now[k], Is.EqualTo(rest[k]).Within(0.0005f));
                moved = Mathf.Max(moved, links.Select((t, k) => (man.Root.InverseTransformPoint(t.position) - still[k]).magnitude).Max());
            }
            Assert.That(moved, Is.InRange(0.02f, 0.25f), "it does swing");
            man.Root.rotation = Quaternion.identity;
            For(4);
            Assert.That(links.Select((t, k) => (man.Root.InverseTransformPoint(t.position) - still[k]).magnitude).Max(), Is.LessThan(0.004f), "and settles");
        }

        /// <summary>In a match nobody is made for close up until a camera is near him, and only the last ten keep that.</summary>
        [Test]
        public void CloseUpHeadsComeWhenTheyAreNeeded()
        {
            var men = Enumerable.Range(0, 11).Select(i =>
            {
                var m = new PlayerModel(false, new GameObject("Man").transform, faced: false) { Detail = People.Detail.Streamed };
                m.Root.parent.SetParent(_root.transform);
                m.Face(Look.Of("streamed " + i));
                return m;
            }).ToList();
            bool Has(PlayerModel m) => m.Root.GetComponentsInChildren<SkinnedMeshRenderer>().Any(r => r.name == "Face");
            foreach (var m in men)
            {
                Assert.That(!Has(m));
                m.Seen(0.1f);
                Assert.That(!Has(m), "from across the rink");
                for (var i = 0; i < 400 && !Has(m) || m.Root.GetComponentsInChildren<SkinnedMeshRenderer>().Any(r => r.forceRenderingOff); i++)
                {
                    m.Seen(1);
                    System.Threading.Thread.Sleep(2);
                }
                Assert.That(Has(m));
                var lods = m.Root.GetComponentInChildren<LODGroup>().GetLODs();
                Assert.That(lods[0].renderers.Any(r => r.name == "Face") && lods[1].renderers.All(r => r.name != "Face"));
            }
            Assert.That(men.Count(Has), Is.EqualTo(10));
            Assert.That(!Has(men[0]), "the first has given his up");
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

        /// <summary>Whatever he picks about his stick is seen on it, a goalie's too, and what he leaves alone stays the team's.</summary>
        [Test]
        public void AStickIsDressedAsHeChose([Values] bool goalie)
        {
            var man = new PlayerModel(goalie, _root.transform);
            var design = Designs.Parts.Default("HAL", new[] { "#1c4a9e", "#f0c820" });
            var kit = new TeamKit(design, design.Home, "HAL");
            string On(Look l)
            {
                kit.Stick(man, l);
                return string.Join(" ", man.Stick.GetComponentsInChildren<MeshRenderer>().Select(r => r.name).Where(n => !n.EndsWith("Stick")).OrderBy(n => n));
            }
            var look = new Look();
            Assert.That(On(look), Is.EqualTo("Flash GripTape Mark TapeFront TapeHeel TapeMid"));
            foreach (var (part, choices) in new[] { (Look.StickPart.Taped, Look.Tapes), (Look.StickPart.Gripped, Look.Grips), (Look.StickPart.Printed, Look.Prints) })
            {
                var seen = Enumerable.Range(0, choices.Length).Select(i =>
                {
                    var l = new Look();
                    l[part] = i;
                    return On(l);
                }).ToList();
                Assert.That(seen.Distinct().Count(), Is.EqualTo(choices.Length), string.Join(" | ", seen));
            }
            var (shaft, tape) = (kit.StickOf(look, Look.StickPart.Shaft), kit.StickOf(look, Look.StickPart.Tape));
            look[Look.StickPart.Shaft] = Look.Find(Look.StickColours, "Red");
            Assert.That(kit.StickOf(look, Look.StickPart.Shaft), Is.Not.EqualTo(shaft));
            Assert.That(kit.StickOf(look, Look.StickPart.Blade), Is.EqualTo(kit.StickOf(look, Look.StickPart.Shaft)), "the blade goes with the shaft");
            Assert.That(kit.StickOf(look, Look.StickPart.Tape), Is.EqualTo(tape));
            look[Look.StickPart.Blade] = Look.Find(Look.StickColours, "White");
            Assert.That(kit.StickOf(look, Look.StickPart.Blade), Is.Not.EqualTo(kit.StickOf(look, Look.StickPart.Shaft)));
            On(look);
            Assert.That(man.Stick.GetComponentsInChildren<MeshRenderer>().SelectMany(r => r.sharedMaterials).Any(m => m.name.StartsWith("Blade")));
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
