#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using HockeyGM.Match;
using HockeyGM.Match.Career;
using HockeyGM.Match.Rink;
using HockeyGM.Match.View;
using UnityEngine;

namespace HockeyGM.Game
{
    /// <summary>
    /// A few seconds of his own game, filmed: once from down on the ice beside him, once more slowly from the net, and then his face. What the
    /// coach has to show him is the plain picture from up high, stopped where it went wrong.
    /// </summary>
    public sealed class ClipFilm
    {
        /// <summary>One piece of film: which ticks, how fast, and where the camera stands.</summary>
        private readonly struct Shot
        {
            public readonly double From, To;
            public readonly float Speed;
            public readonly Place At;
            public Shot(double from, double to, float speed, Place at) => (From, To, Speed, At) = (from, to, speed, at);
        }

        private enum Place { Beside, Net, Face, Close, High, Held, Seats }

        /// <summary>How long it stands still where the coach stops it, in seconds.</summary>
        private const float Hold = 2.2f;
        /// <summary>Black between two clips, going and coming.</summary>
        private const float Fade = 0.35f;

        public readonly Clip Clip;
        private readonly FrameTape _tape;
        private readonly List<Shot> _shots = new List<Shot>();
        private readonly int _him, _other;
        private readonly float _end;
        private int _shot = -1;
        private double _at;
        private float _held, _side = 1;
        private Vector3 _look, _eye;
        private bool _fresh;

        public float Age { get; private set; }
        public bool Over { get; private set; }
        /// <summary>What the picture is sharp on.</summary>
        public Vector3? Watched { get; private set; }
        public MatchFrame? Frame { get; private set; }
        /// <summary>The coach has stopped it, and is about to say something.</summary>
        public bool Stopped => _shot >= 0 && _shot < _shots.Count && _shots[_shot].At == Place.Held;
        public bool TheCoachs => Reel.IsTheCoachs(Clip.Info.Kind);
        /// <summary>How black the picture is, 0 to 1.</summary>
        public float Black => Over ? 1 : Mathf.Clamp01(Mathf.Max(1 - Age / Fade, 1 - Left / Fade));
        /// <summary>The tick it's about went by since it was last asked, at full speed: the horn goes.</summary>
        public bool Went { get; private set; }

        /// <summary>He's there by himself: the same goal, with nobody else in the building.</summary>
        public readonly bool Alone;

        public ClipFilm(Clip clip, Func<string, int> who, bool alone = false)
        {
            Alone = alone;
            (Clip, _tape) = (clip, clip.Tape());
            (_him, _other) = (who(clip.Info.Who), clip.Info.Other == "" ? -1 : who(clip.Info.Other));
            var (first, last, at) = ((double)_tape.First, (double)_tape.Last - 1, (double)Mathf.Clamp(clip.Info.At, _tape.First, _tape.Last - 1));
            _end = _tape.Read(at, out var f, out _, out _) && f.Puck.X < 0 ? -1 : 1;
            void Add(double from, double to, float speed, Place place)
            {
                (from, to) = (Math.Max(first, from), Math.Min(last, to));
                if (to - from > 8 || place == Place.Held) _shots.Add(new Shot(from, to, speed, place));
            }
            if (alone)
            {
                Add(at - 330, at + 60, 0.8f, Place.Seats);
                Add(at - 90, at + 40, 0.4f, Place.Net);
            }
            else if (TheCoachs)
            {
                Add(at - 260, at, 1, Place.High);
                Add(at, at, 1, Place.Held);
                Add(at, at + 45, 0.5f, Place.High);
            }
            else if (clip.Info.Kind == "hit")
            {
                Add(at - 170, at + 40, 1, Place.Beside);
                Add(at - 28, at + 70, 0.32f, Place.Close);
            }
            else
            {
                Add(at - 300, at + 45, 1, Place.Beside);
                Add(at - 80, at + 26, 0.4f, Place.Net);
                Add(at + 85, at + 205, 0.8f, Place.Face);
            }
            Next();
        }

        private void Next()
        {
            _shot++;
            (_fresh, _held) = (true, 0);
            if (_shot >= _shots.Count) Over = true;
            else _at = _shots[_shot].From;
        }

        /// <summary>Seconds of it still to come.</summary>
        private float Left
        {
            get
            {
                var left = 0f;
                for (var i = Math.Max(0, _shot); i < _shots.Count; i++)
                {
                    var s = _shots[i];
                    left += s.At == Place.Held ? Hold - (i == _shot ? _held : 0) : (float)(s.To - (i == _shot ? _at : s.From)) / CoreInfo.TickRate / s.Speed;
                }
                return left;
            }
        }

