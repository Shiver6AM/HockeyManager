#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using HockeyGM.Match.Contract;
using HockeyGM.Match.Design;
using UnityEngine;
using UnityEngine.UIElements;

namespace HockeyGM.Game
{
    /// <summary>The team editor's layers: the logos' tabs, and the free art on jerseys and masks.</summary>
    public sealed partial class Studio
    {
        private static readonly string[] Backs = { "Jersey", "Dark", "Light" };
        private int _back;
        private VisualElement? _layers;

        private Color Backdrop => _back == 1 ? new Color(0.06f, 0.09f, 0.15f) : _back == 2 ? new Color(0.93f, 0.95f, 0.97f) : Real(_design.Home.Jersey.Base.A);

        private void DrawLogo()
        {
            var layers = _tab == Tab.Alternate ? _design.Alt! : _design.Logo;
            _bench ??= new LayerBench(layers, 50, KitCheck.LogoLayers);
            Section(_left, "Add a layer");
            AddButtons(_left);
            var row = _left.Box("add-row");
            if (_tab == Tab.Alternate) row.Press("Copy the logo", () => CopyLayers(_design.Logo), "small-button");
            row.Press("Clear all", () => CopyLayers(new List<DesignLayer>()), "small-button");
            Section(_left, "Layers");
            _layers = _left.Box("layers");
            Section(_left, "Shown on");
            var backs = _left.Box("segments tight");
            for (var i = 0; i < Backs.Length; i++)
            {
                var k = i;
                Button b = null!;
                b = backs.Press(Backs[i], () =>
                {
                    _back = k;
                    foreach (var o in backs.Query<Button>().ToList()) o.EnableInClassList("on", o == b);
                    if (_canvas != null) _canvas.Back = Backdrop;
                }, "segment");
                b.EnableInClassList("on", i == _back);
            }
            // Painted from the design as it is when it's painted, so nothing here is kept from this moment.
            _canvas = new LayerCanvas(_bench, 100, 100, 0, new Vector2(800, 800), Backdrop, () => _artist.Logo(_tab == Tab.Alternate ? _design.Alt! : _design.Logo), LayersChanged, DrawSide);
            _centre.Add(_canvas, "canvas");
        }

        private void LayersChanged(string what)
        {
            if (what == "") _history.Pause();
            Changed(what);
        }

        private void CopyLayers(List<DesignLayer> from)
        {
            var copies = from.Select(LayerBench.Copy).ToList();
            var to = _bench!.Layers;
            to.Clear();
            to.AddRange(copies);
            _bench.Clear();
            LayersChanged("");
            DrawSide();
        }

        /// <summary>What the layers being worked on are on.</summary>
        private string Where => _tab == Tab.Alternate ? "second logo" : OnLogo ? "logo" : _part == Part.MaskArt ? "mask" : _on == "sleeves" ? "sleeves" : $"jersey's {_on}";

        private void AddButtons(VisualElement p)
        {
            var row = p.Box("add-row");
            row.Press("Shape", () => Library(false), "small-button");
            row.Press("Team logo", () => Library(true), "small-button");
            row.Press("Letters", () => Put("text", Team.Abbr, "varsity"), "small-button");
            if (Pictures.CanChoose)
                row.Press("Picture", () =>
                {
                    if (Pictures.Choose($"Choose a picture for the {Where}") is string path) Import(path);
                }, "small-button").tooltip = $"A PNG (up to {Pictures.PngMegabytes} MB and {Pictures.PngSide} pixels a side) or an SVG (up to {Pictures.SvgMegabytes} MB)";
        }

        /// <summary>Bring in a PNG or SVG file and put it on what's being worked on.</summary>
        public void Import(string path)
        {
            try
            {
                var (id, note) = Pictures.Import(path);
                var name = System.IO.Path.GetFileNameWithoutExtension(path);
                if (Put(Picture.Prefix + id, name.Length > KitCheck.Letters ? name.Substring(0, KitCheck.Letters) : name)) Say(note == "" ? $"{name} is on the {Where}." : note);
            }
            catch (FormatException e)
            {
                Say($"That picture can't be used: {e.Message}.");
            }
        }

