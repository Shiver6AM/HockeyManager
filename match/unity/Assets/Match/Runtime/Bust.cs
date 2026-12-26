#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using HockeyGM.Match.Contract;
using HockeyGM.Match.Design;
using UnityEngine;

namespace HockeyGM.Game
{
    /// <summary>
    /// A photographer's studio far below the rink: a player from the chest up in his team's jersey, lit for a portrait, with or
    /// without his helmet. Its lamps are on only while it takes a picture, and the building's are off, so neither is seen in the other.
    /// </summary>
    public sealed class Bust : IDisposable
    {
        private static int _stands;

        /// <summary>Which way he's turned, in degrees; 0 faces you.</summary>
        public float Turn;
        /// <summary>1 is his head and shoulders; more comes closer.</summary>
        public float Near = 1;
        /// <summary>What the picture is of.</summary>
        public enum Of { Face, Stick, Shaft, Blade, Grip }
        public Of What
        {
            get => _what;
            set
            {
                _what = value;
                if (_man != null) _man.Model.Stick.gameObject.SetActive(value != Of.Face);
            }
        }
        private Of _what;

        private readonly Vector3 _place;
        private readonly GameObject _root;
        private readonly Camera _camera;
        private readonly List<Light> _lamps = new List<Light>();
        private readonly List<Vector3> Stands = new List<Vector3>();
        private SkaterFigure? _man;
        private TeamKit? _kit;
        private string _dressed = "";
        private bool _goalie;
        private float _turn, _near = 1, _time;

        public Bust()
        {
            _place = new Vector3(60 * (_stands++ % 8), -1400, 0);
            _root = new GameObject("Portrait");
            _root.transform.position = _place;
            // A soft one from the front, a little fill, and two from behind for the edge of his jaw and shoulders.
            Lamp(new Vector3(-1.9f, 3.0f, -2.8f), new Color(1f, 0.955f, 0.90f), 21, 62);
            Lamp(new Vector3(2.8f, 2.0f, -2.2f), new Color(0.82f, 0.90f, 1f), 5.5f, 70);
            Lamp(new Vector3(2.6f, 2.9f, 2.4f), new Color(0.80f, 0.90f, 1f), 13, 62);
            Lamp(new Vector3(-2.6f, 2.7f, 2.6f), new Color(0.86f, 0.93f, 1f), 9, 62);
            _camera = new GameObject("Camera").AddComponent<Camera>();
            _camera.transform.SetParent(_root.transform, false);
            (_camera.enabled, _camera.clearFlags, _camera.backgroundColor) = (false, CameraClearFlags.SolidColor, new Color(0.055f, 0.075f, 0.12f, 1));
            (_camera.nearClipPlane, _camera.farClipPlane, _camera.fieldOfView) = (0.5f, 20, 10.5f);
            Lens.Television(_camera);
        }

        private void Lamp(Vector3 at, Color colour, float power, float angle)
        {
            var l = new GameObject("Lamp").AddComponent<Light>();
            l.transform.SetParent(_root.transform, false);
            Stands.Add(at);
            (l.type, l.color, l.intensity, l.range, l.spotAngle, l.shadows, l.enabled) = (LightType.Spot, colour, power, 12, angle, LightShadows.Soft, false);
            _lamps.Add(l);
        }

        public Color Back
        {
            set => _camera.backgroundColor = value;
        }

        /// <summary>Who's being photographed: what he wears stays on him until this says something else.</summary>
        public void Dress(TeamDesign design, string team, bool goalie, string name, string number)
        {
            var key = $"{goalie} {name} {number} {team} {ContractJson.Write(design)}";
            if (key == _dressed) return;
            _dressed = key;
            if (_man == null || goalie != _goalie)
            {
                if (_man != null) Gm.Room.Drop(_man.Root.gameObject);
                _goalie = goalie;
                _man = new SkaterFigure("Portrait", goalie, 1, 1.85f, 0.45f, _root.transform, null, faced: false);
                _man.Label.gameObject.SetActive(false);
                _man.Root.Find("Shadow")?.gameObject.SetActive(false);
                _man.Track.enabled = false;
                _man.Model.Stick.gameObject.SetActive(_what != Of.Face);
            }
            _kit?.Dispose();
            _kit = new TeamKit(design, design.Home, team);
            _kit.Dress(_man.Model, name, number, now: true);
            Pose(0.001f);
        }

        /// <summary>The team's own colour for a part of his stick.</summary>
        public Color TeamStick(Look.StickPart p) => _kit?.StickOf(new Look(), p) ?? Color.gray;

