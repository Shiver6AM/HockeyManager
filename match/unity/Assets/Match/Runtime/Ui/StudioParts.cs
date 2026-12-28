#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using HockeyGM.Match.Contract;
using HockeyGM.Match.Design;
using UnityEngine;
using UnityEngine.UIElements;

namespace HockeyGM.Game
{
    /// <summary>The team editor's controls: colours and fills, sliders, grids of little pictures.</summary>
    public sealed partial class Studio
    {
        private static readonly Dictionary<string, Texture2D> Thumbs = new Dictionary<string, Texture2D>();
        private static readonly string[] Gray = { "#3b6fd4", "#f2c14e", "#ffffff", "#0b1220" };

        // ---------------------------------------------------------------- little pictures

        /// <summary>A picture of part of a drawing (x, y, across), painted once.</summary>
        private static Texture2D Thumb(string key, Func<Drawing> draw, double x = 0, double y = 0, double across = 100, int size = 76)
        {
            if (Thumbs.TryGetValue(key, out var t) && t != null) return t;
            if (Thumbs.Count > 1200)
            {
                foreach (var old in Thumbs.Values) UnityEngine.Object.Destroy(old);
                Thumbs.Clear();
            }
            var d = draw();
            var r = new Raster(size, size);
            var k = size / across;
            r.Draw(d, -x * k, -y * k, d.W * k, d.H * k, size);
            t = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = key, wrapMode = TextureWrapMode.Clamp };
            t.SetPixelData(Designs.Flip(r), 0);
            t.Apply(false);
            return Thumbs[key] = t;
        }

        private static Drawing Sheet(DesignLayer l, IReadOnlyList<string> palette) => new Artist(Designs.Parts, palette).Logo(new[] { l });

        /// <summary>A layer as wide and tall as it wants to be, inside a box of this size.</summary>
        private static DesignLayer Fitted(string shape, double x, double y, double size, string? text = null, string? font = null)
        {
            var ratio = 1.0;
            if (shape == "text") ratio = new Artist(Designs.Parts, Gray).Words(text ?? "", font ?? "oswald", 0).Ratio;
            else if (Designs.Parts.Shapes.TryGetValue(shape, out var s)) ratio = s.Ratio;
            else if (Picture.Names(shape) && Pictures.Get(shape.Substring(Picture.Prefix.Length)) is { } picture) ratio = (double)picture.W / picture.H;
            return new DesignLayer
            {
                Shape = shape, Text = text, Font = font, X = x, Y = y, W = Math.Round(ratio >= 1 ? size : size * ratio, 2), H = Math.Round(ratio >= 1 ? size / ratio : size, 2),
                Fill = shape.StartsWith("mark.", StringComparison.Ordinal) ? new DesignFill { A = "0", B = "1" } : DesignFill.Solid("1"),
            };
        }

        private static Texture2D ShapeThumb(string id)
        {
            var l = Fitted(id, 50, 50, 84);
            if (!id.StartsWith("mark.", StringComparison.Ordinal)) l.Fill = DesignFill.Solid("#d5deeb");
            return Thumb(id, () => Sheet(l, Gray));
        }

        /// <summary>A grid of choices, each with a picture.</summary>
        private void Grid(VisualElement p, IEnumerable<(string Id, string Name, Texture2D? Picture)> choices, string? now, Action<string> set, string classes = "")
        {
            var grid = p.Box("grid " + classes);
            foreach (var (id, name, picture) in choices)
            {
                var b = grid.Press("", () => set(id), "tile");
                b.name = name;
                b.tooltip = name;
                b.EnableInClassList("on", id == now);
                if (picture != null) b.Box("tile-picture").style.backgroundImage = Background.FromTexture2D(picture);
                b.Text(name, "tile-name");
            }
        }

        // ---------------------------------------------------------------- controls

        private static void Section(VisualElement p, string text) => p.Text(text.ToUpperInvariant(), "section");

        /// <summary>A slider whose number something else can change: with <see cref="Follow"/> it moves to show that.</summary>
        private sealed class Slid
        {
            public Func<double>? Follow;
            public Action<double> Show = null!;
            public bool Held;
        }

        private readonly List<Slid> _slides = new List<Slid>();

        private Slid Slide(VisualElement p, string label, double lo, double hi, double now, Action<double> set, int digits = 0, string unit = "")
        {
            var format = "F" + digits;
            var slid = new Slid();
            var dial = Ui.Add(p, new Dial(label, lo, hi, now, Math.Pow(10, -digits), v =>
            {
                slid.Held = true;
                set(v);
                Changed(label);
                slid.Held = false;
            }, v => v.ToString(format, CultureInfo.InvariantCulture) + unit));
            slid.Show = dial.Say;
            _slides.Add(slid);
            return slid;
        }