        /// <summary>Everything there is to add, over the canvas.</summary>
        private void Library(bool marks)
        {
            var open = _centre.Q("library");
            if (open != null)
            {
                open.RemoveFromHierarchy();
                if ((bool)open.userData == marks) return;
            }
            var box = _centre.Box("library");
            (box.name, box.userData, box.pickingMode) = ("library", marks, PickingMode.Position);
            var parts = Designs.Parts;
            var kinds = marks ? null : box.Box("add-row");
            var list = box.Add(new ScrollView(ScrollViewMode.Vertical), "scroll").contentContainer;
            if (kinds != null)
                foreach (var kind in parts.Shapes.Select(s => s.Value.Group).Distinct().Prepend("All"))
                    kinds.Press(kind, () =>
                    {
                        _kind = kind;
                        Kinds(list, kinds);
                    }, "small-button");
            if (marks) Grid(list, parts.Marks.OrderBy(m => m.Value.Name, StringComparer.Ordinal).Select(m => ("mark." + m.Key, m.Value.Name, (Texture2D?)ShapeThumb("mark." + m.Key))), null, id => Put(id));
            else Kinds(list, kinds!);
            box.Press("Close", box.RemoveFromHierarchy, "small-button");
            if (Device.Pad) Land();
        }

        /// <summary>Which shapes the library is showing: a group's name, or "All".</summary>
        private string _kind = "All";

        private void Kinds(VisualElement list, VisualElement buttons)
        {
            foreach (var b in buttons.Query<Button>().ToList()) b.EnableInClassList("on", b.text == _kind);
            list.Clear();
            foreach (var g in Designs.Parts.Shapes.GroupBy(s => s.Value.Group))
            {
                if (_kind != "All" && _kind != g.Key) continue;
                Section(list, g.Key);
                Grid(list, g.Select(s => (s.Key, s.Value.Name, (Texture2D?)ShapeThumb(s.Key))), null, id => Put(id));
            }
        }

        private bool Put(string shape, string? text = null, string? font = null)
        {
            // In the middle of what you're looking at, and a sensible size for it.
            var (y, size) = OnLogo ? (50.0, 60.0) : _part == Part.MaskArt ? (12.0, Picture.Names(shape) ? 14.0 : 10.0) : _on == "sleeves" ? (32.0, 18.0) : (45.0, 26.0);
            var l = Fitted(shape, OnLogo ? 50 : 0, y, size, text, font);
            if (shape == "text") l.Fill = DesignFill.Solid("2");
            if (Picture.Names(shape) && (OnLogo || _part != Part.MaskArt))
            {
                // A logo's picture is most likely the whole logo; and a wide one still has to fit.
                var k = OnLogo ? 94 / Math.Max(l.W, l.H) : Math.Min(1, (_on == "sleeves" ? 22 : 40) / l.W);
                (l.W, l.H) = (Math.Round(l.W * k, 2), Math.Round(l.H * k, 2));
            }
            if (!_bench!.Add(l))
            {
                Say($"That's {_bench.Max} layers, which is all there's room for.");
                return false;
            }
            _centre.Q("library")?.RemoveFromHierarchy();
            LayersChanged("");
            DrawSide();
            _canvas!.Focus();
            if (Device.Pad) _canvas.Hold(true);
            return true;
        }

        private static string NameOf(DesignLayer l) =>
            l.Shape == "text" ? $"\"{l.Text}\""
            : Picture.Names(l.Shape) ? (Pictures.Get(l.Shape.Substring(Picture.Prefix.Length)) == null ? "Missing picture" : string.IsNullOrEmpty(l.Text) ? "Picture" : l.Text!)
            : l.Shape.StartsWith("mark.", StringComparison.Ordinal) ? Designs.Parts.Marks[l.Shape.Substring(5)].Name : Designs.Parts.Shapes[l.Shape].Name;

