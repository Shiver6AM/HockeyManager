#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using HockeyGM.Match.Contract;
using HockeyGM.Match.Design;
using UnityEngine;
using UnityEngine.UIElements;
using PieceKit = HockeyGM.Match.Design.Kit;

namespace HockeyGM.Game
{
    /// <summary>The team editor's uniform: pick a piece on the left, change it on the right, see it worn in the middle.</summary>
    public sealed partial class Studio
    {
        public enum Part
        {
            Kits,
            Jersey,
            Pattern,
            Stripes,
            Crest,
            Numbers,
            Art,
            Socks,
            Pants,
            Gear,
            Pads,
            Mask,
            MaskArt,
        }

        public static readonly string[] PartNames =
        {
            "Ready-made kits", "Jersey colours", "Jersey pattern", "Jersey stripes", "Crest and patches", "Name and numbers", "Jersey art", "Socks", "Pants", "Gloves, helmet, skates", "Goalie pads",
            "Goalie mask", "Mask art",
        };

        private string _on = "front";
        private int _stripe;

        public void Show(Part part)
        {
            _part = part;
            _bench = null;
            _stripe = 0;
            CloseMixer();
            if (_stage != null)
            {
                _stage.Goalie = part >= Part.Pads;
                _stage.Turn = part == Part.Numbers || (part == Part.Art && _on == "back") ? 180 : part == Part.Mask ? 35 : 15;
                _stage.Head = part >= Part.Mask;
                _stage.Near = part == Part.MaskArt ? 5 : part == Part.Mask ? 3.5f : 1;
                _stage.Tilt = 0;
            }
            DrawWork();
        }

        private void DrawKit()
        {
            Section(_left, "Uniform");
            for (var i = 0; i < PartNames.Length; i++)
            {
                var k = (Part)i;
                _left.Press(PartNames[i], () => Show(k), "part").EnableInClassList("on", k == _part);
            }
            _layers = null;
            if (_part == Part.Art) DrawArt();
            else if (_part == Part.MaskArt) DrawMaskArt();
            else _centre.Add(Stage(), "stage");
            if (_canvas == null) return;
            AddButtons(_left);
            _layers = _left.Box("layers");
        }

        /// <summary>The player in the uniform. Drag turns him (up and down looks from above or below), the wheel comes closer.</summary>
        private VisualElement Stage()
        {
            var box = new VisualElement { pickingMode = PickingMode.Ignore };
            var view = box.Box("stage-view");
            if (_stage == null) return box;
            var stage = _stage;
            view.pickingMode = PickingMode.Position;
            view.style.backgroundImage = Background.FromRenderTexture(stage.Picture);
            view.style.backgroundSize = new BackgroundSize(BackgroundSizeType.Cover);
            view.style.backgroundPositionX = new BackgroundPosition(BackgroundPositionKeyword.Center);
            view.style.backgroundPositionY = new BackgroundPosition(BackgroundPositionKeyword.Center);
            view.RegisterCallback<PointerDownEvent>(e => view.CapturePointer(e.pointerId));
            view.RegisterCallback<PointerUpEvent>(e => view.ReleasePointer(e.pointerId));
            view.RegisterCallback<PointerMoveEvent>(e =>
            {
                if (!view.HasPointerCapture(e.pointerId)) return;
                stage.Turn -= e.deltaPosition.x * 0.5f;
                stage.Tilt = Mathf.Clamp(stage.Tilt + e.deltaPosition.y * 0.4f, -30, 75);
            });
            view.RegisterCallback<WheelEvent>(e => stage.Near = Mathf.Clamp(stage.Near * (e.delta.y < 0 ? 1.15f : 1 / 1.15f), 0.9f, stage.Closest));
            var row = box.Box("stage-row");
            row.Press("Front", () => (stage.Turn, stage.Tilt) = (15, 0), "small-button");
            row.Press("Side", () => (stage.Turn, stage.Tilt) = (-80, 0), "small-button");
            row.Press("Back", () => (stage.Turn, stage.Tilt) = (180, 0), "small-button");
            row.Press("Skater", () => stage.Goalie = false, "small-button");
            row.Press("Goalie", () => stage.Goalie = true, "small-button");
            return box;
        }

