#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using HockeyGM.Match.Contract;
using HockeyGM.Match.Design;
using HockeyGM.Season;
using UnityEngine;
using TeamDesign = HockeyGM.Match.Contract.TeamDesign;
using Uniform = HockeyGM.Match.Contract.Uniform;

namespace HockeyGM.Game.Gm
{
    /// <summary>
    /// The two teams' best men on game day, waiting in the dark with the lights behind them. Each stands far below the rink in
    /// his own uniform for as long as it takes to take his picture.
    /// </summary>
    public sealed class Faceoff : IDisposable
    {
        private const int Size = 1200;
        private static readonly Vector3 Place = new Vector3(0, -900, 0);

        /// <summary>Your man, on the left, and theirs. Null until they've been taken.</summary>
        public RenderTexture? Us { get; private set; }
        public RenderTexture? Them { get; private set; }

        private sealed class Man
        {
            public TeamDesign Design = null!;
            public Uniform Uniform = null!;
            public string Team = "", Name = "", Number = "";
            public Look Look = null!;
            public float Turn;
            public Task<TeamKit.Woven> Cloth = null!;
        }

        private string _key = "";
        private List<Man>? _men;
        private GameObject? _stage;
        private SkaterFigure? _figure;
        private TeamKit? _kit;
        private Camera? _camera;
        private Material? _tone;
        private readonly List<Light> _lamps = new List<Light>();
        private RenderTexture? _picture;
        private int _taken, _frames;
        private readonly List<Light> _off = new List<Light>();
        private (Color Sky, Color Side, Color Ground)? _was;

        /// <param name="home">Your team is at home: it wears its home uniform, and the other its road one.</param>
        public void Want(TeamInfo us, (string Name, string Number, Look Look) ours, TeamInfo them, (string Name, string Number, Look Look) theirs, bool home)
        {
            var (a, b) = (Room.DesignOf(us), Room.DesignOf(them));
            static string Of((string Name, string Number, Look Look) m) => $"{m.Name} {m.Number} {m.Look.Write()}";
            var key = $"{home} {ContractJson.Write(a)} {Of(ours)} {ContractJson.Write(b)} {Of(theirs)}";
            if (key == _key) return;
            Clear();
            _key = key;
            Man Make(TeamInfo t, TeamDesign d, (string Name, string Number, Look Look) who, bool atHome, float turn)
            {
                var u = atHome ? d.Home : d.Away;
                return new Man { Design = d, Uniform = u, Team = t.Name, Name = who.Name, Number = who.Number, Look = who.Look, Turn = turn, Cloth = Work.Run(TeamKit.Weave(new Kit(Designs.Parts, d, u, t.Name))) };
            }
            _men = new List<Man> { Make(us, a, ours, home, -30), Make(them, b, theirs, !home, 30) };
        }

