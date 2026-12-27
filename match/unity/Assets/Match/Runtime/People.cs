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
        [ExecuteAlways]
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
            // (As much with the chest as the shirt that's round it there, or the side of his neck comes out through the collar when he looks round.)
            var chest = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(1.682f, 1.584f, p.y)) * (1 - head);
            return new BoneWeight { boneIndex0 = 0, weight0 = head, boneIndex1 = 1, weight1 = 1 - head - chest, boneIndex2 = 2, weight2 = chest };
        }

        private static BoneWeight OnHead(Vector3 p) => new BoneWeight { boneIndex0 = 0, weight0 = 1 };

        public static Color Of(string hex)
        {
            ColorUtility.TryParseHtmlString(hex, out var c);
            return c;
        }

        private static Texture Sheet(string name) => Resources.Load<Texture2D>("People/" + name);

        /// <summary>How finely he's made: every way at once; for close up only once a camera is near; or only as he looks from the seats.</summary>
        public enum Detail { All, Streamed, Far }

        /// <summary>One of the meshes a man's head is drawn with.</summary>
        private sealed class Job
        {
            public string Slot = "", Key = "";
            /// <summary>0 close up, 1 across the rink, 2 from the seats.</summary>
            public int Level;
            public bool IsNear => Level == 0 && Slot != "Eyeballs";
            public bool Swings;
            public Func<Skull.Sheet> Make = null!;
            public Skull.Sheet? Made;
            public Sway? Hangs;
        }

        private static (string Hair, string Beard) Grown(Look l) => (Look.Hairs[Mathf.Clamp(l.Hair, 0, Look.Hairs.Length - 1)].Model, Look.Beards[Mathf.Clamp(l.Beard, 0, Look.Beards.Length - 1)].Model);
        private static bool Hangs(string model) => model is "Flow" or "Long" or "Mullet" or "Wild" or "Big" or "Mountain";

        /// <summary>Everything about him that his meshes follow from.</summary>
        private static string Name(Look l, Hat hat) => $"{Skull.Key(l, hat)}/{l.Hair} {l.Beard} {l.Recede:0.00} {l.Brows:0.00}";

        /// <summary>What he'll be drawn with. (Safe on any thread, and so is making it.)</summary>
        private static List<Job> Plan(Look look, Hat hat, ref Skull.Face? had)
        {
            var key = Skull.Key(look, hat);
            if (had == null || had.Key != key) had = Skull.Make(look, hat);
            var (face, jobs) = (had, new List<Job>());
            void Want(int level, string slot, string with, Func<Skull.Sheet> make, bool swings = false) =>
                jobs.Add(new Job { Slot = slot + (level == 0 ? "" : level == 1 ? " middle" : " far"), Key = key + with, Level = level, Make = make, Swings = swings });
            for (var l = 0; l < 3; l++)
            {
                var lod = l == 2 ? 3 : l;
                Want(l, "Face", "", () => Skull.HeadOf(face, lod));
            }
            Want(0, "Eyeballs", "", () => Skull.EyesOf(face));
            var thin = 0.55f * (1 - (float)look.Brows);
            Want(0, "Brows", $" {thin:0.00}", () => Skull.HairOf(face, "Brows", 1, thin, "Scowl", "Smile"));
            Want(1, "Brows", $" {thin:0.00}", () => Skull.HairOf(face, "Brows", 3, thin));
            Want(0, "Lashes", "", () => Skull.HairOf(face, "Lashes", 1, 0, "Blink", "Smile"));
            // Each haircut and beard is drawn by its own: one that changed its mesh could be asked for a picture before the engine had caught up.
            void On(string model, bool swings, float gone, params string[] acts)
            {
                if (!Has(model)) return;
                var n = Skull.Data.Hair[model].Count;
                for (var l = 0; l < 3; l++)
                {
                    // A beard of ten thousand short hairs is no more to look at from the seats than one of two thousand long ones.
                    var (keep, near) = (l == 0 ? 1 : l == 1 ? Mathf.Max(2, n / 2500) : Mathf.Max(5, n / 450), l == 0);
                    Want(l, model, $" {gone:0.00}", () => Skull.HairOf(face, model, keep, gone, near ? acts : Array.Empty<string>()), swings);
                }
            }
            var (hair, beard) = Grown(look);
            if (hair != "") On("Hair" + hair + (hat == Hat.None ? "" : hat.ToString()), Hangs(hair), hat == Hat.None ? 0.5f * (float)look.Recede : 0);
            if (beard != "") On("Beard" + beard + (hat == Hat.Mask ? "Mask" : ""), Hangs(beard), 0, "Smile");
            return jobs;
        }

        private static readonly Dictionary<string, Task<List<Job>>> Started = new Dictionary<string, Task<List<Job>>>();

        /// <summary>
        /// These men will be wanted in a moment: start working their faces out, all at once and behind the scenes, but for how they look close up. Whoever is given his
        /// before it's done waits for what's left of it. Forgets the ones it was told of before.
        /// </summary>
        public static void Expect(IEnumerable<(Look Look, Hat Hat)> men)
        {
            _ = Skull.Data;
            Started.Clear();
#if !UNITY_WEBGL || UNITY_EDITOR
            foreach (var (look, hat) in men)
            {
                var l = look.Copy();
                Started[Name(l, hat)] = Task.Run(() =>
                {
                    Skull.Face? none = null;
                    var jobs = Plan(l, hat, ref none);
                    foreach (var j in jobs) if (!j.IsNear) j.Made = j.Make();
                    return jobs;
                });
            }
#endif
        }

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
                    foreach (var (slot, r) in _parts) if ((slot.EndsWith(" far") || slot == "Eyeballs") && r.Of.gameObject.activeSelf) yield return r.Of;
                }
            }

            /// <summary>
            /// What he's drawn with close up, across the rink, and from the seats: fewer triangles and fewer, wider locks each time. Only what's
            /// different from the last time is made again.
            /// </summary>
            public (List<Renderer> Near, List<Renderer> Middle, List<Renderer> Far) Wear(Look look, Hat hat, Detail detail = Detail.All)
            {
                (Look, Under, _shut, _glad, _cross) = (look, hat, -1, 0, 0);
                (_later, _coming, _come) = (detail == Detail.Streamed, null, null);
                Close.Remove(this);
                var (hair, beard) = Grown(look);
                if (Hangs(hair)) _hairSway ??= new Sway(_on, _bones[0], _bones[2], _binds[0], _binds[2], false, 95);
                if (Hangs(beard)) _beardSway ??= new Sway(_on, _bones[0], _bones[2], _binds[0], _binds[2], true, 130);
                var jobs = Started.TryGetValue(Name(look, hat), out var ready) ? ready.GetAwaiter().GetResult() : Plan(look, hat, ref _face);
                Started.Remove(Name(look, hat));
                if (detail != Detail.All) jobs.RemoveAll(j => detail == Detail.Streamed ? j.IsNear : j.Level < 2 && j.Slot != "Eyeballs");
                if (detail != Detail.All) _face = null; // (a megabyte of him, that he won't need)
                foreach (var j in jobs) j.Hangs = j.Swings ? j.Slot.StartsWith("Hair") ? _hairSway : _beardSway : null;
                Parallel.ForEach(jobs.FindAll(Fresh), j => j.Made ??= j.Make());
                foreach (var (_, r) in _parts) r.Of.gameObject.SetActive(false);
                (_hairNear, _beardNear) = (null, null);
                foreach (var j in jobs) Put(j);
                Colour(look, hair, beard);
                return Levels();
            }

            /// <summary>What's on him now, by how far off it's for. Without a version for close up, or for the middle distance, the next one does.</summary>
            private (List<Renderer> Near, List<Renderer> Middle, List<Renderer> Far) Levels()
            {
                var l = new[] { new List<Renderer>(), new List<Renderer>(), new List<Renderer>() };
                foreach (var (slot, r) in _parts)
                {
                    if (!r.Of.gameObject.activeSelf) continue;
                    if (slot == "Eyeballs") foreach (var level in l) level.Add(r.Of); // (few enough for any distance)
                    else l[slot.EndsWith(" far") ? 2 : slot.EndsWith(" middle") ? 1 : 0].Add(r.Of);
                }
                if (l[1].Count < 2) l[1] = l[2];
                if (l[0].Count < 2) l[0] = l[1];
                return (new List<Renderer>(l[0]), new List<Renderer>(l[1]), new List<Renderer>(l[2]));
            }

            private bool Fresh(Job j) => !_parts.TryGetValue(j.Slot, out var had) || had.Key != j.Key;

            private void Put(Job j)
            {
                var r = _parts.TryGetValue(j.Slot, out var had) ? had.Of : Part(j);
                if (Fresh(j) && j.Made is { } made)
                    Fill(r.sharedMesh, made, j.Hangs == null ? _binds : _hung[j.Hangs], j.Hangs != null ? j.Hangs.On : j.Slot.StartsWith("Face") ? OnNeck : (Func<Vector3, BoneWeight>)OnHead);
                j.Made = null; // (the engine has its own now)
                _parts[j.Slot] = (r, j.Key);
                r.sharedMaterial = Of(j.Slot);
                r.forceRenderingOff = false;
                r.gameObject.SetActive(true);
                if (j.Hangs == null || j.Level > 0) return;
                if (j.Hangs == _hairSway) _hairNear = r;
                else _beardNear = r;
            }

            // The version for close up is most of what a man takes to hold, every hair of him, and few are ever seen that near. So in a match it's
            // made behind the scenes when a camera is coming close to him, handed over a piece a frame, and only the last few keep theirs.
            private const int KeepClose = 10;
            private static readonly List<Head> Close = new List<Head>();
            private bool _later;
            private Task<List<Job>>? _coming;
            private Queue<Job>? _come;

            /// <summary>A camera is close to him, this frame. True when what he's drawn with has changed (<see cref="Now"/>).</summary>
            public bool Nearer()
            {
                if (!_later || Look == null) return false;
                if (_coming == null && _come == null)
                {
                    var (look, hat) = (Look.Copy(), Under);
                    _coming = Task.Run(() =>
                    {
                        Skull.Face? none = null;
                        var jobs = Plan(look, hat, ref none).FindAll(j => j.IsNear);
                        foreach (var j in jobs) j.Made = j.Make();
                        return jobs;
                    });
                    return false;
                }
                if (_coming != null)
                {
                    if (!_coming.IsCompleted) return false;
                    (_come, _coming) = (new Queue<Job>(_coming.GetAwaiter().GetResult()), null);
                }
                var next = _come!.Dequeue();
                next.Hangs = next.Swings ? next.Slot.StartsWith("Hair") ? _hairSway : _beardSway : null;
                Put(next);
                if (_come.Count > 0) _parts[next.Slot].Of.forceRenderingOff = true; // not till all of him is here
                else
                {
                    foreach (var (_, r) in _parts) r.Of.forceRenderingOff = false;
                    (_later, _come) = (false, null);
                    Close.Add(this);
                    if (Close.Count > KeepClose) Close[0].Further();
                    return true;
                }
                return false;
            }

            /// <summary>What he's drawn with has changed since it was last asked.</summary>
            public bool Changed { get; private set; }

            public (List<Renderer> Near, List<Renderer> Middle, List<Renderer> Far) Now()
            {
                Changed = false;
                return Levels();
            }

            /// <summary>Let go of the version of him for close up.</summary>
            private void Further()
            {
                Close.Remove(this);
                (_later, Changed, _hairNear, _beardNear) = (true, true, null, null);
                var near = new List<string>();
                foreach (var (slot, r) in _parts)
                    if (slot != "Eyeballs" && !slot.EndsWith(" far") && !slot.EndsWith(" middle")) near.Add(slot);
                foreach (var slot in near)
                {
                    var r = _parts[slot].Of;
                    _parts.Remove(slot);
                    if (r == null) continue; // (he's gone altogether)
                    _owned.Meshes.Remove(r.sharedMesh);
                    r.gameObject.SetActive(false);
                    Gm.Room.Drop(r.sharedMesh);
                    Gm.Room.Drop(r.gameObject);
                }
            }

            private Material Of(string slot) => slot.StartsWith("Face") ? _skin : slot.StartsWith("Eyeballs") ? _eyes : slot.StartsWith("Brows") ? _brows : slot.StartsWith("Lashes") ? _lashes : slot.StartsWith("Hair") ? _hair : _beard;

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
                _skin.SetFloat("_Deep", kind == "Dark" ? 0.5f : kind == "Mid" ? 0.8f : 1);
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
            /// <summary>He sits, and his hair hangs as a sitting man's does; or he's skating again.</summary>
            public void Settle(bool sits)
            {
                if (_hairSway != null) _hairSway.Falls = sits ? 0.7f : Sway.Skating;
            }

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
            /// <param name="unseen">Even if nobody's looking.</param>
            public void Swing(float dt, bool unseen = false)
            {
                Swing(_hairSway, _hairNear, dt, unseen);
                Swing(_beardSway, _beardNear, dt, unseen);
            }

            private static void Swing(Sway? sway, SkinnedMeshRenderer? near, float dt, bool unseen)
            {
                if (sway == null || near == null) return;
                // From across the rink nobody could tell: it's worked out only while the closest of him is being drawn.
                if (unseen || near.isVisible || dt < 0.0005f) sway.Tick(dt);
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
