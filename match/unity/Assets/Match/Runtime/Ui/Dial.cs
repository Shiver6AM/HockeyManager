#nullable enable
using System;
using HockeyGM.Match.View;
using UnityEngine;
using UnityEngine.UIElements;

namespace HockeyGM.Game
{
    /// <summary>
    /// A number to set, on a line of its own: its name, how far along it is, and what it says. With a gamepad left and right move
    /// it, faster the longer it's held; with a mouse it's dragged, or pressed where it should be.
    /// </summary>
    public sealed class Dial : Button
    {
        private readonly Func<double, string> _words;
        private readonly Action<double> _set;
        private readonly VisualElement _track, _fill, _knob;
        private readonly Label _number;
        private readonly double _lo, _hi, _step;
        private int _run;
        private float _last;

        public double Value { get; private set; }
        /// <summary>It's being dragged.</summary>
        public bool Held { get; private set; }

        /// <param name="middle">The bar grows from here (0 for something that goes both ways).</param>
        public Dial(string label, double lo, double hi, double now, double step, Action<double> set, Func<double, string>? words = null)
        {
            (_lo, _hi, _step, _set, _words) = (lo, hi, step, set, words ?? (v => v.ToString("0")));
            name = label;
            AddToClassList("dial");
            this.Text(label, "dial-label");
            _track = this.Box("dial-track");
            _track.pickingMode = PickingMode.Position;
            var rail = _track.Box("dial-rail");
            _fill = rail.Box("dial-fill");
            _knob = rail.Box("dial-knob");
            _number = this.Text("", "dial-number");
            Say(now);
            RegisterCallback<NavigationMoveEvent>(e =>
            {
                var by = e.direction switch { NavigationMoveEvent.Direction.Left => -1, NavigationMoveEvent.Direction.Right => 1, _ => 0 };
                if (by == 0) return;
                e.StopPropagation();
                focusController?.IgnoreEvent(e);
                _run = Time.unscaledTime - _last < 0.25f ? _run + 1 : 0;
                _last = Time.unscaledTime;
                To(Value + by * _step * (_run > 12 ? Math.Max(5, Math.Round((_hi - _lo) / _step / 40)) : _run > 4 ? 2 : 1));
            });
            _track.RegisterCallback<PointerDownEvent>(e =>
            {
                e.StopPropagation();
                Held = true;
                _track.CapturePointer(e.pointerId);
                Drag(e.localPosition.x);
            });
            _track.RegisterCallback<PointerMoveEvent>(e =>
            {
                if (Held) Drag(e.localPosition.x);
            });
            _track.RegisterCallback<PointerUpEvent>(e =>
            {
                e.StopPropagation();
                Held = false;
                _track.ReleasePointer(e.pointerId);
            });
            _track.RegisterCallback<PointerCaptureOutEvent>(_ => Held = false);
        }

        private void Drag(float x)
        {
            var w = _track.layout.width;
            if (w > 0) To(_lo + (_hi - _lo) * Mathf.Clamp01(x / w));
        }

        private void To(double v)
        {
            v = Math.Round(Math.Max(_lo, Math.Min(_hi, v)) / _step) * _step;
            if (Math.Abs(v - Value) < _step * 0.01) return;
            Say(v);
            _set(v);
        }

        /// <summary>Show this, without setting anything.</summary>
        public void Say(double v)
        {
            Value = v;
            _number.text = _words(v);
            var from = _lo < 0 && _hi > 0 ? (float)(-_lo / (_hi - _lo)) : 0;
            var at = Mathf.Clamp01((float)((v - _lo) / (_hi - _lo)));
            _fill.style.left = Length.Percent(100 * Mathf.Min(from, at));
            _fill.style.width = Length.Percent(100 * Mathf.Abs(at - from));
            _knob.style.left = Length.Percent(100 * at);
        }
    }
}
