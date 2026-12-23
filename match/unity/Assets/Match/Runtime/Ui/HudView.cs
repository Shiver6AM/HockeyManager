#nullable enable
using System.Linq;
using HockeyGM.Match;
using HockeyGM.Match.Contract;
using HockeyGM.Match.Sim;
using HockeyGM.Match.View;
using UnityEngine;
using UnityEngine.UIElements;
using CoreMatch = HockeyGM.Match.Sim.Match;

namespace HockeyGM.Game
{
    /// <summary>
    /// What's on screen during play: the score bug, the man you have, shot power, the skill stick, and banners for
    /// goals, penalties and whistles. It sits beside the rink in the overhead view, so it never covers the ice you need.
    /// </summary>
    public sealed class HudView
    {
        private sealed class TeamRow
        {
            public readonly VisualElement Strip;
            public readonly Label Abbr, Score, Shots;

            public TeamRow(VisualElement parent)
            {
                var row = parent.Box("bug-team");
                Strip = row.Box("bug-strip");
                Abbr = row.Text("", "bug-abbr");
                Shots = row.Text("", "bug-shots");
                Score = row.Text("0", "bug-score");
            }

            public void Set(TeamSetup t)
            {
                Strip.style.backgroundColor = Ui.OnDark(Ui.Colour(t, 0, Color.gray));
                Abbr.text = t.Abbr;
            }
        }

        public readonly VisualElement Root;
        private readonly VisualElement _tag, _card, _cardAway, _cardHome;
        private readonly VisualElement _skip, _keys;
        private readonly Label _drawHow;
        private readonly VisualElement[] _drawKeys = new VisualElement[4];
        private readonly VisualElement _bug, _strength, _player, _energy, _power, _powerFill, _stick, _dot, _banner, _bannerStrip, _toast;
        private readonly TeamRow _away, _home;
        private readonly Label _period, _clock, _strengthText, _name, _pos, _hint, _powerText, _bannerTitle, _bannerMain, _bannerSub, _toastText;

        private CoreMatch? _match;
        private int _goals, _penalties;
        private MatchPhase _phase;
        private int _periodSeen;
        private float _bannerLeft, _toastLeft, _drawLeft;
        private readonly VisualElement _draw;
        private readonly Label _drawTitle, _drawNote;
        private readonly (VisualElement Box, Label Name, Label Beats)[] _picks = new (VisualElement, Label, Label)[4];
        /// <summary>What the faceoff panel says, or "" when it's down (tests read this).</summary>
        public string DrawTitle => _drawLeft > 0 ? _drawTitle.text : "";
        public string DrawNote => _drawLeft > 0 ? _drawNote.text : "";

        public HudView(VisualElement parent)
        {
            Root = parent.Box("hud");
            _bug = Root.Box("bug");
            _away = new TeamRow(_bug);
            _home = new TeamRow(_bug);
            var time = _bug.Box("bug-time");
            _period = time.Text("1st", "bug-period");
            _clock = time.Text("20:00", "bug-clock");
            _strength = _bug.Box("bug-strength");
            _strengthText = _strength.Text("", "bug-strength-text");

            _player = Root.Box("player");
            var top = _player.Box("player-top");
            _name = top.Text("", "player-name");
            _pos = top.Text("", "player-pos");
            _energy = _player.Box("bar").Box("bar-fill energy");
            _hint = _player.Text("", "player-hint");
            _power = _player.Box("power");
            _powerText = _power.Text("", "power-text");
            _powerFill = _power.Box("bar tall").Box("bar-fill shot");

            _stick = Root.Box("stick");
            _dot = _stick.Box("stick-dot");
            _keys = Root.Box("keys");

            _banner = Root.Box("banner");
            _bannerStrip = _banner.Box("banner-strip");
            var words = _banner.Box("banner-words");
            _bannerTitle = words.Text("", "banner-title");
            _bannerMain = words.Text("", "banner-main");
            _bannerSub = words.Text("", "banner-sub");
            _toast = Root.Box("toast");
            _toastText = _toast.Text("", "toast-text");

            _draw = Root.Box("draw");
            _drawTitle = _draw.Text("", "draw-title");
            var pad = _draw.Box("draw-pad");
            foreach (var (k, key) in new[] { (0, "W"), (1, "A"), (2, "S"), (3, "D") })
            {
                var box = pad.Box("draw-pick pick-" + key.ToLowerInvariant());
                _drawKeys[k] = box.Box("draw-key");
                var words_ = box.Box("draw-words");
                _picks[k] = (box, words_.Text("", "draw-name"), words_.Text("", "draw-beats"));
            }
            _drawNote = _draw.Text("", "draw-note");
            _drawHow = _draw.Text("", "draw-how");

            _tag = Root.Box("replay-tag");
            _tag.Box("replay-dot");
            _tag.Text("REPLAY", "replay-word");
            _card = Root.Box("card");
            _cardAway = _card.Box("card-side");
            _card.Text("AT", "card-at");
            _cardHome = _card.Box("card-side");
            _skip = Root.Box("skip");
            Redevice();
        }

