#nullable enable
using System;
using System.Threading.Tasks;
using HockeyGM.Match.Contract;
using HockeyGM.Match.Design;
using UnityEngine;
using UnityEngine.UIElements;

namespace HockeyGM.Game
{
    /// <summary>
    /// A sheet to work on: a logo, or a piece of a uniform laid flat. Click picks a layer, drag moves it, the corners and
    /// sides of the frame stretch it and the knob above turns it. The picture is painted on another thread.
    /// </summary>
    public sealed class LayerCanvas : VisualElement
    {
        private const float Grip = 13, Knob = 38;
        private static readonly (int X, int Y)[] Handles = { (-1, -1), (0, -1), (1, -1), (1, 0), (1, 1), (0, 1), (-1, 1), (-1, 0) };

        private enum Doing
        {
            Nothing,
            Moving,
            Stretching,
            Turning,
        }

        private readonly LayerBench _bench;
        private readonly Func<Drawing> _draw;
        private readonly Action<string> _changed;
        private readonly Action _picked;
        private readonly double _w, _h, _middle;
        private readonly float _scale;
        private readonly VisualElement _marks;

        private Texture2D? _picture;
        private Task<byte[]>? _job;
        private bool _stale = true;
        private Doing _doing;
        private (int X, int Y) _handle;
        private Vector2 _down;
        private (double X, double Y) _pivot;
        private bool _moved, _repick;

        /// <param name="draw">The whole sheet, w by h, as it looks now.</param>
        /// <param name="middle">Where the layers' x = 0 is on the sheet.</param>
        /// <param name="changed">Something was changed: "drag", "nudge" or "" for a change of its own.</param>
        public LayerCanvas(LayerBench bench, double w, double h, double middle, Vector2 room, Color back, Func<Drawing> draw, Action<string> changed, Action picked)
        {
            (_bench, _w, _h, _middle, _draw, _changed, _picked) = (bench, w, h, middle, draw, changed, picked);
            _scale = Mathf.Min(room.x / (float)w, room.y / (float)h);
            style.width = (float)w * _scale;
            style.height = (float)h * _scale;
            style.flexShrink = 0;
            style.backgroundColor = back;
            focusable = true;
            name = "canvas";
            _marks = this.Box("canvas-marks");
            _marks.generateVisualContent += Marks;
            RegisterCallback<PointerDownEvent>(Down);
            RegisterCallback<PointerMoveEvent>(Move);
            RegisterCallback<PointerUpEvent>(Up);
            RegisterCallback<KeyDownEvent>(Key);
            RegisterCallback<NavigationMoveEvent>(e =>
            {
                e.StopPropagation();
                focusController?.IgnoreEvent(e);
            });
            RegisterCallback<NavigationSubmitEvent>(_ =>
            {
                if (Device.Pad) Hold(!Held);
            });
            RegisterCallback<FocusOutEvent>(_ => Held = false);
            RegisterCallback<DetachFromPanelEvent>(_ =>
            {
                if (_picture != null) UnityEngine.Object.Destroy(_picture);
                _picture = null;
            });
        }

        // ---------------------------------------------------------------- with a gamepad

        /// <summary>What's picked is in his hands: the sticks move it.</summary>
        public bool Held
        {
            get => _held;
            private set
            {
                _held = value;
                EnableInClassList("held", value);
                _marks.MarkDirtyRepaint();
            }
        }
        private bool _held;
        private Vector2 _rest;
        private float _turned;

        public void Hold(bool on)
        {
            if (on && _bench.Picked.Count == 0)
            {
                DesignLayer? top = null;
                foreach (var l in _bench.Shown) top = l;
                if (top == null) return;
                _bench.Pick(top, false);
                _picked();
            }
            var was = Held;
            Held = on;
            if (was && !on)
            {
                _changed("");
                _picked();
            }
        }

