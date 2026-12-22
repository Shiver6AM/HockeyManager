#nullable enable
using System.Collections.Generic;
using HockeyGM.Match.Rink;
using UnityEngine;
using UnityEngine.InputSystem;

namespace HockeyGM.Game
{
    /// <summary>
    /// The low broadcast camera: high in the stands on the side opposite the benches, sliding along
    /// the rink with the puck and widening when play spreads out.
    /// </summary>
    public sealed class BroadcastCamera : MonoBehaviour
    {
        public float Height = 14f;
        public float Back = 15f;
        public float MinFov = 32f;
        public float MaxFov = 55f;
        /// <summary>How quickly the camera catches up (per second).</summary>
        public float Follow = 2.5f;
        /// <summary>How far the camera's focus leans from the puck toward the skater you control (0..1).</summary>
        public const float ControlledPull = 0.3f;

        private float _x;
        private float _fov = 45f;
        private Vector3 _look;

        public void Snap(Vector3 puck)
        {
            _x = Mathf.Clamp(puck.x * 0.85f, -24f, 24f);
            _look = puck;
            Place(GetComponent<Camera>());
        }

        /// <summary>Follow the puck; <paramref name="spread"/> is how far play reaches from it, in metres.</summary>
        public void Track(Vector3 puck, float spread, float dt)
        {
            var k = 1 - Mathf.Exp(-Follow * dt);
            _x = Mathf.Lerp(_x, Mathf.Clamp(puck.x * 0.85f, -24f, 24f), k);
            _look = Vector3.Lerp(_look, new Vector3(puck.x, 0, puck.z * 0.5f), k);
            _fov = Mathf.Lerp(_fov, Mathf.Clamp(MinFov + spread * 1.1f, MinFov, MaxFov), k * 0.5f);
            Place(GetComponent<Camera>());
        }

        private void Place(Camera? cam)
        {
            transform.position = new Vector3(_x, Height, -(float)RinkGeometry.HalfWidth - Back);
            transform.LookAt(new Vector3((_x + _look.x) / 2, 0, _look.z));
            if (cam != null) cam.fieldOfView = _fov;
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