        private void DrawArt()
        {
            _bench ??= new LayerBench(Kit.Jersey.Art ??= new List<DesignLayer>(), 0, KitCheck.ArtLayers, _on);
            var box = _centre.Box("art");
            var tabs = box.Box("segments");
            foreach (var on in new[] { "front", "back", "sleeves" })
                tabs.Press(char.ToUpperInvariant(on[0]) + on.Substring(1), () =>
                {
                    _on = on;
                    Show(Part.Art);
                }, "segment").EnableInClassList("on", on == _on);
            var row = box.Box("art-row");
            const double half = 34.5;
            var room = new Vector2(620, 690);
            _canvas = _on == "sleeves"
                ? new LayerCanvas(_bench, PieceKit.SleeveW, PieceKit.SleeveH, PieceKit.SleeveW / 2, room, Color.black, () => Dressed().Sleeve(), LayersChanged, DrawSide)
                : new LayerCanvas(_bench, 2 * half, PieceKit.BodyH, half, room, Color.black, () =>
                {
                    var to = Affine.Move(half - (_on == "back" ? PieceKit.Back : PieceKit.Front), 0);
                    var d = new Drawing(2 * half, PieceKit.BodyH);
                    var kit = Dressed();
                    d.Add(kit.Body().Items, to);
                    if (_on == "back") d.Add(kit.Letters("Name", "00").Items, to);
                    return d;
                }, LayersChanged, DrawSide);
            row.Add(_canvas, "canvas");
            row.Add(Stage(), "stage small");
        }

        /// <summary>The mask laid flat gets the room, and the goalie the small window. Otherwise the other way round.</summary>
        private bool _bigSheet;

        private void DrawMaskArt()
        {
            _bench ??= new LayerBench(Kit.Goalie.Mask.Layers ??= new List<DesignLayer>(), 0, KitCheck.MaskLayers);
            var box = _centre.Box("art");
            _canvas = new LayerCanvas(_bench, PieceKit.MaskW, PieceKit.MaskH, PieceKit.MaskW / 2, _bigSheet ? new Vector2(860, 441) : new Vector2(480, 246), Color.black, () => Dressed().Mask(), LayersChanged, DrawSide);
            var stage = Stage();
            stage.Q(className: "stage-row")?.Press(_bigSheet ? "Bigger mask" : "Bigger sheet", () =>
            {
                _bigSheet = !_bigSheet;
                DrawWork();
            }, "small-button");
            if (!_bigSheet) box.Add(stage, "stage wide");
            box.Add(_canvas, "canvas");
            box.Text("The middle is the front of the mask. The two ends meet at the back.", "dim");
            if (_bigSheet) box.Add(stage, "stage small");
        }

        private PieceKit Dressed() => new PieceKit(Designs.Parts, _design, Kit, Team.Name);

        /// <summary>A flat picture of a piece in plain colours, for the grids.</summary>
        private static PieceKit Sample(Action<Uniform> with)
        {
            var u = new Uniform();
            u.Jersey.Crest.Art = "none";
            u.Jersey.Collar = "0";
            with(u);
            return new PieceKit(Designs.Parts, new TeamDesign { Palette = Gray.ToList() }, u, "");
        }

        // ---------------------------------------------------------------- the right-hand side