        /// <summary>The prompts, for the device in use.</summary>
        public void Redevice()
        {
            _keys.Clear();
            _skip.Clear();
            void Key(VisualElement at, string key, string words)
            {
                at.Text(key, "cap");
                at.Text(words, "hint-words");
            }
            if (Device.Pad)
            {
                _keys.Hint(PadKeys.Select, "Controls");
                _keys.Hint(PadKeys.Start, "Pause");
                _skip.Hint(PadKeys.A, "Skip");
            }
            else
            {
                Key(_keys, "H", "Controls");
                Key(_keys, "Esc", "Pause");
                Key(_skip, "Space", "Skip");
            }
            for (var k = 0; k < 4; k++)
            {
                _drawKeys[k].Clear();
                // A stick pushed the way it has to go, or the key.
                if (Device.Pad) _drawKeys[k].Box("stick-cap").Box("stick-nub nub-" + "wasd"[k]);
                else _drawKeys[k].Text("WASD"[k].ToString(), "draw-letter");
            }
            _drawHow.text = Device.Pad ? $"Flick the right stick as the puck lands, or hold the left one and press {Device.Name(PadKeys.A)}" : "Hold a key, and click as the puck lands";
        }

        /// <summary>One side of the matchup card.</summary>
        private static void Card(VisualElement side, CoreMatch m, TeamState team)
        {
            side.Clear();
            var t = team.Setup;
            side.style.borderTopColor = Ui.OnDark(Ui.Colour(t, 0, Color.gray));
            side.Badge(t);
            side.Text(t.City.ToUpperInvariant(), "team-city");
            side.Text(t.Name.ToUpperInvariant(), "team-name");
            var g = m.Players[team.Goalie].Setup;
            side.Text($"In goal: {g.FirstName} {g.LastName}", "card-goalie");
        }

        /// <summary>What a replay or the opening puts on screen.</summary>
        public bool ShowsReplay { get; private set; }
        public bool ShowsCard { get; private set; }

        /// <summary>The words on the big banner, or "" when it's down (tests read this).</summary>
        public string Banner => _bannerLeft > 0 ? $"{_bannerTitle.text} | {_bannerMain.text} | {_bannerSub.text}" : "";
        public string Toast => _toastLeft > 0 ? _toastText.text : "";
        public string Clock => $"{_period.text} {_clock.text}";
        public string Strength => _strengthText.text;

