#nullable enable
using System;
using System.Collections.Generic;
using UnityEngine;

namespace HockeyGM.Game
{
    /// <summary>The bones of the Blender rig (match/art/build_models.py), parents before children.</summary>
    public enum Bone
    {
        Hips, Spine, Chest, Neck, Head,
        ShoulderL, UpperArmL, ForearmL, HandL,
        ShoulderR, UpperArmR, ForearmR, HandR,
        ThighL, ShinL, FootL,
        ThighR, ShinR, FootR,
    }

    /// <summary>
    /// One player's model: his bones, his stick, and the material for each piece of gear. Poses are given
    /// in his own space (x right, y up, z the way he faces, metres for a man of 1.85 m) as turns away from the
    /// upright rest pose, so nothing here depends on how the exporter pointed the bones' own axes.
    /// </summary>
    public sealed class PlayerModel
    {
        public const float Height = 1.85f;
        /// <summary>He's shown in full detail while he fills at least this much of the screen's height.</summary>
        public const float CloseUp = 0.30f;

        public readonly Transform Root;
        public readonly Transform Stick;
        public readonly bool Goalie;
        public readonly SkinnedMeshRenderer? Skin;

        private readonly Transform[] _bones = new Transform[Enum.GetValues(typeof(Bone)).Length];
        private readonly Quaternion[] _restTurn;
        private readonly Vector3[] _rest;
        private readonly Quaternion _stickRest;
        // A goalie's pads: left and right, each one stiff piece that turns round his leg.
        private readonly Transform?[] _pads = new Transform?[2];
        private readonly Quaternion[] _padTurn = new Quaternion[2];
        private readonly Vector3[] _padRest = new Vector3[2];
        /// <summary>The middle of a pad as he stands upright (x is out from the middle of him).</summary>
        public static readonly Vector3 PadMiddle = new Vector3(0.125f, 0.43f, 0.15f);
        private readonly Dictionary<string, Material> _materials = new Dictionary<string, Material>();

        public PlayerModel(bool goalie, Transform parent)
        {
            Goalie = goalie;
            Root = new GameObject("Model").transform;
            Root.SetParent(parent, false);
            var body = Spawn(goalie ? "Goalie" : "Skater", Root);
            foreach (var t in body.GetComponentsInChildren<Transform>())
                if (Enum.TryParse<Bone>(t.name.Replace(".", "").Replace("_", ""), out var b)) _bones[(int)b] = t;
            _restTurn = new Quaternion[_bones.Length];
            _rest = new Vector3[_bones.Length];
            for (var i = 0; i < _bones.Length; i++)
            {
                if (_bones[i] == null) throw new InvalidOperationException($"The {(goalie ? "goalie" : "skater")} model has no bone {(Bone)i}");
                _restTurn[i] = Quaternion.Inverse(Root.rotation) * _bones[i].rotation;
                _rest[i] = Root.InverseTransformPoint(_bones[i].position);
            }
            foreach (var t in body.GetComponentsInChildren<Transform>())
            {
                var k = t.name.Replace(".", "").Replace("_", "") switch { "PadL" => 0, "PadR" => 1, _ => -1 };
                if (k < 0) continue;
                (_pads[k], _padTurn[k], _padRest[k]) = (t, Quaternion.Inverse(Root.rotation) * t.rotation, Root.InverseTransformPoint(t.position));
            }
            if (goalie && (_pads[0] == null || _pads[1] == null)) throw new InvalidOperationException("The goalie model has no pad bones: run match/art/build_models.py");
            SkinnedMeshRenderer? far = null;
            foreach (var skin in body.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                skin.updateWhenOffscreen = false;
                skin.localBounds = new Bounds(skin.localBounds.center, Vector3.one * 4); // arms and falls stay inside it
                if (skin.name.EndsWith("Far")) far = skin;
                else Skin = skin;
            }
            if (Skin != null && far != null)
            {
                // Every lace and finger up close; the lighter build of the same man once he's small on the screen.
                var group = body.AddComponent<LODGroup>();
                group.SetLODs(new[] { new LOD(CloseUp, new Renderer[] { Skin }), new LOD(0, new Renderer[] { far }) });
                group.localReferencePoint = body.transform.InverseTransformPoint(Root.TransformPoint(new Vector3(0, 0.9f, 0)));
                group.size = 1.9f / Mathf.Max(1e-3f, body.transform.lossyScale.y);
            }
            Stick = new GameObject("Stick").transform;
            Stick.SetParent(Root, false);
            var stick = Spawn(goalie ? "GoalieStick" : "SkaterStick", Stick);
            _stickRest = stick.transform.localRotation;
            OwnMaterials(body);
            OwnMaterials(stick);
        }

