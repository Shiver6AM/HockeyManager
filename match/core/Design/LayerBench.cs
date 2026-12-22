using System;
using System.Collections.Generic;
using System.Linq;
using HockeyGM.Match.Contract;

namespace HockeyGM.Match.Design
{
    /// <summary>
    /// Working on a list of layers the way an emblem editor does: pick, move, stretch, turn, flip, copy, reorder and group.
    /// It changes the list it's given. A drag starts with <see cref="Begin"/>, and each step of it works from there, so
    /// snapping and rounding never add up.
    /// </summary>
    public sealed class LayerBench
    {
        public readonly List<DesignLayer> Layers;
        /// <summary>The line layers are mirrored in: 50 for a logo, 0 for a jersey.</summary>
        public readonly double Axis;
        public readonly int Max;
        private readonly string? _on;
        private readonly HashSet<DesignLayer> _picked = new HashSet<DesignLayer>();
        private readonly Dictionary<DesignLayer, DesignLayer> _start = new Dictionary<DesignLayer, DesignLayer>();
        private Frame _from;

        /// <param name="on">Only the layers on this part of a jersey, or null for all.</param>
        public LayerBench(List<DesignLayer> layers, double axis, int max, string? on = null) => (Layers, Axis, Max, _on) = (layers, axis, max, on);

        /// <summary>A box round what's picked, turned R degrees.</summary>
        public readonly struct Frame
        {
            public readonly double X, Y, W, H, R;
            public Frame(double x, double y, double w, double h, double r) => (X, Y, W, H, R) = (x, y, w, h, r);

            /// <summary>A point of the box: (-1, -1) is its top left corner, (0, 0) its middle.</summary>
            public (double X, double Y) At(double sx, double sy)
            {
                var (x, y) = Affine.Turn(R).Map(sx * W / 2, sy * H / 2);
                return (X + x, Y + y);
            }

            /// <summary>A point as the box sees it, from its middle.</summary>
            public (double X, double Y) Local(double x, double y) => Affine.Turn(-R).Map(x - X, y - Y);

            public bool Holds(double x, double y)
            {
                var (a, b) = Local(x, y);
                return Math.Abs(a) <= W / 2 && Math.Abs(b) <= H / 2;
            }
        }

        private bool Here(DesignLayer l) => _on == null || (l.On ?? "front") == _on;

        /// <summary>The layers here, bottom first.</summary>
        public IEnumerable<DesignLayer> Shown => Layers.Where(Here);
        public IReadOnlyCollection<DesignLayer> Picked => _picked;
        public bool Has(DesignLayer l) => _picked.Contains(l);
        public DesignLayer? One => _picked.Count == 1 ? _picked.First() : null;
        public bool Full => Layers.Count >= Max;

        // ---------------------------------------------------------------- picking

        public void Clear() => _picked.Clear();

        /// <summary>Pick a layer and the rest of its group.</summary>
        public void Pick(DesignLayer l, bool add)
        {
            var with = l.Group is int g ? Shown.Where(o => o.Group == g).ToList() : new List<DesignLayer> { l };
            var had = _picked.Contains(l);
            if (!add) _picked.Clear();
            foreach (var o in with)
                if (add && had) _picked.Remove(o);
                else _picked.Add(o);
        }

        public static Frame Around(DesignLayer l) => new Frame(l.X, l.Y, l.W, l.H, l.R ?? 0);

        /// <summary>Pick the top layer at a point; at the same point again, the next one down. False if there's nothing.</summary>
        public bool PickAt(double x, double y, bool add)
        {
            var under = Shown.Reverse().Where(l => Around(l).Holds(x, y) || (l.Mirror == true && Around(l).Holds(2 * Axis - x, y))).ToList();
            if (under.Count == 0)
            {
                if (!add) Clear();
                return false;
            }
            var now = add ? -1 : under.FindLastIndex(_picked.Contains);
            Pick(under[(now + 1) % under.Count], add);
            return true;
        }

        /// <summary>The box round what's picked, or null.</summary>
        public Frame? Box
        {
            get
            {
                if (_picked.Count == 0) return null;
                if (One is DesignLayer l) return Around(l);
                var corners = _picked.Select(Around).SelectMany(f => new[] { f.At(-1, -1), f.At(1, -1), f.At(1, 1), f.At(-1, 1) }).ToList();
                double x0 = corners.Min(c => c.X), x1 = corners.Max(c => c.X), y0 = corners.Min(c => c.Y), y1 = corners.Max(c => c.Y);
                return new Frame((x0 + x1) / 2, (y0 + y1) / 2, x1 - x0, y1 - y0, 0);
            }
        }

        // ---------------------------------------------------------------- dragging

        public void Begin()
        {
            _start.Clear();
            foreach (var l in _picked) _start[l] = Copy(l);
            _from = Box ?? default;
        }

        private static double Tidy(double v, double lo, double hi) => Math.Max(lo, Math.Min(hi, Math.Round(v, 2)));
        private static double Turned(double r) => Tidy(r - 360 * Math.Floor((r + 180) / 360), -180, 180);

        private static void Put(DesignLayer l, double x, double y, double w, double h) =>
            (l.X, l.Y, l.W, l.H) = (Tidy(x, -200, 300), Tidy(y, -200, 300), Tidy(w, 0.5, 400), Tidy(h, 0.5, 400));

        /// <param name="snap">Come to rest on the middle line when this close to it.</param>
        public void DragBy(double dx, double dy, double snap = 0)
        {
            if (Math.Abs(_from.X + dx - Axis) < snap) dx = Axis - _from.X;
            foreach (var (l, s) in _start) Put(l, s.X + dx, s.Y + dy, s.W, s.H);
        }