        /// <summary>One frame of the sticks: one moves it, gently or right across; the other turns it (left and right) and sizes it (up and down).</summary>
        public void Steer(Vector2 move, Vector2 shape, float dt)
        {
            static float Eased(float v) => Mathf.Abs(v) < 0.15f ? 0 : Mathf.Sign(v) * Mathf.Pow((Mathf.Abs(v) - 0.15f) / 0.85f, 1.8f);
            if (!(_bench.Box is LayerBench.Frame f)) return;
            var did = false;
            var by = move.magnitude < 0.15f ? Vector2.zero : move.normalized * Eased(move.magnitude);
            _rest += new Vector2(by.x, -by.y) * ((float)Math.Max(_w, _h) * 0.55f * dt);
            if (_rest.magnitude > 0.03f)
            {
                _bench.Begin();
                _bench.DragBy(_rest.x, _rest.y);
                _rest = Vector2.zero;
                did = true;
            }
            // Mostly one or the other: a thumb is never quite straight.
            var (turn, size) = Mathf.Abs(shape.x) > Mathf.Abs(shape.y) ? (Eased(shape.x), 0f) : (0f, Eased(shape.y));
            _turned += turn * 120 * dt;
            if (Mathf.Abs(_turned) >= 1)
            {
                var whole = Mathf.Round(_turned);
                _bench.Begin();
                _bench.DragTurn(whole);
                _turned -= whole;
                did = true;
            }
            if (size != 0)
            {
                var k = 1 + size * 1.1f * dt;
                var (x, y) = f.At(2 * k - 1, 2 * k - 1);
                _bench.Begin();
                _bench.DragHandle(1, 1, x, y, false);
                if (_bench.Box is LayerBench.Frame now)
                {
                    _bench.Begin();
                    _bench.DragBy(f.X - now.X, f.Y - now.Y);
                }
                did = true;
            }
            if (!did) return;
            _changed("drag");
            Refresh();
        }

        public Color Back { set => style.backgroundColor = value; }

        /// <summary>Paint again when there's time.</summary>
        public void Refresh()
        {
            _stale = true;
            _marks.MarkDirtyRepaint();
        }

        public void Tick()
        {
            if (_job is { IsCompleted: true })
            {
                if (_job.IsFaulted) Debug.LogException(_job.Exception);
                else
                {
                    if (_picture == null)
                    {
                        _picture = new Texture2D(PixelsX, PixelsY, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "Canvas" };
                        style.backgroundImage = Background.FromTexture2D(_picture);
                    }
                    _picture.SetPixelData(_job.Result, 0);
                    _picture.Apply(false);
                    MarkDirtyRepaint();
                }
                _job = null;
            }
            if (_job != null || !_stale) return;
            _stale = false;
            var d = _draw();
            var (w, h) = (PixelsX, PixelsY);
            _job = Work.Run(() =>
            {
                var r = new Raster(w, h);
                r.Draw(d, 0, 0, w, h);
                return Designs.Flip(r);
            });
        }

        private int PixelsX => Mathf.RoundToInt((float)_w * _scale);
        private int PixelsY => Mathf.RoundToInt((float)_h * _scale);

        private Vector2 On((double X, double Y) p) => new Vector2((float)(p.X + _middle), (float)p.Y) * _scale;
        private (double X, double Y) Sheet(Vector2 at) => (at.x / _scale - _middle, at.y / _scale);

        private Vector2 KnobAt(LayerBench.Frame f)
        {
            var top = On(f.At(0, -1));
            var a = (float)f.R * Mathf.Deg2Rad;
            return top + new Vector2(Mathf.Sin(a), -Mathf.Cos(a)) * Knob;
        }

        private bool Usable((int X, int Y) h) => _bench.Picked.Count == 1 || (h.X != 0 && h.Y != 0);

        private void Down(PointerDownEvent e)
        {
            if (e.button != 0) return;
            Focus();
            Vector2 at = e.localPosition;
            (_down, _moved, _repick, _doing) = (at, false, false, Doing.Nothing);
            var (x, y) = Sheet(at);
            if (_bench.Box is LayerBench.Frame f)
            {
                _pivot = (f.X, f.Y);
                if ((KnobAt(f) - at).magnitude < Grip + 5) _doing = Doing.Turning;
                else
                    foreach (var h in Handles)
                        if (Usable(h) && (On(f.At(h.X, h.Y)) - at).magnitude < Grip + 3)
                        {
                            (_doing, _handle) = (Doing.Stretching, h);
                            break;
                        }
                // Inside the frame a drag moves what's picked; only a plain click picks something else.
                if (_doing == Doing.Nothing && !e.shiftKey && f.Holds(x, y)) (_doing, _repick) = (Doing.Moving, true);
            }
            if (_doing == Doing.Nothing)
            {
                if (_bench.PickAt(x, y, e.shiftKey)) _doing = Doing.Moving;
                Picked();
            }
            _bench.Begin();
            this.CapturePointer(e.pointerId);
            e.StopPropagation();
        }