        /// <summary>The list of layers, top one first, and what to do with them.</summary>
        private void DrawLayers()
        {
            if (_layers == null || _bench == null) return;
            _layers.Clear();
            var bench = _bench;
            var tools = _layers.Box("tools");
            void Tool(string text, Action act, bool can) => tools.Press(text, () =>
            {
                act();
                LayersChanged("");
                DrawSide();
            }, "tool").SetEnabled(can);
            var any = bench.Picked.Count > 0;
            Tool("Up", () => bench.Raise(1), any);
            Tool("Down", () => bench.Raise(-1), any);
            Tool("Copy", () => bench.Duplicate(OnLogo ? 4 : 2), any && !bench.Full);
            if (bench.Grouped) Tool("Split", bench.Ungroup, true);
            else Tool("Group", bench.Group, bench.Picked.Count > 1);
            Tool("Delete", bench.Delete, any);
            var list = _layers.Add(new ScrollView(ScrollViewMode.Vertical), "scroll").contentContainer;
            foreach (var l in bench.Shown.Reverse())
            {
                var b = list.Add(new Button { text = "" }, "layer");
                b.name = "layer";
                b.EnableInClassList("on", bench.Has(l));
                var chip = b.Box("layer-chip");
                if (Picture.Names(l.Shape)) chip.style.backgroundImage = Background.FromTexture2D(ShapeThumb(l.Shape));
                else chip.style.backgroundColor = Real(l.Fill.A);
                b.Text(NameOf(l), "layer-name");
                if (l.Group is int g) b.Text($"group {g}", "layer-group");
                b.RegisterCallback<ClickEvent>(e =>
                {
                    bench.Pick(l, e.shiftKey || e.actionKey);
                    _canvas!.Refresh();
                    DrawSide();
                });
                b.userData = l;
                b.RegisterCallback<NavigationSubmitEvent>(_ =>
                {
                    bench.Pick(l, false);
                    _canvas!.Refresh();
                    DrawSide();
                });
            }
            if (!bench.Shown.Any()) list.Text("Nothing here yet. Add a shape, a logo or some letters.", "dim wrap");
        }

