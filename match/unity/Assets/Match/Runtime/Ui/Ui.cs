#nullable enable
using System;
using System.Collections.Generic;
using HockeyGM.Match.Contract;
using HockeyGM.Match.View;
using UnityEngine;
using UnityEngine.UIElements;

namespace HockeyGM.Game
{
    /// <summary>The pieces every screen is made of. How they look is in Resources/UI/Match.uss.</summary>
    public static class Ui
    {
        public static T Add<T>(this VisualElement parent, T child, string classes = "") where T : VisualElement
        {
            foreach (var c in classes.Split(' ', StringSplitOptions.RemoveEmptyEntries)) child.AddToClassList(c);
            parent.Add(child);
            return child;
        }

        public static VisualElement Box(this VisualElement parent, string classes = "") => parent.Add(new VisualElement { pickingMode = PickingMode.Ignore }, classes);

        public static Label Text(this VisualElement parent, string text, string classes = "") => parent.Add(new Label(text) { pickingMode = PickingMode.Ignore, enableRichText = false }, classes);

        /// <summary>Something was pressed (the sound of it).</summary>
        public static Action? Pressed;
        /// <summary>A sound a page makes, and how loud. Null where there are none.</summary>
        public static Action<HockeyGM.Match.Sound.Sfx, float>? Heard;

        public static Button Press(this VisualElement parent, string text, Action act, string classes = "button") =>
            parent.Add(new Button(() =>
            {
                Pressed?.Invoke();
                act();
            }) { text = text, name = text }, classes);

        /// <summary>A gamepad's button, drawn as one.</summary>
        public static Label Cap(this VisualElement parent, PadKeys key)
        {
            var face = !Device.Sony && (key is PadKeys.A or PadKeys.B or PadKeys.X or PadKeys.Y);
            return parent.Text(Device.Name(key), face ? $"cap face face-{key.ToString().ToLowerInvariant()}" : "cap");
        }

        /// <summary>A button and what it does.</summary>
        public static void Hint(this VisualElement parent, PadKeys key, string words)
        {
            parent.Cap(key);
            parent.Text(words, "hint-words");
        }

        /// <summary>
        /// One choice out of a few, side by side. Only the one chosen can be stepped onto, so up and down go from setting to
        /// setting, and left and right change it there and then.
        /// </summary>
        public static VisualElement Pick(this VisualElement parent, string label, IReadOnlyList<string> options, int now, Action<int> set, string classes = "")
        {
            var row = parent.Box("setting" + (classes == "" ? "" : " " + classes));
            row.Text(label, "setting-label");
            var group = row.Box("segments");
            var buttons = new List<Button>();
            for (var i = 0; i < options.Count; i++)
            {
                var k = i;
                var b = group.Press(options[i], () =>
                {
                    set(k);
                    Mark(k);
                }, "segment");
                buttons.Add(b);
            }
            Mark(now);
            void Mark(int k)
            {
                now = k;
                for (var j = 0; j < buttons.Count; j++)
                {
                    buttons[j].EnableInClassList("on", j == k);
                    buttons[j].focusable = j == k;
                }
            }
            group.RegisterCallback<NavigationMoveEvent>(e =>
            {
                var by = e.direction switch { NavigationMoveEvent.Direction.Left => -1, NavigationMoveEvent.Direction.Right => 1, _ => 0 };
                if (by == 0) return;
                e.StopPropagation();
                group.focusController?.IgnoreEvent(e);
                var to = Mathf.Clamp(now + by, 0, buttons.Count - 1);
                if (to == now) return;
                Pressed?.Invoke();
                set(to);
                Mark(to);
                buttons[to].Focus();
            }, TrickleDown.TrickleDown);
            return row;
        }

        public static void Show(this VisualElement e, bool on) => e.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;

        public static Color Colour(TeamSetup t, int i, Color fallback) => t.Colors.Count > i ? Shapes.Parse(t.Colors[i], fallback) : fallback;

        /// <summary>White or near-black, whichever reads on this colour.</summary>
        public static Color Ink(Color on) => 0.299f * on.r + 0.587f * on.g + 0.114f * on.b > 0.6f ? new Color(0.03f, 0.04f, 0.08f) : Color.white;

        /// <summary>A colour that reads against the dark panels: a navy team gets a lighter navy.</summary>
        public static Color OnDark(Color c)
        {
            // Towards white until it stands out from the panels by enough to read: a full blue is as dark to the eye as a navy.
            var dark = Seen(new Color(0.043f, 0.071f, 0.125f)) + 0.05f;
            for (var k = 0; k < 20 && (Seen(c) + 0.05f) / dark < 5f; k++) c = Color.Lerp(c, Color.white, 0.10f);
            return c;
        }

        /// <summary>How bright a colour is to the eye, 0 to 1.</summary>
        private static float Seen(Color c)
        {
            var l = c.linear;
            return 0.2126f * l.r + 0.7152f * l.g + 0.0722f * l.b;
        }

        /// <summary>A team's logo.</summary>
        public static VisualElement Badge(this VisualElement parent, TeamSetup t, string classes = "badge")
        {
            var e = parent.Box(classes);
            e.style.backgroundImage = Background.FromTexture2D(Designs.Logo(Designs.For(t)));
            return e;
        }
    }
}
