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
    /// <summary>
    /// The team editor. Logos are layers of shapes, marks and letters on a canvas; uniforms are worked on piece by piece
    /// with the player standing beside you in them. Everything can be undone, and is kept when you leave.
    /// StudioLogo.cs has the layers, StudioKit.cs the uniform, StudioParts.cs the controls.
    /// </summary>
    public sealed partial class Studio
    {
        public enum Tab
        {
            Logo,
            Alternate,
            Home,
            Away,
            Third,
            Players,
        }

        private static readonly string[] TabNames = { "Logo", "Second logo", "Home", "Away", "Third", "Players" };
        private int Tabs => _teams.Just ? (int)Tab.Players : TabNames.Length;
        /// <summary>Paint the player this long after the last change (seconds).</summary>
        private const float Settle = 0.12f;

        private readonly Teams _teams;
        private readonly VisualElement _root, _top, _left, _centre, _palette, _mixer;
        private readonly ScrollView _right;
        private readonly Label _status;
        private readonly Button _undo, _redo;
        private readonly KitStage? _stage;

        private int _team;
        private TeamDesign _design = null!;
        private DesignHistory _history = null!;
        private Artist _artist = null!;
        private Tab _tab = Tab.Home;
        private Part _part = Part.Kits;
        private LayerCanvas? _canvas;
        private LayerBench? _bench;
        private bool _stale, _reset;
        private float _wait;
        private string _said = "";

        internal TeamSetup Team => _teams.All[_team];
        private Uniform Kit => _tab == Tab.Away ? _design.Away : _tab == Tab.Third ? _design.Third : _design.Home;
        private bool OnLogo => _tab <= Tab.Alternate;
        private bool OnKit => _tab > Tab.Alternate && _tab < Tab.Players;

        /// <summary>What's being designed now.</summary>
        public TeamDesign Design => _design;

        /// <param name="stage">Where the players stand, or null (tests).</param>
        public Studio(VisualElement parent, Teams teams, string abbr, KitStage? stage, Action done)
        {
            (_teams, _stage, _team) = (teams, stage, Math.Max(0, teams.IndexOf(abbr)));
            _root = parent.Box("studio");
            _root.focusable = true;
            _top = _root.Box("studio-top");
            var middle = _root.Box("studio-middle");
            _left = middle.Box("studio-left");
            _centre = middle.Box("studio-centre");
            _right = middle.Add(new ScrollView(ScrollViewMode.Vertical) { horizontalScrollerVisibility = ScrollerVisibility.Hidden }, "studio-right");
            var foot = _root.Box("studio-foot");
            _palette = foot.Box("palette");
            _status = foot.Text("", "studio-status");
            var tools = foot.Box("studio-tools");
            _undo = tools.Press("Undo", () => Restore(_history.Undo()), "small-button");
            _redo = tools.Press("Redo", () => Restore(_history.Redo()), "small-button");
            tools.Press("My designs", Mine, "small-button").Show(Others().Count > 0);
            tools.Press("Copy code", CopyCode, "small-button");
            tools.Press("Paste code", PasteCode, "small-button");
            tools.Press("Start over", StartOver, "small-button");
            foot.Press("Done", done, "small-button main first");
            _mixer = _root.Box("mixer");
            _mixer.pickingMode = PickingMode.Position;
            _mixer.Show(false);
            _root.RegisterCallback<KeyDownEvent>(e =>
            {
                if (!e.actionKey || Typing(e.target)) return;
                if (e.keyCode == KeyCode.Z && !e.shiftKey) Restore(_history.Undo());
                else if (e.keyCode == KeyCode.Y || e.keyCode == KeyCode.Z) Restore(_history.Redo());
            });
            Open();
        }

        private static bool Typing(IEventHandler? target)
        {
            for (var e = target as VisualElement; e != null; e = e.parent)
                if (e is TextField)
                    return true;
            return false;
        }

        private void Open()
        {
            _design = Designs.Copy(Designs.For(Team));
            _history = new DesignHistory(_design);
            _reset = false;
            _said = "";
            Draw();
        }

        /// <summary>Everything again: another team, another tab, or a step back.</summary>
        private void Draw() => Kept(DrawAll);

        private void DrawAll()
        {
            _artist = new Artist(Designs.Parts, _design.Palette);
            CloseMixer();
            _top.Clear();
            var team = _top.Box("studio-team");
            if (!_teams.Just) team.Press("<", () => Turn(-1), "arrow small");
            var names = team.Box("studio-names");
            names.Text(Team.City, "team-city");
            names.Text(Team.Name.ToUpperInvariant(), "studio-name");
            if (!_teams.Just) team.Press(">", () => Turn(1), "arrow small");
            var tabs = _top.Box("segments");
            for (var i = 0; i < Tabs; i++)
            {
                var t = (Tab)i;
                tabs.Press(TabNames[i], () => Show(t), "segment tab").EnableInClassList("on", t == _tab);
            }
            _top.Box("studio-gap");
            DrawPalette();
            DrawWork();
            Touch();
        }

        public void Show(Tab tab)
        {
            _tab = tab;
            _said = ""; // (it was about the last one)
            _bench = null;
            if (tab == Tab.Alternate && _design.Alt == null)
            {
                // Until there's one, the logo stands in for it: start from that.
                _design.Alt = _design.Logo.Select(LayerBench.Copy).ToList();
                Changed("");
            }
            _history.Pause();
            Draw();
        }

        private void Turn(int by)
        {
            Keep();
            _bench = null;
            _team = (_team + by + _teams.All.Count) % _teams.All.Count;
            Open();
        }

        /// <summary>The left list, the middle and the right-hand side for this tab.</summary>
        private void DrawWork() => Kept(Work_);

        private void Work_()
        {
            KeepLooks();
            _root.EnableInClassList("players", _tab == Tab.Players);
            _right.Show(_tab != Tab.Players);
            _left.Clear();
            _centre.Clear();
            _canvas = null;
            _layers = null;
            if (OnLogo) DrawLogo();
            else if (_tab == Tab.Players) DrawPlayers();
            else DrawKit();
            DrawSide();
        }

        /// <summary>The controls for what's picked.</summary>
        private void DrawSide() => Kept(Side_);

        private void Side_()
        {
            var at = _right.scrollOffset;
            _right.contentContainer.Clear();
            _slides.Clear();
            if (_canvas != null) LayerSide(_right.contentContainer);
            else if (OnKit) KitSide(_right.contentContainer);
            _right.scrollOffset = at;
            if (_canvas != null) DrawLayers();
        }

        // ---------------------------------------------------------------- changes

        /// <summary>
        /// Something in the design was changed. The same <paramref name="what"/> twice running is one step to undo;
        /// "" is always a step of its own.
        /// </summary>
        private void Changed(string what)
        {
            _history.Note(_design, what);
            _reset = false;
            _canvas?.Refresh();
            foreach (var s in _slides) if (!s.Held && s.Follow != null) s.Show(s.Follow());
            Touch();
        }

        private void Touch()
        {
            (_stale, _wait) = (true, Settle);
            _undo.SetEnabled(_history.CanUndo);
            _redo.SetEnabled(_history.CanRedo);
        }

        private void Restore(TeamDesign? d)
        {
            if (d == null) return;
            _design = d;
            _bench = null;
            Draw();
        }

        private void Replace(TeamDesign d)
        {
            _design = d;
            _bench = null;
            _history.Pause();
            Changed("");
            Draw();
        }

        private void StartOver()
        {
            Replace(Designs.Copy(_teams.Original(_team)));
            _reset = true;
            _said = "Back to what the team started with. Undo brings yours back.";
        }

        /// <summary>The teams designed on this computer whose design could be used here.</summary>
        private List<string> Others() => Designs.Mine().Where(a => (_teams.Shared || a != Team.Abbr) && Designs.Saved(a) != null).ToList();

        /// <summary>The designs made on this computer, to put this team in one of them.</summary>
        private void Mine()
        {
            var open = _mixer.childCount > 0 && _opener == "My designs";
            CloseMixer();
            if (open) return;
            _opener = "My designs";
            _mixer.Show(true);
            _mixer.AddToClassList("schemes");
            _mixer.AddToClassList("mine");
            _mixer.Text("DESIGNS MADE ON THIS COMPUTER", "section first");
            var list = _mixer.Add(new ScrollView(ScrollViewMode.Vertical) { horizontalScrollerVisibility = ScrollerVisibility.Hidden }, "mine-list");
            list.contentContainer.AddToClassList("scheme-list");
            foreach (var abbr in Others())
            {
                var d = Designs.Saved(abbr)!;
                var name = HockeyGM.Season.Names.Franchises.FirstOrDefault(f => f.Abbr == abbr) is { } f ? $"{f.City} {f.Name}" : abbr;
                var b = list.contentContainer.Press("", () =>
                {
                    Replace(Designs.Copy(d));
                    Say($"In your {name} design. Undo brings the last one back.");
                    if (Device.Pad) Land();
                }, "scheme mine");
                b.name = "mine " + abbr;
                b.Box("mine-logo").style.backgroundImage = Background.FromTexture2D(Designs.Logo(d));
                b.Text(name, "scheme-name");
            }
            if (Device.Pad) list.Q<Button>()?.Focus();
        }

        private void CopyCode()
        {
            var (design, pictures) = DesignCode.WithoutPictures(_design);
            GUIUtility.systemCopyBuffer = DesignCode.Write(design);
            Say(pictures == 0 ? "Copied. Send it to a friend, or paste it into the web app." : "Copied, without the pictures you brought in: those stay on this computer.");
        }

        private void PasteCode()
        {
            var problem = "";
            TeamDesign? d = null;
            try
            {
                d = Designs.Read(DesignCode.Json(GUIUtility.systemCopyBuffer ?? ""), out problem);
            }
            catch (FormatException e)
            {
                problem = e.Message;
            }
            if (d == null)
            {
                Say($"Nothing pasted: {problem}.");
                return;
            }
            Replace(d);
            _said = "Pasted.";
        }

        private void Say(string text)
        {
            _said = text;
            _status.text = text;
        }

        /// <summary>Save if anything was changed.</summary>
        public void Keep()
        {
            KeepLooks();
            if (!_history.Changed && !_teams.Unsent) return;
            var errors = KitCheck.Errors(_design, Designs.Parts);
            if (errors.Count > 0)
            {
                Debug.LogWarning($"{Team.Abbr}'s design wasn't saved: {errors[0]}");
                return;
            }
            _teams.Keep(_team, _reset ? null : _design);
        }

        public void Close()
        {
            Keep();
            _stage?.Dispose();
        }

        public void Update(float dt)
        {
            _canvas?.Tick();
            _looks?.Tick(dt);
            if (_stage != null && OnKit) _stage.Step(dt);
            if (!_stale || (_wait -= dt) > 0) return;
            _stale = false;
            _history.Pause();
            if (OnKit) _stage?.Wear(_design, Kit, Team.Name);
            _status.text = Warning();
            _status.EnableInClassList("warn", _status.text != _said);
        }

        private string Warning()
        {
            var errors = KitCheck.Errors(_design, Designs.Parts);
            if (errors.Count > 0) return $"This can't be saved yet. {errors[0]}.";
            if (!OnKit) return _said;
            if (!KitCheck.NumberReads(Designs.Parts, _design, Kit)) return "The number is hard to read on this jersey, so it'll be white or black in a game.";
            if (_tab != Tab.Third && Tone.Apart(KitCheck.FromAfar(Designs.Parts, _design, _design.Home), KitCheck.FromAfar(Designs.Parts, _design, _design.Away)) < KitCheck.TooClose)
                return "Home and away look alike. One of them should be light and the other dark.";
            return _said;
        }

        // ---------------------------------------------------------------- the palette

        private void DrawPalette()
        {
            _palette.Clear();
            _palette.Text("TEAM COLOURS", "palette-label");
            for (var i = 0; i < _design.Palette.Count; i++)
            {
                var k = i;
                var b = _palette.Press("", () => { }, "swatch big");
                b.name = $"palette {k}";
                b.style.backgroundColor = Shapes.Parse(_design.Palette[k], Color.gray);
                b.clicked += () => Mix(b, () => _design.Palette[k], c =>
                {
                    _design.Palette[k] = c;
                    b.style.backgroundColor = Shapes.Parse(c, Color.gray);
                    if (_canvas != null && OnLogo) _canvas.Back = Backdrop;
                    Changed($"palette {k}");
                });
            }
            if (_design.Palette.Count < 8)
                _palette.Press("+", () =>
                {
                    _design.Palette.Add("#7a8aa3");
                    Changed("");
                    Draw();
                }, "swatch big text").name = "palette add";
            if (_design.Palette.Count > 2) _palette.Press("-", () => Replace(DesignCode.DropColour(_design)), "swatch big text").name = "palette drop";
            _palette.Press("Schemes", Schemes, "small-button");
        }

        /// <summary>Ready-made colours, over the mixer's corner.</summary>
        private void Schemes()
        {
            var open = _mixer.childCount > 0 && _mixer.ClassListContains("schemes");
            CloseMixer();
            if (open) return;
            _opener = "Schemes";
            _mixer.Show(true);
            _mixer.AddToClassList("schemes");
            _mixer.Text("COLOUR SCHEMES", "section first");
            var list = _mixer.Box("scheme-list");
            foreach (var s in Designs.Parts.Schemes)
            {
                var b = list.Press("", () =>
                {
                    for (var i = 0; i < s.Colors.Count; i++)
                        if (i < _design.Palette.Count) _design.Palette[i] = s.Colors[i];
                        else _design.Palette.Add(s.Colors[i]);
                    Changed("");
                    Draw();
                }, "scheme");
                b.name = s.Name;
                var chips = b.Box("scheme-chips");
                foreach (var c in s.Colors) chips.Box("scheme-chip").style.backgroundColor = Shapes.Parse(c, Color.gray);
                b.Text(s.Name, "scheme-name");
            }
            if (Device.Pad) list.Q<Button>()?.Focus();
        }
    }
}
