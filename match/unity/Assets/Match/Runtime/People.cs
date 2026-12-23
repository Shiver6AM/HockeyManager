#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using HockeyGM.Match.Design;
using UnityEngine;
using UnityEngine.Rendering;

namespace HockeyGM.Game
{
    /// <summary>
    /// The heads, eyes, hair and beards match/art/build_people.py grows (Resources/People), and putting them on a player. The meshes are
    /// shared by everybody; a man's own are his materials and how far his face goes each way.
    /// </summary>
    public static class People
    {
        /// <summary>What's on his head: how much of his hair can be seen.</summary>
        public enum Hat { None, Helmet, Mask }

        private sealed class Raw
        {
            public Vector3[] At = null!, Normal = null!;
            public Vector4[] Tangent = null!;
            public Vector2[] Uv = null!;
            public Color32[] Colour = null!;
            public int[] Tris = null!;
            public List<(string Name, int[] Of, Vector3[] Move, Vector3[] Turn)> Shapes = new List<(string, int[], Vector3[], Vector3[])>();
        }

        private static Dictionary<string, Raw>? _raw;
        private static readonly Dictionary<(string, bool), Mesh> Meshes = new Dictionary<(string, bool), Mesh>();

        private static Dictionary<string, Raw> All
        {
            get
            {
                if (_raw != null) return _raw;
                var file = Resources.Load<TextAsset>("People/People");
                if (file == null) throw new InvalidOperationException("No Resources/People/People.bytes: run match/art/build_people.py");
                using var zip = new GZipStream(new MemoryStream(file.bytes), CompressionMode.Decompress);
                using var all = new MemoryStream();
                zip.CopyTo(all);
                all.Position = 0;
                var r = new BinaryReader(all);
                T[] Many<T>(int n, Func<T> one)
                {
                    var a = new T[n];
                    for (var i = 0; i < n; i++) a[i] = one();
                    return a;
                }
                Vector3 V() => new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                Vector3 Small() => new Vector3(r.ReadSByte(), r.ReadSByte(), r.ReadSByte()) / 127f;
                string Word() => Encoding.UTF8.GetString(r.ReadBytes(r.ReadInt32()));
                r.ReadInt32();
                var count = r.ReadInt32();
                var found = new Dictionary<string, Raw>();
                for (var k = 0; k < count; k++)
                {
                    var name = Word();
                    var (corners, tris, shapes) = (r.ReadInt32(), r.ReadInt32(), r.ReadInt32());
                    var (low, size) = (V(), V() / 65535f);
                    var m = new Raw
                    {
                        At = Many(corners, () => low + new Vector3(r.ReadUInt16() * size.x, r.ReadUInt16() * size.y, r.ReadUInt16() * size.z)), Normal = Many(corners, Small),
                        Uv = Many(corners, () => new Vector2(r.ReadUInt16() / 32768f, r.ReadUInt16() / 32768f)),
                        Colour = Many(corners, () => new Color32(r.ReadByte(), r.ReadByte(), r.ReadByte(), r.ReadByte())),
                        Tangent = Many(corners, () => { var t = Small(); return new Vector4(t.x, t.y, t.z, 1); }), Tris = Many(tris * 3, r.ReadInt32),
                    };
                    for (var s = 0; s < shapes; s++)
                    {
                        var shape = Word();
                        var n = r.ReadInt32();
                        m.Shapes.Add((shape, Many(n, r.ReadInt32), Many(n, () => new Vector3(r.ReadInt16(), r.ReadInt16(), r.ReadInt16()) * 1e-6f), Many(n, Small)));
                    }
                    found[name] = m;
                }
                Resources.UnloadAsset(file);
                return _raw = found;
            }
        }

        public static bool Has(string mesh) => All.ContainsKey(mesh);
        public static IEnumerable<string> Names => All.Keys;

