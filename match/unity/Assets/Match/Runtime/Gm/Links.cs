#nullable enable
using System;
using UnityEngine.UIElements;

namespace HockeyGM.Game.Gm
{
    /// <summary>
    /// A name that can be pressed inside something that can be too, as on the website: a team in a row that opens the player, say. For a
    /// mouse only: a gamepad opens the row, and gets there from that.
    /// </summary>
    internal static class Links
    {
        public static Button Link(this VisualElement into, string words, Action act, string classes = "cell-name")
        {
            var b = into.Press(words, act, "link " + classes);
            b.focusable = false;
            // (As with a row's buttons: a press on it isn't one on what it's in.)
            b.RegisterCallback<PointerDownEvent>(e => e.StopPropagation());
            b.RegisterCallback<ClickEvent>(e => e.StopPropagation());
            return b;
        }
    }
}