        /// <summary>Once a frame. True when there's another picture to show.</summary>
        public bool Step()
        {
            if (_men == null || _men.Any(m => !m.Cloth.IsCompleted)) return false;
            if (_men.Find(m => m.Cloth.IsFaulted) is { } failed)
            {
                Debug.LogException(failed.Cloth.Exception);
                _men = null;
                return false;
            }
            var man = _men[_taken];
            if (_stage == null) Build();
            if (_figure == null)
            {
                // The strong light is on the side he's facing.
                foreach (var l in _lamps)
                {
                    var p = l.transform.localPosition;
                    l.transform.localPosition = new Vector3(Mathf.Abs(p.x) * Mathf.Sign(l.name == "Lamp left" ? -man.Turn : man.Turn), p.y, p.z);
                    l.transform.LookAt(Place + new Vector3(0, 1.1f, 0));
                }
                _figure = new SkaterFigure("Star", false, 1, 1.85f, 0.45f, _stage!.transform, null);
                _figure.Label.gameObject.SetActive(false);
                _figure.Root.Find("Shadow")?.gameObject.SetActive(false);
                _figure.Track.enabled = false;
                _kit = new TeamKit(man.Design, man.Uniform, man.Team, man.Cloth.Result);
                _kit.Dress(_figure.Model, man.Name, man.Number, now: true, look: man.Look);
                for (var i = 0; i < 60; i++) Pose(man, 1 / 60f);
                _frames = 0;
                return false;
            }
            Pose(man, 0.0001f);
            // (His skin follows his bones a frame behind, and the first look through a new camera is of nothing.)
            var last = ++_frames >= 6;
            var side = last ? Size * 2 : 64;
            var big = RenderTexture.GetTemporary(new RenderTextureDescriptor(side, side, RenderTextureFormat.ARGBHalf, 24) { msaaSamples = 4 });
            _camera!.targetTexture = big;
            _camera.Render();
            _camera.targetTexture = null;
            if (last)
            {
                _picture = new RenderTexture(Size, Size, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { name = "Game day" };
                _tone ??= new Material(Resources.Load<Shader>("Shaders/Tone"));
                Graphics.Blit(big, _picture, _tone);
            }
            RenderTexture.active = null;
            RenderTexture.ReleaseTemporary(big);
            if (!last) return false;
            if (_taken == 0) Us = _picture;
            else Them = _picture;
            _picture = null;
            Strip();
            if (++_taken == 2) Down();
            return true;
        }

        private void Pose(Man man, float dt)
        {
            var facing = Quaternion.Euler(0, 180 + man.Turn, 0);
            _figure!.Draw(Place, (90 - facing.eulerAngles.y) * Math.PI / 180, new MotionInput { Blade = Place + facing * new Vector3(-0.1f, 0, 0.55f), Dt = dt });
            _figure.Motion.Stand(1);
            _figure.Model.Head.Gaze(new Vector2(-man.Turn / 90, 0)); // (most of the way to you)
            _figure.Model.Head.Blink(0.16f);
            _figure.Model.Head.Sweat(0.2f);
            _figure.Marker.gameObject.SetActive(false);
        }

        private void Build()
        {
            _stage = new GameObject("Game day");
            _stage.transform.position = Place;
            // The building's own lights go down.
            foreach (var l in UnityEngine.Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (l.type == LightType.Directional && l.enabled)
                {
                    l.enabled = false;
                    _off.Add(l);
                }
            _was = (RenderSettings.ambientSkyColor, RenderSettings.ambientEquatorColor, RenderSettings.ambientGroundColor);
            (RenderSettings.ambientSkyColor, RenderSettings.ambientEquatorColor, RenderSettings.ambientGroundColor) = (new Color(0.15f, 0.17f, 0.22f), new Color(0.10f, 0.11f, 0.14f), new Color(0.13f, 0.14f, 0.17f));
            // One from the front and to the side, a little to fill in, and two from behind for his edges.
            Lamp(new Vector3(-3.0f, 3.3f, -3.6f), new Color(1f, 0.955f, 0.90f), 34, 60);
            Lamp(new Vector3(3.2f, 1.6f, -3.6f), new Color(0.78f, 0.88f, 1f), 7, 70);
            Lamp(new Vector3(3.4f, 2.8f, 2.6f), new Color(0.78f, 0.88f, 1f), 46, 70);
            Lamp(new Vector3(-3.4f, 3.0f, 2.8f), new Color(0.78f, 0.88f, 1f), 36, 70);
            _camera = new GameObject("Camera").AddComponent<Camera>();
            _camera.transform.SetParent(_stage.transform, false);
            (_camera.enabled, _camera.clearFlags, _camera.backgroundColor) = (false, CameraClearFlags.SolidColor, new Color(0, 0, 0, 0));
            (_camera.nearClipPlane, _camera.farClipPlane, _camera.fieldOfView) = (0.5f, 40, 15.4f);
            var look = Place + new Vector3(0, 1.32f, 0);
            _camera.transform.position = look + new Vector3(0, -0.42f, -5.1f);
            _camera.transform.LookAt(look);
        }

        private void Lamp(Vector3 at, Color colour, float power, float angle)
        {
            var l = new GameObject(at.x < 0 ? "Lamp left" : "Lamp right").AddComponent<Light>();
            _lamps.Add(l);
            l.transform.SetParent(_stage!.transform, false);
            l.transform.localPosition = at;
            l.transform.LookAt(Place + new Vector3(0, 1.1f, 0));
            (l.type, l.color, l.intensity, l.range, l.spotAngle, l.shadows) = (LightType.Spot, colour, power, 30, angle, LightShadows.Soft);
        }

        /// <summary>He's done.</summary>
        private void Strip()
        {
            if (_figure != null) Room.Drop(_figure.Root.gameObject);
            _kit?.Dispose();
            (_figure, _kit) = (null, null);
        }

        /// <summary>The stage goes, and the building's lights come back.</summary>
        private void Down()
        {
            Strip();
            if (_stage != null) Room.Drop(_stage);
            foreach (var l in _off)
                if (l != null) l.enabled = true;
            _off.Clear();
            _lamps.Clear();
            if (_was is { } w) (RenderSettings.ambientSkyColor, RenderSettings.ambientEquatorColor, RenderSettings.ambientGroundColor) = w;
            (_stage, _camera, _men, _was, _taken) = (null, null, null, null, 0);
        }

        private void Clear()
        {
            Down();
            if (_picture != null) Room.Drop(_picture);
            _picture = null;
            if (Us != null) Room.Drop(Us);
            if (Them != null) Room.Drop(Them);
            (Us, Them, _key) = (null, null, "");
        }

        public void Dispose()
        {
            Clear();
            if (_tone != null) Room.Drop(_tone);
            _tone = null;
        }
    }
}
