#nullable enable
using System.Collections.Generic;
using HockeyGM.Match.Maths;
using UnityEngine;
using UnityEngine.Rendering;

namespace HockeyGM.Game
{
    /// <summary>
    /// The core's rink coordinates are metres with x along the rink, y across and z up; Unity's are
    /// x, y up, z. Core (x, y, z) is drawn at Unity (x, z, y).
    /// </summary>
    public static class Coords
    {
        public static Vector3 ToUnity(Vec3 v) => new Vector3((float)v.X, (float)v.Z, (float)v.Y);
        public static Vector3 ToUnity(Vec2 v, double height = 0) => new Vector3((float)v.X, (float)height, (float)v.Y);
        public static Vec2 ToCore(Vector3 v) => new Vec2(v.x, v.z);

        /// <summary>A core facing angle as a Unity direction on the ice.</summary>
        public static Vector3 Direction(double angle) => new Vector3(Mathf.Cos((float)angle), 0, Mathf.Sin((float)angle));

        /// <summary>A rotation that looks along a core facing angle.</summary>
        public static Quaternion Facing(double angle) => Quaternion.LookRotation(Direction(angle), Vector3.up);

        /// <summary>
        /// A stick push on screen turned into a rink direction for this camera: up on the stick is
        /// away from the camera along the ice, right is the camera's right.
        /// </summary>
        public static Vec2 StickToRink(Vector2 stick, Transform camera)
        {
            var fwd = camera.forward;
            fwd.y = 0;
            if (fwd.sqrMagnitude < 1e-6f) fwd = camera.up;
            fwd.y = 0;
            fwd.Normalize();
            var right = new Vector3(fwd.z, 0, -fwd.x);
            var world = right * stick.x + fwd * stick.y;
            return new Vec2(world.x, world.z).ClampLength(1);
        }
    }

    /// <summary>
    /// Gray-box materials, made at runtime from templates in Resources/Materials (which is what keeps
    /// their URP shaders in a standalone build), or from the shaders themselves if those are missing.
    /// </summary>
    public static class Mats
    {
        private static readonly Dictionary<(Color, int), Material> Cache = new Dictionary<(Color, int), Material>();

        private static Shader? Find(params string[] names)
        {
            foreach (var n in names)
            {
                var s = Shader.Find(n);
                if (s != null) return s;
            }
            return null;
        }

        /// <summary>A lit, opaque colour.</summary>
        public static Material? Solid(Color c) => Make(c, 0);

        /// <summary>An unlit colour, for ice markings.</summary>
        public static Material? Flat(Color c) => Make(c, 1);

        private static Material? _lines;

        /// <summary>For LineRenderers: colour comes from the line's own start and end colours.</summary>
        public static Material? Lines()
        {
            if (_lines != null) return _lines;
            var shader = Find("Sprites/Default", "Universal Render Pipeline/Particles/Unlit");
            return _lines = shader == null ? null : new Material(shader);
        }

        /// <summary>An unlit, see-through colour, for glass and netting.</summary>
        public static Material? Clear(Color c) => Make(c, 2);

        /// <summary>A material of its own with a picture on it, from the same templates (0 lit, 1 unlit, 2 see-through).</summary>
        public static Material? Picture(Texture picture, int kind, Color tint)
        {
            var basis = Make(new Color(1, 1, 1, kind == 2 ? 0.99f : 1), kind);
            if (basis == null) return null;
            var m = new Material(basis) { mainTexture = picture };
            m.SetTexture("_BaseMap", picture);
            m.SetColor("_BaseColor", tint);
            return m;
        }

        /// <summary>One of the game's own shaders (Resources/Shaders), which a build keeps because it's a resource.</summary>
        public static Material? Of(string shader)
        {
            var s = Resources.Load<Shader>("Shaders/" + shader);
            return s == null ? null : new Material(s) { name = shader };
        }

        /// <summary>Something painted in the ice, under its shine. <paramref name="see"/>: the picture has gaps in it.</summary>
        public static Material? Ice(Color c, Texture? paint = null, bool see = false)
        {
            var m = Of("Ice");
            if (m == null) return Solid(c);
            m.SetColor("_BaseColor", c);
            if (paint != null) m.SetTexture("_BaseMap", paint);
            m.SetTexture("_Cuts", Feel.Cuts);
            if (!see) return m;
            m.SetFloat("_Src", (float)BlendMode.SrcAlpha);
            m.SetFloat("_Dst", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0);
            m.renderQueue = (int)RenderQueue.Transparent - 100;
            return m;
        }

        /// <summary>A hard surface with a shine: painted boards, plastic, steel.</summary>
        public static Material? Hard(Color c, float smooth, float metal = 0, float coat = 0)
        {
            var m = Of("Gear");
            if (m == null) return Solid(c);
            m.SetColor("_BaseColor", c);
            m.SetFloat("_Smoothness", smooth);
            m.SetFloat("_Metallic", metal);
            m.SetFloat("_Coat", coat);
            return m;
        }