        private static GameObject Spawn(string name, Transform parent)
        {
            var asset = Resources.Load<GameObject>("Players/" + name);
            if (asset == null) throw new InvalidOperationException($"No model Players/{name}: run match/art/build_models.py");
            var go = UnityEngine.Object.Instantiate(asset, parent, false);
            go.name = name;
            return go;
        }

        /// <summary>His own copy of each material, made from the project's lit template so the shader is in a build.</summary>
        private void OwnMaterials(GameObject go)
        {
            foreach (var r in go.GetComponentsInChildren<Renderer>())
            {
                var mats = r.sharedMaterials;
                for (var i = 0; i < mats.Length; i++)
                {
                    var name = mats[i] != null ? mats[i].name.Replace(" (Instance)", "") : "Skates";
                    if (!_materials.TryGetValue(name, out var m)) _materials[name] = m = Gear.Make(name);
                    mats[i] = m;
                }
                r.sharedMaterials = mats;
            }
        }

        /// <summary>The material of one piece ("Jersey", "Socks", "Pads"...), or null if he doesn't wear it.</summary>
        public Material? Piece(string name) => _materials.TryGetValue(name, out var m) ? m : null;
        public IEnumerable<string> Pieces => _materials.Keys;

        public void Paint(string piece, Color colour)
        {
            if (Piece(piece) is Material m) Gear.Colour(m, colour);
        }

        // ---- posing ----

        /// <summary>Where a joint is in the rest pose, and where it is now, in his own space.</summary>
        public Vector3 Rest(Bone b) => _rest[(int)b];
        public Vector3 At(Bone b) => Root.InverseTransformPoint(_bones[(int)b].position);
        /// <summary>Which way a bone is turned, away from the rest pose (world).</summary>
        public Quaternion Facing(Bone b) => _bones[(int)b].rotation * Quaternion.Inverse(_restTurn[(int)b]);
        public Transform this[Bone b] => _bones[(int)b];

        /// <summary>Turn a bone (and all it carries) to <paramref name="turn"/> away from the rest pose. Set parents first.</summary>
        public void Turn(Bone b, Quaternion turn) => _bones[(int)b].rotation = Root.rotation * turn * _restTurn[(int)b];

        /// <summary>Put a pad (0 left, 1 right) with its middle here, turned this way from upright and facing front.</summary>
        public void LayPad(int k, Vector3 middle, Quaternion turn)
        {
            if (!(_pads[k] is Transform t)) return;
            t.rotation = Root.rotation * turn * _padTurn[k];
            t.position = Root.TransformPoint(middle + turn * (_padRest[k] - PadRest(k)));
        }

        public static Vector3 PadRest(int k) => new Vector3(k == 0 ? -PadMiddle.x : PadMiddle.x, PadMiddle.y, PadMiddle.z);

        /// <summary>Where a pad sits strapped to the front of the shin, as he has it now.</summary>
        public (Vector3 Middle, Quaternion Turn) PadOnShin(int k)
        {
            var shin = k == 0 ? Bone.ShinL : Bone.ShinR;
            var turn = Quaternion.Inverse(Root.rotation) * Facing(shin);
            return (At(shin) + turn * (PadRest(k) - Rest(shin)), turn);
        }

        public void MoveHips(Vector3 at) => _bones[(int)Bone.Hips].position = Root.TransformPoint(at);