        private void Move(PointerMoveEvent e)
        {
            if (!this.HasPointerCapture(e.pointerId) || _doing == Doing.Nothing) return;
            Vector2 at = e.localPosition;
            if (!_moved && (at - _down).magnitude < 4) return;
            _moved = true;
            var (x, y) = Sheet(at);
            var (x0, y0) = Sheet(_down);
            switch (_doing)
            {
                case Doing.Moving:
                    _bench.DragBy(x - x0, y - y0, e.shiftKey ? 0 : 7 / _scale);
                    break;
                case Doing.Stretching:
                    _bench.DragHandle(_handle.X, _handle.Y, x, y, e.shiftKey);
                    break;
                case Doing.Turning:
                    var (a, b) = (Math.Atan2(y0 - _pivot.Y, x0 - _pivot.X), Math.Atan2(y - _pivot.Y, x - _pivot.X));
                    _bench.DragTurn((b - a) * 180 / Math.PI, e.shiftKey ? 15 : 1);
                    break;
            }
            _changed("drag");
            Refresh();
        }

        private void Up(PointerUpEvent e)
        {
            if (!this.HasPointerCapture(e.pointerId)) return;
            this.ReleasePointer(e.pointerId);
            var (x, y) = Sheet(e.localPosition);
            if (!_moved && _repick)
            {
                _bench.PickAt(x, y, false);
                Picked();
            }
            else if (_moved) _picked(); // the sliders catch up
            _doing = Doing.Nothing;
            _changed("");
        }

        private void Picked()
        {
            _marks.MarkDirtyRepaint();
            _picked();
        }

        private void Key(KeyDownEvent e)
        {
            var far = e.shiftKey ? 5.0 : 0.5;
            switch (e.keyCode)
            {
                case KeyCode.LeftArrow: _bench.Nudge(-far, 0); break;
                case KeyCode.RightArrow: _bench.Nudge(far, 0); break;
                case KeyCode.UpArrow: _bench.Nudge(0, -far); break;
                case KeyCode.DownArrow: _bench.Nudge(0, far); break;
                case KeyCode.Delete:
                case KeyCode.Backspace:
                    _bench.Delete();
                    break;
                case KeyCode.D when e.actionKey: _bench.Duplicate(3); break;
                case KeyCode.G when e.actionKey: _bench.Group(); break;
                case KeyCode.LeftBracket: _bench.Raise(-1); break;
                case KeyCode.RightBracket: _bench.Raise(1); break;
                default: return;
            }
            e.StopPropagation();
            _changed(e.keyCode is KeyCode.LeftArrow or KeyCode.RightArrow or KeyCode.UpArrow or KeyCode.DownArrow ? "nudge" : "");
            Refresh();
            _picked();
        }

        private void Marks(MeshGenerationContext c)
        {
            var p = c.painter2D;
            void Frame(LayerBench.Frame f, Color colour, float width)
            {
                p.strokeColor = colour;
                p.lineWidth = width;
                p.BeginPath();
                p.MoveTo(On(f.At(-1, -1)));
                p.LineTo(On(f.At(1, -1)));
                p.LineTo(On(f.At(1, 1)));
                p.LineTo(On(f.At(-1, 1)));
                p.ClosePath();
                p.Stroke();
            }
            if (!(_bench.Box is LayerBench.Frame box)) return;
            var gold = new Color(0.98f, 0.75f, 0.14f);
            if (_bench.Picked.Count > 1)
                foreach (var l in _bench.Picked) Frame(LayerBench.Around(l), new Color(1, 1, 1, 0.45f), 1.5f);
            Frame(box, new Color(0, 0, 0, 0.6f), 4);
            Frame(box, gold, Held ? 5 : 2);
            void Dot(Vector2 at, bool round)
            {
                p.fillColor = Color.white;
                p.strokeColor = new Color(0.05f, 0.08f, 0.14f);
                p.lineWidth = 2;
                p.BeginPath();
                if (round) p.Arc(at, 9, 0, 360);
                else
                {
                    p.MoveTo(at + new Vector2(-7, -7));
                    p.LineTo(at + new Vector2(7, -7));
                    p.LineTo(at + new Vector2(7, 7));
                    p.LineTo(at + new Vector2(-7, 7));
                }
                p.ClosePath();
                p.Fill();
                p.Stroke();
            }
            p.strokeColor = gold;
            p.lineWidth = 2;
            p.BeginPath();
            p.MoveTo(On(box.At(0, -1)));
            p.LineTo(KnobAt(box));
            p.Stroke();
            Dot(KnobAt(box), true);
            foreach (var h in Handles)
                if (Usable(h)) Dot(On(box.At(h.X, h.Y)), false);
        }
    }
}
