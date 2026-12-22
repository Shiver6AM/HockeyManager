#nullable enable
using System;
using System.Collections.Generic;
using HockeyGM.Match.Contract;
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

        public static Button Press(this VisualElement parent, string text, Action act, string classes = "button") =>
            parent.Add(new Button(act) { text = text, name = text }, classes);

        /// <summary>One choice out of a few, side by side.</summary>
        public static VisualElement Pick(this VisualElement parent, string label, IReadOnlyList<string> options, int now, Action<int> set)
        {
            var row = parent.Box("setting");
            row.Text(label, "setting-label");
            var group = row.Box("segments");
            var buttons = new List<Button>();
            for (var i = 0; i < options.Count; i++)
            {
                var k = i;
                var b = group.Press(options[i], () =>
                {
                    set(k);
                    for (var j = 0; j < buttons.Count; j++) buttons[j].EnableInClassList("on", j == k);
                }, "segment");
                b.EnableInClassList("on", i == now);
                buttons.Add(b);
            }
            return row;
        }

        public static void Show(this VisualElement e, bool on) => e.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;

        public static Color Colour(TeamSetup t, int i, Color fallback) => t.Colors.Count > i ? Shapes.Parse(t.Colors[i], fallback) : fallback;

        /// <summary>White or near-black, whichever reads on this colour.</summary>
        public static Color Ink(Color on) => 0.299f * on.r + 0.587f * on.g + 0.114f * on.b > 0.6f ? new Color(0.03f, 0.04f, 0.08f) : Color.white;

        /// <summary>A colour that reads against the dark panels: a navy team gets a lighter navy.</summary>
        public static Color OnDark(Color c)
        {
            Color.RGBToHSV(c, out var h, out var s, out var v);
            return v < 0.55f ? Color.HSVToRGB(h, s * 0.85f, 0.62f) : c;
        }

        /// <summary>A team's badge: its colours and letters (its own logo, once a team has designed one).</summary>
        public static VisualElement Badge(this VisualElement parent, TeamSetup t, string classes = "badge")
        {
            Color a = Colour(t, 0, new Color(0.2f, 0.3f, 0.5f)), b = Colour(t, 1, Color.white);
            var e = parent.Box(classes);
            e.style.backgroundColor = a;
            e.style.borderTopColor = e.style.borderBottomColor = e.style.borderLeftColor = e.style.borderRightColor = b;
            e.Text(t.Abbr, "badge-text").style.color = Ink(a);
            return e;
        }
    }
}