        public void Update(MatchApp app, float dt)
        {
            var m = app.Match;
            Root.Show(m != null && app.Current != MatchApp.Mode.Menu);
            if (m == null || app.Current == MatchApp.Mode.Menu)
            {
                _match = null;
                return;
            }
            var f = app.Frame;
            if (m != _match) Begin(m, f);
            (ShowsReplay, ShowsCard) = (app.Replaying, app.Opening);
            _tag.Show(ShowsReplay);
            _card.EnableInClassList("up", ShowsCard);
            _bug.Show(!ShowsCard);
            _skip.Show(ShowsReplay || ShowsCard);

            _away.Score.text = f.AwayScore.ToString();
            _home.Score.text = f.HomeScore.ToString();
            _away.Shots.text = $"{m.Away.Shots} SH";
            _home.Shots.text = $"{m.Home.Shots} SH";
            _period.text = Hud.Period(f.Period, m.InShootout);
            _clock.text = f.Phase == MatchPhase.Final ? "FINAL" : m.InShootout ? "" : Hud.Clock(f.ClockLeft);
            ShowStrength(m);
            ShowPlayer(app, m);
            News(m, f);
            ShowDraw(app, m, dt);

            _bannerLeft -= dt;
            _toastLeft -= dt;
            _banner.EnableInClassList("up", _bannerLeft > 0);
            _banner.EnableInClassList("low", ShowsReplay);
            _toast.EnableInClassList("up", _toastLeft > 0 && _bannerLeft <= 0);
            _keys.Show(app.Current == MatchApp.Mode.Live && Prefs.Hints && !ShowsReplay && !ShowsCard);
        }

        private void Begin(CoreMatch m, MatchFrame f)
        {
            _match = m;
            Card(_cardAway, m, m.Away);
            Card(_cardHome, m, m.Home);
            _away.Set(m.Setup.Away);
            _home.Set(m.Setup.Home);
            (_goals, _penalties, _phase, _periodSeen) = (m.GoalEvents.Count, m.PenaltyEvents.Count, f.Phase, f.Period);
            _bannerLeft = _toastLeft = _drawLeft = 0;
        }

        private void ShowStrength(CoreMatch m)
        {
            int h = m.SkatersFor(Side.Home), a = m.SkatersFor(Side.Away);
            string text = "", time = "";
            TeamSetup? up = null;
            if (!m.InShootout && h != a)
            {
                var (more, less) = h > a ? (m.Home, m.Away) : (m.Away, m.Home);
                var left = less.Box.Where(b => b.Counts).Select(b => b.TicksLeft).DefaultIfEmpty(0).Min();
                up = more.Setup;
                var (x, y) = (System.Math.Max(h, a), System.Math.Min(h, a));
                text = less.Box.Any(b => b.Counts) ? x == 5 && y == 4 ? "POWER PLAY" : $"{x} ON {y}" : "EXTRA ATTACKER";
                if (left > 0) time = "  " + Hud.Clock((left + CoreInfo.TickRate - 1) / CoreInfo.TickRate);
            }
            else if (m.Home.GoaliePulled || m.Away.GoaliePulled) text = "GOALIE PULLED";
            else if (h < 5 && !m.InShootout) text = $"{h} ON {a}";
            if (m.DelayedPenalty is Side against)
            {
                text = "DELAYED PENALTY";
                time = "";
                up = m.Opponent(against).Setup;
            }
            _strength.Show(text != "" && !m.IsOver);
            _strengthText.text = text + time;
            var c = up != null ? Ui.Colour(up, 0, Color.gray) : new Color(0.11f, 0.165f, 0.267f);
            _strength.style.backgroundColor = c;
            _strengthText.style.color = Ui.Ink(c);
        }

        private void ShowPlayer(MatchApp app, CoreMatch m)
        {
            var i = app.Replaying || app.Opening ? -1 : app.Controlled;
            _player.Show(i >= 0);
            _stick.Show(i >= 0 && app.Reader.StickMode);
            if (i < 0) return;
            var me = m.Players[i];
            var number = me.Setup.Number is int n ? $"#{n} " : "";
            _name.text = number + me.Setup.LastName.ToUpperInvariant();
            _pos.text = me.Setup.Pos;
            _energy.style.width = Length.Percent((float)me.Energy);
            _energy.EnableInClassList("low", me.Energy < 40);

            var mine = m.Puck.Carrier == i;
            var charge = (float)app.Person.Pad.Charge;
            var hint = "";
            if (app.Person.OneTimerCalled) hint = "ONE-TIMER READY";
            else if (app.Person.Receiving) hint = Device.Pad ? "Pass coming: right stick up for a one-timer" : "Pass coming: shoot for a one-timer";
            else if (mine)
            {
                var to = app.PassTarget;
                hint = to >= 0 ? $"Pass to {m.Players[to].Setup.LastName}" : "Pass into space";
            }
            _hint.text = hint;
            _hint.EnableInClassList("hot", app.Person.OneTimerCalled);
            _power.Show(mine && charge > 0);
            var slap = charge >= 1;
            _powerText.text = slap ? "SLAP SHOT" : "WRIST SHOT";
            _powerFill.style.width = Length.Percent(charge * 100);
            _powerFill.EnableInClassList("full", slap);

            var s = app.Reader.ScreenStick;
            _dot.style.left = Length.Percent(50 + s.x * 42);
            _dot.style.top = Length.Percent(50 - s.y * 42);
        }

