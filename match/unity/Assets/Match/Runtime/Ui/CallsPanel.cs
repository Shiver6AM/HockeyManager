#nullable enable
using HockeyGM.Match.Sim;
using HockeyGM.Match.View;
using UnityEngine;
using UnityEngine.UIElements;

namespace HockeyGM.Game
{
    /// <summary>What a career's player can call (<see cref="CallMenu"/>), over his name: a tab while it's closed, the list while it's open.</summary>
    public sealed class CallsPanel
    {
        private readonly VisualElement _root, _tab, _list;
        private string _shown = "";
        private bool _pad;

        /// <summary>The words on it now, for tests.</summary>
        public string Words { get; private set; } = "";

        public CallsPanel(VisualElement parent)
        {
            _root = parent.Box("calls");
            _list = _root.Box("calls-list");
            _tab = _root.Box("calls-tab");
        }

        public void Update(MatchApp app)
        {
            var calls = app.Calls;
            var him = app.Him;
            var show = calls != null && app.Match != null && him >= 0 && !app.Replaying && !app.Opening && !app.Paused && !app.PeriodOver && !app.Match.IsOver;
            var rows = show ? calls!.Open ? calls.Rows : CallMenu.For(app.Match!, app.Match!.Players[him]) : System.Array.Empty<CallMenu.Row>();
            _root.Show(rows.Count > 0);
            if (rows.Count == 0)
            {
                Words = "";
                return;
            }
            // Whatever can only be said now is named; the rest is a list.
            var first = rows[0].Call is Call.Tap or Call.Timeout or Call.Chirp or Call.Argue ? rows[0].Text : rows[rows.Count - 1].Call == Call.Stick ? rows[rows.Count - 1].Text : "Calls";
            var now = !calls!.Open ? first : $"{calls.At}|{calls.Option}|{string.Join("|", System.Linq.Enumerable.Select(rows, r => r.Text + r.Now + r.Options.Count))}";
            if (now == _shown && _pad == Device.Pad) return;
            (_shown, _pad) = (now, Device.Pad);
            _tab.Show(!calls.Open);
            _list.Show(calls.Open);
            _tab.Clear();
            _list.Clear();
            if (!calls.Open)
            {
                Hint(_tab, PadKeys.Right, first);
                Words = first;
                return;
            }
            var row = rows[calls.At];
            if (calls.Option < 0)
                for (var i = 0; i < rows.Count; i++) Line(rows[i].Text, rows[i].Now, i == calls.At);
            else
            {
                _list.Text(row.Text, "calls-title");
                for (var i = 0; i < row.Options.Count; i++) Line(row.Options[i].Text, row.Options[i].Text == row.Now ? "Now" : "", i == calls.Option);
            }
            var foot = _list.Box("calls-foot");
            Hint(foot, PadKeys.Right, calls.Option < 0 && row.Options.Count > 0 ? "Choose" : "Say it");
            Hint(foot, PadKeys.Left, calls.Option < 0 ? "Close" : "Back");
            Words = calls.Option < 0 ? row.Text : $"{row.Text}: {row.Options[calls.Option].Text}";
        }

        private void Line(string text, string now, bool on)
        {
            var line = _list.Box("calls-row" + (on ? " on" : ""));
            line.Text(text, "calls-text");
            line.Text(now, "calls-now");
        }

        private static void Hint(VisualElement into, PadKeys key, string words)
        {
            if (Device.Pad)
            {
                into.Hint(key, words);
                return;
            }
            into.Text(key switch { PadKeys.Right => "L", PadKeys.Left => "J", _ => "" }, "cap");
            into.Text(words, "hint-words");
        }
    }
}