        /// <param name="bare">Without his helmet or mask.</param>
        public void Face(Look look, bool bare)
        {
            if (_man == null) return;
            _man.Model.Bare(bare);
            _man.Model.Face(look, bare ? People.Hat.None : (People.Hat?)null);
            _man.Model.Head.Sweat(0.06f);
            _kit!.Stick(_man.Model, look);
        }

        private void Pose(float dt)
        {
            var facing = Quaternion.Euler(0, 180, 0);
            _man!.Draw(_place, (90 - facing.eulerAngles.y) * Math.PI / 180, new MotionInput { Blade = _place + facing * new Vector3(-0.1f, 0, 0.55f), Dt = dt });
            _man.Motion.Stand(_time += dt);
            _man.Marker.gameObject.SetActive(false);
        }

        /// <summary>Move him on by this long and take his picture. (A change shows a frame or two after it's made.)</summary>
        public void Take(RenderTexture picture, float dt)
        {
            if (_man == null) return;
            var k = dt <= 0 ? 1 : 1 - Mathf.Exp(-14 * dt);
            (_turn, _near) = (Mathf.LerpAngle(_turn, Turn, k), Mathf.Lerp(_near, Near, k));
            Pose(Mathf.Max(dt, 0.0001f));
            // He looks at the camera, as far as his eyes go, and blinks now and then.
            var away = Mathf.DeltaAngle(0, _turn);
            _man.Model.Head.Gaze(new Vector2(Mathf.Clamp(-away / 75, -0.6f, 0.6f) * Mathf.InverseLerp(80, 55, Mathf.Abs(away)), 0));
            var beat = _time % 4.3f;
            _man.Model.Head.Blink(dt > 0 && beat < 0.16f ? Mathf.Sin(beat / 0.16f * Mathf.PI) : 0);

            var m = _man.Model;
            var head = m.Root.TransformPoint(m.At(Bone.Head)) + new Vector3(0, Mathf.Lerp(0.015f, 0.075f, Mathf.InverseLerp(1, 1.8f, _near)), 0);
            var stick = m.Stick;
            var far = _goalie ? SkaterMotion.GoalieStickLength : SkaterMotion.StickLength;
            var middle = _what switch
            {
                Of.Stick => stick.position + stick.forward * (far * 0.58f),
                Of.Shaft => stick.position + stick.forward * (far * 0.66f),
                Of.Blade => Blade(stick, stick.position + stick.forward * far),
                Of.Grip => stick.position + stick.forward * 0.17f,
                _ => head,
            };
            head = middle;
            // He stands still: the camera and the lamps go round him.
            var round = Quaternion.Euler(0, -_turn, 0);
            _camera.transform.position = head + round * new Vector3(0, 0.02f, -4.1f / _near);
            _camera.transform.LookAt(head);
            for (var i = 0; i < _lamps.Count; i++)
            {
                _lamps[i].transform.localPosition = round * Stands[i];
                _lamps[i].transform.LookAt(_what == Of.Face ? _place + new Vector3(0, 1.62f, 0) : head);
            }

            // Close up, it's the stick alone: his glove is over most of the grip.
            var bare = _what < Of.Shaft ? new List<Renderer>() : _man.Root.GetComponentsInChildren<Renderer>().Where(r => r.enabled && !r.transform.IsChildOf(stick)).ToList();
            foreach (var r in bare) r.enabled = false;
            var building = UnityEngine.Object.FindObjectsByType<Light>(FindObjectsSortMode.None).Where(l => l.enabled && !_lamps.Contains(l)).ToList();
            foreach (var l in building) l.enabled = false;
            foreach (var l in _lamps) l.enabled = true;
            var was = (RenderSettings.ambientSkyColor, RenderSettings.ambientEquatorColor, RenderSettings.ambientGroundColor);
            (RenderSettings.ambientSkyColor, RenderSettings.ambientEquatorColor, RenderSettings.ambientGroundColor) = (new Color(0.24f, 0.26f, 0.30f), new Color(0.17f, 0.18f, 0.20f), new Color(0.14f, 0.14f, 0.15f));
            try
            {
                // Twice the size and then down: single hairs are finer than a dot.
                var big = RenderTexture.GetTemporary(new RenderTextureDescriptor(picture.width * 2, picture.height * 2, RenderTextureFormat.ARGB32, 24) { msaaSamples = 4, sRGB = true });
                _camera.targetTexture = big;
                _camera.Render();
                _camera.targetTexture = null;
                Graphics.Blit(big, picture);
                RenderTexture.ReleaseTemporary(big);
            }
            finally
            {
                _camera.targetTexture = null;
                RenderTexture.active = null;
                (RenderSettings.ambientSkyColor, RenderSettings.ambientEquatorColor, RenderSettings.ambientGroundColor) = was;
                foreach (var l in _lamps) l.enabled = false;
                foreach (var l in building) l.enabled = true;
                foreach (var r in bare) r.enabled = true;
            }
        }