        /// <summary>A light or a screen: its own colour, brighter than white if <paramref name="power"/> is over 1, so it glows.</summary>
        public static Material? Glow(Color c, float power, Texture? picture = null)
        {
            var basis = Flat(Color.white);
            if (basis == null) return null;
            var m = new Material(basis);
            if (picture != null) m.SetTexture("_BaseMap", picture);
            m.SetColor("_BaseColor", new Color(c.r * power, c.g * power, c.b * power, 1));
            return m;
        }

        /// <summary>The template materials by kind: lit, unlit, see-through.</summary>
        public static readonly string[] Templates = { "Solid", "Flat", "Clear" };

        private static Material? Make(Color c, int kind)
        {
            if (Cache.TryGetValue((c, kind), out var m) && m != null) return m;
            var template = Resources.Load<Material>("Materials/" + Templates[kind]);
            if (template != null)
            {
                m = new Material(template) { color = c };
                m.SetColor("_BaseColor", c);
                Cache[(c, kind)] = m;
                return m;
            }
            var shader = kind == 0
                ? Find("Universal Render Pipeline/Lit", "Standard")
                : Find("Universal Render Pipeline/Unlit", "Unlit/Color", "Universal Render Pipeline/Lit");
            if (shader == null) return null;
            m = new Material(shader) { color = c };
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (kind == 2) MakeClear(m);
            Cache[(c, kind)] = m;
            return m;
        }

        /// <summary>Turn a URP unlit material see-through.</summary>
        public static void MakeClear(Material m)
        {
            m.SetFloat("_Surface", 1);
            m.SetFloat("_Blend", 0);
            m.SetOverrideTag("RenderType", "Transparent");
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0);
            m.SetFloat("_Cull", 0);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = (int)RenderQueue.Transparent;
        }
    }

    /// <summary>Builds a mesh from triangles. Every triangle is two-sided, so winding never hides a face.</summary>
    public sealed class MeshBuilder
    {
        private readonly List<Vector3> _v = new List<Vector3>();
        private readonly List<int> _t = new List<int>();

        public int Triangles => _t.Count / 3;

        public void Tri(Vector3 a, Vector3 b, Vector3 c)
        {
            Add(a, b, c);
            Add(a, c, b);
        }

        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            Tri(a, b, c);
            Tri(a, c, d);
        }

        /// <summary>A quad seen from one side only: the one <paramref name="normal"/> points to.</summary>
        public void Face(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal)
        {
            if (Vector3.Dot(Vector3.Cross(b - a, c - a), normal) < 0) (b, d) = (d, b);
            Add(a, b, c);
            Add(a, c, d);
        }

        /// <summary>Texture coordinates from a point and the way its face looks; none by default.</summary>
        public System.Func<Vector3, Vector3, Vector2>? Uv;

        private void Add(Vector3 a, Vector3 b, Vector3 c)
        {
            var i = _v.Count;
            _v.Add(a);
            _v.Add(b);
            _v.Add(c);
            _t.Add(i);
            _t.Add(i + 1);
            _t.Add(i + 2);
        }

        public Mesh Build(string name)
        {
            var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(_v);
            mesh.SetTriangles(_t, 0);
            mesh.RecalculateNormals();
            if (Uv != null)
            {
                var normals = mesh.normals;
                var uv = new Vector2[_v.Count];
                for (var i = 0; i < uv.Length; i++) uv[i] = Uv(_v[i], normals[i]);
                mesh.SetUVs(0, uv);
            }
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>A child object drawing this mesh.</summary>
        public GameObject Spawn(string name, Transform parent, Material? material)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = Build(name);
            var r = go.AddComponent<MeshRenderer>();
            if (material != null) r.sharedMaterial = material;
            r.shadowCastingMode = ShadowCastingMode.Off;
            return go;
        }
    }

    public static class Shapes
    {
        private static Texture2D? _spot;

        /// <summary>White, solid in the middle and gone at the edge: a soft shadow.</summary>
        public static Texture2D SoftSpot
        {
            get
            {
                if (_spot != null) return _spot;
                const int n = 64;
                _spot = new Texture2D(n, n, TextureFormat.RGBA32, true) { name = "Soft spot", wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
                var px = new Color32[n * n];
                for (var y = 0; y < n; y++)
                    for (var x = 0; x < n; x++)
                    {
                        var r = new Vector2(x - (n - 1) / 2f, y - (n - 1) / 2f).magnitude / (n / 2f);
                        px[y * n + x] = new Color32(255, 255, 255, (byte)(255 * Mathf.SmoothStep(1, 0, Mathf.InverseLerp(0.25f, 1, r))));
                    }
                _spot.SetPixels32(px);
                _spot.Apply(true, true);
                return _spot;
            }
        }

        /// <summary>A Unity primitive without its collider (the core does all the physics).</summary>
        public static GameObject Primitive(PrimitiveType type, string name, Transform parent, Material? material)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            var col = go.GetComponent<Collider>();
            if (col != null) Object.DestroyImmediate(col);
            go.transform.SetParent(parent, false);
            if (material != null) go.GetComponent<Renderer>().sharedMaterial = material;
            return go;
        }

        public static Color Parse(string? hex, Color fallback) =>
            hex != null && ColorUtility.TryParseHtmlString(hex, out var c) ? c : fallback;
    }
}
