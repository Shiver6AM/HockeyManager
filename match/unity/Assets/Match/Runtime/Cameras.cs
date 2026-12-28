#nullable enable
using System.Collections.Generic;
using HockeyGM.Match.Rink;
using UnityEngine;
using UnityEngine.InputSystem;

namespace HockeyGM.Game
{
    /// <summary>How the game is filmed. In the first two your team is at the bottom, attacking up the screen, every period.</summary>
    public enum GameView
    {
        /// <summary>From high above and a little behind.</summary>
        Overhead,
        /// <summary>Straight down, like a rink diagram.</summary>
        TopDown,
        /// <summary>From the stands, side on.</summary>
        Broadcast,
    }

    /// <summary>The game camera: follows the puck, leaning toward the skater you control, in any <see cref="GameView"/>.</summary>
    public sealed class GameCamera : MonoBehaviour
    {
        /// <summary>Degrees down from level that a view looks: 90 is straight down. What it starts at, and how far it can be set.</summary>
        public const float OverheadTilt = 42f, MinOverhead = 30f, MaxOverhead = 80f;
        public const float BroadcastTilt = 27f, MinBroadcast = 18f, MaxBroadcast = 50f;
        /// <summary>From the stands, how far from the middle of the ice.</summary>
        public const float BroadcastAway = 31.3f;
        public const float OverheadFov = 34f;
        /// <summary>Metres of ice up and down the screen from above, before zooming.</summary>
        public const float OverheadLength = 24f;
        /// <summary>From above, how far up the ice of the puck the picture is centred, so you see what's ahead.</summary>
        public const float LookAhead = 2.5f;
        /// <summary>And this much behind it when it's deep in his own end.</summary>
        public const float LookBack = 3.5f;
        /// <summary>How far the camera's focus leans from the puck toward the skater you control (0..1).</summary>
        public const float ControlledPull = 0.3f;
        public const float MinZoom = 0.6f, MaxZoom = 1.6f;

        public float MinFov = 32f;
        public float MaxFov = 55f;
        /// <summary>How quickly the camera catches up (per second).</summary>
        public float Follow = 2.5f;

        public GameView View = GameView.Overhead;
        /// <summary>From above: bigger is farther away.</summary>
        public float Zoom = 1f;
        /// <summary>How far down each view looks; straight down is always straight down.</summary>
        private float _overhead = OverheadTilt, _side = BroadcastTilt;

        /// <summary>How far down this view looks, in degrees.</summary>
        public float Tilt(GameView v) => v switch { GameView.Overhead => _overhead, GameView.Broadcast => _side, _ => 90 };

        public void Tilt(GameView v, float degrees)
        {
            if (v == GameView.Overhead) _overhead = Mathf.Clamp(degrees, MinOverhead, MaxOverhead);
            else if (v == GameView.Broadcast) _side = Mathf.Clamp(degrees, MinBroadcast, MaxBroadcast);
            Place(GetComponent<Camera>()); // seen at once, in a paused game too
        }

        /// <summary>How far down a view can be set to look, and whether it can.</summary>
        public static (float Least, float Most) Tilts(GameView v) => v switch
        {
            GameView.Overhead => (MinOverhead, MaxOverhead),
            GameView.Broadcast => (MinBroadcast, MaxBroadcast),
            _ => (90, 90),
        };

        /// <summary>0 to 1: in close on what it's following (a fight), and how far in it has got.</summary>
        public float Near;
        private float _near;
        private float _x;
        private float _fov = 45f;
        private Vector3 _look;
        private int _attack = 1;

        private Vector3 _jolt, _jolting;

        /// <summary>Your man took a knock: the picture gives a few centimetres the same way, and settles.</summary>
        public void Jolt(Vector3 push) => _jolting += Vector3.ClampMagnitude(push, 7) * 0.32f;

        private void Settle(float dt)
        {
            for (var left = Mathf.Min(dt, 0.1f); left > 0; left -= 1 / 120f)
            {
                var h = Mathf.Min(left, 1 / 120f);
                _jolting += (-_jolt * 380 - _jolting * 24) * h;
                _jolt += _jolting * h;
            }
        }

        /// <param name="attack">+1 if your team attacks the +x net now, -1 if the other.</param>
        public void Snap(Vector3 puck, int attack = 1)
        {
            _attack = attack;
            _x = Mathf.Clamp(puck.x * 0.85f, -24f, 24f);
            _look = Focus(puck);
            Place(GetComponent<Camera>());
        }