        private void Choice(VisualElement p, string label, string[] ids, string[] names, string now, Action<string> set)
        {
            var row = p.Box("choice");
            row.Text(label, "slide-label");
            var group = row.Box("segments tight");
            for (var i = 0; i < ids.Length; i++)
            {
                var id = ids[i];
                group.Press(names[i], () =>
                {
                    set(id);
                    Changed("");
                    DrawSide();
                }, "segment").EnableInClassList("on", id == now);
                group[group.childCount - 1].name = $"{label} {names[i]}";
            }
        }

        private void Switch(VisualElement p, string label, bool now, Action<bool> set) => Choice(p, label, new[] { "y", "n" }, new[] { "On", "Off" }, now ? "y" : "n", v => set(v == "y"));

        private Color Real(string c) => Shapes.Parse(_artist.Colour(c), Color.gray);

        /// <summary>One colour: one of the team's, or any other.</summary>
        private void Colour(VisualElement p, string label, Func<string> get, Action<string> set)
        {
            var row = p.Box("choice");
            row.Text(label, "slide-label");
            var chips = row.Box("swatches");
            var now = get();
            for (var i = 0; i < _design.Palette.Count; i++)
            {
                var c = i.ToString();
                var b = chips.Press("", () =>
                {
                    set(c);
                    Changed("");
                    DrawSide();
                }, "swatch");
                b.name = $"{label} {c}";
                b.style.backgroundColor = Real(c);
                b.EnableInClassList("on", now == c);
            }
            var own = now.Length > 1;
            var other = chips.Press(own ? "" : "...", () => { }, "swatch text");
            other.name = $"{label} other";
            other.EnableInClassList("on", own);
            if (own) other.style.backgroundColor = Real(now);
            other.clicked += () => Mix(other, () => _artist.Colour(get()), c =>
            {
                set(c);
                other.text = "";
                other.style.backgroundColor = Shapes.Parse(c, Color.gray);
                Changed(label);
            });
        }

        /// <summary>A fill: one colour or two running into each other, each as see-through as you like.</summary>
        private void Fill(VisualElement p, string label, Func<DesignFill> get, Action<DesignFill> set, bool none = false)
        {
            var f = get();
            var kinds = none ? new[] { "solid", "linear", "radial", "none" } : new[] { "solid", "linear", "radial" };
            Choice(p, label, kinds, new[] { "Solid", "Fade", "Glow", "None" }, f.Kind, k =>
            {
                f.Kind = k;
                if (k == "linear" || k == "radial")
                {
                    f.B ??= f.A == "1" ? "0" : "1";
                    if (k == "linear") f.Angle ??= 90;
                }
                else (f.B, f.Angle, f.BOpacity) = (null, null, null);
                set(f);
            });
            if (f.Kind == "none") return;
            var two = f.Kind != "solid";
            Colour(p, two ? "From" : "Colour", () => f.A, c =>
            {
                f.A = c;
                set(f);
            });
            Slide(p, two ? "From, opacity" : "Opacity", 0, 100, (f.AOpacity ?? 1) * 100, v => f.AOpacity = v >= 100 ? (double?)null : v / 100, 0, "%");
            if (!two) return;
            Colour(p, "To", () => f.B ?? f.A, c =>
            {
                f.B = c;
                set(f);
            });
            Slide(p, "To, opacity", 0, 100, (f.BOpacity ?? 1) * 100, v => f.BOpacity = v >= 100 ? (double?)null : v / 100, 0, "%");
            if (f.Kind == "linear") Slide(p, "Direction", -180, 180, f.Angle ?? 0, v => f.Angle = v, 0, "°");
        }

        private void Outline(VisualElement p, string label, Func<DesignLine?> get, Action<DesignLine?> set, double most, double usual)
        {
            var l = get();
            Switch(p, label, l != null, on => set(on ? new DesignLine { Color = "3", Width = usual } : null));
            if (l == null) return;
            Colour(p, "Line", () => l.Color, c => l.Color = c);
            Slide(p, "Width", 0.1, most, l.Width, v => l.Width = v, 1);
        }

        private void Fonts(VisualElement p, string now, string sample, Action<string> set)
        {
            Grid(p, Designs.Parts.Fonts.Select(f => (f.Key, f.Value.Name, (Texture2D?)Thumb($"font {f.Key} {sample}", () =>
            {
                var l = Fitted("text", 50, 50, 80, sample, f.Key);
                l.Fill = DesignFill.Solid("#d5deeb");
                return Sheet(l, Gray);
            }))), now, f =>
            {
                set(f);
                Changed("");
                DrawSide();
            });
        }