        /// <summary>
        /// Bend a two-bone limb so its end reaches <paramref name="target"/>, the middle joint pushed toward
        /// <paramref name="pole"/>. Short of reach it points straight at the target; returns where the end got to.
        /// </summary>
        /// <param name="front">Which way the front of the limb looks (a pad's face), if not the way it bends.</param>
        public Vector3 Reach(Bone upper, Bone lower, Bone end, Vector3 target, Vector3 pole, Vector3? front = null)
        {
            var a = At(upper);
            var l1 = (Rest(lower) - Rest(upper)).magnitude;
            var l2 = (Rest(end) - Rest(lower)).magnitude;
            var d = target - a;
            var len = Mathf.Clamp(d.magnitude, Mathf.Abs(l1 - l2) + 0.03f, (l1 + l2) * 0.998f);
            var dir = d.sqrMagnitude > 1e-8f ? d.normalized : Vector3.down;
            var bend = Vector3.ProjectOnPlane(pole, dir);
            bend = bend.sqrMagnitude > 1e-6f ? bend.normalized : Vector3.ProjectOnPlane(Vector3.forward + Vector3.up * 0.1f, dir).normalized;
            var along = (l1 * l1 - l2 * l2 + len * len) / (2 * len);
            var middle = a + dir * along + bend * Mathf.Sqrt(Mathf.Max(0, l1 * l1 - along * along));
            var tip = a + dir * len;
            // The limb's front: the outside of the bend for a knee, the inside of it for an elbow.
            var knee = upper == Bone.ThighL || upper == Bone.ThighR;
            var look = front ?? (knee ? bend : -bend);
            Turn(upper, Aim(Rest(lower) - Rest(upper), middle - a, look, bend));
            Turn(lower, Aim(Rest(end) - Rest(lower), tip - middle, look, bend));
            return tip;
        }

        /// <summary>The turn that takes a limb's rest direction to <paramref name="to"/> with its front toward <paramref name="look"/>.</summary>
        private static Quaternion Aim(Vector3 rest, Vector3 to, Vector3 look, Vector3 otherwise)
        {
            var side = Vector3.ProjectOnPlane(look, to);
            if (side.sqrMagnitude < 0.02f) side = Vector3.ProjectOnPlane(look + otherwise * 0.5f, to);
            if (side.sqrMagnitude < 1e-6f) side = Vector3.up;
            return Quaternion.LookRotation(to, side) * Quaternion.Inverse(Quaternion.LookRotation(rest, Vector3.ProjectOnPlane(Vector3.forward, rest)));
        }

        /// <summary>The length the skater's stick is modelled at.</summary>
        private const float StickMade = 1.36f;

        /// <summary>
        /// Lay the stick from the butt end to the heel of the blade; the blade runs on from the heel the way the
        /// shaft is leaning. <paramref name="hand"/>: +1 shoots left, -1 right (which way the blade curves).
        /// </summary>
        public void LayStick(Vector3 butt, Vector3 heel, int hand)
        {
            var shaft = (heel - butt).normalized;
            var toe = Vector3.ProjectOnPlane(new Vector3(shaft.x, 0, shaft.z), shaft);
            if (toe.sqrMagnitude < 1e-6f) toe = Vector3.ProjectOnPlane(Vector3.forward, shaft);
            toe.Normalize();
            // The model's shaft runs along +z and its blade toward -x.
            Stick.localRotation = Quaternion.LookRotation(shaft, Vector3.Cross(shaft, -toe));
            Stick.localPosition = butt;
            Stick.localScale = new Vector3(1, hand, Goalie ? 1 : SkaterMotion.StickLength / StickMade);
        }

        private sealed class Bent
        {
            public MeshFilter On = null!;
            public Mesh Straight = null!, Own = null!;
            public Vector3[] At = null!, Now = null!;
            /// <summary>How far down the shaft each point is, as its share of the bend.</summary>
            public float[] Share = null!;
        }

        private Bent[]? _bent;
        private bool _bowed;

