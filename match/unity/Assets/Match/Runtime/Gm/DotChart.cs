#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using HockeyGM.Game;
using UnityEngine;
using UnityEngine.UIElements;

namespace HockeyGM.Game.Gm
{
    /// <summary>Teams as dots, by two numbers, with a line where the two are the same. Each has its name beside it, on whichever side there's room.</summary>
    internal sealed class DotChart : VisualElement
    {
        public sealed class Dot
        {
            public string Name = "";
            public double X, Y;
            public bool Lit;
        }

        private const float Side = 58, Foot = 62, Top = 34, End = 24;
        private static readonly Color Grid = new Color32(0x2C, 0x32, 0x39, 255), Mark = new Color32(0xED, 0xEF, 0xF2, 255), Lit = new Color32(0xF0, 0xDC, 0x64, 255), Even = new Color32(0x6E, 0x77, 0x82, 255);

        private readonly IReadOnlyList<Dot> _dots;
        private readonly double _lo, _hi, _step;
        private readonly List<(Label Label, double At, bool Up)> _scale = new List<(Label, double, bool)>();
        private readonly List<Label> _names = new List<Label>();
        private readonly Label _across, _up, _said;
        private readonly string _xs, _ys;

        public DotChart(IReadOnlyList<Dot> dots, string across, string up)
        {
            _dots = dots.OrderBy(d => d.Lit ? 1 : 0).ToList();
            var (lo, hi) = (dots.Min(d => Math.Min(d.X, d.Y)), dots.Max(d => Math.Max(d.X, d.Y)));
            _step = new[] { 1.0, 2, 5, 10, 20, 25, 50, 100 }.First(s => (hi - lo) / s <= 7 || s == 100);
            (_lo, _hi) = (Math.Floor(lo / _step) * _step, Math.Ceiling((hi + _step * 0.2) / _step) * _step);
            AddToClassList("chart");
            for (var v = _lo; v <= _hi + _step * 0.01; v += _step)
            {
                _scale.Add((this.Text(Words.N(v), "chart-scale"), v, true));
                _scale.Add((this.Text(Words.N(v), "chart-foot middle"), v, false));
            }
            (_across, _up) = (this.Text(across, "chart-foot right"), this.Text(up, "chart-foot"));
            foreach (var d in _dots)
            {
                var name = this.Text(d.Name, "dot-name" + (d.Lit ? " lit" : ""));
                _names.Add(name);
            }
            RegisterCallback<GeometryChangedEvent>(_ => Lay());
            generateVisualContent += Paint;
            (_xs, _ys) = (across, up);
            _said = this.Text("", "chart-note");
            RegisterCallback<PointerMoveEvent>(e => Point(e.localPosition));
            RegisterCallback<PointerLeaveEvent>(_ => Point(null));
        }

        private Rect Inside => new Rect(Side, Top, Mathf.Max(1, contentRect.width - Side - End), Mathf.Max(1, contentRect.height - Top - Foot));
        private float X(double v) => Inside.xMin + Inside.width * (float)((v - _lo) / (_hi - _lo));
        private float Y(double v) => Inside.yMax - Inside.height * (float)((v - _lo) / (_hi - _lo));

        /// <summary>With the mouse on a team, its two numbers.</summary>
        private void Point(Vector2? at)
        {
            var on = at is { } m ? _dots.OrderBy(d => Vector2.Distance(m, new Vector2(X(d.X), Y(d.Y)))).FirstOrDefault(d => Vector2.Distance(m, new Vector2(X(d.X), Y(d.Y))) < 18) : null;
            _said.EnableInClassList("there", on != null);
            if (on == null) return;
            _said.text = $"{on.Name}: {_xs.ToLowerInvariant()} {Words.N(on.X)}, {_ys.ToLowerInvariant()} {Words.N(on.Y)}";
            var right = X(on.X) > Inside.center.x;
            (_said.style.top, _said.style.left, _said.style.right) = (Mathf.Max(0, Y(on.Y) - 46), right ? StyleKeyword.Auto : X(on.X) + 12, right ? contentRect.width - X(on.X) + 12 : StyleKeyword.Auto);
        }

