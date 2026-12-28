#nullable enable
using System;
using System.Collections.Generic;
using HockeyGM.Match.Design;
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
        /// <summary>And how much for every line of his face and every hair.</summary>
        public const float FaceToFace = 0.85f;

        public readonly Transform Root;
        public readonly Transform Stick;
        public readonly bool Goalie;
        public readonly SkinnedMeshRenderer? Skin;

        private readonly Transform[] _bones = new Transform[Enum.GetValues(typeof(Bone)).Length];
        private readonly Quaternion[] _restTurn;
        private readonly Vector3[] _rest;
        // Which way each limb runs at rest, and what an elbow or knee is off straight there.
        private readonly Vector3[] _along;
        private readonly Quaternion[] _straight;
        /// <summary>From how a bone's piece is made to how the body in it is turned: a catcher is modelled with its open face to the front, and that's his palm.</summary>
        private readonly Quaternion[] _inside;
        private readonly Quaternion _stickRest;
        // A goalie's pads: left and right, each one stiff piece that turns round his leg.
        private readonly Transform?[] _pads = new Transform?[2];
        private readonly Quaternion[] _padTurn = new Quaternion[2];
        private readonly Transform?[] _cloth = new Transform?[6]; // on each arm: yoke, sleeve, and below the elbow
        private readonly Quaternion[] _clothTurn = new Quaternion[6];
        private readonly Transform?[] _cuffs = new Transform?[2];
        private readonly Quaternion[] _cuffTurn = new Quaternion[2];
        private readonly Vector3[] _padRest = new Vector3[2];
        /// <summary>The middle of a pad as he stands upright (x is out from the middle of him).</summary>
        public static readonly Vector3 PadMiddle = new Vector3(0.125f, 0.43f, 0.15f);
        private readonly LODGroup? _group;
        private readonly Renderer[] _nearBody = Array.Empty<Renderer>(), _farBody = Array.Empty<Renderer>();
        /// <summary>His head, hair and beard (<see cref="Face"/>).</summary>
        public People.Head Head { get; }
        private readonly Dictionary<string, Material> _materials = new Dictionary<string, Material>();

        /// <param name="faced">With a face; if not, somebody gives him his own next.</param>
        public PlayerModel(bool goalie, Transform parent, bool faced = true)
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
            _along = new Vector3[_bones.Length];
            _straight = new Quaternion[_bones.Length];
            _inside = new Quaternion[_bones.Length];
            for (var i = 0; i < _bones.Length; i++) (_along[i], _straight[i], _inside[i]) = (Vector3.up, Quaternion.identity, Quaternion.identity);
            foreach (var (upper, lower, end) in Limbs)
            {
                var (a, c) = ((Rest(lower) - Rest(upper)).normalized, (Rest(end) - Rest(lower)).normalized);
                (_along[(int)upper], _along[(int)lower], _along[(int)end]) = (a, c, end is Bone.HandL or Bone.HandR ? c : Vector3.up);
                _straight[(int)lower] = Quaternion.LookRotation(a, Vector3.ProjectOnPlane(Vector3.forward, a)) * Quaternion.Inverse(Quaternion.LookRotation(c, Vector3.ProjectOnPlane(Vector3.forward, c)));
            }
            if (goalie)
            {
                var arm = _along[(int)Bone.HandL];
                _inside[(int)Bone.HandL] = Quaternion.LookRotation(Vector3.forward, arm) * Quaternion.Inverse(Quaternion.LookRotation(Vector3.Cross(Vector3.forward, arm), arm));
            }
            foreach (var t in body.GetComponentsInChildren<Transform>())
            {
                var name = t.name.Replace(".", "").Replace("_", "");
                if (name.StartsWith("Yoke") || name.StartsWith("Sleeve"))
                {
                    var c = (name[0] == 'Y' ? 0 : name.StartsWith("SleeveLow") ? 2 : 1) + (name[^1] == 'L' ? 0 : 3);
                    (_cloth[c], _clothTurn[c]) = (t, Quaternion.Inverse(Root.rotation) * t.rotation);
                }
                if (name is "CuffL" or "CuffR")
                {
                    var c = name == "CuffL" ? 0 : 1;
                    (_cuffs[c], _cuffTurn[c]) = (t, Quaternion.Inverse(Root.rotation) * t.rotation);
                }
                var k = name switch { "PadL" => 0, "PadR" => 1, _ => -1 };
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
                var group = _group = body.AddComponent<LODGroup>();
                (_nearBody, _farBody) = (new Renderer[] { Skin }, new Renderer[] { far });
                group.SetLODs(new[] { new LOD(CloseUp, _nearBody), new LOD(0, _farBody) });
                group.localReferencePoint = body.transform.InverseTransformPoint(Root.TransformPoint(new Vector3(0, 0.9f, 0)));
                group.size = 1.9f / Mathf.Max(1e-3f, body.transform.lossyScale.y);
            }
            Stick = new GameObject("Stick").transform;
            Stick.SetParent(Root, false);
            var stick = Spawn(goalie ? "GoalieStick" : "SkaterStick", Stick);
            _stickRest = stick.transform.localRotation;
            OwnMaterials(body);
            OwnMaterials(stick);
            DressStick(new Look());
            Head = new People.Head(Root, new[] { this[Bone.Head], this[Bone.Neck], this[Bone.Chest] }, goalie);
            if (faced) Face(new Look());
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

        /// <summary>Give him this face, with the hair that shows under his helmet or mask.</summary>
        public void Face(Look look, People.Hat? hat = null)
        {
            _skin = People.Of(Look.Skins[Mathf.Clamp(look.Skin, 0, Look.Skins.Length - 1)].Hex);
            Levels(Head.Wear(look, hat ?? (Goalie ? People.Hat.Mask : People.Hat.Helmet), Detail));
        }

        /// <summary>How finely his face is made.</summary>
        public People.Detail Detail = People.Detail.All;

        /// <summary>How much of the height of the picture he takes up, 0 to 1 (<see cref="People.Head.Nearer"/>).</summary>
        public void Seen(float share)
        {
            if (Head.Changed || share * QualitySettings.lodBias > FaceToFace * 0.6f && Head.Nearer()) Levels(Head.Now());
        }

        private void Levels((System.Collections.Generic.List<Renderer> Near, System.Collections.Generic.List<Renderer> Middle, System.Collections.Generic.List<Renderer> Far) of)
        {
            if (_group == null) return;
            var (near, middle, far) = of;
            near.AddRange(_nearBody);
            middle.AddRange(_nearBody);
            far.AddRange(_farBody);
            _group.SetLODs(new[] { new LOD(FaceToFace, near.ToArray()), new LOD(CloseUp, middle.ToArray()), new LOD(0, far.ToArray()) });
        }

        private static readonly Dictionary<Mesh, Mesh> Gloveless = new Dictionary<Mesh, Mesh>();
        private static readonly Dictionary<(Mesh, int), (Mesh Mesh, int[] Pieces)> Loose = new Dictionary<(Mesh, int), (Mesh, int[])>();
        private readonly List<(SkinnedMeshRenderer On, Mesh Was)> _gloved = new List<(SkinnedMeshRenderer, Mesh)>();
        private GameObject[]? _bareHands;
        private Color _skin = People.Of(Look.Skins[0].Hex);

        /// <summary>Whether what moves with a bone is a glove's.</summary>
        private bool Hand(Transform bone, int k = -1)
        {
            var name = bone.name.Replace(".", "").Replace("_", "");
            return name is "HandL" or "CuffL" && k != 1 || name is "HandR" or "CuffR" && k != 0;
        }

        /// <summary>His gloves on, with his stick in them; or off, his bare hands and no stick.</summary>
        public void Gloves(bool on)
        {
            if (on == (_gloved.Count == 0) || Goalie) return;
            Stick.gameObject.SetActive(on);
            if (on)
            {
                foreach (var (r, was) in _gloved) r.sharedMesh = was;
                _gloved.Clear();
                foreach (var h in _bareHands!) h.SetActive(false);
                return;
            }
            foreach (var r in Root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var with = r.sharedMesh;
                if (r != Skin && !r.name.EndsWith("Far")) continue;
                if (!Gloveless.TryGetValue(with, out var bare) || bare == null)
                {
                    bare = UnityEngine.Object.Instantiate(with);
                    bare.name = with.name + " without gloves";
                    var (weights, bones) = (bare.boneWeights, r.bones);
                    var hand = Array.ConvertAll(bones, b => Hand(b));
                    for (var k = 0; k < bare.subMeshCount; k++)
                    {
                        var t = bare.GetTriangles(k);
                        var keep = new List<int>(t.Length);
                        for (var q = 0; q < t.Length; q += 3)
                            if (!hand[weights[t[q]].boneIndex0]) keep.AddRange(new[] { t[q], t[q + 1], t[q + 2] });
                        if (keep.Count < t.Length) bare.SetTriangles(keep, k);
                    }
                    Gloveless[with] = bare;
                }
                _gloved.Add((r, with));
                r.sharedMesh = bare;
            }
            if (_bareHands == null)
            {
                // Made where the model's own hands are at rest, and hung on them there.
                var both = Spawn("Fists", Root);
                OwnMaterials(both);
                _bareHands = new GameObject[2];
                for (var k = 0; k < 2; k++)
                {
                    var bone = k == 0 ? Bone.HandL : Bone.HandR;
                    foreach (var t in both.GetComponentsInChildren<MeshRenderer>())
                    {
                        if (!t.name.EndsWith(k == 0 ? "L" : "R")) continue;
                        var off = Root.InverseTransformPoint(t.transform.position) - Rest(bone);
                        var turn = Quaternion.Inverse(Root.rotation) * t.transform.rotation;
                        t.transform.SetParent(this[bone], true);
                        t.transform.rotation = Root.rotation * Quaternion.Inverse(Root.rotation) * Facing(bone) * turn;
                        t.transform.position = this[bone].position + Facing(bone) * Vector3.Scale(off, Root.lossyScale);
                        _bareHands[k] = t.gameObject;
                    }
                }
                Gone(both);
            }
            Gear.Colour(Piece("Skin")!, _skin);
            foreach (var h in _bareHands) h.SetActive(true);
        }

        private static void Gone(UnityEngine.Object o)
        {
            if (Application.isPlaying) UnityEngine.Object.Destroy(o);
            else UnityEngine.Object.DestroyImmediate(o);
        }

        /// <summary>One of his gloves by itself, in his colours, where his hand is: to throw down.</summary>
        public Transform? Glove(int k)
        {
            if (Skin == null) return null;
            var with = _gloved.Find(g => g.On == Skin).Was;
            if (with == null) with = Skin.sharedMesh;
            var bone = k == 0 ? Bone.HandL : Bone.HandR;
            if (!Loose.TryGetValue((with, k), out var made) || made.Mesh == null)
            {
                var (weights, bones) = (with.boneWeights, Skin.bones);
                var mine = Array.ConvertAll(bones, b => Hand(b, k));
                var at = Array.IndexOf(bones, this[bone]);
                var home = with.bindposes[at];
                var (points, normals, uvs) = (with.vertices, with.normals, with.uv);
                var mesh = new Mesh { name = "Glove" };
                var (into, v, n, uv, parts, pieces) = (new Dictionary<int, int>(), new List<Vector3>(), new List<Vector3>(), new List<Vector2>(), new List<List<int>>(), new List<int>());
                for (var s = 0; s < with.subMeshCount; s++)
                {
                    var t = with.GetTriangles(s);
                    var part = new List<int>();
                    for (var q = 0; q < t.Length; q += 3)
                    {
                        if (!mine[weights[t[q]].boneIndex0]) continue;
                        for (var c = 0; c < 3; c++)
                        {
                            if (!into.TryGetValue(t[q + c], out var to))
                            {
                                into[t[q + c]] = to = v.Count;
                                v.Add(home.MultiplyPoint3x4(points[t[q + c]]));
                                n.Add(home.MultiplyVector(normals[t[q + c]]).normalized);
                                uv.Add(uvs[t[q + c]]);
                            }
                            part.Add(to);
                        }
                    }
                    if (part.Count == 0) continue;
                    parts.Add(part);
                    pieces.Add(s);
                }
                mesh.SetVertices(v);
                mesh.SetNormals(n);
                mesh.SetUVs(0, uv);
                mesh.subMeshCount = parts.Count;
                for (var s = 0; s < parts.Count; s++) mesh.SetTriangles(parts[s], s);
                mesh.RecalculateTangents();
                Loose[(with, k)] = made = (mesh, pieces.ToArray());
            }
            var go = new GameObject("Dropped glove");
            go.transform.SetParent(this[bone], false);
            go.AddComponent<MeshFilter>().sharedMesh = made.Mesh;
            var mats = Skin.sharedMaterials;
            go.AddComponent<MeshRenderer>().sharedMaterials = Array.ConvertAll(made.Pieces, s => mats[s]);
            return go.transform;
        }

        /// <summary>The way a limb's own piece runs, in its bone's frame at rest.</summary>
        public Vector3 Along(Bone b) => _along[(int)b];

        private static readonly Dictionary<Mesh, Mesh> Hatless = new Dictionary<Mesh, Mesh>();
        private Mesh? _hatted;

        /// <summary>With his helmet or mask off, or on again. (Give him his face after: how his hair lies follows from it.)</summary>
        public void Bare(bool off)
        {
            if (Skin == null || off == (_hatted != null)) return;
            if (!off)
            {
                (Skin.sharedMesh, _hatted) = (_hatted, null);
                return;
            }
            _hatted = Skin.sharedMesh;
            if (!Hatless.TryGetValue(_hatted, out var bare) || bare == null)
            {
                // All that moves with his head is what he has on it: the head itself is somebody else's (People).
                bare = UnityEngine.Object.Instantiate(_hatted);
                bare.name = _hatted.name + " without a hat";
                var (weights, bones) = (bare.boneWeights, Skin.bones);
                var head = Array.IndexOf(bones, this[Bone.Head]);
                for (var k = 0; k < bare.subMeshCount; k++)
                {
                    var t = bare.GetTriangles(k);
                    var keep = new List<int>(t.Length);
                    for (var q = 0; q < t.Length; q += 3)
                        if (weights[t[q]].boneIndex0 != head) keep.AddRange(new[] { t[q], t[q + 1], t[q + 2] });
                    if (keep.Count < t.Length) bare.SetTriangles(keep, k);
                }
                Hatless[_hatted] = bare;
            }
            Skin.sharedMesh = bare;
        }

        /// <summary>The material of one piece ("Jersey", "Socks", "Pads"...), or null if he doesn't wear it.</summary>
        public Material? Piece(string name) => _materials.TryGetValue(name, out var m) ? m : null;
        public IEnumerable<string> Pieces => _materials.Keys;

        /// <summary>What's on his stick: tape, grip and print, as he's chosen them. (Each is an object of its own in the model: match/art/build_sticks.py.)</summary>
        public void DressStick(Look look)
        {
            var (tape, grip, print) = (look.Taping, look[Look.StickPart.Gripped], look[Look.StickPart.Printed]);
            foreach (var t in Stick.GetComponentsInChildren<Transform>(true))
            {
                bool? on = t.name switch
                {
                    "TapeHeel" => tape.Heel, "TapeMid" => tape.Mid, "TapeFront" => tape.Front, "TapeToe" => tape.Toe,
                    "GripTape" => grip != 2, "GripLong" => grip == 1,
                    "Mark" => print < 2, "Flash" => print % 2 == 0,
                    _ => null,
                };
                if (on is bool b && t.gameObject.activeSelf != b) t.gameObject.SetActive(b);
            }
        }

        public void Paint(string piece, Color colour)
        {
            if (Piece(piece) is Material m) Gear.Colour(m, colour);
        }

        // ---- posing ----

        /// <summary>Arms and legs, joint by joint.</summary>
        public static readonly (Bone Upper, Bone Lower, Bone End)[] Limbs =
        {
            (Bone.UpperArmL, Bone.ForearmL, Bone.HandL), (Bone.UpperArmR, Bone.ForearmR, Bone.HandR),
            (Bone.ThighL, Bone.ShinL, Bone.FootL), (Bone.ThighR, Bone.ShinR, Bone.FootR),
        };

        /// <summary>Where a joint is in the rest pose, and where it is now, in his own space.</summary>
        public Vector3 Rest(Bone b) => _rest[(int)b];
        /// <summary>A joint, in the world.</summary>
        public Vector3 Where(Bone b) => _bones[(int)b].position;
        public Vector3 At(Bone b) => Root.InverseTransformPoint(_bones[(int)b].position);
        /// <summary>Which way a bone is turned, away from the rest pose (world).</summary>
        public Quaternion Facing(Bone b) => _bones[(int)b].rotation * Quaternion.Inverse(_restTurn[(int)b]);
        public Transform this[Bone b] => _bones[(int)b];

        /// <summary>How a bone is turned from its rest pose against the bone it hangs from: the axis, as long as the turn is in degrees.</summary>
        public Vector3 Swung(Bone b)
        {
            var q = Quaternion.Inverse(b == Bone.Hips ? Root.rotation : Facing(Joints.Parent(b))) * Facing(b);
            if (q.w < 0) q = new Quaternion(-q.x, -q.y, -q.z, -q.w);
            var v = new Vector3(q.x, q.y, q.z);
            var sin = v.magnitude;
            return sin < 1e-6f ? Vector3.zero : v / sin * (2 * Mathf.Atan2(sin, q.w) * Mathf.Rad2Deg);
        }

        /// <summary>Turn it to that, or as near to it as the joint goes. Set parents first.</summary>
        public void Swing(Bone b, Vector3 to) =>
            Turn(b, (b == Bone.Hips ? Quaternion.identity : Quaternion.Inverse(Root.rotation) * Facing(Joints.Parent(b))) * Quaternion.AngleAxis(to.magnitude, to));

        /// <summary>A joint as he has it now, in the numbers it's judged by (<see cref="Joints.Read"/>).</summary>
        public Vector3 Joint(Bone b) => Joints.Read(b, Quaternion.Inverse(Facing(Joints.Parent(b)) * _straight[(int)b]) * Facing(b) * _inside[(int)b], _along[(int)b]);

        /// <summary>How far past what it can do a joint is as he stands there, degrees. It should never be anything (JointTests).</summary>
        public float Past(Bone b) => b == Bone.Hips ? 0 : Joints.Past(b, Quaternion.Inverse(Facing(Joints.Parent(b)) * _straight[(int)b]) * Facing(b) * _inside[(int)b], _along[(int)b], Goalie);

        /// <summary>For measuring what the animation asks of him: let every joint go wherever it's told.</summary>
        public static bool Boneless;
        /// <summary>How far past what it can do each joint was last asked to go, degrees.</summary>
        public readonly float[] Asked = new float[Enum.GetValues(typeof(Bone)).Length];

        /// <summary>How far a hand or a foot is from where it was put, for want of a joint that goes there, metres.</summary>
        public readonly float[] Short = new float[Enum.GetValues(typeof(Bone)).Length];

        /// <summary>
        /// Turn a bone (and all it carries) to <paramref name="turn"/> away from the rest pose, or as near to it as that joint
        /// goes (<see cref="Joints"/>). Set parents first.
        /// </summary>
        public void Turn(Bone b, Quaternion turn)
        {
            if (b != Bone.Hips)
            {
                var from = Quaternion.Inverse(Root.rotation) * Facing(Joints.Parent(b)) * _straight[(int)b];
                var asked = Quaternion.Inverse(from) * turn * _inside[(int)b];
                var can = Joints.Within(b, asked, _along[(int)b], Goalie);
                Asked[(int)b] = Quaternion.Angle(asked, can);
                if (!Boneless) turn = from * can * Quaternion.Inverse(_inside[(int)b]);
            }
            _bones[(int)b].rotation = Root.rotation * turn * _restTurn[(int)b];
            if (b == Bone.UpperArmL) Sleeve(0, Bone.ShoulderL, b);
            if (b == Bone.UpperArmR) Sleeve(3, Bone.ShoulderR, b);
            if (b == Bone.ForearmL) SleeveLow(0, Bone.UpperArmL, b);
            if (b == Bone.ForearmR) SleeveLow(3, Bone.UpperArmR, b);
            if (b == Bone.HandL) Cuff(0, Bone.ForearmL, b);
            if (b == Bone.HandR) Cuff(1, Bone.ForearmR, b);
        }

        /// <summary>
        /// A sleeve is a loose tube: it goes where his arm goes, but it doesn't turn about itself with it. (On the arm's own bones it
        /// was wrung like a cloth above the elbow.) At the shoulder it goes half the way, so there's no fold in his armpit.
        /// </summary>
        private void Sleeve(int k, Bone girdle, Bone upper)
        {
            if (!(_cloth[k] is Transform yoke) || !(_cloth[k + 1] is Transform sleeve)) return;
            var rest = Rest(upper == Bone.UpperArmL ? Bone.ForearmL : Bone.ForearmR) - Rest(upper);
            var from = Facing(girdle);
            var swing = Quaternion.FromToRotation(from * rest, Facing(upper) * rest);
            yoke.rotation = Quaternion.Slerp(Quaternion.identity, swing, 0.5f) * from * _clothTurn[k];
            sleeve.rotation = swing * from * _clothTurn[k + 1];
        }

        private void SleeveLow(int k, Bone upper, Bone fore)
        {
            if (!(_cloth[k + 1] is Transform sleeve) || !(_cloth[k + 2] is Transform low)) return;
            var rest = Rest(fore) - Rest(upper); // the arm's straight at rest
            low.rotation = Quaternion.FromToRotation(Facing(upper) * rest, Facing(fore) * rest) * sleeve.rotation * Quaternion.Inverse(_clothTurn[k + 1]) * _clothTurn[k + 2];
        }

        /// <summary>The cuff of his glove goes round his forearm however his wrist is bent; it turns with the hand.</summary>
        private void Cuff(int k, Bone fore, Bone hand)
        {
            if (!(_cuffs[k] is Transform c)) return;
            var rest = Rest(hand) - Rest(fore);
            var turn = Facing(hand);
            var swing = Quaternion.FromToRotation(turn * rest, Facing(fore) * rest);
            c.rotation = Quaternion.Slerp(Quaternion.identity, swing, 0.85f) * turn * _cuffTurn[k];
        }

        /// <summary>Put a pad (0 left, 1 right) with its middle here, turned this way from upright and facing front.</summary>
        public void LayPad(int k, Vector3 middle, Quaternion turn)
        {
            if (!(_pads[k] is Transform t)) return;
            t.rotation = Root.rotation * turn * _padTurn[k];
            t.position = Root.TransformPoint(middle + turn * (_padRest[k] - PadRest(k)));
        }

        /// <summary>Where a pad has been put.</summary>
        public (Vector3 Middle, Quaternion Turn) PadAt(int k)
        {
            if (!(_pads[k] is Transform t)) return PadOnShin(k);
            var turn = Quaternion.Inverse(Root.rotation) * t.rotation * Quaternion.Inverse(_padTurn[k]);
            return (Root.InverseTransformPoint(t.position) - turn * (_padRest[k] - PadRest(k)), turn);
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
        /// How far past what a shoulder does this would be, degrees: the upper arm that way, the elbow bent out <paramref name="bend"/>
        /// from the line between shoulder and hand.
        /// </summary>
        public float Shoulder(Bone upper, Vector3 way, Vector3 bend, Quaternion outOfChest)
        {
            var along = _along[(int)upper];
            return Joints.Past(upper, outOfChest * Aim(along, way, -bend, bend), along, Goalie);
        }

        /// <summary>How far round from where it was wanted each elbow and knee is, this frame and last, and how far it can swing in one.</summary>
        private readonly float[] _swung = new float[4], _swungWas = new float[4];
        private float _swingMost = 360;

        /// <summary>How far round each elbow and knee is this frame. Something that poses him a second time in a frame puts it back as it was.</summary>
        public Vector4 Swings
        {
            get => new Vector4(_swung[0], _swung[1], _swung[2], _swung[3]);
            set
            {
                for (var k = 0; k < 4; k++) _swung[k] = value[k];
            }
        }

        /// <summary>A new frame: call it before posing him. Without a time he may be anywhere, as he is when he first appears.</summary>
        public void Next(float dt = 0)
        {
            for (var k = 0; k < 4; k++) _swungWas[k] = dt > 0 ? _swung[k] : 0;
            _swingMost = dt > 0 ? 540 * dt : 360;
        }

        /// <summary>
        /// Bend a two-bone limb so its end reaches <paramref name="target"/>, the middle joint pushed toward
        /// <paramref name="pole"/>. If a shoulder or a hip doesn't go that way, the elbow or knee swings round to the nearest place
        /// where it does. Short of reach it points straight at the target; returns where the end got to.
        /// </summary>
        /// <param name="then">How the hand or foot will be turned, if that's known: he bends the limb so the wrist or ankle can do it.</param>
        /// <param name="kept">The elbow's own place is remembered already (an <see cref="Arm"/> does): it starts from there, not from where it last had to swing to.</param>
        /// <param name="own">How each half is rolled about itself, if he's to keep that (<see cref="Rolled"/>).</param>
        public Vector3 Reach(Bone upper, Bone lower, Bone end, Vector3 target, Vector3 pole, Quaternion? then = null, bool kept = false, (Quaternion Upper, Quaternion Lower)? own = null, float sweep = 180)
        {
            var (rollUpper, rollLower) = own ?? (Quaternion.identity, Quaternion.identity);
            var a = At(upper);
            var l1 = (Rest(lower) - Rest(upper)).magnitude;
            var l2 = (Rest(end) - Rest(lower)).magnitude;
            var d = target - a;
            var knee = upper == Bone.ThighL || upper == Bone.ThighR;
            // A joint only folds so far.
            var least = Mathf.Sqrt(l1 * l1 + l2 * l2 + 2 * l1 * l2 * Mathf.Cos((knee ? Joints.Knee : Joints.Elbow) * Mathf.Deg2Rad));
            var len = Mathf.Clamp(d.magnitude, Mathf.Max(least, Mathf.Abs(l1 - l2) + 0.03f), (l1 + l2) * 0.998f);
            var dir = d.sqrMagnitude > 1e-8f ? d.normalized : Vector3.down;
            var bend = Vector3.ProjectOnPlane(pole, dir);
            bend = bend.sqrMagnitude > 1e-6f ? bend.normalized : Vector3.ProjectOnPlane(Vector3.forward + Vector3.up * 0.1f, dir).normalized;
            var along = (l1 * l1 - l2 * l2 + len * len) / (2 * len);
            var out_ = Mathf.Sqrt(Mathf.Max(0, l1 * l1 - along * along));
            var from = Quaternion.Inverse(Root.rotation) * Facing(Joints.Parent(upper));
            var back = Quaternion.Inverse(from);
            // The limb's front: the outside of the bend for a knee, the inside of it for an elbow.
            (Quaternion, Quaternion) Bent(Vector3 b)
            {
                var way = dir * along + b * out_;
                var look = knee ? b : -b;
                return (Aim(Rest(lower) - Rest(upper), way, look, b) * rollUpper, Aim(Rest(end) - Rest(lower), dir * len - way, look, b) * rollLower);
            }
            // (No need for the whole of it once it comes to more than this.)
            float Strain(Vector3 b, float room)
            {
                var (u, l) = Bent(b);
                var past = Joints.Past(upper, back * u, _along[(int)upper], Goalie);
                // A man whose hand is down in front of him doesn't have his elbow up over his head.
                if (!knee && !kept) past += 250 * Mathf.Max(0, dir.y * along + b.y * out_ - Mathf.Max(0.04f, dir.y * len));
                if (past < room && then is Quaternion t) past += 0.7f * Joints.Past(end, Quaternion.Inverse(l) * t * _inside[(int)end], _along[(int)end], Goalie);
                return past;
            }
            var limb = end switch { Bone.HandL => 0, Bone.HandR => 1, Bone.FootL => 2, _ => 3 };
            var was = kept ? 0 : _swungWas[limb];
            var strain = Strain(bend, float.MaxValue);
            var at = 0f;
            if (strain > 0.01f && !Boneless)
            {
                // The nearest place round that suits him, and near where he had it; if none quite does, the one that comes closest.
                float Far(float by) => 0.04f * Mathf.Abs(by) + 0.05f * Mathf.Abs(Mathf.DeltaAngle(by, was));
                var best = strain + Far(0);
                for (var step = 9f; step > 0.3f; step *= 0.4f)
                {
                    var middle = at;
                    var n = step > 8 ? 20 : 3;
                    // From the middle out, so a good one turns up early: a place so far round that this alone is worse isn't worth a look.
                    for (var j = 2; j <= 2 * n + 1; j++)
                    {
                        var by = middle + (j % 2 == 0 ? j / 2 : -(j / 2)) * step;
                        if (Mathf.Abs(by) > sweep) continue;
                        var far = Far(by);
                        if (far >= best) continue;
                        var cost = Strain(Quaternion.AngleAxis(by, dir) * bend, best - far) + far;
                        if (cost < best) (best, at) = (cost, by);
                    }
                }
            }
            // An elbow or a knee swings round there; it's never suddenly there.
            if (!kept) at = was + Mathf.Clamp(Mathf.DeltaAngle(was, at), -_swingMost, _swingMost);
            _swung[limb] = Mathf.DeltaAngle(0, at);
            if (at != 0) bend = Quaternion.AngleAxis(at, dir) * bend;
            var (up, low) = Bent(bend);
            Turn(upper, up);
            if (Asked[(int)upper] > 0.2f)
            {
                // The upper half stopped short of there: from where it is, the lower half goes for the target.
                Turn(lower, low);
                var off = (At(end) - target).sqrMagnitude;
                var held = Quaternion.Inverse(Root.rotation) * Facing(lower);
                var look = Quaternion.Inverse(Root.rotation) * Facing(upper) * Vector3.forward;
                Turn(lower, Aim(Rest(end) - Rest(lower), target - At(lower), look, look) * rollLower);
                if ((At(end) - target).sqrMagnitude > off) Turn(lower, held);
            }
            else Turn(lower, low);
            var got = At(end);
            Short[(int)end] = (got - (a + dir * len)).magnitude;
            return got;
        }

        /// <summary>How the two halves of a limb are rolled about themselves, next to how <see cref="Reach"/> would leave them bent as they are.</summary>
        public (Quaternion Upper, Quaternion Lower) Rolled(Bone upper, Bone lower, Bone end)
        {
            var (a, b, c) = (At(upper), At(lower), At(end));
            var bend = Vector3.ProjectOnPlane(b - a, c - a);
            if (bend.sqrMagnitude < 1e-8f) return (Quaternion.identity, Quaternion.identity);
            bend = bend.normalized;
            var look = upper == Bone.ThighL || upper == Bone.ThighR ? bend : -bend;
            var home = Quaternion.Inverse(Root.rotation);
            return (Quaternion.Inverse(Aim(Rest(lower) - Rest(upper), b - a, look, bend)) * home * Facing(upper), Quaternion.Inverse(Aim(Rest(end) - Rest(lower), c - b, look, bend)) * home * Facing(lower));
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
        /// shaft is leaning. That's right on the ice, but it turns the blade right over as the shaft comes up past level: for a
        /// stick that goes up there, give <paramref name="toe"/>. <paramref name="hand"/>: +1 shoots left, -1 right (which way the blade curves).
        /// </summary>
        public void LayStick(Vector3 butt, Vector3 heel, int hand, Vector3? toe = null)
        {
            var shaft = (heel - butt).normalized;
            LayStick(butt, shaft, hand, toe is Vector3 t ? Vector3.ProjectOnPlane(t, shaft).normalized : ToeOnIce(shaft));
        }

        /// <summary>Which way the toe is off the shaft (square to it) with the blade on the ice.</summary>
        public static Vector3 ToeOnIce(Vector3 shaft)
        {
            var toe = Vector3.ProjectOnPlane(new Vector3(shaft.x, 0, shaft.z), shaft);
            if (toe.sqrMagnitude < 1e-6f) toe = Vector3.ProjectOnPlane(Vector3.forward, shaft);
            return toe.normalized;
        }

        private void LayStick(Vector3 butt, Vector3 shaft, int hand, Vector3 toe)
        {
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
                foreach (var f in Stick.GetComponentsInChildren<MeshFilter>(true))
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
                if (!bowed || !b.On.gameObject.activeSelf) continue;
                var by = b.On.transform.InverseTransformVector(Root.TransformVector(bow));
                for (var i = 0; i < b.At.Length; i++) b.Now[i] = b.At[i] + by * b.Share[i];
                b.Own.vertices = b.Now;
            }
        }
    }

    /// <summary>Materials for gear: what each piece is made of, before anyone colours it.</summary>
    public static class Gear
    {
        /// <summary>One stuff: how it shines, what it feels like up close, and how it hangs.</summary>
        private readonly struct Stuff
        {
            public readonly float Smooth, Metal, Coat, Fuzz;
            public readonly Func<Texture2D>? Weave;
            /// <summary>The weave repeats every this many metres, and is this deep.</summary>
            public readonly float Size, Deep;
            /// <summary>The same for its folds.</summary>
            public readonly float Fold, Creased;

            public Stuff(float smooth, float metal = 0, float coat = 0, float fuzz = 0, Func<Texture2D>? weave = null, float size = 0.03f, float deep = 0, float fold = 0.5f, float creased = 0) =>
                (Smooth, Metal, Coat, Fuzz, Weave, Size, Deep, Fold, Creased) = (smooth, metal, coat, fuzz, weave, size, deep, fold, creased);
        }

        private static readonly Stuff Hide = new Stuff(0.46f, coat: 0.10f, weave: () => Feel.Leather, size: 0.026f, deep: 0.00010f, fold: 0.35f, creased: 0.0014f),
            Shell = new Stuff(0.55f, coat: 0.85f), Plastic = new Stuff(0.5f, coat: 0.25f);

        private static (Color, Stuff) MadeOf(string piece) => piece switch
        {
            "Skates" => (new Color(0.05f, 0.05f, 0.06f), new Stuff(0.56f, coat: 0.7f, weave: () => Feel.Nylon, size: 0.009f, deep: 0.00008f)),
            "Palm" => (new Color(0.06f, 0.05f, 0.05f), Hide),
            "Dark" => (new Color(0.035f, 0.035f, 0.04f), new Stuff(0.22f, weave: () => Feel.Nylon, size: 0.007f, deep: 0.0002f)), // webbing, screws, the inside of a vent
            "Holders" => (new Color(0.92f, 0.92f, 0.92f), Plastic),
            "Eyes" => (new Color(0.93f, 0.93f, 0.92f), new Stuff(0.7f, coat: 0.6f)),
            "Straps" => (new Color(0.88f, 0.85f, 0.77f), new Stuff(0.15f, fuzz: 0.2f, weave: () => Feel.Nylon, size: 0.012f, deep: 0.0004f)),
            "Gloves" or "Rolls" or "Cuffs" => (new Color(0.92f, 0.92f, 0.90f), new Stuff(0.30f, fuzz: 0.18f, weave: () => Feel.Nylon, size: 0.0062f, deep: 0.00016f, fold: 0.22f, creased: 0.0011f)),
            "Steel" => (new Color(0.82f, 0.84f, 0.86f), new Stuff(0.74f, 0.9f)),
            "Cage" => (new Color(0.75f, 0.77f, 0.80f), new Stuff(0.74f, 0.9f)),
            "Stick" => (new Color(0.07f, 0.07f, 0.08f), new Stuff(0.5f, coat: 0.45f, weave: () => Feel.Twill, size: 0.008f, deep: 0.00004f)),
            "Blade" => (new Color(0.07f, 0.07f, 0.08f), new Stuff(0.42f, coat: 0.3f, weave: () => Feel.Twill, size: 0.008f, deep: 0.00005f)),
            "StickTrim" => (new Color(0.92f, 0.92f, 0.92f), new Stuff(0.5f, coat: 0.45f)),
            "Tape" or "Grip" => (new Color(0.90f, 0.90f, 0.88f), new Stuff(0.08f, fuzz: 0.3f, weave: () => Feel.Nylon, size: 0.010f, deep: 0.0005f)),
            "Helmet" => (new Color(0.12f, 0.12f, 0.13f), Shell),
            "Mask" => (new Color(0.92f, 0.92f, 0.92f), Shell),
            "Trim" => (new Color(0.92f, 0.92f, 0.90f), Hide),
            "Jersey" => (Color.white, new Stuff(0.10f, fuzz: 0.40f, weave: () => Feel.Knit, size: 0.0112f, deep: 0.00034f, fold: 0.55f, creased: 0.0125f)),
            "Socks" => (Color.white, new Stuff(0.10f, fuzz: 0.6f, weave: () => Feel.Rib, size: 0.019f, deep: 0.0006f, fold: 0.30f, creased: 0.0025f)),
            "Pants" => (Color.white, new Stuff(0.28f, fuzz: 0.25f, weave: () => Feel.Nylon, size: 0.012f, deep: 0.00035f, fold: 0.62f, creased: 0.0032f)),
            "Pads" => (Color.white, new Stuff(0.50f, coat: 0.14f, weave: () => Feel.Leather, size: 0.026f, deep: 0.00010f, fold: 0.45f, creased: 0.0018f)),
            _ => (new Color(0.92f, 0.92f, 0.90f), Hide), // blocker, trapper
        };

        public static Material Make(string piece)
        {
            if (piece == "Visor" && Mats.Of("Glass") is Material glass)
            {
                glass.name = piece;
                glass.SetColor("_BaseColor", new Color(0.70f, 0.84f, 0.92f, 0.10f));
                glass.SetFloat("_Shine", 1.5f);
                return glass;
            }
            var m = Mats.Of("Gear");
            var (colour, w) = MadeOf(piece);
            if (m == null) m = new Material(Resources.Load<Material>("Materials/Solid"));
            m.name = piece;
            Colour(m, colour);
            m.SetFloat("_Smoothness", w.Smooth);
            m.SetFloat("_Metallic", w.Metal);
            m.SetFloat("_Coat", w.Coat);
            m.SetFloat("_Fuzz", w.Fuzz);
            if (w.Weave != null)
            {
                m.SetTexture("_Micro", w.Weave());
                m.SetFloat("_MicroSize", w.Size);
                m.SetFloat("_MicroDeep", w.Deep);
            }
            if (w.Creased > 0 || piece == "Skates" || piece == "Holders")
            {
                m.SetTexture("_Folds", Feel.Folds);
                m.SetFloat("_FoldSize", w.Fold);
                m.SetFloat("_FoldDeep", w.Creased);
            }
            if (piece == "Jersey")
            {
                m.SetTexture("_Twill", Feel.Twill);
                m.SetFloat("_TwillSize", 0.0072f);
            }
            if (piece == "Skates" || piece == "Holders") m.SetFloat("_Snow", 0.085f);
            if (piece == "Pads" || piece == "Socks") m.SetFloat("_Snow", piece == "Pads" ? 0.12f : 0);
            // You can see up a sleeve.
            if (piece == "Jersey" || piece == "Pads" || piece == "Mask" || piece == "Helmet" || piece == "Trapper") m.SetFloat("_Cull", 0);
            return m;
        }

        public static void Colour(Material m, Color c) => m.SetColor("_BaseColor", c);
    }
}
