#nullable enable
using System;
using HockeyGM.Match;
using HockeyGM.Match.Sim;
using HockeyGM.Match.View;
using UnityEngine;
using UnityEngine.UIElements;
using CoreMatch = HockeyGM.Match.Sim.Match;

namespace HockeyGM.Game
{
    /// <summary>
    /// A fight on the screen: who's asking and what it's over, what to press to say yes, then what each man has left on his feet
    /// and in his lungs. The answer to being asked is always there to be left alone: do nothing and he skates away.
    /// </summary>
    public sealed class FightHud
    {
        private readonly VisualElement _root, _time, _timeFill, _keys, _men;
        private readonly Label _title, _note;
        private readonly Half[] _sides;
        private int _refused = -100000;
        private string _hints = "";

        private readonly struct Half
        {
            public readonly VisualElement Box, Balance, Wind;
            public readonly Label Name, Doing;
            public Half(VisualElement parent)
            {
                var box = Box = parent.Box("fight-man");
                Name = Box.Text("", "fight-name");
                VisualElement Bar(string what)
                {
                    var row = box.Box("fight-row");
                    row.Text(what, "fight-what");
                    return row.Box("fight-bar").Box("fight-fill");
                }
                (Balance, Wind) = (Bar("Balance"), Bar("Wind"));
                Doing = Box.Text("", "fight-doing");
            }
        }

        public FightHud(VisualElement root)
        {
            _root = root.Box("fight");
            _title = _root.Text("", "draw-title");
            _note = _root.Text("", "draw-note");
            _men = _root.Box("fight-men");
            _sides = new[] { new Half(_men), new Half(_men) };
            _keys = _root.Box("fight-keys");
            _time = _root.Box("fight-time");
            _timeFill = _time.Box("fight-fill");
        }

        public bool Up { get; private set; }
        public string Title => Up ? _title.text : "";

        /// <summary>The device changed, so what to press has too.</summary>
        public void Redevice() => _hints = "";

        private static string Name(CoreMatch m, int i) => m.Players[i].Setup.LastName;

        public void Clear()
        {
            Up = false;
            _refused = -100000;
            _root.EnableInClassList("up", false);
        }

        /// <param name="mine">The man you have, or -1 watching.</param>
        /// <returns>Something to say in passing, or nothing.</returns>
        public string? Update(CoreMatch m, int mine, bool on)
        {
            var g = m.Fight;
            var jump = on && mine >= 0 ? m.CouldJump(m.Players[mine]) : -1;
            Up = on && (g.On || jump >= 0);
            _root.EnableInClassList("up", Up);
            string? say = null;
            if (g.RefusedBy >= 0 && g.RefusedTick > _refused && m.Tick - g.RefusedTick < 60) say = $"{Name(m, g.RefusedBy)} says no";
            _refused = Math.Max(_refused, g.RefusedTick);
            if (_refused > m.Tick) _refused = m.Tick; // (a replay gone back)
            if (!Up) return on ? say : null;

            var asked = g.Stage == FightStage.Asking && !g.Jumped;
            var me = g.Has(mine);
            _men.Show(g.Dropped);
            _time.Show(asked && me && g.B.Man == mine);
            if (!g.On)
            {
                (_title.text, _note.text) = ($"{Name(m, jump)} won't go", "Go after him and it's 2 for instigating and a 10-minute misconduct");
                Hints("jump", (PadKeys.Y, "Q", "Hold it: go anyway"));
            }
            else if (asked)
            {
                var (a, b) = (Name(m, g.A.Man), Name(m, g.B.Man));
                _title.text = me && g.B.Man == mine ? $"{a} wants to go" : me ? $"You're asking {b}" : $"{a} is asking {b}";
                var about = Fights.About(g.Cause, g.Over >= 0 ? Name(m, g.Over) : "him");
                _note.text = about == "" ? "" : $"Over {about}";
                if (me && g.B.Man == mine)
                {
                    Hints("asked", (PadKeys.Y, "Q", "Drop the gloves"), (PadKeys.None, "", "or do nothing and skate away"));
                    _timeFill.style.width = Length.Percent(100 * (1 - Mathf.Clamp01(g.Ticks / (float)CoreMatch.AskTicks)));
                }
                else Hints("");
            }
            else
            {
                var fresh = g.Stage == FightStage.Squaring;
                _title.text = fresh ? "Gloves are off" : g.Stage == FightStage.Fighting ? "Fighting" : g.Winner >= 0 ? $"{Name(m, g.Winner)} {(g.End == FightEnd.Down ? "puts him down" : "gets the better of it")}" : "Even. The linesmen are in";
                _note.text = "";
                var (left, right) = m.Players[g.A.Man].Side == Side.Away ? (g.A, g.B) : (g.B, g.A);
                Man(m, _sides[0], left, mine);
                Man(m, _sides[1], right, mine);
                if (me && g.Stage != FightStage.Over)
                    Hints("fight", (PadKeys.LT, "Space", "Hold on"), (PadKeys.RT, "Z", "Chin down"), (PadKeys.None, Device.Pad ? "Right stick" : "", Device.Pad ? "Up: over the top. Down: from underneath" : ""),
                        (PadKeys.None, Device.Pad ? "" : "Right button", Device.Pad ? "" : "Over the top"), (PadKeys.None, Device.Pad ? "" : "Left button", Device.Pad ? "" : "From underneath"));
                else Hints("");
            }
            return say;
        }

        private static void Man(CoreMatch m, Half s, Fighter f, int mine)
        {
            var p = m.Players[f.Man];
            s.Name.text = Name(m, f.Man);
            s.Name.EnableInClassList("you", f.Man == mine);
            var team = m.Team(p.Side).Setup;
            s.Box.style.borderTopColor = Ui.OnDark(Ui.Colour(team, 0, Color.gray));
            void Fill(VisualElement bar, double v)
            {
                bar.style.width = Length.Percent(100 * Mathf.Clamp01((float)v));
                bar.EnableInClassList("low", v < 0.6);
                bar.EnableInClassList("bad", v < 0.3);
            }
            Fill(s.Balance, f.Balance);
            Fill(s.Wind, f.Wind);
            s.Doing.text = f.Balance <= 0 ? "Down" : f.Rocked > 0 ? "Rocked" : f.Tuck > 0.5 ? "Chin down" : f.Grip > 0.5 ? "Has hold of him" : "";
        }

        /// <summary>What to press, on the device in use. A key with no words is left out.</summary>
        private void Hints(string which, params (PadKeys Key, string Word, string Does)[] keys)
        {
            if (which == _hints && which != "") return;
            _hints = which;
            _keys.Clear();
            _keys.Show(which != "");
            foreach (var (key, word, does) in keys)
            {
                if (does == "") continue;
                if (key != PadKeys.None && Device.Pad) _keys.Hint(key, does);
                else
                {
                    if (word != "") _keys.Text(word, "cap");
                    _keys.Text(does, "hint-words");
                }
            }
        }
    }
}
