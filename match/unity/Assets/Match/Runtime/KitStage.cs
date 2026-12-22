#nullable enable
using System;
using System.Threading.Tasks;
using HockeyGM.Match.Contract;
using HockeyGM.Match.Design;
using UnityEngine;

namespace HockeyGM.Game
{
    /// <summary>A skater and a goalie standing far below the rink in the uniform being designed, filmed for the team editor.</summary>
    public sealed class KitStage
    {
        private static readonly Vector3 Place = new Vector3(0, -500, 0);

        public readonly RenderTexture Picture;
        /// <summary>Which way the player is turned, in degrees; 0 faces you.</summary>
        public float Turn = 25;
        public float Near = 1;
        public bool Goalie;

        private readonly GameObject _root;
        private readonly Camera _camera;
        private readonly SkaterFigure[] _men = new SkaterFigure[2];
        private readonly (string Name, string Number)[] _who;
        private TeamKit? _kit, _old;
        private (TeamDesign Design, Uniform Uniform, string Team)? _next;
        private (TeamDesign Design, Uniform Uniform, string Team, Task<Raster> Cloth)? _making;
        private float _turn = 25, _time;

        public KitStage(int width, int height, (string Name, string Number) skater, (string Name, string Number) goalie)
        {
            _who = new[] { skater, goalie };
            _root = new GameObject("Kit stage");
            _root.transform.position = Place;
            for (var k = 0; k < 2; k++)
            {
                _men[k] = new SkaterFigure(k == 0 ? "Skater" : "Goalie", k == 1, 1, 1.85f, 0.45f, _root.transform, null);
                _men[k].Label.gameObject.SetActive(false);
            }
            var floor = Shapes.Primitive(PrimitiveType.Cylinder, "Ice", _root.transform, Mats.Solid(new Color(0.5f, 0.57f, 0.66f)));
            floor.transform.localPosition = new Vector3(0, -0.05f, 0);
            floor.transform.localScale = new Vector3(14, 0.05f, 14);
            Picture = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 4, name = "Kit stage" };
            _camera = new GameObject("Kit camera").AddComponent<Camera>();
            _camera.transform.SetParent(_root.transform, false);
            _camera.targetTexture = Picture;
            _camera.fieldOfView = 26;
            _camera.nearClipPlane = 0.5f;
            _camera.farClipPlane = 30;
            _camera.clearFlags = CameraClearFlags.SolidColor;
            _camera.backgroundColor = new Color(0.075f, 0.105f, 0.17f);
            Step(0.001f);
        }

        /// <summary>Dress both in a uniform, as soon as it's painted; they wear the last one until then.</summary>
        public void Wear(TeamDesign d, Uniform u, string team)
        {
            // As it is now: it may be changed while it's painted.
            var copy = Designs.Copy(d);
            _next = (copy, u == d.Away ? copy.Away : u == d.Third ? copy.Third : copy.Home, team);
        }

        private void Tailor()
        {
            if (_old != null)
            {
                _kit!.Step();
                if (_kit.Waiting > 0) return;
                _old.Dispose();
                _old = null;
            }
            else if (_making is { } m)
            {
                if (!m.Cloth.IsCompleted) return;
                _making = null;
                if (m.Cloth.IsFaulted)
                {
                    Debug.LogException(m.Cloth.Exception);
                    return;
                }
                var first = _kit == null;
                var kit = new TeamKit(m.Design, m.Uniform, m.Team, m.Cloth.Result);
                for (var k = 0; k < 2; k++) kit.Dress(_men[k].Model, _who[k].Name, _who[k].Number, now: first, keep: true);
                (_old, _kit) = (_kit, kit);
            }
            else if (_next is { } n)
            {
                _next = null;
                _making = (n.Design, n.Uniform, n.Team, Work.Run(TeamKit.Weave(new Kit(Designs.Parts, n.Design, n.Uniform, n.Team))));
            }
        }

        public void Step(float dt)
        {
            Tailor();
            _turn = Mathf.LerpAngle(_turn, Turn, 1 - Mathf.Exp(-14 * dt));
            var facing = Quaternion.Euler(0, 180 + _turn, 0);
            for (var k = 0; k < 2; k++)
            {
                _men[k].Root.gameObject.SetActive(k == 1 == Goalie);
                if (k == 1 != Goalie) continue;
                _men[k].Draw(Place, (90 - facing.eulerAngles.y) * Math.PI / 180, new MotionInput { Blade = Place + facing * new Vector3(-0.1f, 0, 0.55f), Dt = dt });
                if (k == 0) _men[k].Motion.Stand(_time += dt); // upright, so the whole sweater shows
                _men[k].Marker.gameObject.SetActive(false);
            }
            var far = (Goalie ? 5.1f : 4.7f) / Near;
            var look = Place + new Vector3(0, Mathf.Lerp(0.93f, 1.3f, Mathf.InverseLerp(1, 2.2f, Near)), 0);
            _camera.transform.position = look + new Vector3(0, 0.1f * far, -far);
            _camera.transform.LookAt(look);
        }

        public void Dispose()
        {
            _kit?.Dispose();
            _old?.Dispose();
            _camera.targetTexture = null;
            Drop(Picture);
            Drop(_root);
        }

        private static void Drop(UnityEngine.Object o)
        {
            if (Application.isPlaying) UnityEngine.Object.Destroy(o);
            else UnityEngine.Object.DestroyImmediate(o);
        }
    }
}
