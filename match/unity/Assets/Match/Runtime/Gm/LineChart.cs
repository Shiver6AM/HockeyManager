#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace HockeyGM.Game.Gm
{
    /// <summary>One line of a <see cref="LineChart"/>. What it's called is written where it ends.</summary>
    internal sealed class ChartLine
    {
        public string Name = "";
        /// <summary>A number for each step along the bottom; null where there's none.</summary>
        public IReadOnlyList<double?> At = Array.Empty<double?>();
        public Color Colour = Color.white;
        public bool Dashed;
        /// <summary>A column for each, up or down from nought, rather than a line.</summary>
        public bool Bars;
        public float Thick = 4;
    }

    /// <summary>Numbers over a season, as lines: a scale up the side, the first and last game along the bottom.</summary>
    internal sealed class LineChart : VisualElement
    {
        private const float Side = 62, End = 150, Foot = 34, Top = 12;
        private static readonly Color Grid = new Color32(0x2C, 0x32, 0x39, 255), Down = new Color32(0xF5, 0x90, 0x78, 255);

        private readonly IReadOnlyList<ChartLine> _lines;
        private readonly double _lo, _hi, _step;
        private readonly int _count;
        private readonly bool _down, _bars;
        private readonly List<(Label Label, double Value)> _scale = new List<(Label, double)>();
        private readonly List<(Label Label, ChartLine Line, double Value)> _ends = new List<(Label, ChartLine, double)>();
        private readonly Label _first, _last, _said;
        private readonly Func<double, string> _words;
        /// <summary>What each step along the bottom is called, for the numbers under the mouse: "Game 12".</summary>
        public Func<int, string>? Steps;
        private int _on = -1;

        /// <param name="down">The least is at the top: for places, where first is best.</param>
        public LineChart(IReadOnlyList<ChartLine> lines, double lo, double hi, double step, Func<double, string> words, string first, string last, bool down = false)
        {
            (_lines, _lo, _hi, _step, _down) = (lines, lo, hi, step, down);
            _count = Math.Max(2, lines.Count == 0 ? 0 : lines.Max(l => l.At.Count));
            (_words, _bars) = (words, lines.Any(l => l.Bars));
            AddToClassList("chart");
            for (var v = lo; v <= hi + step * 0.01; v += step) _scale.Add((this.Text(words(v), "chart-scale"), v));
            foreach (var l in lines)
                if (l.At.LastOrDefault(x => x != null) is double end)
                {
                    var said = this.Text(l.Name, "chart-end");
                    said.style.color = l.Colour;
                    _ends.Add((said, l, end));
                }
            (_first, _last) = (this.Text(first, "chart-foot"), this.Text(last, "chart-foot right"));
            RegisterCallback<GeometryChangedEvent>(_ => Lay());
            generateVisualContent += Paint;
            _said = this.Text("", "chart-note");
            RegisterCallback<PointerMoveEvent>(e => Point(e.localPosition));
            RegisterCallback<PointerLeaveEvent>(_ => Point(null));
        }

        private Rect Inside => new Rect(Side, Top, Mathf.Max(1, contentRect.width - Side - End), Mathf.Max(1, contentRect.height - Top - Foot));
        private float Y(double v)
        {
            var (r, k) = (Inside, (float)((v - _lo) / (_hi - _lo)));
            return _down ? r.yMin + k * r.height : r.yMax - k * r.height;
        }

        /// <summary>With the mouse on it, each line's number there.</summary>
        private void Point(Vector2? at)
        {
            var r = Inside;
            var on = at is { } m && m.x > r.xMin - 12 && m.x < r.xMax + 12 && m.y > r.yMin - 6 && m.y < r.yMax + 6 ? Mathf.Clamp(_bars ? Mathf.FloorToInt((m.x - r.xMin) / r.width * _count) : Mathf.RoundToInt((m.x - r.xMin) / r.width * (_count - 1)), 0, _count - 1) : -1;
            if (on == _on) return;
            _on = on;
            MarkDirtyRepaint();
            var said = on < 0 ? new List<string>() : _lines.Where(l => on < l.At.Count && l.At[on] != null && (!_bars || l.Bars)).Select(l => _lines.Count == 1 || _bars ? _words(l.At[on]!.Value) : $"{l.Name} {_words(l.At[on]!.Value)}").ToList();
            _said.EnableInClassList("there", said.Count > 0);
            if (said.Count == 0) return;
            _said.text = (Steps == null ? "" : Steps(on) + ": ") + string.Join(",  ", said);
            var right = X(on) > r.center.x;
            (_said.style.top, _said.style.left, _said.style.right) = (r.yMin, right ? StyleKeyword.Auto : X(on) + 10, right ? contentRect.width - X(on) + 10 : StyleKeyword.Auto);
        }

        /// <summary>(Columns are as wide as their share: the first and last keep inside.)</summary>
        private float X(int i) => _bars ? Inside.xMin + Inside.width * (i + 0.5f) / _count : Inside.xMin + Inside.width * i / (_count - 1);

        private void Lay()
        {
            var r = Inside;
            foreach (var (label, v) in _scale) (label.style.left, label.style.width, label.style.top) = (0, Side - 12, Y(v) - 14);
            // Names that would sit on each other are moved apart, in the order the lines end.
            var at = _ends.OrderBy(e => Y(e.Value)).ToList();
            var tops = at.Select(e => Y(e.Value)).ToList();
            for (var pass = 0; pass < 20; pass++)
                for (var i = 1; i < tops.Count; i++)
                    if (tops[i] - tops[i - 1] is var gap && gap < 26)
                    {
                        tops[i - 1] -= (26 - gap) / 2;
                        tops[i] += (26 - gap) / 2;
                    }
            for (var i = 0; i < at.Count; i++) (at[i].Label.style.left, at[i].Label.style.top) = (r.xMax + 10, tops[i] - 15);
            (_first.style.left, _first.style.top) = (r.xMin, r.yMax + 6);
            (_last.style.left, _last.style.width, _last.style.top) = (r.xMax - 160, 160, r.yMax + 6);
            MarkDirtyRepaint();
        }

        private void Paint(MeshGenerationContext c)
        {
            var (r, p) = (Inside, c.painter2D);
            (p.lineWidth, p.strokeColor) = (1, Grid);
            foreach (var (_, v) in _scale)
            {
                p.BeginPath();
                p.MoveTo(new Vector2(r.xMin, Y(v)));
                p.LineTo(new Vector2(r.xMax, Y(v)));
                p.Stroke();
            }
            if (_on >= 0)
            {
                (p.lineWidth, p.strokeColor) = (2, new Color32(0x6E, 0x77, 0x82, 255));
                p.BeginPath();
                p.MoveTo(new Vector2(X(_on), r.yMin));
                p.LineTo(new Vector2(X(_on), r.yMax));
                p.Stroke();
            }
            foreach (var l in _lines.Where(l => l.Bars))
            {
                var wide = Mathf.Max(2, r.width / _count * 0.7f);
                for (var i = 0; i < l.At.Count; i++)
                    if (l.At[i] is double v && v != 0)
                    {
                        var (from, to) = (Y(Math.Max(_lo, Math.Min(_hi, 0))), Y(Math.Max(_lo, Math.Min(_hi, v))));
                        p.fillColor = v < 0 ? Down : l.Colour;
                        p.BeginPath();
                        p.MoveTo(new Vector2(X(i) - wide / 2, from));
                        p.LineTo(new Vector2(X(i) - wide / 2, to));
                        p.LineTo(new Vector2(X(i) + wide / 2, to));
                        p.LineTo(new Vector2(X(i) + wide / 2, from));
                        p.ClosePath();
                        p.Fill();
                    }
            }
            foreach (var l in _lines.Where(l => !l.Bars))
            {
                (p.lineWidth, p.strokeColor, p.lineJoin, p.lineCap) = (l.Thick, l.Colour, LineJoin.Round, l.Dashed ? LineCap.Butt : LineCap.Round);
                Vector2? was = null;
                float gone = 0;
                for (var i = 0; i < l.At.Count; i++)
                {
                    if (l.At[i] is not double v)
                    {
                        was = null;
                        continue;
                    }
                    var to = new Vector2(X(i), Y(Math.Max(_lo, Math.Min(_hi, v))));
                    if (was is { } from) Stroke(p, from, to, l.Dashed, ref gone);
                    was = to;
                }
            }
        }

        /// <summary>From one point to the next. Dashes go on from where the last piece left off.</summary>
        private static void Stroke(Painter2D p, Vector2 from, Vector2 to, bool dashed, ref float gone)
        {
            const float dash = 9, gap = 7;
            var length = Vector2.Distance(from, to);
            for (float at = 0; at < length;)
            {
                var k = gone % (dash + gap);
                var end = dashed ? Mathf.Min(length, at + (k < dash ? dash - k : dash + gap - k)) : length;
                if (!dashed || k < dash)
                {
                    p.BeginPath();
                    p.MoveTo(Vector2.Lerp(from, to, at / length));
                    p.LineTo(Vector2.Lerp(from, to, end / length));
                    p.Stroke();
                }
                gone += Mathf.Max(0.01f, end - at);
                at = Mathf.Max(end, at + 0.01f);
            }
        }
    }
}