        /// <summary>
        /// Your faceoff: the four ways to take it, laid out as they are on the keys in this view, what each beats, what the other
        /// man likes to do, and afterwards why you won or lost it.
        /// </summary>
        private void ShowDraw(MatchApp app, CoreMatch m, float dt)
        {
            var side = app.You;
            var d = m.Draw;
            var on = app.Current == MatchApp.Mode.Live && !app.Replaying && !app.Opening;
            var taking = on && m.Phase == MatchPhase.Faceoff && app.Controlled == m.DrawMan(side).Index;
            if (taking) _drawLeft = 2.4f;
            else _drawLeft -= dt;
            if (!on || d.Winner == null && !taking) _drawLeft = 0;
            _draw.EnableInClassList("up", _drawLeft > 0);
            if (_drawLeft <= 0) return;
            var (mine, theirs) = (d.Of(side), d.Of(side == Side.Home ? Side.Away : Side.Home));
            if (taking && app.ViewFrom != null)
                for (var k = 0; k < 4; k++)
                {
                    var push = k == 0 ? Vector2.up : k == 1 ? Vector2.left : k == 2 ? Vector2.down : Vector2.right;
                    var move = m.DrawFrom(side, Coords.StickToRink(push, app.ViewFrom));
                    var (box, name, beats) = _picks[k];
                    name.text = Title(move);
                    beats.text = move switch { DrawMove.Pull => "beats a sweep", DrawMove.TieUp => "beats a pull back", _ => "beats a tie-up" };
                    box.EnableInClassList("on", mine.Pick == move);
                }
            _draw.EnableInClassList("won", !taking && d.Winner == side);
            _draw.EnableInClassList("lost", !taking && d.Winner != side);
            _drawHow.Show(taking);
            if (taking)
            {
                var him = m.DrawMan(side == Side.Home ? Side.Away : Side.Home);
                _drawTitle.text = mine.SwungAt >= 0 ? d.Timed(mine.SwungAt) > 0 || mine.SwungAt >= d.DropTick ? "..." : "TOO SOON" : mine.Pick == DrawMove.None ? "PICK YOUR DRAW" : d.Dropped ? "GO AS IT LANDS" : "WAIT FOR IT";
                _drawNote.text = $"{him.Setup.LastName} likes to {DrawState.Favourite(him) switch { DrawMove.Pull => "pull it back", DrawMove.TieUp => "tie up", _ => "sweep it" }}";
                return;
            }
            _drawTitle.text = d.Winner == side ? "WON THE DRAW" : "LOST THE DRAW";
            var met = DrawState.Beats(mine.Pick, theirs.Pick);
            var read = mine.Pick == DrawMove.None ? "you didn't pick a draw"
                : met > 0 ? $"your {Word(mine.Pick)} beat a {Word(theirs.Pick)}" : met < 0 ? $"your {Word(mine.Pick)} lost to a {Word(theirs.Pick)}" : $"both went for a {Word(mine.Pick)}";
            _drawNote.text = $"{When(mine, d)}; {read}";
        }

        private static string Title(DrawMove m) => m switch { DrawMove.Pull => "PULL BACK", DrawMove.TieUp => "TIE UP", _ => "SWEEP" };
        private static string Word(DrawMove m) => m switch { DrawMove.Pull => "pull back", DrawMove.TieUp => "tie-up", _ => "sweep" };