        private void Lay()
        {
            var r = Inside;
            foreach (var (label, v, up) in _scale)
                if (up) (label.style.left, label.style.width, label.style.top) = (0, Side - 12, Y(v) - 14);
                else (label.style.left, label.style.width, label.style.top) = (X(v) - 40, 80, r.yMax + 4);
            (_across.style.left, _across.style.width, _across.style.top) = (r.xMax - 240, 240, r.yMax + 30);
            (_up.style.left, _up.style.top) = (0, 0);

            // Each name goes where it covers the least of the others: first those with somebody close by.
            var spots = _dots.Select(d => new Rect(X(d.X) - 8, Y(d.Y) - 8, 16, 16)).ToList();
            var taken = new List<Rect>(spots);
            float Near(int i) => _dots.Select((_, j) => j == i ? 9999 : Vector2.Distance(spots[i].center, spots[j].center)).DefaultIfEmpty(9999).Min();
            foreach (var i in Enumerable.Range(0, _dots.Count).OrderBy(i => _dots[i].Lit ? -1 : Near(i)))
            {
                var (c, w, h) = (spots[i].center, 13f * _dots[i].Name.Length + 4, 26f);
                Rect? best = null;
                var least = float.MaxValue;
                foreach (var to in new[] { new Vector2(13, -h / 2), new Vector2(-13 - w, -h / 2), new Vector2(-w / 2, -h - 8), new Vector2(-w / 2, 9), new Vector2(8, -h - 4), new Vector2(8, 4), new Vector2(-8 - w, -h - 4), new Vector2(-8 - w, 4) })
                {
                    var at = new Rect(c.x + to.x, c.y + to.y, w, h);
                    float covers = 0;
                    foreach (var t in taken)
                        if (t != spots[i] && at.Overlaps(t)) covers += (Mathf.Min(at.xMax, t.xMax) - Mathf.Max(at.xMin, t.xMin)) * (Mathf.Min(at.yMax, t.yMax) - Mathf.Max(at.yMin, t.yMin));
                    if (at.xMin < r.xMin || at.xMax > contentRect.width || at.yMin < 0 || at.yMax > r.yMax) covers += 400;
                    if (covers >= least) continue;
                    (best, least) = (at, covers);
                }
                taken.Add(best!.Value);
                (_names[i].style.left, _names[i].style.top, _names[i].style.width) = (best.Value.x, best.Value.y, w);
            }
            MarkDirtyRepaint();
        }

        private void Paint(MeshGenerationContext c)
        {
            var (r, p) = (Inside, c.painter2D);
            void Line(Vector2 a, Vector2 b)
            {
                p.BeginPath();
                p.MoveTo(a);
                p.LineTo(b);
                p.Stroke();
            }
            (p.lineWidth, p.strokeColor) = (1, Grid);
            foreach (var (_, v, up) in _scale)
                if (up) Line(new Vector2(r.xMin, Y(v)), new Vector2(r.xMax, Y(v)));
                else Line(new Vector2(X(v), r.yMin), new Vector2(X(v), r.yMax));
            (p.lineWidth, p.strokeColor) = (2, Even);
            var (from, to) = (new Vector2(X(_lo), Y(_lo)), new Vector2(X(_hi), Y(_hi)));
            var n = Mathf.Max(1, Mathf.RoundToInt(Vector2.Distance(from, to) / 16));
            for (var i = 0; i < n; i++) Line(Vector2.Lerp(from, to, (float)i / n), Vector2.Lerp(from, to, (i + 0.55f) / n));
            foreach (var d in _dots)
            {
                p.fillColor = d.Lit ? Lit : Mark;
                p.BeginPath();
                p.Arc(new Vector2(X(d.X), Y(d.Y)), d.Lit ? 9 : 6, 0, 360);
                p.Fill();
            }
        }
    }
}