        /// <summary>Drag a corner (sx and sy both 1 or -1) or a side (one of them 0) to a point; the opposite one stays put.</summary>
        /// <param name="free">A corner stretches instead of keeping the shape. More than one layer always keeps it.</param>
        public void DragHandle(int sx, int sy, double x, double y, bool free)
        {
            var (px, py) = _from.Local(x, y);
            double w = Math.Max(0.5, sx * px + _from.W / 2), h = Math.Max(0.5, sy * py + _from.H / 2);
            var even = _start.Count > 1 || (sx != 0 && sy != 0 && !free);
            var k = Math.Max(sx == 0 ? 0 : w / _from.W, sy == 0 ? 0 : h / _from.H);
            if (even) (w, h) = (_from.W * k, _from.H * k);
            else (w, h) = (sx == 0 ? _from.W : w, sy == 0 ? _from.H : h);
            if (_start.Count == 1)
            {
                var (l, s) = (_start.Keys.First(), _start.Values.First());
                var (cx, cy) = _from.At(sx * (w - _from.W) / _from.W, sy * (h - _from.H) / _from.H);
                Put(l, cx, cy, w, h);
                if (even) Thicken(l, s, k);
                return;
            }
            var (ax, ay) = _from.At(-sx, -sy);
            foreach (var (l, s) in _start)
            {
                Put(l, ax + (s.X - ax) * k, ay + (s.Y - ay) * k, s.W * k, s.H * k);
                Thicken(l, s, k);
            }
        }

        private static void Thicken(DesignLayer l, DesignLayer s, double k)
        {
            if (l.Line != null && s.Line != null) l.Line.Width = Tidy(s.Line.Width * k, 0, 20);
        }

        /// <summary>Turn what's picked round its middle.</summary>
        /// <param name="step">Whole steps of this many degrees; 0 for any angle.</param>
        public void DragTurn(double degrees, double step = 0)
        {
            if (step > 0) degrees = _start.Count == 1 ? Math.Round((_from.R + degrees) / step) * step - _from.R : Math.Round(degrees / step) * step;
            var turn = Affine.Turn(degrees);
            foreach (var (l, s) in _start)
            {
                var (x, y) = turn.Map(s.X - _from.X, s.Y - _from.Y);
                Put(l, _from.X + x, _from.Y + y, s.W, s.H);
                var r = Turned((s.R ?? 0) + degrees);
                l.R = r == 0 ? (double?)null : r;
            }
        }

        // ---------------------------------------------------------------- everything else

        public void Nudge(double dx, double dy)
        {
            Begin();
            DragBy(dx, dy);
        }

        /// <summary>Left for right, or top for bottom.</summary>
        public void Flip(bool across)
        {
            if (!(Box is Frame b)) return;
            var one = _picked.Count == 1;
            foreach (var l in _picked)
            {
                if (across) l.FlipX = l.FlipX == true ? (bool?)null : true;
                else l.FlipY = l.FlipY == true ? (bool?)null : true;
                if (l.Fill.Kind == "linear") l.Fill.Angle = Turned(across ? 180 - (l.Fill.Angle ?? 0) : -(l.Fill.Angle ?? 0));
                if (one) continue;
                if (across) l.X = Tidy(2 * b.X - l.X, -200, 300);
                else l.Y = Tidy(2 * b.Y - l.Y, -200, 300);
                if (l.R is double r) l.R = Turned(-r);
            }
        }

        /// <summary>Put a layer on top and pick it. False if there's no room.</summary>
        public bool Add(DesignLayer l)
        {
            if (Full) return false;
            if (_on != null) l.On = _on;
            Layers.Add(l);
            _picked.Clear();
            _picked.Add(l);
            return true;
        }

        public static DesignLayer Copy(DesignLayer l) => ContractJson.Read<DesignLayer>(ContractJson.WriteAny(l));

        /// <summary>A copy on top, a little to the side. A copied group is a group of its own.</summary>
        public bool Duplicate(double shift)
        {
            var from = Shown.Where(Has).ToList();
            if (from.Count == 0 || Layers.Count + from.Count > Max) return false;
            var groups = new Dictionary<int, int>();
            _picked.Clear();
            foreach (var l in from)
            {
                var c = Copy(l);
                Put(c, c.X + shift, c.Y + shift, c.W, c.H);
                if (c.Group is int g)
                {
                    if (!groups.ContainsKey(g)) groups[g] = NewGroup();
                    c.Group = groups[g];
                }
                Layers.Add(c);
                _picked.Add(c);
            }
            return true;
        }

        public void Delete()
        {
            Layers.RemoveAll(_picked.Contains);
            _picked.Clear();
        }

        private int NewGroup()
        {
            var g = 1;
            while (Layers.Any(l => l.Group == g)) g++;
            return g;
        }

        public bool Grouped => _picked.Any(l => l.Group != null);

        /// <summary>Make what's picked one group, which moves and is picked together.</summary>
        public void Group()
        {
            if (_picked.Count < 2) return;
            foreach (var l in _picked) l.Group = null;
            var g = NewGroup();
            foreach (var l in _picked) l.Group = g;
        }

        public void Ungroup()
        {
            foreach (var l in _picked) l.Group = null;
        }

        /// <summary>One place up (1) or down (-1) among the layers here.</summary>
        public void Raise(int by)
        {
            var at = Enumerable.Range(0, Layers.Count).Where(i => Here(Layers[i])).ToList();
            if (by > 0) at.Reverse();
            for (var i = 1; i < at.Count; i++)
                if (Has(Layers[at[i]]) && !Has(Layers[at[i - 1]]))
                    (Layers[at[i]], Layers[at[i - 1]]) = (Layers[at[i - 1]], Layers[at[i]]);
        }
    }
}