        /// <param name="lite">From a distance: a quarter of the locks, each wider.</param>
        private static Mesh Get(string name, bool lite, Matrix4x4[] binds)
        {
            if (Meshes.TryGetValue((name, lite), out var had) && had != null) return had;
            var raw = All[name];
            var (at, normal, uv, colour, tangent, tris) = (raw.At, raw.Normal, raw.Uv, raw.Colour, raw.Tangent, raw.Tris);
            if (lite)
            {
                // A lock is a strip of pairs, root to tip; which are kept doesn't matter, they were grown in no order.
                var row = 0;
                while (uv[row].y < 0.999f) row += 2;
                row += 2;
                var (all, keep) = (at.Length / row, Mathf.Max(1, at.Length / row / 4));
                T[] Cut<T>(T[] a)
                {
                    var b = new T[keep * row];
                    Array.Copy(a, b, b.Length);
                    return b;
                }
                (at, normal, uv, colour, tangent) = (Cut(at), Cut(normal), Cut(uv), Cut(colour), Cut(tangent));
                for (var i = 0; i + 1 < at.Length; i += 2)
                {
                    var (mid, half) = ((at[i] + at[i + 1]) * 0.5f, (at[i + 1] - at[i]) * 0.5f);
                    (at[i], at[i + 1]) = (mid - half * 2.4f, mid + half * 2.4f);
                }
                var steps = row / 2 - 1;
                tris = new int[keep * steps * 6];
                for (int s = 0, k = 0; s < keep; s++)
                    for (var j = 0; j < steps; j++)
                    {
                        var a = s * row + j * 2;
                        foreach (var c in new[] { 0, 3, 1, 0, 2, 3 }) tris[k++] = a + c;
                    }
            }
            var mesh = new Mesh { name = name, indexFormat = at.Length > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16, hideFlags = HideFlags.DontSave };
            mesh.vertices = at;
            mesh.normals = normal;
            mesh.tangents = tangent;
            mesh.uv = uv;
            mesh.colors32 = colour;
            mesh.triangles = tris;
            if (!lite)
                foreach (var (shape, of, move, turn) in raw.Shapes)
                {
                    var (d, n) = (new Vector3[at.Length], new Vector3[at.Length]);
                    for (var i = 0; i < of.Length; i++) (d[of[i]], n[of[i]]) = (move[i], turn[i]);
                    mesh.AddBlendShapeFrame(shape, 100, d, n, null);
                }
            var weights = new BoneWeight[at.Length];
            var skin = name.StartsWith("Head");
            for (var i = 0; i < at.Length; i++) weights[i] = skin ? OnNeck(at[i]) : name.StartsWith("Hair") || name.StartsWith("Beard") ? Hanging(at[i]) : new BoneWeight { boneIndex0 = 0, weight0 = 1 };
            mesh.boneWeights = weights;
            mesh.bindposes = binds;
            mesh.RecalculateBounds();
            return Meshes[(name, lite)] = mesh;
        }

