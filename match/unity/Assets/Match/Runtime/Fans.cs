#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using UnityEngine;
using UnityEngine.Rendering;

namespace HockeyGM.Game
{
    /// <summary>
    /// The people in the seats. Sixteen figures come from match/art/build_crowd.py, each at three sizes, with the ways they sit,
    /// clap and jump up. Everyone is one of them in clothes and colours of his own: the graphics card bends him, and he's drawn
    /// as finely as he's near.
    /// </summary>
    [ExecuteAlways] // so that what it made is freed in the editor's tests too
    public sealed class Fans : MonoBehaviour
    {
        public const int Bones = 11;

        /// <summary>One of them, as the shader reads him (see Fans.shader).</summary>
        private struct Fan
        {
            public Vector3 At;
            public float Turned, Size, Own;
            public uint Figure, Visitor;
            public uint Shirt, Trim, Skin, Hair;
            public uint Trousers, Held, Glasses, Crest;
        }

        private sealed class Cast
        {
            public Mesh[,] Meshes = new Mesh[0, 0];
            public ComputeBuffer Bones = null!;
            public int Figures, Poses, Sizes;
        }

        private static Cast? _cast;
        private static readonly int People_ = Shader.PropertyToID("_Fans"), Order = Shader.PropertyToID("_Order"), First = Shader.PropertyToID("_First"), Frames = Shader.PropertyToID("_Frames"), Poses = Shader.PropertyToID("_Poses");

        private readonly List<Fan> _fans = new List<Fan>();
        private Vector3[] _at = Array.Empty<Vector3>();
        private byte[] _figure = Array.Empty<byte>(), _slot = Array.Empty<byte>();
        private uint[] _order = Array.Empty<uint>();
        private int[] _count = Array.Empty<int>(), _first = Array.Empty<int>();
        private ComputeBuffer? _people, _orders;
        private GraphicsBuffer? _args;
        private GraphicsBuffer.IndirectDrawIndexedArgs[] _calls = Array.Empty<GraphicsBuffer.IndirectDrawIndexedArgs>();
        private MaterialPropertyBlock[] _blocks = Array.Empty<MaterialPropertyBlock>();
        private readonly Plane[] _sides = new Plane[6], _under = new Plane[6];
        private Material? _material;

        /// <summary>Whose picture they're drawn for, if it isn't the main camera's.</summary>
        public Camera? For;

        public int Count => _fans.Count;
        /// <summary>How many were drawn last time at each size, the finest first.</summary>
        public readonly int[] Drawn = new int[3];

        /// <summary>Which figure wears what: see WHO in build_crowd.py.</summary>
        public static readonly string[] Names = { "jersey", "capjersey", "toque", "bald", "hoodie", "longhair", "ponytail", "scarf", "kid", "shaggy", "bigbeard", "oldman", "teen", "mum", "square", "toquewoman" };
        /// <summary>What some of them have in their hands: see things() in build_crowd.py.</summary>
        private const uint Cup = 1, Phone = 2, Popcorn = 3, Finger = 4, Sign = 5;