        public void Step(MatchView view, Camera camera, float dt, bool film = true)
        {
            Went = false;
            if (Over) return;
            var s = _shots[_shot];
            if (!_tape.Read(_at, out var a, out var b, out var t))
            {
                Over = true;
                return;
            }
            Age += dt;
            Frame = b;
            view.Others.Clear();
            view.Only = Alone ? _him : -1;
            if (TheCoachs && _him >= 0 && _at > Clip.Info.At - 70) view.Others.Add((_him, "You"));
            view.Apply(a, b, (float)t, -1, camera, -1, s.At == Place.Held ? 0 : dt * s.Speed);
            if (film) Film(view, camera, s, dt);
            var was = _at;
            if (s.At == Place.Held) _held += dt;
            else _at += dt * CoreInfo.TickRate * s.Speed;
            Went = _shot == 0 && was < Clip.Info.At && _at >= Clip.Info.At;
            if (s.At == Place.Held ? _held >= Hold : _at >= s.To) Next();
        }

        private static readonly Vector3 Up = Vector3.up;
        /// <summary>Where it stands for as long as this shot lasts.</summary>
        private Vector3 _post;

        private void Film(MatchView view, Camera camera, Shot s, float dt)
        {
            var puck = view.Puck.position;
            var him = _him >= 0 ? view.Player(_him).position : puck;
            float wide = (float)RinkGeometry.HalfWidth, length = (float)RinkGeometry.HalfLength;
            float quick = 7, fov;
            Vector3 want, eye;
            switch (s.At)
            {
                case Place.Net:
                    want = Vector3.Lerp(puck, new Vector3(_end * (float)RinkGeometry.GoalLineX, 0.6f, 0), 0.3f);
                    if (_fresh) _side = him.z > 0 ? -1 : 1;
                    eye = new Vector3(_end * (length - 0.5f), 2.5f, _side * 2.1f);
                    fov = Mathf.Lerp(50, 26, Mathf.InverseLerp(5, 22, (want - eye).magnitude));
                    quick = 11;
                    break;
                case Place.Face:
                {
                    // Low, in front of him: from one place, that he can be seen from until the end of it.
                    if (_fresh) _post = Post(s, him);
                    want = him + Up * 1.42f;
                    eye = _post + Vector3.Cross(Up, (him - _post).normalized) * ((float)(_at - s.From) * 0.0022f);
                    fov = Mathf.Clamp(2 * Mathf.Atan(0.92f / Mathf.Max(1, Vector3.Distance(eye, want))) * Mathf.Rad2Deg, 13, 38);
                    quick = 60;
                    break;
                }
                case Place.Close:
                {
                    var mid = _other >= 0 ? (him + view.Player(_other).position) / 2 : him;
                    want = mid + Up * 0.95f;
                    if (_fresh) _side = him.z > 0 ? -1 : 1;
                    eye = mid + new Vector3(Mathf.Sin((float)(_at - s.From) * 0.008f) * 2.2f, 0.75f, _side * 4.6f);
                    (fov, quick) = (34, 6);
                    break;
                }
                case Place.Seats:
                    // From somewhere up in the seats, where one man is a long way off.
                    want = Vector3.Lerp(him, new Vector3(_end * 20, 0, 0), 0.35f);
                    eye = new Vector3(_end * 6, 7.2f, -wide - 11);
                    (fov, quick) = (30, 2.5f);
                    break;
                case Place.High:
                case Place.Held:
                    want = Vector3.Lerp(puck, him, s.At == Place.Held ? 0.75f : 0.5f);
                    want.y = 0;
                    eye = new Vector3(want.x * 0.75f, 15.5f, -wide - 7);
                    (fov, quick) = (27, 3.2f);
                    break;
                default:
                {
                    // On the ice beside him, on the open side, the play in front of both.
                    if (_fresh) _side = him.z > 0 ? -1 : 1;
                    want = Vector3.Lerp(him, puck, 0.4f) + Up * 0.75f;
                    eye = him + new Vector3(-_end * 5.2f, 1.25f, _side * 4.4f);
                    (fov, quick) = (44, 4.5f);
                    break;
                }
            }
            if (s.At is not (Place.High or Place.Held or Place.Net or Place.Seats))
            {
                eye = Inside(eye);
                if (s.At != Place.Face) eye = Clear(view, eye, want);
            }
            _look = _fresh ? want : Vector3.Lerp(_look, want, 1 - Mathf.Exp(-quick * dt));
            _eye = _fresh ? eye : Vector3.Lerp(_eye, eye, 1 - Mathf.Exp(-quick * 0.7f * dt));
            _fresh = false;
            Watched = s.At == Place.Net ? puck : s.At is Place.Face or Place.Close or Place.Beside ? him : (Vector3?)null;
            camera.transform.SetPositionAndRotation(_eye, Quaternion.LookRotation(_look - _eye, Up));
            camera.fieldOfView = fov;
        }