        // Bones: 0 his head, 1 his neck, 2 his chest.
        private static BoneWeight OnNeck(Vector3 p)
        {
            // The chin stays with the head; the throat under it goes with the neck, and the collar end of it with the chest.
            var y = p.y + Mathf.Clamp(p.z, -0.06f, 0.09f) * 0.55f;
            var head = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(1.615f, 1.690f, y));
            var chest = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(1.600f, 1.560f, p.y)) * (1 - head);
            return new BoneWeight { boneIndex0 = 0, weight0 = head, boneIndex1 = 1, weight1 = 1 - head - chest, boneIndex2 = 2, weight2 = chest };
        }

        private static BoneWeight Hanging(Vector3 p)
        {
            // What hangs down over his collar lies on his chest and back, and goes partly with them.
            var chest = 0.75f * Mathf.SmoothStep(0, 1, Mathf.InverseLerp(1.63f, 1.46f, p.y));
            return new BoneWeight { boneIndex0 = 0, weight0 = 1 - chest, boneIndex1 = 2, weight1 = chest };
        }

        public static Color Of(string hex)
        {
            ColorUtility.TryParseHtmlString(hex, out var c);
            return c;
        }

        private static Texture Sheet(string name) => Resources.Load<Texture2D>("People/" + name);

        /// <summary>His head, for as long as he has it.</summary>
        public sealed class Head
        {
            private readonly Transform _on;
            private readonly Transform[] _bones;
            private readonly Matrix4x4[] _binds;
            private readonly bool _goalie;
            private readonly Dictionary<string, SkinnedMeshRenderer> _parts = new Dictionary<string, SkinnedMeshRenderer>();
            private readonly Material _skin, _eyes, _hair, _beard, _lashes;
            /// <summary>What he looks like, and what he has on his head.</summary>
            public Look? Look { get; private set; }
            public Hat Under { get; private set; }

            public Head(Transform on, Transform[] bones, bool goalie)
            {
                (_on, _bones, _goalie) = (on, bones, goalie);
                _binds = Array.ConvertAll(bones, b => b.worldToLocalMatrix * on.localToWorldMatrix);
                Material Of(string shader) => Mats.Of(shader) ?? new Material(Resources.Load<Material>("Materials/Solid"));
                (_skin, _eyes, _hair, _beard, _lashes) = (Of("Skin"), Of("Eye"), Of("Hair"), Of("Hair"), Of("Hair"));
                _skin.SetTexture("_BaseMap", Sheet("Face"));
                _skin.SetTexture("_Mask", Sheet("FaceMask"));
                _skin.SetTexture("_Bump", Sheet("FaceBump"));
                foreach (var m in new[] { _hair, _beard, _lashes }) m.SetTexture("_BaseMap", Sheet("Strands"));
                _lashes.SetColor("_BaseColor", new Color(0.05f, 0.035f, 0.03f));
                _lashes.SetColor("_Tip", new Color(0.05f, 0.035f, 0.03f));
                _lashes.SetFloat("_Shine", 0.2f);
            }

            public Material Skin => _skin;

            /// <summary>The parts of him that are drawn from a distance.</summary>
            public IEnumerable<SkinnedMeshRenderer> Distant
            {
                get
                {
                    foreach (var (slot, r) in _parts) if (slot.EndsWith(" far") && r.gameObject.activeSelf) yield return r;
                }
            }

            /// <summary>What shows up close, and what stands in for it from a distance.</summary>
            public (List<Renderer> Near, List<Renderer> Far) Wear(Look look, Hat hat)
            {
                (Look, Under) = (look, hat);
                var (near, far) = (new List<Renderer>(), new List<Renderer>());
                var keep = new HashSet<string>();
                SkinnedMeshRenderer Part(string slot, string mesh, bool lite, Material m)
                {
                    keep.Add(slot);
                    if (!_parts.TryGetValue(slot, out var r))
                    {
                        var go = new GameObject(slot) { layer = _on.gameObject.layer };
                        go.transform.SetParent(_on, false);
                        _parts[slot] = r = go.AddComponent<SkinnedMeshRenderer>();
                        r.bones = _bones;
                        r.rootBone = _bones[0];
                        r.updateWhenOffscreen = false;
                    }
                    r.gameObject.SetActive(true);
                    r.sharedMesh = Get(mesh, lite, _binds);
                    r.localBounds = new Bounds(Vector3.zero, Vector3.one * 1.3f);
                    r.sharedMaterial = m;
                    return r;
                }
                near.Add(Part("Face", "Head", false, _skin));
                far.Add(Part("Face far", "HeadFar", false, _skin));
                var eyes = Part("Eyeballs", "Eyes", false, _eyes);
                near.Add(eyes);
                far.Add(Part("Eyeballs far", "Eyes", false, _eyes));
                near.Add(Part("Brows", "Brows", false, _beard));
                near.Add(Part("Lashes", "Lashes", false, _lashes));
                // Each haircut and beard is drawn by its own: one that changed its mesh could be asked for a picture before the engine had caught up.
                void Grown(string model, Material m)
                {
                    if (model == "" || !Has(model)) return;
                    near.Add(Part(model, model, false, m));
                    far.Add(Part(model + " far", model, true, m));
                }
                var (hair, beard) = (Design(Match.Design.Look.Hairs, look.Hair), Design(Match.Design.Look.Beards, look.Beard));
                if (hair != "") Grown("Hair" + hair + (hat == Hat.None ? "" : hat.ToString()), _hair);
                if (beard != "") Grown("Beard" + beard + (hat == Hat.Mask ? "Mask" : ""), _beard);
                foreach (var (slot, r) in _parts) if (!keep.Contains(slot)) r.gameObject.SetActive(false);
                foreach (var (slot, r) in _parts)
                {
                    if (!keep.Contains(slot)) continue;
                    // A shadow from each hair would cost more than it shows.
                    r.shadowCastingMode = r.name is "Brows" or "Lashes" or "Eyeballs" or "Eyeballs far" ? ShadowCastingMode.Off : ShadowCastingMode.On;
                    if (r.sharedMesh.blendShapeCount == 0) continue;
                    for (var i = 0; i < Match.Design.Look.Shapes.Length; i++)
                    {
                        var k = r.sharedMesh.GetBlendShapeIndex(Match.Design.Look.Shapes[i]);
                        if (k >= 0) r.SetBlendShapeWeight(k, (float)(look.Face[i] * 100));
                    }
                }
                Colour(look, hair, beard);
                return (near, far);
            }

            private static string Design((string Name, string Model)[] list, int i) => list[Mathf.Clamp(i, 0, list.Length - 1)].Model;

            private void Colour(Look look, string hair, string beard)
            {
                Color Pick((string Name, string Hex)[] list, int i) => People.Of(list[Mathf.Clamp(i, 0, list.Length - 1)].Hex);
                var skin = Pick(Match.Design.Look.Skins, look.Skin);
                var dark = Mathf.InverseLerp(3, 9, look.Skin);
                _skin.SetColor("_BaseColor", skin);
                _skin.SetFloat("_Even", Mathf.Lerp(1, 0.62f, dark));
                _skin.SetFloat("_Flush", Mathf.Lerp(0.45f, 0.1f, dark));
                var (top, face) = (Pick(Match.Design.Look.HairColours, look.HairColour), Pick(Match.Design.Look.HairColours, look.BeardColour));
                _skin.SetColor("_HairColour", top);
                _skin.SetColor("_BeardColour", face);
                // Under a beard the skin is hidden by it; clean shaven, a dark man still has a shadow.
                _skin.SetFloat("_Stubble", beard is "Short" or "Full" or "Big" or "Mountain" ? 2.4f : beard != "" ? 0.35f : look.Beard switch { 0 => 0.10f + 0.12f * (1 - top.grayscale), 1 => 0.42f, _ => 1.35f * (1 - 0.6f * face.grayscale) });
                _skin.SetFloat("_Scalp", hair != "" ? 0.92f : look.Hair == 0 ? 0.22f : 0.80f * (1 - 0.45f * top.grayscale));
                _skin.SetFloat("_Brows", 0.75f);
                Color.RGBToHSV(top, out _, out _, out var bright);
                foreach (var (m, c) in new[] { (_hair, top), (_beard, face) })
                {
                    m.SetColor("_BaseColor", c * 0.85f);
                    m.SetColor("_Tip", Color.Lerp(c * 1.25f, new Color(0.55f, 0.42f, 0.28f), 0.10f * (1 - bright)));
                    m.SetFloat("_Grey", (float)look.Grey * (m == _beard ? 1 : 0.7f));
                }
                _eyes.SetColor("_BaseColor", Pick(Match.Design.Look.EyeColours, look.Eyes));
            }

            /// <summary>How much he shines with it: 0 fresh from the shower, 1 deep in the third.</summary>
            public void Sweat(float how) => _skin.SetFloat("_Sweat", how);

            /// <summary>His lids: 0 open, 1 shut.</summary>
            public void Blink(float shut)
            {
                foreach (var slot in new[] { "Face", "Lashes" })
                    if (_parts.TryGetValue(slot, out var r) && r.sharedMesh.GetBlendShapeIndex("Blink") is >= 0 and var k) r.SetBlendShapeWeight(k, shut * 100);
            }

            /// <summary>Where he's looking, from straight ahead: across and up, -1 to 1.</summary>
            public void Gaze(Vector2 to) => _eyes.SetVector("_Gaze", new Vector2(Mathf.Clamp(to.x, -1, 1) * 0.42f, Mathf.Clamp(to.y, -1, 1) * 0.22f));
        }
    }
}