        private void KitSide(VisualElement p)
        {
            var u = Kit;
            var j = u.Jersey;
            void Redo()
            {
                Changed("");
                DrawSide();
            }
            switch (_part)
            {
                case Part.Kits:
                    KitsSide(p);
                    break;
                case Part.Jersey:
                    Section(p, "Body");
                    Fill(p, "Fill", () => j.Base, f => j.Base = f);
                    Colour(p, "Collar", () => j.Collar, c => j.Collar = c);
                    Section(p, "Sleeves");
                    Switch(p, "Own colour", j.Sleeves != null, on => j.Sleeves = on ? DesignFill.Solid("1") : null);
                    if (j.Sleeves is DesignFill sleeves) Fill(p, "Fill", () => sleeves, f => j.Sleeves = f);
                    Section(p, "Yoke");
                    Grid(p, new[] { ("", "None", (Texture2D?)null) }.Concat(Designs.Parts.Yokes.Select(y => (y.Key, y.Value.Name, (Texture2D?)Thumb("yoke " + y.Key,
                        () => Sample(s => s.Jersey.Yoke = new YokeDesign { Style = y.Key, Fill = DesignFill.Solid("1") }).Body(), PieceKit.Front - 40, 0, 80)))), j.Yoke?.Style ?? "", id =>
                    {
                        j.Yoke = id == "" ? null : new YokeDesign { Style = id, Fill = j.Yoke?.Fill ?? DesignFill.Solid("1") };
                        Redo();
                    });
                    if (j.Yoke is YokeDesign yoke) Fill(p, "Fill", () => yoke.Fill, f => yoke.Fill = f);
                    break;
                case Part.Pattern:
                    PatternSide(p, () => j.Pattern, v => j.Pattern = v, true);
                    break;
                case Part.Stripes:
                    StripesSide(p, j.Stripes, true);
                    break;
                case Part.Crest:
                    Section(p, "On the chest");
                    Choice(p, "Crest", new[] { "logo", "alt", "name", "none" }, new[] { "Logo", "Second", "Name", "None" }, j.Crest.Art, v => j.Crest.Art = v);
                    if (j.Crest.Art != "none")
                    {
                        Slide(p, "Size", 8, 48, j.Crest.Size, v => j.Crest.Size = v, 0, " cm");
                        Slide(p, "Down from collar", 10, 70, j.Crest.Y, v => j.Crest.Y = v, 0, " cm");
                        Outline(p, "Outline", () => j.Crest.Line, v => j.Crest.Line = v, 4, 0.8);
                    }
                    Section(p, "On the shoulders");
                    Choice(p, "Patch", new[] { "logo", "alt", "none" }, new[] { "Logo", "Second", "None" }, j.Shoulders.Art, v => j.Shoulders.Art = v);
                    if (j.Shoulders.Art != "none") Slide(p, "Patch size", 4, 16, j.Shoulders.Size, v => j.Shoulders.Size = v, 1, " cm");
                    break;
                case Part.Numbers:
                    Section(p, "Numbers");
                    Fonts(p, j.Number.Font, "19", f => j.Number.Font = f);
                    Fill(p, "Fill", () => j.Number.Fill, f => j.Number.Fill = f);
                    Outline(p, "Outline", () => j.Number.Line, v => j.Number.Line = v, 3, 0.9);
                    Outline(p, "Second outline", () => j.Number.Line2, v => j.Number.Line2 = v, 3, 0.8);
                    Slide(p, "Number size", 18, 36, j.Number.Size, v => j.Number.Size = v, 0, " cm");
                    Switch(p, "On sleeves", j.Number.Sleeves, on => j.Number.Sleeves = on);
                    Section(p, "Names");
                    Fonts(p, j.Name.Font, "Abc", f => j.Name.Font = f);
                    Colour(p, "Colour", () => j.Name.Fill, c => j.Name.Fill = c);
                    Outline(p, "Outline", () => j.Name.Line, v => j.Name.Line = v, 1.5, 0.4);
                    Slide(p, "Name size", 4, 9, j.Name.Size, v => j.Name.Size = v, 1, " cm");
                    break;
                case Part.Socks:
                    Section(p, "Colour");
                    Fill(p, "Fill", () => u.Socks.Base, f => u.Socks.Base = f);
                    StripesSide(p, u.Socks.Stripes ??= new List<DesignStripe>(), false);
                    PatternSide(p, () => u.Socks.Pattern, v => u.Socks.Pattern = v, false);
                    break;
                case Part.Pants:
                    Section(p, "Colour");
                    Fill(p, "Fill", () => u.Pants.Base, f => u.Pants.Base = f);
                    Section(p, "Down the side");
                    Switch(p, "Stripe", u.Pants.Side != null, on => u.Pants.Side = on ? DesignFill.Solid("1") : null);
                    if (u.Pants.Side is DesignFill side) Fill(p, "Fill", () => side, f => u.Pants.Side = f);
                    break;
                case Part.Gear:
                    Section(p, "Gloves");
                    Colour(p, "Back", () => u.Gloves.Base, c => u.Gloves.Base = c);
                    Colour(p, "Cuff", () => u.Gloves.Cuff, c => u.Gloves.Cuff = c);
                    Colour(p, "Fingers", () => u.Gloves.Rolls, c => u.Gloves.Rolls = c);
                    Section(p, "Helmet");
                    Colour(p, "Shell", () => u.Helmet, c => u.Helmet = c);
                    Section(p, "Skates");
                    Colour(p, "Boot", () => u.Skates, c => u.Skates = c);
                    Colour(p, "Holder", () => u.Holders, c => u.Holders = c);
                    Section(p, "Stick");
                    Colour(p, "Shaft", () => u.Stick.Shaft, c => u.Stick.Shaft = c);
                    Colour(p, "Tape", () => u.Stick.Tape, c => u.Stick.Tape = c);
                    break;
                case Part.Pads:
                    var g = u.Goalie;
                    Section(p, "Style");
                    Grid(p, Designs.Parts.Pads.Select(s => (s.Key, s.Value.Name, (Texture2D?)Thumb("pads " + s.Key,
                        () => Sample(o => o.Goalie = new GoalieDesign { Style = s.Key, Base = "2", One = "0", Two = "1" }).Pad(), 3, 0, 72))), g.Style, id =>
                    {
                        g.Style = id;
                        Redo();
                    });
                    Section(p, "Colours");
                    Colour(p, "Base", () => g.Base, c => g.Base = c);
                    Colour(p, "First", () => g.One, c => g.One = c);
                    Colour(p, "Second", () => g.Two, c => g.Two = c);
                    break;
                case Part.Mask:
                    var m = u.Goalie.Mask;
                    Section(p, "Shell");
                    Fill(p, "Fill", () => m.Base, f => m.Base = f);
                    Colour(p, "Cage", () => u.Goalie.Cage, c => u.Goalie.Cage = c);
                    Choice(p, "Both sides", new[] { "logo", "alt", "none" }, new[] { "Logo", "Second", "None" }, m.Art, v => m.Art = v);
                    PatternSide(p, () => m.Pattern, v => m.Pattern = v, false);
                    break;
            }
        }