        /// <summary>
        /// Where to stand for all of a shot of him. It's on the tape where he goes and who jumps on him, so it's where most of his face is seen for most of
        /// the time, with nobody between and nobody too near.
        /// </summary>
        private Vector3 Post(Shot s, Vector3 him)
        {
            const int looks = 7;
            var (at, face, others) = (new List<Vector3>(), new List<Vector3>(), new List<List<Vector3>>());
            for (var k = 0; k < looks && _him >= 0; k++)
            {
                if (!_tape.Read(s.From + (s.To - 1 - s.From) * k / (looks - 1.0), out _, out var f, out _)) continue;
                at.Add(Coords.ToUnity(f.Players[_him].Position));
                face.Add(new Vector3((float)Math.Cos(f.Players[_him].Facing), 0, (float)Math.Sin(f.Players[_him].Facing)));
                others.Add(f.Players.Where((p, i) => i != _him && p.OnIce).Select(p => Coords.ToUnity(p.Position)).ToList());
            }
            if (at.Count == 0) return Inside(him + Vector3.right * 4) + Up * 1.35f;
            var middle = at.Aggregate((a, b) => a + b) / at.Count;
            var (best, least) = (middle, float.MaxValue);
            foreach (var far in new[] { 4.2f, 5.6f, 7.2f })
                for (var turn = 0; turn < 360; turn += 12)
                {
                    var from = middle + Quaternion.Euler(0, turn, 0) * Vector3.forward * far;
                    if (Vector3.Distance(Inside(from), from) > 0.01f) continue;
                    var cost = far * 6;
                    for (var k = 0; k < at.Count; k++)
                    {
                        var line = at[k] - from;
                        var long_ = line.magnitude;
                        // (A profile is fine. The back of him isn't, and nor is he when he fills it.)
                        cost += 0.55f * Mathf.Max(0, Vector3.Angle(face[k], -line) - 35) + 130 * Mathf.InverseLerp(3.4f, 1.8f, long_);
                        line /= Mathf.Max(0.01f, long_);
                        foreach (var p in others[k])
                        {
                            var along = Vector3.Dot(p - from, line);
                            cost += 200 * Mathf.InverseLerp(1.7f, 0.8f, Vector3.Distance(p, from));
                            if (along > 0 && along < long_ - 0.35f) cost += 70 * Mathf.InverseLerp(0.85f, 0.4f, (p - from - line * along).magnitude);
                        }
                    }
                    if (cost < least) (best, least) = (from, cost);
                }
            return best + Up * 1.35f;
        }

        /// <summary>The nearest place to it that's on this side of the boards, round corners and all.</summary>
        internal static Vector3 Inside(Vector3 p)
        {
            const float off = 0.65f;
            var r = (float)RinkGeometry.CornerRadius;
            var (x, z) = ((float)RinkGeometry.HalfLength - r, (float)RinkGeometry.HalfWidth - r);
            var (nearX, nearZ) = (Mathf.Clamp(p.x, -x, x), Mathf.Clamp(p.z, -z, z));
            var out_ = Vector2.ClampMagnitude(new Vector2(p.x - nearX, p.z - nearZ), r - off);
            return new Vector3(nearX + out_.x, p.y, nearZ + out_.y);
        }

        /// <summary>Up and over anybody who stands between it and what it's looking at, or too near to it.</summary>
        private Vector3 Clear(MatchView view, Vector3 eye, Vector3 want)
        {
            var (from, line) = (new Vector2(eye.x, eye.z), new Vector2(want.x - eye.x, want.z - eye.z));
            var (far, over) = (line.magnitude, 0f);
            line /= Mathf.Max(0.01f, far);
            for (var i = 0; i < view.Count; i++)
            {
                var p = view.Player(i);
                if (i == _him || !p.gameObject.activeInHierarchy) continue;
                var to = new Vector2(p.position.x, p.position.z) - from;
                var along = Vector2.Dot(to, line);
                if (along < -1.2f || along > far - 0.8f) continue;
                var aside = Mathf.Abs(to.x * line.y - to.y * line.x);
                // The nearer he is, the more of the picture he takes.
                over = Mathf.Max(over, Mathf.Clamp01((1.7f - aside) / 0.9f) * Mathf.Clamp01(1.25f - Mathf.Max(0, along) / 6));
            }
            eye.y = Mathf.Lerp(eye.y, 3.3f, over);
            return eye;
        }
    }
}