        /// <summary>How he timed it, in words.</summary>
        public static string When(DrawSide s, DrawState d)
        {
            if (s.SwungAt < 0) return "You never went for it";
            if (s.SwungAt < d.DropTick) return "You went before the drop";
            var off = s.SwungAt - d.LandTick;
            return System.Math.Abs(off) <= 1 ? "Right on time" : $"{System.Math.Abs(off) / (float)CoreInfo.TickRate:0.00} s {(off < 0 ? "early" : "late")}";
        }

        /// <summary>Goals, penalties and whistles, as they happen. A replay that jumps shows nothing for what it skipped.</summary>
        private void News(CoreMatch m, MatchFrame f)
        {
            if (m.GoalEvents.Count == _goals + 1) Goal(m, m.GoalEvents[^1]);
            else if (m.PenaltyEvents.Count == _penalties + 1) Penalty(m, m.PenaltyEvents[^1]);
            else if (f.Phase == MatchPhase.Stoppage && _phase != MatchPhase.Stoppage && f.Stoppage != StoppageReason.None && f.Stoppage != StoppageReason.Penalty) Say(Whistle(f.Stoppage));
            else if (f.Phase == MatchPhase.Shootout && _phase != MatchPhase.Shootout) Say("SHOOTOUT");
            else if (f.Period != _periodSeen && f.Period == _periodSeen + 1) Say(f.Period > m.Setup.Rules.Periods ? "OVERTIME" : $"{Hud.Period(f.Period, false)} PERIOD");
            (_goals, _penalties, _phase, _periodSeen) = (m.GoalEvents.Count, m.PenaltyEvents.Count, f.Phase, f.Period);
        }

        public static string Whistle(StoppageReason r) => r switch
        {
            StoppageReason.Offside => "OFFSIDE",
            StoppageReason.Icing => "ICING",
            StoppageReason.Frozen => "GOALIE COVERS",
            StoppageReason.OutOfPlay => "OUT OF PLAY",
            StoppageReason.NetOff => "NET OFF ITS PEGS",
            _ => "WHISTLE",
        };

        private void Say(string text)
        {
            _toastText.text = text;
            _toastLeft = 1.8f;
        }

        private void Goal(CoreMatch m, GoalEvent g)
        {
            var team = g.TeamId == m.Setup.Home.Id ? m.Setup.Home : m.Setup.Away;
            var tag = g.Strength switch { "PP" => "POWER-PLAY GOAL", "SH" => "SHORT-HANDED GOAL", "EN" => "EMPTY-NET GOAL", _ => "GOAL" };
            var total = m.GoalEvents.Count(o => o.Scorer == g.Scorer);
            var sub = g.Assists.Count == 0 ? "Unassisted" : "From " + string.Join(" and ", g.Assists.Select(id => Name(m, id)));
            Raise(team, $"{team.Name.ToUpperInvariant()} {tag}", total == 3 ? $"{Name(m, g.Scorer)}: hat trick!" : total > 1 ? $"{Name(m, g.Scorer)} ({total})" : Name(m, g.Scorer), sub, 4.5f);
        }

        private void Penalty(CoreMatch m, PenaltyEvent p)
        {
            var team = p.TeamId == m.Setup.Home.Id ? m.Setup.Home : m.Setup.Away;
            Raise(team, $"{team.Name.ToUpperInvariant()} PENALTY", Name(m, p.PlayerId), $"{p.Minutes} minutes, {p.Infraction.ToLowerInvariant()}", 3.2f);
        }

        private void Raise(TeamSetup team, string title, string main, string sub, float seconds)
        {
            (_bannerTitle.text, _bannerMain.text, _bannerSub.text) = (title, main, sub);
            var c = Ui.Colour(team, 0, Color.gray);
            _bannerStrip.style.backgroundColor = c;
            _bannerTitle.style.color = Ui.OnDark(c);
            _bannerLeft = seconds;
        }

        public static string Name(CoreMatch m, string id)
        {
            var i = m.IndexOf(id);
            if (i < 0) return "Unknown";
            var p = m.Players[i].Setup;
            return $"{p.FirstName} {p.LastName}".Trim();
        }
    }
}
