#nullable enable
using System;
using HockeyGM.Match;
using HockeyGM.Match.Rink;
using HockeyGM.Match.Sim;
using HockeyGM.Match.View;
using UnityEngine;

namespace HockeyGM.Game
{
    /// <summary>
    /// A goal shown again: the last seconds of it off the tape, slower, from a camera close to it. The match waits; nothing
    /// in it changes.
    /// </summary>
    public sealed class GoalReplay
    {
        /// <summary>Ticks from the goal to its replay: the red light and the arms in the air come first.</summary>
        public const int Wait = 246;
        private const int Before = 210, After = 62;

        private readonly FrameTape _tape = new FrameTape(600);
        private int _goal, _shot;
        private double _at, _to;
        private float _end = 1;
        private Vector3 _look;
        private bool _fresh;

        /// <summary>The last of the game as it was drawn: a career's clips are cut from it too.</summary>
        public FrameTape Tape => _tape;
        public bool On { get; private set; }
        /// <summary>Seconds it has been on.</summary>
        public float Age { get; private set; }
        /// <summary>The frame being shown, while it's on.</summary>
        public MatchFrame? Frame { get; private set; }

        public void Clear()
        {
            _tape.Clear();
            Stop();
        }

        public void Keep(MatchFrame f) => _tape.Add(f);

        /// <summary>Roll it, if enough of the goal at this tick is on the tape.</summary>
        public bool Start(int goalTick)
        {
            _goal = goalTick;
            var from = goalTick - 1;
            while (from > goalTick - Before && _tape.Read(from - 1, out var a, out _, out _) && a.Phase == MatchPhase.Play) from--;
            if (goalTick - from < 30 || !_tape.Read(goalTick, out var goal, out _, out _)) return false;
            (_at, _to) = (from, Math.Min(_tape.Last, goalTick + After));
            _end = goal.Puck.X >= 0 ? 1 : -1;
            _shot++;
            (On, Age, _fresh) = (true, 0, true);
            return true;
        }

        public void Stop()
        {
            On = false;
            Frame = null;
        }

        /// <summary>How fast it runs: easy at first, slower as the puck goes in.</summary>
        public static float Speed(double toGoal) => Mathf.Lerp(0.38f, 0.85f, Mathf.InverseLerp(35, 95, (float)Math.Abs(toGoal)));

        /// <summary>Show the next moment of it. Stops itself at the end.</summary>
        public void Step(MatchView view, Camera camera, float dt, bool film = true)
        {
            if (!_tape.Read(_at, out var a, out var b, out var t))
            {
                Stop();
                return;
            }
            var speed = Speed(_goal - _at);
            Frame = b;
            view.Apply(a, b, (float)t, -1, camera, -1, dt * speed);
            if (film) Film(view.Puck.position, b.Scorer >= 0 && b.Tick > _goal + 14 ? view.Player(b.Scorer).position : (Vector3?)null, camera, dt);
            Age += dt;
            _at += dt * CoreInfo.TickRate * speed;
            if (_at >= _to) Stop();
        }

        /// <summary>Two places to stand, turn about: up over the glass behind the net, and by the glass at the half wall, across from the puck.
        /// Both are inside it: nothing's in the way of the picture.</summary>
        private void Film(Vector3 puck, Vector3? scorer, Camera camera, float dt)
        {
            var net = new Vector3(_end * (float)RinkGeometry.GoalLineX, 0.7f, 0);
            var want = Vector3.Lerp(puck, net, 0.25f);
            if (scorer is { } man) want = man + Vector3.up * 1.2f; // it's in: now the man who did it
            if (_fresh) _side = puck.z > 0 ? -1 : 1;
            _look = _fresh ? want : Vector3.Lerp(_look, want, 1 - Mathf.Exp((scorer == null ? -11 : -3.5f) * dt));
            _fresh = false;
            float wide = (float)RinkGeometry.HalfWidth, length = (float)RinkGeometry.HalfLength;
            var at = _shot % 2 == 0
                ? new Vector3(_end * (length - 0.35f), 3.7f, _side * 1.5f + _look.z * 0.25f)
                : new Vector3(_end * 18.5f, 4.1f, _side * (wide - 0.6f));
            // Not with somebody's back filling the picture.
            var near = new Vector2(_look.x - at.x, _look.z - at.z).magnitude;
            if (near < 5) at.y = Mathf.Lerp(at.y, 4.2f, 1 - near / 5);
            camera.transform.SetPositionAndRotation(at, Quaternion.LookRotation(_look - at, Vector3.up));
            camera.fieldOfView = Mathf.Lerp(52, 28, Mathf.InverseLerp(5, 22, (_look - at).magnitude));
        }

        private float _side = 1;
    }

    /// <summary>Before the first faceoff: the camera comes down over the rink while the card shows who's playing.</summary>
    public static class Opening
    {
        public const float Seconds = 6f;

        /// <param name="t">0 to 1 through it.</param>
        public static void Film(Camera camera, float t)
        {
            var ease = Mathf.SmoothStep(0, 1, t);
            var turn = Mathf.Lerp(-150, -80, ease) * Mathf.Deg2Rad;
            var at = new Vector3(Mathf.Cos(turn) * Mathf.Lerp(30, 17, ease), Mathf.Lerp(15, 8, ease), Mathf.Sin(turn) * Mathf.Lerp(17, 15, ease));
            camera.transform.SetPositionAndRotation(at, Quaternion.LookRotation(new Vector3(0, 1.4f, 0) - at, Vector3.up));
            camera.fieldOfView = Mathf.Lerp(50, 38, ease);
        }
    }
}