        private void KitsSide(VisualElement p)
        {
            Section(p, "Ready-made kits");
            p.Text("A place to start. It replaces this whole uniform.", "dim wrap");
            var look = DesignCode.Write(new TeamDesign { Palette = _design.Palette, Logo = _design.Logo });
            Uniform Of(DesignParts.KitSet k) => _tab == Tab.Away ? k.Away : _tab == Tab.Third ? k.Third : k.Home;
            void Wear(Uniform u)
            {
                if (_tab == Tab.Away) _design.Away = u;
                else if (_tab == Tab.Third) _design.Third = u;
                else _design.Home = u;
                Changed("");
                DrawSide();
            }
            Grid(p, Designs.Parts.Kits.Select(k => (k.Key, k.Value.Name, (Texture2D?)Thumb($"kit {k.Key} {_tab} {Team.Name} {look}",
                () => new PieceKit(Designs.Parts, _design, Of(k.Value), Team.Name).Body(), PieceKit.Front - 39, 0, 78, 128))), null, id => Wear(Of(Designs.Parts.Kit(id))), "large");
            Section(p, "Copy another uniform");
            var row = p.Box("add-row");
            foreach (var (t, u) in new[] { (Tab.Home, _design.Home), (Tab.Away, _design.Away), (Tab.Third, _design.Third) })
                if (t != _tab)
                    row.Press($"Copy {TabNames[(int)t].ToLowerInvariant()}", () => Wear(DesignParts.Copy(u)), "small-button");
        }