        private static Cast Load()
        {
            if (_cast != null && _cast.Meshes.Length > 0 && _cast.Meshes[0, 0] != null && _cast.Bones.IsValid()) return _cast;
            var file = Resources.Load<TextAsset>("People/Crowd");
            if (file == null) throw new InvalidOperationException("No Resources/People/Crowd.bytes: run match/art/build_crowd.py");
            using var zip = new GZipStream(new MemoryStream(file.bytes), CompressionMode.Decompress);
            using var all = new MemoryStream();
            zip.CopyTo(all);
            all.Position = 0;
            var r = new BinaryReader(all);
            if (r.ReadInt32() != 0x43524F57) throw new InvalidOperationException("Crowd.bytes isn't a crowd");
            var c = new Cast { Figures = r.ReadInt32(), Poses = r.ReadInt32(), Sizes = r.ReadInt32() };
            c.Meshes = new Mesh[c.Figures, c.Sizes];
            var rows = new Vector4[c.Figures * c.Poses * Bones * 3];
            for (var f = 0; f < c.Figures; f++)
            {
                for (var i = 0; i < c.Poses * Bones * 3; i++) rows[f * c.Poses * Bones * 3 + i] = new Vector4(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                for (var s = 0; s < c.Sizes; s++)
                {
                    int nv = r.ReadInt32(), ni = r.ReadInt32();
                    var v = new Vector3[nv];
                    var n = new Vector3[nv];
                    var uv = new Vector2[nv];
                    var bones = new Vector3[nv];
                    for (var i = 0; i < nv; i++)
                    {
                        v[i] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                        n[i] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                        uv[i] = new Vector2(r.ReadSingle(), r.ReadSingle());
                        bones[i] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                    }
                    var t = new ushort[ni];
                    for (var i = 0; i < ni; i++) t[i] = r.ReadUInt16();
                    var m = new Mesh { name = $"Fan {f} {s}", hideFlags = HideFlags.HideAndDontSave };
                    m.SetVertices(v);
                    m.SetNormals(n);
                    m.SetUVs(0, uv);
                    m.SetUVs(1, bones);
                    m.SetTriangles(t, 0);
                    m.UploadMeshData(true);
                    c.Meshes[f, s] = m;
                }
            }
            c.Bones = new ComputeBuffer(rows.Length, 16);
            c.Bones.SetData(rows);
            return _cast = c;
        }

        private static uint Packed(Color c) => (uint)(Mathf.Clamp01(c.r) * 255) | (uint)(Mathf.Clamp01(c.g) * 255) << 8 | (uint)(Mathf.Clamp01(c.b) * 255) << 16;
        /// <summary>One of the team colours the shader is told of (ArenaView.Paint), so that dressing the building for a new game costs nothing.</summary>
        private static uint Team(int which) => 0xFF000000u | (uint)which;

        private static readonly Color[] Skins =
        {
            new Color(0.90f, 0.70f, 0.60f), new Color(0.86f, 0.65f, 0.53f), new Color(0.80f, 0.58f, 0.46f), new Color(0.70f, 0.49f, 0.37f), new Color(0.52f, 0.35f, 0.26f), new Color(0.36f, 0.24f, 0.18f),
        };
        private static readonly int[] SkinOdds = { 0, 0, 0, 1, 1, 1, 2, 2, 3, 4, 5 };
        private static readonly Color[] Hairs =
        {
            new Color(0.09f, 0.07f, 0.06f), new Color(0.20f, 0.13f, 0.09f), new Color(0.31f, 0.21f, 0.13f), new Color(0.52f, 0.38f, 0.22f), new Color(0.70f, 0.55f, 0.34f), new Color(0.45f, 0.22f, 0.12f), new Color(0.58f, 0.57f, 0.55f),
        };
        // Winter: navy, charcoal, black, olive, burgundy, tan, denim, grey, cream.
        private static readonly Color[] Coats =
        {
            new Color(0.10f, 0.13f, 0.22f), new Color(0.16f, 0.17f, 0.19f), new Color(0.07f, 0.07f, 0.08f), new Color(0.24f, 0.25f, 0.17f), new Color(0.32f, 0.10f, 0.13f), new Color(0.50f, 0.39f, 0.27f),
            new Color(0.23f, 0.32f, 0.45f), new Color(0.42f, 0.43f, 0.45f), new Color(0.74f, 0.71f, 0.64f), new Color(0.13f, 0.27f, 0.25f), new Color(0.62f, 0.62f, 0.65f), new Color(0.35f, 0.24f, 0.17f),
        };
        private static readonly Color[] Trousers = { new Color(0.13f, 0.17f, 0.26f), new Color(0.20f, 0.26f, 0.37f), new Color(0.09f, 0.09f, 0.10f), new Color(0.25f, 0.24f, 0.23f), new Color(0.38f, 0.32f, 0.24f), new Color(0.12f, 0.14f, 0.20f) };

        // How many of each figure there are, out of 1.
        private static readonly float[] Odds = { 0.12f, 0.10f, 0.07f, 0.05f, 0.08f, 0.08f, 0.06f, 0.05f, 0.06f, 0.05f, 0.07f, 0.04f, 0.05f, 0.05f, 0.05f, 0.02f };

        /// <summary>Where everybody's head is, more or less.</summary>
        public Vector3[] Heads => _at;

        /// <summary>Somebody sits down here, facing <paramref name="ahead"/>.</summary>
        public void Seat(Vector3 at, Vector3 ahead, System.Random rng)
        {
            float R() => (float)rng.NextDouble();
            Color Of(Color[] c) => Color.Lerp(c[rng.Next(c.Length)], c[rng.Next(c.Length)], 0.35f * R()) * (0.85f + 0.3f * R());
            var pick = R();
            // Half of them in the team's sweater, a few in the visitors'.
            var figure = 0;
            for (var k = 0; k < Odds.Length && pick > Odds[k]; k++) (pick, figure) = (pick - Odds[k], Math.Min(k + 1, Odds.Length - 1));
            var sweater = figure is 0 or 1 or 5 or 8 or 10 or 13;
            var visitor = R() < (sweater ? 0.09f : 0.03f);
            uint shirt, trim;
            if (visitor) (shirt, trim) = R() < 0.6f ? (Team(3), Packed(new Color(0.85f, 0.85f, 0.86f))) : (Packed(new Color(0.80f, 0.80f, 0.82f)), Team(3));
            else if (sweater || R() < 0.42f)
                (shirt, trim) = R() switch
                {
                    < 0.56f => (Team(0), Team(2)),
                    < 0.80f => (Packed(new Color(0.80f, 0.80f, 0.82f)), Team(0)), // the white one
                    < 0.93f => (Team(2), Team(0)),
                    _ => (Packed(new Color(0.09f, 0.09f, 0.10f)), Team(0)),
                };
            else (shirt, trim) = (Packed(Of(Coats)), R() < 0.4f ? Team(0) : Packed(Of(Coats)));
            var skin = SkinOdds[rng.Next(SkinOdds.Length)];
            var hair = figure == 11 ? Hairs[6] : skin >= 3 ? Hairs[rng.Next(2)] : Of(Hairs);
            var (has, kid) = (R(), figure == 8);
            var held = has < 0.13f ? kid ? Popcorn : Cup : has < 0.19f ? Phone : has < 0.24f ? Popcorn : has < (kid ? 0.42f : 0.262f) ? Finger : has < 0.2645f ? Sign : 0;
            if (visitor && held == Sign) held = 0;
            _fans.Add(new Fan
            {
                At = at, Turned = Mathf.Atan2(ahead.x, ahead.z) + (R() - 0.5f) * 0.16f, Size = 0.95f + 0.09f * R(), Own = R(), Figure = (uint)figure, Visitor = visitor ? 1u : 0u,
                Shirt = shirt, Trim = trim, Skin = Packed(Skins[skin] * (0.94f + 0.12f * R())), Hair = Packed(hair), Trousers = Packed(Of(Trousers)),
                Held = held, Glasses = !kid && R() < (figure == 11 ? 0.7f : 0.16f) ? 1u : 0u, Crest = (sweater || figure is 4 or 9 or 12) && ((shirt | trim) >> 24) != 0 ? 1u : 0u,
            });
        }

        /// <summary>One of the people working the game: a dark sweater, and no favourites.</summary>
        public void Official(Vector3 at, Vector3 ahead, System.Random rng)
        {
            Seat(at, ahead, rng);
            var f = _fans[^1];
            (f.Held, f.Crest) = (0, 0);
            (f.Figure, f.Shirt, f.Trim, f.Visitor) = ((uint)(rng.NextDouble() < 0.6 ? 3 : 7), Packed(new Color(0.09f, 0.10f, 0.13f)), Packed(new Color(0.55f, 0.56f, 0.6f)), 1);
            _fans[^1] = f;
        }

        /// <summary>The crests they wear and wave.</summary>
        public void Dress(Texture? home, Texture? away)
        {
            if (_material == null) return;
            if (home != null) _material.SetTexture("_HomeCrest", home);
            if (away != null) _material.SetTexture("_AwayCrest", away);
        }

        /// <summary>Everybody's in: send them to the graphics card.</summary>
        public void Ready(float light)
        {
            if (_fans.Count == 0 || !SystemInfo.supportsComputeShaders) return;
            var cast = Load();
            _material = Mats.Of("Fans");
            if (_material == null) return;
            _material.SetFloat("_Dim", light);
            _material.SetTexture("_Zones", Resources.Load<Texture2D>("People/CrowdZones"));
            _material.SetTexture("_Shape", Resources.Load<Texture2D>("People/CrowdShape"));
            _people = new ComputeBuffer(_fans.Count, 64);
            _people.SetData(_fans);
            _orders = new ComputeBuffer(_fans.Count, 4);
            _order = new uint[_fans.Count];
            _slot = new byte[_fans.Count];
            _at = new Vector3[_fans.Count];
            _figure = new byte[_fans.Count];
            for (var i = 0; i < _fans.Count; i++) (_at[i], _figure[i]) = (_fans[i].At + Vector3.up * 0.8f, (byte)_fans[i].Figure);
            var n = cast.Figures * cast.Sizes;
            (_count, _first, _blocks) = (new int[n], new int[n], new MaterialPropertyBlock[n]);
            _calls = new GraphicsBuffer.IndirectDrawIndexedArgs[n];
            _args = new GraphicsBuffer(GraphicsBuffer.Target.IndirectArguments, n, GraphicsBuffer.IndirectDrawIndexedArgs.size);
            for (var i = 0; i < n; i++)
            {
                var b = _blocks[i] = new MaterialPropertyBlock();
                b.SetBuffer(People_, _people);
                b.SetBuffer(Order, _orders);
                b.SetBuffer(Frames, cast.Bones);
                b.SetInt(Poses, cast.Poses);
            }
        }

        private void LateUpdate()
        {
            if (!Application.isPlaying) return;
            var cam = For != null ? For : Camera.main;
            if (cam == null)
                foreach (var c in Camera.allCameras)
                    if (c.targetTexture == null) cam = c;
            if (cam != null) Draw(cam);
        }

        /// <summary>Draws them for whoever looks this frame, as finely as they are near to this camera.</summary>
        public void Draw(Camera cam)
        {
            if (_people == null || _orders == null || _args == null || _material == null) return;
            var cast = Load();
            const float room = 1.3f; // round somebody jumping
            var eye = cam.transform.position;
            GeometryUtility.CalculateFrustumPlanes(cam, _sides);
            // What the ice reflects is seen from as far under it.
            for (var i = 0; i < 6; i++)
            {
                var n = _sides[i].normal;
                _under[i] = new Plane { normal = new Vector3(n.x, -n.y, n.z), distance = _sides[i].distance };
            }
            var wide = Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) / Mathf.Tan(20 * Mathf.Deg2Rad);
            var reach = Application.isPlaying ? Quality.Crowd : 1;
            float near = 15 * reach / wide, middle = 40 * reach / wide;
            (near, middle) = (near * near, middle * middle);
            Array.Clear(_count, 0, _count.Length);
            for (var i = 0; i < _at.Length; i++)
            {
                var p = _at[i];
                bool seen = true, under = true;
                for (var k = 0; k < 4 && (seen || under); k++)
                {
                    if (seen && _sides[k].GetDistanceToPoint(p) < -room) seen = false;
                    if (under && _under[k].GetDistanceToPoint(p) < -room) under = false;
                }
                if (!seen && !under)
                {
                    _slot[i] = 255;
                    continue;
                }
                var d = (p - eye).sqrMagnitude;
                var s = (byte)(_figure[i] * cast.Sizes + (seen && d < near ? 0 : seen && d < middle ? 1 : 2));
                _slot[i] = s;
                _count[s]++;
            }
            for (int i = 0, at = 0; i < _count.Length; at += _count[i++]) _first[i] = at;
            var next = (int[])_first.Clone();
            for (var i = 0; i < _slot.Length; i++)
                if (_slot[i] != 255) _order[next[_slot[i]]++] = (uint)i;
            _orders.SetData(_order);
            Array.Clear(Drawn, 0, Drawn.Length);
            for (var f = 0; f < cast.Figures; f++)
                for (var s = 0; s < cast.Sizes; s++)
                {
                    var i = f * cast.Sizes + s;
                    _calls[i] = new GraphicsBuffer.IndirectDrawIndexedArgs { indexCountPerInstance = cast.Meshes[f, s].GetIndexCount(0), instanceCount = (uint)_count[i] };
                    Drawn[s] += _count[i];
                }
            _args.SetData(_calls);
            for (var i = 0; i < _count.Length; i++)
            {
                if (_count[i] == 0) continue;
                _blocks[i].SetInt(First, _first[i]);
                var how = new RenderParams(_material) { worldBounds = new Bounds(new Vector3(0, 10, 0), new Vector3(140, 40, 110)), matProps = _blocks[i], shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false, layer = Layers.Crowd };
                Graphics.RenderMeshIndirect(how, cast.Meshes[i / cast.Sizes, i % cast.Sizes], _args, 1, i);
            }
        }

        private void OnDestroy()
        {
            _people?.Release();
            _orders?.Release();
            _args?.Release();
            (_people, _orders, _args) = (null, null, null);
        }

#if UNITY_EDITOR
        [UnityEditor.InitializeOnLoadMethod]
        private static void Tidy() => UnityEditor.AssemblyReloadEvents.beforeAssemblyReload += () => { _cast?.Bones?.Release(); _cast = null; };
#endif
    }
}