        /// <summary>The middle of the blade, which is where the tape is.</summary>
        private static Vector3 Blade(Transform stick, Vector3 heel)
        {
            foreach (var f in stick.GetComponentsInChildren<MeshFilter>(true))
                if (f.name == "TapeMid" && f.sharedMesh != null) return f.transform.TransformPoint(f.sharedMesh.bounds.center);
            return heel;
        }

        public static RenderTexture Paper(int size) => new RenderTexture(size, size, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 4, name = "Portrait" };

        public void Dispose()
        {
            _kit?.Dispose();
            _kit = null;
            Gm.Room.Drop(_root);
        }
    }

    /// <summary>
    /// Small portraits, asked for as often as you like: each is taken once, a couple of frames apart so nothing waits for them, and
    /// the last few dozen are kept.
    /// </summary>
    public sealed class Portraits : IDisposable
    {
        private const int Kept = 48, Settle = 3;

        /// <summary>Who, in what, and how he looks.</summary>
        public sealed class Sitter
        {
            public TeamDesign Design = null!;
            public string Team = "", Name = "", Number = "";
            public bool Goalie, Bare = true;
            public Look Look = null!;
            public float Near = 2, Turn = 14;
            public Bust.Of What;

            internal string Clothes => $"{Team} {ContractJson.Write(Design)}";
            internal string Key => $"{Look.Write()} {Goalie} {Bare} {Near} {Turn} {What} {Clothes}";
        }

        private readonly int _size;
        private readonly List<(string Key, RenderTexture Picture)> _done = new List<(string, RenderTexture)>();
        private readonly List<(string Key, Sitter Who)> _queue = new List<(string, Sitter)>();
        private Bust? _bust;
        private string _sitting = "";
        private int _frames;

        public Portraits(int size) => _size = size;

        /// <summary>His picture, or null if it's still to be taken.</summary>
        public RenderTexture? Of(Sitter who)
        {
            var key = who.Key;
            var i = _done.FindIndex(d => d.Key == key);
            if (i >= 0 && _done[i].Picture.IsCreated())
            {
                var d = _done[i];
                _done.RemoveAt(i);
                _done.Add(d);
                return d.Picture;
            }
            if (!_queue.Any(q => q.Key == key)) _queue.Add((key, who));
            return null;
        }

        /// <summary>Forget what was asked for and hasn't been taken.</summary>
        public void Drop() => _queue.Clear();

        public bool Busy => _queue.Count > 0;

        /// <summary>Once a frame. True when another has been taken.</summary>
        public bool Step()
        {
            if (_queue.Count == 0) return false;
            var (key, who) = _queue[0];
            if (_sitting != key)
            {
                _bust ??= new Bust();
                _bust.Dress(who.Design, who.Team, who.Goalie, who.Name, who.Number);
                _bust.Face(who.Look, who.Bare);
                (_bust.Turn, _bust.Near, _bust.What) = (who.Turn, who.Near, who.What);
                (_sitting, _frames) = (key, 0);
            }
            if (++_frames < Settle)
            {
                if (_frames == 1 && _done.Count == 0) Warm(); // (the first look through a new camera is of nothing)
                return false;
            }
            var paper = Bust.Paper(_size);
            _bust!.Take(paper, 0);
            _done.Add((key, paper));
            while (_done.Count > Kept)
            {
                Gm.Room.Drop(_done[0].Picture);
                _done.RemoveAt(0);
            }
            _queue.RemoveAt(0);
            return true;
        }

        private void Warm()
        {
            var paper = RenderTexture.GetTemporary(64, 64, 24);
            _bust!.Take(paper, 0);
            RenderTexture.ReleaseTemporary(paper);
        }

        public void Dispose()
        {
            _queue.Clear();
            foreach (var (_, p) in _done) Gm.Room.Drop(p);
            _done.Clear();
            _bust?.Dispose();
            _bust = null;
        }
    }
}