        // ---------------------------------------------------------------- the colour mixer

        private const int Square = 260;
        private Texture2D? _square, _rainbow;

        private void CloseMixer()
        {
            _mixer.Clear();
            _mixer.RemoveFromClassList("schemes");
            _mixer.RemoveFromClassList("mine");
            _mixer.Show(false);
        }

        /// <summary>Any colour at all: how strong and how light on the square, which one on the bar, or its code.</summary>
        private void Mix(VisualElement from, Func<string> get, Action<string> set)
        {
            var again = _mixer.userData == from && _mixer.childCount > 0;
            CloseMixer();
            _mixer.userData = from;
            if (again) return;
            _opener = from.name;
            _mixer.Show(true);
            Color.RGBToHSV(Shapes.Parse(get(), Color.gray), out var h, out var s, out var v);
            var area = _mixer.Box("mix-square");
            var dot = area.Box("mix-dot");
            var bar = _mixer.Box("mix-bar");
            var pin = bar.Box("mix-pin");
            var turns = _mixer.Box("mix-dials");
            var foot = _mixer.Box("mix-foot");
            var chip = foot.Box("mix-chip");
            var code = foot.Add(new TextField { maxLength = 7, isDelayed = true, name = "colour code" }, "mix-code");
            foot.Press("OK", () => Escape(), "small-button");
            area.pickingMode = bar.pickingMode = PickingMode.Position;
            if (_rainbow == null)
            {
                _rainbow = new Texture2D(64, 1, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
                _rainbow.SetPixels(Enumerable.Range(0, 64).Select(i => Color.HSVToRGB(i / 63f, 1, 1)).ToArray());
                _rainbow.Apply();
            }
            _square ??= new Texture2D(32, 32, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            bar.style.backgroundImage = Background.FromTexture2D(_rainbow);
            // The same three by number, for whoever has no pointer.
            Dial Turn(string name, float now, Action<float> to) => Ui.Add(turns, new Dial(name, 0, 100, Math.Round(now * 100), 1, v =>
            {
                to((float)v / 100);
                Set();
            }));
            Dial hue = null!, strong = null!, light = null!;
            (hue, strong, light) = (Turn("Hue", h, x => h = x), Turn("Strength", s, x => s = x), Turn("Light", v, x => v = x));
            void Show()
            {
                hue.Say(Math.Round(h * 100));
                strong.Say(Math.Round(s * 100));
                light.Say(Math.Round(v * 100));
                var px = new Color[32 * 32];
                for (var i = 0; i < px.Length; i++) px[i] = Color.HSVToRGB(h, i % 32 / 31f, i / 32 / 31f);
                _square!.SetPixels(px);
                _square.Apply();
                area.style.backgroundImage = Background.FromTexture2D(_square);
                area.MarkDirtyRepaint();
                (dot.style.left, dot.style.top, pin.style.left) = (s * Square, (1 - v) * Square, h * Square);
                var c = Color.HSVToRGB(h, s, v);
                chip.style.backgroundColor = c;
                code.SetValueWithoutNotify("#" + ColorUtility.ToHtmlStringRGB(c).ToLowerInvariant());
            }
            void Set()
            {
                Show();
                set(code.value);
            }
            void Drag(VisualElement e, Action<Vector2> at)
            {
                void Go(Vector2 p)
                {
                    at(new Vector2(Mathf.Clamp01(p.x / Square), Mathf.Clamp01(p.y / Square)));
                    Set();
                }
                e.RegisterCallback<PointerDownEvent>(d =>
                {
                    e.CapturePointer(d.pointerId);
                    Go(d.localPosition);
                });
                e.RegisterCallback<PointerMoveEvent>(d =>
                {
                    if (e.HasPointerCapture(d.pointerId)) Go(d.localPosition);
                });
                e.RegisterCallback<PointerUpEvent>(d =>
                {
                    e.ReleasePointer(d.pointerId);
                    _history.Pause();
                });
            }
            Drag(area, p => (s, v) = (p.x, 1 - p.y));
            Drag(bar, p => h = p.x);
            code.RegisterValueChangedCallback(e =>
            {
                var text = e.newValue.StartsWith("#", StringComparison.Ordinal) ? e.newValue : "#" + e.newValue;
                if (text.Length == 7 && ColorUtility.TryParseHtmlString(text, out var c)) Color.RGBToHSV(c, out h, out s, out v);
                Set();
            });
            Show();
            if (Device.Pad) hue.Focus();
        }
    }
}