        /// <summary>Follow the puck; <paramref name="spread"/> is how far play reaches from it, in metres.</summary>
        public void Track(Vector3 puck, float spread, float dt, int attack = 1)
        {
            if (attack != _attack)
            {
                Snap(puck, attack); // the teams changed ends
                return;
            }
            Settle(dt);
            var k = 1 - Mathf.Exp(-(View == GameView.Broadcast ? Follow : Follow * 1.8f) * dt);
            _x = Mathf.Lerp(_x, Mathf.Clamp(puck.x * 0.85f, -24f, 24f), k);
            _near = Mathf.MoveTowards(_near, Near, dt / 1.1f);
            var close = Mathf.SmoothStep(0, 1, _near);
            _look = Vector3.Lerp(_look, Vector3.Lerp(Focus(puck), new Vector3(puck.x, 0.6f, puck.z), close), k);
            _fov = Mathf.Lerp(_fov, Mathf.Lerp(Mathf.Clamp(MinFov + spread * 1.1f, MinFov, MaxFov), 11, close), k * 0.5f);
            Place(GetComponent<Camera>());
        }

        private Vector3 Focus(Vector3 puck)
        {
            if (View == GameView.Broadcast) return new Vector3(puck.x, 0, puck.z * 0.5f);
            // Past the end boards there's nothing to see, and the rink nearly fits across.
            var end = Mathf.Max(0, (float)RinkGeometry.HalfLength - OverheadLength * Zoom / 2 + 3);
            // Up the ice he looks ahead; deep in his own end, back, so his goalie stays in the picture.
            var u = puck.x * _attack;
            var ahead = Mathf.Lerp(-LookBack, LookAhead, Mathf.InverseLerp(-22, -6, u));
            return new Vector3(_attack * Mathf.Clamp(u + ahead, -end - 2.5f, end), 0, puck.z * Mathf.Lerp(0.55f, 0.1f, Zoom - 0.5f));
        }

        private void Place(Camera? cam)
        {
            if (View == GameView.Broadcast)
            {
                var up = _side * Mathf.Deg2Rad;
                transform.position = new Vector3(_x, BroadcastAway * Mathf.Sin(up), -BroadcastAway * Mathf.Cos(up));
                transform.LookAt(new Vector3((_x + _look.x) / 2, 0, _look.z) + _jolt * 0.6f);
                if (cam != null) cam.fieldOfView = _fov;
                return;
            }
            var into = Mathf.SmoothStep(0, 1, _near);
            var turn = Quaternion.Euler(Mathf.Lerp(Tilt(View), Mathf.Min(Tilt(View), 24), into), _attack > 0 ? 90 : -90, 0);
            var away = OverheadLength * Mathf.Lerp(Zoom, 0.24f, into) / 2 / Mathf.Tan(OverheadFov / 2 * Mathf.Deg2Rad);
            transform.SetPositionAndRotation(_look + _jolt - turn * Vector3.forward * away, turn);
            if (cam != null) cam.fieldOfView = OverheadFov;
        }

        /// <summary>How far play reaches from the puck: the farthest of the nearer skaters.</summary>
        public static float Spread(Vector3 puck, IEnumerable<Vector3> skaters)
        {
            var d = new List<float>();
            foreach (var s in skaters) d.Add(Vector3.Distance(new Vector3(s.x, 0, s.z), new Vector3(puck.x, 0, puck.z)));
            if (d.Count == 0) return 0;
            d.Sort();
            return d[Mathf.Min(d.Count - 1, 5)];
        }
    }

    /// <summary>A debugging fly camera: WASD / arrows to move, Q and E down and up, right mouse to look, Shift for speed.</summary>
    public sealed class FreeCamera : MonoBehaviour
    {
        public float Speed = 12f;
        public float LookSpeed = 0.15f;
        private float _yaw;
        private float _pitch = 30f;

        private void OnEnable()
        {
            var e = transform.eulerAngles;
            _yaw = e.y;
            _pitch = e.x > 180 ? e.x - 360 : e.x;
        }

        private void Update()
        {
            var kb = Keyboard.current;
            var mouse = Mouse.current;
            if (mouse != null && mouse.rightButton.isPressed)
            {
                var d = mouse.delta.ReadValue();
                _yaw += d.x * LookSpeed;
                _pitch = Mathf.Clamp(_pitch - d.y * LookSpeed, -89f, 89f);
            }
            transform.rotation = Quaternion.Euler(_pitch, _yaw, 0);
            if (kb == null) return;
            var move = Vector3.zero;
            if (kb.wKey.isPressed || kb.upArrowKey.isPressed) move += transform.forward;
            if (kb.sKey.isPressed || kb.downArrowKey.isPressed) move -= transform.forward;
            if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) move += transform.right;
            if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) move -= transform.right;
            if (kb.eKey.isPressed) move += Vector3.up;
            if (kb.qKey.isPressed) move -= Vector3.up;
            var speed = Speed * (kb.leftShiftKey.isPressed ? 3f : 1f);
            transform.position += move * (speed * Time.unscaledDeltaTime);
        }
    }
}