        /// <summary>The share of the bend at this part of the way from the butt to the heel: none at either end.</summary>
        public static float BowAt(float along) => along <= 0 || along >= 1 ? 0 : Mathf.Pow(Mathf.Sin(along * Mathf.PI), 1.4f);

        /// <summary>Bend the shaft: its middle this far out of line (in his own space), the butt and the blade where they are.</summary>
        public void Bow(Vector3 bow)
        {
            var bowed = bow.sqrMagnitude > 1e-5f;
            if (!bowed && !_bowed) return;
            _bowed = bowed;
            if (_bent == null)
            {
                var all = new List<Bent>();
                foreach (var f in Stick.GetComponentsInChildren<MeshFilter>())
                {
                    var b = new Bent { On = f, Straight = f.sharedMesh, Own = UnityEngine.Object.Instantiate(f.sharedMesh) };
                    b.Own.MarkDynamic();
                    b.At = b.Straight.vertices;
                    b.Now = new Vector3[b.At.Length];
                    b.Share = new float[b.At.Length];
                    for (var i = 0; i < b.At.Length; i++) b.Share[i] = BowAt(Stick.InverseTransformPoint(f.transform.TransformPoint(b.At[i])).z / StickMade);
                    all.Add(b);
                }
                _bent = all.ToArray();
            }
            foreach (var b in _bent)
            {
                b.On.sharedMesh = bowed ? b.Own : b.Straight;
                if (!bowed) continue;
                var by = b.On.transform.InverseTransformVector(Root.TransformVector(bow));
                for (var i = 0; i < b.At.Length; i++) b.Now[i] = b.At[i] + by * b.Share[i];
                b.Own.vertices = b.Now;
            }
        }
    }

    /// <summary>Materials for gear: what each piece is made of, before anyone colours it.</summary>
    public static class Gear
    {
        public static Material Make(string piece)
        {
            var template = Resources.Load<Material>("Materials/" + (piece == "Visor" ? "Clear" : "Solid"));
            var m = template != null ? new Material(template) : new Material(Shader.Find("Universal Render Pipeline/Lit"));
            m.name = piece;
            var (colour, smooth, metal) = piece switch
            {
                "Skin" => (new Color(0.80f, 0.60f, 0.48f), 0.25f, 0f),
                "Skates" => (new Color(0.05f, 0.05f, 0.06f), 0.45f, 0f),
                "Palm" => (new Color(0.06f, 0.05f, 0.05f), 0.2f, 0f),
                "Holders" => (new Color(0.92f, 0.92f, 0.92f), 0.4f, 0f),
                "Eyes" => (new Color(0.93f, 0.93f, 0.92f), 0.6f, 0f),
                "Straps" => (new Color(0.86f, 0.82f, 0.72f), 0.1f, 0f),
                "Steel" => (new Color(0.78f, 0.80f, 0.83f), 0.8f, 0.9f),
                "Cage" => (new Color(0.75f, 0.77f, 0.80f), 0.7f, 0.8f),
                "Visor" => (new Color(0.75f, 0.88f, 0.95f, 0.17f), 0.9f, 0f),
                "Stick" => (new Color(0.07f, 0.07f, 0.08f), 0.4f, 0f),
                "Tape" => (new Color(0.90f, 0.90f, 0.88f), 0.05f, 0f),
                "Helmet" => (new Color(0.12f, 0.12f, 0.13f), 0.6f, 0f),
                "Mask" => (new Color(0.92f, 0.92f, 0.92f), 0.65f, 0f),
                "Jersey" => (Color.white, 0.08f, 0f),
                "Socks" => (Color.white, 0.05f, 0f),
                _ => (new Color(0.92f, 0.92f, 0.90f), 0.2f, 0f),
            };
            Colour(m, colour);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metal);
            if (piece == "Jersey" || piece == "Pads" || piece == "Mask" || piece == "Helmet" || piece == "Trapper") m.SetFloat("_Cull", 0); // you can see up a sleeve
            return m;
        }

        public static void Colour(Material m, Color c)
        {
            m.color = c;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        }
    }
}