        /// <summary>The controls for the picked layer.</summary>
        private void LayerSide(VisualElement p)
        {
            var bench = _bench!;
            if (bench.Picked.Count == 0 && Device.Pad)
            {
                Section(p, "Layers");
                p.Text("Pick a layer from the list, or go to the picture and pick one up. One stick moves it, the other turns it and changes its size.", "dim wrap");
                return;
            }
            if (bench.Picked.Count == 0)
            {
                Section(p, "Layers");
                p.Text("Click a layer to change it. Drag it to move it, drag a corner to size it, and drag the round knob to turn it.", "dim wrap");
                p.Text("Hold Shift on a corner to stretch it freely. Shift and click picks several layers, which you can group.", "dim wrap");
                p.Text("Arrow keys nudge, Delete removes, Ctrl+D copies, Ctrl+Z undoes.", "dim wrap");
                return;
            }
            var one = bench.One;
            Section(p, one == null ? $"{bench.Picked.Count} layers" : NameOf(one));
            var row = p.Box("add-row");
            foreach (var across in new[] { true, false })
                row.Press(across ? "Flip across" : "Flip down", () =>
                {
                    bench.Flip(across);
                    LayersChanged("");
                    DrawSide();
                }, "small-button");
            if (one == null)
            {
                Slide(p, "Opacity", 0, 100, (bench.Picked.First().Opacity ?? 1) * 100, v =>
                {
                    foreach (var o in bench.Picked) o.Opacity = v >= 100 ? (double?)null : v / 100;
                }, 0, "%");
                return;
            }
            var l = one;
            Switch(p, "Mirror", l.Mirror == true, on => l.Mirror = on ? true : (bool?)null);
            if (l.Shape == "text")
            {
                var words = p.Box("choice");
                words.Text("Letters", "slide-label");
                var t = words.Add(new TextField { maxLength = KitCheck.Letters, value = l.Text ?? "", name = "letters" }, "text");
                t.RegisterValueChangedCallback(e =>
                {
                    Reword(l, () => l.Text = e.newValue);
                    Changed("letters");
                });
                words.Press("ABC", () => Letters(l, t), "small-button").name = "letter board";
                Slide(p, "Size", 1, OnLogo ? 100 : 40, LetterSize(l), v => Resize(l, v), 1).Follow = () => LetterSize(l);
                Bend(p, l);
                Fonts(p, l.Font ?? "oswald", "Ab", f => Reword(l, () => l.Font = f));
            }
            var picture = Picture.Names(l.Shape); // it has its own colours
            Section(p, picture ? "Picture" : "Colour");
            if (l.Shape.StartsWith("mark.", StringComparison.Ordinal))
            {
                Colour(p, "First", () => l.Fill.A, c => l.Fill.A = c);
                Colour(p, "Second", () => l.Fill.B ?? "1", c => l.Fill.B = c);
            }
            else if (!picture) Fill(p, "Fill", () => l.Fill, f => l.Fill = f, none: true);
            Slide(p, "Layer opacity", 0, 100, (l.Opacity ?? 1) * 100, v => l.Opacity = v >= 100 ? (double?)null : v / 100, 0, "%");
            if (!picture) Outline(p, "Outline", () => l.Line, v => l.Line = v, OnLogo ? 12 : 4, OnLogo ? 2 : 0.6);
            Section(p, "Place");
            if (l.Shape != "text" && !picture) Bend(p, l);
            Slide(p, "Turned", -180, 180, l.R ?? 0, v => l.R = v == 0 ? (double?)null : v, 0, "°").Follow = () => l.R ?? 0;
            Slide(p, "Width", 1, OnLogo ? 150 : 80, l.W, v => l.W = v, 1).Follow = () => l.W;
            Slide(p, "Height", 1, OnLogo ? 150 : 80, l.H, v => l.H = v, 1).Follow = () => l.H;
        }

        private void Bend(VisualElement p, DesignLayer l) =>
            Slide(p, "Bend", -180, 180, l.Bend ?? 0, v => Reword(l, () => l.Bend = Math.Abs(v) < 1 ? (double?)null : v), 0, "°");

        /// <summary>How tall its capitals are, before any bend.</summary>
        private double LetterSize(DesignLayer l)
        {
            var (path, _) = _artist.Write(l.Text ?? "", l.Font ?? "oswald", 0, l.Bend ?? 0);
            if (path.IsEmpty) return l.H;
            var (_, y0, _, y1) = path.Bounds();
            return l.H * 100 / Math.Max(1, y1 - y0);
        }

        /// <summary>Letters this tall, with the shape they have.</summary>
        private void Resize(DesignLayer l, double size)
        {
            var k = size / Math.Max(0.01, LetterSize(l));
            k = Math.Min(k, 400 / Math.Max(l.W, l.H));
            k = Math.Max(k, 0.5 / Math.Min(l.W, l.H));
            (l.W, l.H) = (Math.Round(l.W * k, 2), Math.Round(l.H * k, 2));
        }

        /// <summary>Change letters or a bend without squashing anything: it stays as tall as it was, or as wide when it's bent.</summary>
        private void Reword(DesignLayer l, Action change)
        {
            double Ratio() => _artist.Ratio(l);
            var stretch = l.W / l.H / Ratio(); // done on purpose, so it stays
            var bend = l.Bend;
            change();
            var ratio = Ratio() * stretch;
            if (l.Bend != bend) l.H = Math.Round(Math.Max(0.5, Math.Min(400, l.W / ratio)), 2);
            else l.W = Math.Round(Math.Max(0.5, Math.Min(400, l.H * ratio)), 2);
        }
    }
}