        /// <param name="where">A jersey's can be on the body, the sleeves or both.</param>
        private void PatternSide(VisualElement p, Func<DesignPattern?> get, Action<DesignPattern?> set, bool where)
        {
            Section(p, "Pattern");
            var now = get();
            Grid(p, new[] { ("", "None", (Texture2D?)null) }.Concat(Designs.Parts.Patterns.Select(t => (t.Key, t.Value.Name, (Texture2D?)Thumb("pattern " + t.Key,
                () => Sample(s => s.Socks.Pattern = new DesignPattern { Id = t.Key, Fill = DesignFill.Solid("1") }).Socks(), 10, 10, 26)))), now?.Id ?? "", id =>
            {
                if (id == "") set(null);
                else if (now == null) set(new DesignPattern { Id = id, Fill = DesignFill.Solid("1"), Opacity = 0.35 });
                else now.Id = id;
                Changed("");
                DrawSide();
            });
            if (now == null) return;
            if (where) Choice(p, "On", new[] { "all", "body", "sleeves" }, new[] { "All of it", "Body", "Sleeves" }, now.On, v => now.On = v);
            Slide(p, "Size", 0.5, 5, now.Size, v => now.Size = v, 1, "x");
            Slide(p, "Turned", -90, 90, now.Angle, v => now.Angle = v, 0, "°");
            Slide(p, "All opacity", 0, 100, (now.Opacity ?? 1) * 100, v => now.Opacity = v >= 100 ? (double?)null : v / 100, 0, "%");
            Fill(p, "Fill", () => now.Fill, f => now.Fill = f);
        }

        private void StripesSide(VisualElement p, List<DesignStripe> list, bool jersey)
        {
            Section(p, "Stripes");
            void Redo()
            {
                Changed("");
                DrawSide();
            }
            void Add(DesignStripe s)
            {
                if (list.Count >= KitCheck.Stripes)
                {
                    Say($"That's {KitCheck.Stripes} stripes, which is all there's room for.");
                    return;
                }
                list.Add(s);
                _stripe = list.Count - 1;
                Redo();
            }
            var row = p.Box("add-row");
            row.Press(jersey ? "Add to body" : "Add a stripe", () => Add(new DesignStripe { On = "body", At = 15, Size = 4, Fill = DesignFill.Solid("1") }), "small-button");
            if (jersey) row.Press("Add to sleeves", () => Add(new DesignStripe { On = "sleeves", At = 20, Size = 4, Fill = DesignFill.Solid("1") }), "small-button");
            _stripe = Math.Max(0, Math.Min(_stripe, list.Count - 1));
            foreach (var on in jersey ? new[] { "body", "sleeves" } : new[] { "body" })
                foreach (var s in list.Where(s => s.On == on).OrderByDescending(s => s.At))
                {
                    var i = list.IndexOf(s);
                    var b = p.Press("", () =>
                    {
                        _stripe = i;
                        DrawSide();
                    }, "layer");
                    b.name = "stripe";
                    b.EnableInClassList("on", i == _stripe);
                    b.Box("layer-chip").style.backgroundColor = Real(s.Fill.A);
                    b.Text($"{(on == "sleeves" ? "Sleeves" : jersey ? "Body" : "Stripe")}, {s.Size:0.#} cm", "layer-name");
                    b.Text($"{s.At:0}% up", "layer-group");
                }
            if (list.Count == 0) return;
            var now = list[_stripe];
            Section(p, "This stripe");
            Slide(p, "How far up", 0, 100, now.At, v => now.At = v, 0, "%");
            Slide(p, "Thickness", 0.3, 40, now.Size, v => now.Size = v, 1, " cm");
            Fill(p, "Fill", () => now.Fill, f => now.Fill = f);
            var tools = p.Box("add-row");
            tools.Press("Copy", () => Add(new DesignStripe { On = now.On, At = Math.Min(100, now.At + 6), Size = now.Size, Fill = now.Fill.Copy() }), "small-button");
            tools.Press("On top", () =>
            {
                list.Remove(now);
                list.Add(now);
                _stripe = list.Count - 1;
                Redo();
            }, "small-button");
            tools.Press("Delete", () =>
            {
                list.Remove(now);
                Redo();
            }, "small-button");
        }
    }
}
