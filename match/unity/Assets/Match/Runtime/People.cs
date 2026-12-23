#nullable enable
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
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

        /// <summary>Start unpacking them behind the scenes: nobody should see the game stop for it.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        public static void Warm() => Skull.Warm();

        public static bool Has(string mesh) => Skull.Data.Hair.ContainsKey(mesh);
        public static IEnumerable<string> Names => Skull.Data.Hair.Keys;

        /// <summary>Hand a mesh that's been worked out to the engine.</summary>
        private static void Fill(Mesh mesh, Skull.Sheet s, Matrix4x4[] binds, Func<Vector3, BoneWeight> on)
        {
            mesh.Clear();
            mesh.indexFormat = s.At.Length > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            mesh.vertices = s.At;
            mesh.normals = s.Normal;
            mesh.tangents = s.Tangent;
            mesh.uv = s.Uv;
            mesh.colors32 = s.Colour;
            mesh.triangles = s.Tris;
            foreach (var (name, move, turn) in s.Acts) mesh.AddBlendShapeFrame(name, 100, move, turn, null);
            mesh.boneWeights = Array.ConvertAll(s.At, p => on(p));
            mesh.bindposes = binds;
            mesh.RecalculateBounds();
        }

        /// <summary>The meshes made for one man go when he does.</summary>
        private sealed class Owned : MonoBehaviour
        {
            public readonly List<Mesh> Meshes = new List<Mesh>();

            private void OnDestroy()
            {
                foreach (var m in Meshes) if (m != null) Gm.Room.Drop(m);
            }
        }

        // Bones: 0 his head, 1 his neck, 2 his chest; for hair that hangs, 0 his head and then the chains it swings on (Sway).
        private static BoneWeight OnNeck(Vector3 p)
        {
            // The chin stays with the head; the throat under it goes with the neck, and the collar end of it with the chest.
            var y = p.y + Mathf.Clamp(p.z, -0.06f, 0.09f) * 0.55f;
            var head = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(1.615f, 1.690f, y));
            var chest = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(1.600f, 1.560f, p.y)) * (1 - head);
            return new BoneWeight { boneIndex0 = 0, weight0 = head, boneIndex1 = 1, weight1 = 1 - head - chest, boneIndex2 = 2, weight2 = chest };
        }

        private static BoneWeight OnHead(Vector3 p) => new BoneWeight { boneIndex0 = 0, weight0 = 1 };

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
            private readonly Owned _owned;
            private Sway? _hairSway, _beardSway;
            private Skull.Face? _face;
            private float _shut = -1, _glad, _cross;
            private Vector2 _gaze;
            private readonly Dictionary<string, (SkinnedMeshRenderer Of, string Key)> _parts = new Dictionary<string, (SkinnedMeshRenderer, string)>();
            private SkinnedMeshRenderer? _hairNear, _beardNear;
            private readonly Material _skin, _eyes, _hair, _beard, _lashes, _brows;
            /// <summary>What he looks like, and what he has on his head.</summary>
            public Look? Look { get; private set; }
            public Hat Under { get; private set; }

            public Head(Transform on, Transform[] bones, bool goalie)
            {
                _owned = on.gameObject.AddComponent<Owned>();
                (_on, _bones, _goalie) = (on, bones, goalie);
                _binds = Array.ConvertAll(bones, b => b.worldToLocalMatrix * on.localToWorldMatrix);
                Material Of(string shader) => Mats.Of(shader) ?? new Material(Resources.Load<Material>("Materials/Solid"));
                (_skin, _eyes, _hair, _beard, _lashes, _brows) = (Of("Skin"), Of("Eye"), Of("Hair"), Of("Hair"), Of("Hair"), Of("Hair"));
                _skin.SetTexture("_Mask", Sheet("SkinMask"));
                _skin.SetTexture("_Pores", Sheet("Pores"));
                foreach (var m in new[] { _hair, _beard, _lashes, _brows }) m.SetTexture("_BaseMap", Sheet("Strands"));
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
                    foreach (var (slot, r) in _parts) if (slot.EndsWith(" far") && r.Of.gameObject.activeSelf) yield return r.Of;
                }
            }

            private sealed class Job
            {
                public string Slot = "", Key = "";
                public Material Of = null!;
                public Func<Skull.Sheet> Make = null!;
                public Skull.Sheet? Made;
                public Sway? Hangs;
            }

            /// <summary>
            /// What he's drawn with close up, across the rink, and from the seats: fewer triangles and fewer, wider locks each time. Only what's
            /// different from the last time is made again.
            /// </summary>
            public (List<Renderer> Near, List<Renderer> Middle, List<Renderer> Far) Wear(Look look, Hat hat)
            {
                (Look, Under, _shut, _glad, _cross) = (look, hat, -1, 0, 0);
                var key = Skull.Key(look, hat);
                if (_face == null || _face.Key != key) _face = Skull.Make(look, hat);
                var (face, jobs, levels) = (_face, new List<Job>(), new[] { new List<Renderer>(), new List<Renderer>(), new List<Renderer>() });
                void Want(int level, string slot, string with, Material m, Func<Skull.Sheet> make, Sway? hangs = null) =>
                    jobs.Add(new Job { Slot = slot + (level == 0 ? "" : level == 1 ? " middle" : " far"), Key = key + with, Of = m, Make = make, Hangs = hangs });
                for (var l = 0; l < 3; l++)
                {
                    var lod = l;
                    Want(l, "Face", "", _skin, () => Skull.HeadOf(face, lod == 2 ? 3 : lod));
                    Want(l, "Eyeballs", "", _eyes, () => Skull.EyesOf(face));
                }
                var thin = 0.55f * (1 - (float)look.Brows);
                Want(0, "Brows", $" {thin:0.00}", _brows, () => Skull.HairOf(face, "Brows", 1, thin, "Scowl", "Smile"));
                Want(1, "Brows", $" {thin:0.00}", _brows, () => Skull.HairOf(face, "Brows", 3, thin));
                Want(0, "Lashes", "", _lashes, () => Skull.HairOf(face, "Lashes", 1, 0, "Blink", "Smile"));
                // Each haircut and beard is drawn by its own: one that changed its mesh could be asked for a picture before the engine had caught up.
                void Grown(string model, Material m, float gone, Sway? hangs, params string[] acts)
                {
                    if (!Has(model)) return;
                    for (var l = 0; l < 3; l++)
                    {
                        var (keep, lod) = (l == 0 ? 1 : l == 1 ? 2 : 5, l);
                        Want(l, model, $" {gone:0.00}", m, () => Skull.HairOf(face, model, keep, gone, lod == 0 ? acts : Array.Empty<string>()), hangs);
                    }
                }
                var (hair, beard) = (Design(Match.Design.Look.Hairs, look.Hair), Design(Match.Design.Look.Beards, look.Beard));
                var (hairHangs, beardHangs) = (hair is "Flow" or "Long" or "Mullet" or "Wild", beard is "Big" or "Mountain");
                if (hairHangs) _hairSway ??= new Sway(_on, _bones[0], _bones[2], _binds[0], _binds[2], false, 95);
                if (beardHangs) _beardSway ??= new Sway(_on, _bones[0], _bones[2], _binds[0], _binds[2], true, 130);
                if (hair != "") Grown("Hair" + hair + (hat == Hat.None ? "" : hat.ToString()), _hair, hat == Hat.None ? 0.5f * (float)look.Recede : 0, hairHangs ? _hairSway : null);
                if (beard != "") Grown("Beard" + beard + (hat == Hat.Mask ? "Mask" : ""), _beard, 0, beardHangs ? _beardSway : null, "Smile");

                var fresh = jobs.FindAll(j => !_parts.TryGetValue(j.Slot, out var had) || had.Key != j.Key);
                Parallel.ForEach(fresh, j => j.Made = j.Make());
                foreach (var (_, r) in _parts) r.Of.gameObject.SetActive(false);
                (_hairNear, _beardNear) = (null, null);
                foreach (var j in jobs)
                {
                    var r = _parts.TryGetValue(j.Slot, out var had) ? had.Of : Part(j);
                    if (j.Made is { } made)
                    {
                        var binds = j.Hangs == null ? _binds : _hung[j.Hangs];
                        Fill(r.sharedMesh, made, binds, j.Hangs != null ? j.Hangs.On : j.Slot.StartsWith("Face") ? OnNeck : (Func<Vector3, BoneWeight>)OnHead);
                    }
                    _parts[j.Slot] = (r, j.Key);
                    r.sharedMaterial = j.Of;
                    r.gameObject.SetActive(true);
                    levels[j.Slot.EndsWith(" far") ? 2 : j.Slot.EndsWith(" middle") ? 1 : 0].Add(r);
                    if (j.Hangs != null && !j.Slot.EndsWith(" far") && !j.Slot.EndsWith(" middle"))
                    {
                        if (j.Hangs == _hairSway) _hairNear = r;
                        else _beardNear = r;
                    }
                }
                Colour(look, hair, beard);
                return (levels[0], levels[1], levels[2]);
            }

            private readonly Dictionary<Sway, Matrix4x4[]> _hung = new Dictionary<Sway, Matrix4x4[]>();

            private SkinnedMeshRenderer Part(Job j)
            {
                var go = new GameObject(j.Slot) { layer = _on.gameObject.layer };
                go.transform.SetParent(_on, false);
                var r = go.AddComponent<SkinnedMeshRenderer>();
                r.bones = j.Hangs?.Bones ?? _bones;
                r.rootBone = _bones[0];
                r.updateWhenOffscreen = false;
                r.sharedMesh = new Mesh { name = j.Slot, hideFlags = HideFlags.DontSave };
                r.localBounds = new Bounds(Vector3.zero, Vector3.one * 1.3f);
                // A shadow from each hair would cost more than it shows.
                r.shadowCastingMode = j.Slot.StartsWith("Brows") || j.Slot.StartsWith("Lashes") || j.Slot.StartsWith("Eyeballs") ? ShadowCastingMode.Off : ShadowCastingMode.On;
                _owned.Meshes.Add(r.sharedMesh);
                if (j.Hangs != null) _hung[j.Hangs] = j.Hangs.Binds(_binds[0]);
                return r;
            }

            private static string Design((string Name, string Model)[] list, int i) => list[Mathf.Clamp(i, 0, list.Length - 1)].Model;

            private void Colour(Look look, string hair, string beard)
            {
                Color Pick((string Name, string Hex)[] list, int i) => People.Of(list[Mathf.Clamp(i, 0, list.Length - 1)].Hex);
                var skin = Pick(Match.Design.Look.Skins, look.Skin);
                var dark = Mathf.InverseLerp(3, 9, look.Skin);
                var kind = look.Skin >= 6 ? "Dark" : look.Skin >= 4 ? "Mid" : "Fair";
                _skin.SetTexture("_BaseMap", Sheet("Skin" + kind));
                _skin.SetTexture("_OldMap", Sheet("Skin" + kind + "Old"));
                _skin.SetTexture("_Lines", Sheet("Lines" + kind));
                _skin.SetFloat("_Age", (float)look.Age);
                _skin.SetFloat("_Recede", (float)look.Recede);
                _skin.SetColor("_BaseColor", skin);
                _skin.SetFloat("_Even", look.Skin < 3 ? 1.45f - 0.15f * look.Skin : Mathf.Lerp(1, 0.62f, dark)); // the fairer he is, the more of what's under it shows
                _skin.SetFloat("_Flush", Mathf.Lerp(0.45f, 0.1f, dark));
                var (top, face) = (Pick(Match.Design.Look.HairColours, look.HairColour), Pick(Match.Design.Look.HairColours, look.BeardColour));
                _skin.SetColor("_HairColour", top);
                _skin.SetColor("_BeardColour", face);
                // Under a beard the skin is hidden by it; clean shaven, a dark man still has a shadow.
                _skin.SetFloat("_Stubble", beard is "Short" or "Full" or "Big" or "Mountain" ? 2.4f : beard != "" ? 0.35f : look.Beard switch { 0 => 0.10f + 0.12f * (1 - top.grayscale), 1 => 0.42f, _ => 1.35f * (1 - 0.6f * face.grayscale) });
                _skin.SetFloat("_Scalp", hair != "" ? 0.92f : look.Hair == 0 ? 0.22f : 0.80f * (1 - 0.45f * top.grayscale));
                // Eyebrows go with his hair, not his beard, and a fair man's are darker than it.
                var brow = Color.Lerp(top, new Color(0.16f, 0.11f, 0.08f), top.grayscale > 0.14f ? 0.30f : 0.05f);
                _skin.SetColor("_BrowColour", brow);
                _skin.SetFloat("_Brows", 0.22f + 0.22f * (float)look.Brows);
                Color.RGBToHSV(top, out _, out _, out var bright);
                foreach (var (m, c) in new[] { (_hair, top), (_beard, face), (_brows, brow) })
                {
                    m.SetColor("_BaseColor", c * 0.85f);
                    m.SetColor("_Tip", Color.Lerp(c * 1.25f, new Color(0.55f, 0.42f, 0.28f), 0.10f * (1 - bright)));
                    m.SetFloat("_Grey", (float)look.Grey * (m == _beard ? 1 : m == _brows ? 0.35f : 0.7f));
                }
                _eyes.SetColor("_BaseColor", Pick(Match.Design.Look.EyeColours, look.Eyes));
            }

            /// <summary>How much he shines with it: 0 fresh from the shower, 1 deep in the third.</summary>
            public void Sweat(float how) => _skin.SetFloat("_Sweat", how);

            private void Act(string name, float how)
            {
                foreach (var (_, (r, _)) in _parts)
                    if (r.gameObject.activeSelf && r.sharedMesh.blendShapeCount > 0 && r.sharedMesh.GetBlendShapeIndex(name) is >= 0 and var k) r.SetBlendShapeWeight(k, how * 100);
            }

            /// <summary>His lids: 0 open, 1 shut.</summary>
            public void Blink(float shut)
            {
                if (Mathf.Abs(shut - _shut) < 0.01f) return;
                Act("Blink", _shut = shut);
            }

            /// <summary>0 as he is, 1 as glad as he gets: his cheeks up and his eyes narrowed over a grin.</summary>
            public void Smile(float how)
            {
                if (Mathf.Abs(how - _glad) < 0.02f) return;
                Act("Smile", _glad = how);
            }

            /// <summary>0 as he is, 1 with his brows right down: working, or looking for a fight.</summary>
            public void Scowl(float how)
            {
                if (Mathf.Abs(how - _cross) < 0.02f) return;
                Act("Scowl", _cross = how);
            }

            /// <summary>His neck and chest have been put where they go: let what hangs from his head catch up by this long.</summary>
            public void Swing(float dt)
            {
                Swing(_hairSway, _hairNear, dt);
                Swing(_beardSway, _beardNear, dt);
            }

            private static void Swing(Sway? sway, SkinnedMeshRenderer? near, float dt)
            {
                if (sway == null || near == null) return;
                // From across the rink nobody could tell: it's worked out only while the closest of him is being drawn.
                if (near.isVisible || dt < 0.0005f) sway.Tick(dt);
                else sway.Forget();
            }

            /// <summary>Turn his eyes to something: how far it is round and up from the way his head points, in degrees.</summary>
            public void LookAt(float round, float up, float dt)
            {
                _gaze = Vector2.Lerp(_gaze, new Vector2(Mathf.Clamp(round / 40, -1, 1), Mathf.Clamp(up / 30, -1, 1)), 1 - Mathf.Exp(-22 * dt));
                Gaze(_gaze);
            }

            /// <summary>Where he's looking, from straight ahead: across and up, -1 to 1.</summary>
            public void Gaze(Vector2 to) => _eyes.SetVector("_Gaze", new Vector2(Mathf.Clamp(to.x, -1, 1) * 0.42f, Mathf.Clamp(to.y, -1, 1) * 0.22f));
        }
    }
}
