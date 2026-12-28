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
    /// What's on screen during play: one thin strip with the score, the man you have, shot power, the skill stick, and banners for
    /// goals, penalties and whistles. It sits beside the rink in the overhead view, so it never covers the ice you need.
    /// </summary>
    public sealed class HudView
    {
        private sealed class TeamRow
        {
            private readonly VisualElement _crest, _colour;
            public readonly Label Abbr, Score, Shots;

            public TeamRow(VisualElement parent)
            {
                var row = parent.Box("bug-team");
                _colour = row.Box("bug-colour");
                _crest = row.Box("bug-crest");
                Abbr = row.Text("", "bug-abbr");
                Score = row.Text("0", "bug-score");
                Shots = row.Text("", "bug-shots");
            }

            public void Set(TeamSetup t)
            {
                _colour.style.backgroundColor = Ui.OnDark(Ui.Colour(t, 0, Color.gray));
                _crest.style.backgroundImage = Background.FromTexture2D(Designs.Logo(Designs.For(t)));
                Abbr.text = t.Abbr;
            }
        }

        public readonly VisualElement Root;
        private readonly VisualElement _tag, _card, _cardAway, _cardHome;
        private readonly VisualElement _skip, _keys;
        private readonly Label _drawHow;
        private readonly VisualElement[] _drawKeys = new VisualElement[4];
        private readonly VisualElement _bug, _strength, _player, _energy, _power, _powerFill, _stick, _dot, _banner, _bannerStrip, _bannerCrest, _toast;
        private readonly TeamRow _away, _home;
        private readonly Label _period, _clock, _strengthText, _name, _pos, _hint, _powerText, _bannerTitle, _bannerMain, _bannerSub, _toastText;

        private CoreMatch? _match;
        private int _goals, _penalties;
        private MatchPhase _phase;
        private int _periodSeen, _hurt;
        private (int Home, int Away) _inGoal = (-1, -1);
        private bool _watching;
        private float _bannerLeft, _toastLeft, _drawLeft;
        private readonly VisualElement _draw;
        public readonly FightHud Fight;
        public readonly PreGameHud Evening;
        /// <summary>Online: what the game waits for.</summary>
        private readonly Label _waiting;
        private readonly Label _drawTitle, _drawNote;
        private readonly (VisualElement Box, Label Name, Label Beats)[] _picks = new (VisualElement, Label, Label)[4];
        /// <summary>What the faceoff panel says, or "" when it's down (tests read this).</summary>
        public string DrawTitle => _drawLeft > 0 ? _drawTitle.text : "";
        /// <summary>What a career's player can call.</summary>
        public CallsPanel Calls { get; }
        private int _said;
        public string DrawNote => _drawLeft > 0 ? _drawNote.text : "";

        public HudView(VisualElement parent)
        {
            Root = parent.Box("hud");
            _bug = Root.Box("bug");
            var line = _bug.Box("bug-line");
            _away = new TeamRow(line);
            _home = new TeamRow(line);
            var time = line.Box("bug-time");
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

            Calls = new CallsPanel(Root);

            _stick = Root.Box("stick");
            _dot = _stick.Box("stick-dot");
            _keys = Root.Box("keys");

            _banner = Root.Box("banner");
            _bannerStrip = _banner.Box("banner-strip");
            _bannerCrest = _bannerStrip.Box("banner-crest");
            var words = _banner.Box("banner-words");
            _bannerTitle = words.Text("", "banner-title");
            _bannerMain = words.Text("", "banner-main");
            _bannerSub = words.Text("", "banner-sub");
            _waiting = Root.Text("", "hud-waiting");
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

            Fight = new FightHud(Root);

            _tag = Root.Box("replay-tag");
            _tag.Text("Replay", "replay-word");
            _card = Root.Box("card");
            _cardAway = _card.Box("card-side");
            _card.Text("at", "card-at");
            _cardHome = _card.Box("card-side home");
            Evening = new PreGameHud(Root);
            _skip = Root.Box("skip");
            Redevice();
        }

        /// <summary>The prompts, for the device in use.</summary>
        public void Redevice()
        {
            _keys.Clear();
            _skip.Clear();
            Fight?.Redevice();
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
            if (_watching)
            {
                _keys.Clear();
                if (Device.Pad) _keys.Hint(PadKeys.Up, "Camera");
                else Key(_keys, "V", "Camera");
                if (Device.Pad) _keys.Hint(PadKeys.Start, "Menu");
                else Key(_keys, "Esc", "Menu");
            }
            _drawHow.text = Device.Pad ? $"Flick the right stick as the puck lands, or hold the left one and press {Device.Name(PadKeys.A)}" : "Hold a key, and click as the puck lands";
        }

        /// <summary>One side of the matchup card.</summary>
        private static void Card(VisualElement side, CoreMatch m, TeamState team)
        {
            side.Clear();
            var t = team.Setup;
            side.style.borderBottomColor = Ui.OnDark(Ui.Colour(t, 0, Color.gray));
            side.Badge(t, "card-crest");
            var words = side.Box("card-words");
            words.Text(PreGameHud.Record(t) is { Length: > 0 } record ? $"{t.City}   {record}" : t.City, "card-city");
            words.Text(t.Name, "card-name");
            var g = m.Players[team.Goalie].Setup;
            words.Text($"{g.FirstName} {g.LastName} in goal", "card-goalie");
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
            var off = m == null || app.Current is MatchApp.Mode.Menu or MatchApp.Mode.Film;
            Root.Show(!off);
            if (off || m == null)
            {
                _match = null;
                return;
            }
            var f = app.Frame;
            if (_watching != app.Watching)
            {
                _watching = app.Watching;
                Redevice();
            }
            if (m != _match) Begin(m, f);
            Evening.Update(app);
            // (The card is the end of the show, and before that there's nothing else on the screen.)
            (ShowsReplay, ShowsCard) = (app.Replaying, app.Opening);
            var early = app.Opening && app.Evening!.Now != PreGame.Part.Faceoff;
            _tag.Show(ShowsReplay);
            _card.EnableInClassList("up", ShowsCard && !early);
            _bug.Show(!ShowsCard);
            _skip.Show((ShowsReplay || ShowsCard) && !early);

            _away.Score.text = f.AwayScore.ToString();
            _home.Score.text = f.HomeScore.ToString();
            _away.Shots.text = Shots(m.Away.Shots);
            _home.Shots.text = Shots(m.Home.Shots);
            _period.text = Hud.Period(f.Period, m.InShootout);
            _clock.text = f.Phase == MatchPhase.Final ? "Final" : m.InShootout ? "" : Hud.Clock(f.ClockLeft);
            _period.Show(f.Phase != MatchPhase.Final);
            ShowStrength(m);
            _waiting.text = app.Sitting && !ShowsReplay && !ShowsCard ? Bench(app, m) : app.OnlineNote;
            _waiting.Show(_waiting.text != "");
            ShowPlayer(app, m);
            News(m, f);
            ShowDraw(app, m, dt);
            if (Fight.Update(m, app.Controlled, app.Current is MatchApp.Mode.Live or MatchApp.Mode.Replay && !app.Replaying && !app.Opening) is { } said) Say(said);
            if (Fight.Up) _drawLeft = 0;
            _draw.EnableInClassList("up", _drawLeft > 0);
            Calls.Update(app);
            if (app.Calls is { } calls && calls.Times != _said)
            {
                _said = calls.Times;
                if (calls.Said != "") Say(calls.Said);
            }
            var signed = app.Him >= 0 ? m.Players[app.Him].Feats.Signatures : 0;
            if (signed > _signed) Say(app.OwnMove);
            _signed = signed;

            _bannerLeft -= dt;
            _toastLeft -= dt;
            _banner.EnableInClassList("up", _bannerLeft > 0);
            _banner.EnableInClassList("low", ShowsReplay);
            _toast.EnableInClassList("up", _toastLeft > 0 && _bannerLeft <= 0);
            _keys.Show(app.Current == MatchApp.Mode.Live && Prefs.Hints && !ShowsReplay && !ShowsCard);
        }

        /// <summary>What to say to a career's player while he isn't on the ice.</summary>
        private static string Bench(MatchApp app, CoreMatch m) => m.Team(app.You).Box.Any(b => b.Player == app.Him) ? "In the box" : "On the bench";

        private static string Shots(int n) => n == 1 ? "1 shot" : $"{n} shots";

        private void Begin(CoreMatch m, MatchFrame f)
        {
            _match = m;
            Card(_cardAway, m, m.Away);
            Card(_cardHome, m, m.Home);
            _away.Set(m.Setup.Away);
            _home.Set(m.Setup.Home);
            (_goals, _penalties, _phase, _periodSeen) = (m.GoalEvents.Count, m.PenaltyEvents.Count, f.Phase, f.Period);
            (_hurt, _inGoal) = (m.InjuryEvents.Count, (m.Home.Goalie, m.Away.Goalie));
            _bannerLeft = _toastLeft = _drawLeft = 0;
            Fight.Clear();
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
                text = less.Box.Any(b => b.Counts) ? x == 5 && y == 4 ? $"{more.Setup.City} power play" : $"{more.Setup.City} power play, {x} on {y}" : $"{more.Setup.City} extra attacker";
                if (left > 0) time = " for " + Hud.Clock((left + CoreInfo.TickRate - 1) / CoreInfo.TickRate);
            }
            else if (m.Home.GoaliePulled || m.Away.GoaliePulled) text = "Goalie pulled";
            else if (h < 5 && !m.InShootout) text = $"{h} on {a}";
            if (m.DelayedPenalty is Side against)
            {
                text = "Delayed penalty";
                time = "";
                up = m.Opponent(against).Setup;
            }
            _strength.Show(text != "" && !m.IsOver);
            _strengthText.text = text + time;
            var c = up != null ? Ui.Colour(up, 0, Color.gray) : new Color(0.16f, 0.22f, 0.35f);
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
            var number = me.Setup.Number is int n ? $"{n} " : "";
            _name.text = number + me.Setup.LastName;
            var team = m.Team(me.Side);
            var on = (me.Setup.Pos.Contains("D") ? team.DefenceShiftTicks : team.ForwardShiftTicks) / CoreInfo.TickRate;
            if (app.Career is { } his) on = his.ShiftSeconds;
            _pos.text = me.IsGoalie || m.InShootout ? me.Setup.Pos : $"{on} s on the ice";
            _energy.style.width = Length.Percent((float)me.Energy);
            _energy.EnableInClassList("low", me.Energy < 40);

            var mine = m.Puck.Carrier == i;
            var charge = (float)app.Person.Pad.Charge;
            var hint = "";
            if (app.Person.OneTimerCalled) hint = "One-timer ready";
            else if (app.Person.Receiving) hint = Device.Pad ? "Pass coming: right stick up for a one-timer" : "Pass coming: shoot for a one-timer";
            else if (mine)
            {
                var to = app.PassTarget;
                hint = to >= 0 ? $"Pass to {m.Players[to].Setup.LastName}" : "Pass into space";
                if (me.IsGoalie) hint += Device.Pad ? $"   {Device.Name(PadLayout.KeyFor(Prefs.Scheme, PadActs.Protect, true))}: cover it" : "   Z: cover it";
            }
            if (me.PinnedBy >= 0) hint = "Pinned: push away from the boards";
            else if (m.Holds(me) is { } held) hint = $"Pinning {held.Setup.LastName}: keep it down";
            var called = false;
            if (app.Career != null && !m.InShootout && !mine)
            {
                // (The coach has called his line, or he has had enough himself.)
                called = app.Career.Called && !app.Person.ComingOff;
                var off = Device.Pad ? Device.Name(PadLayout.KeyFor(Prefs.Scheme, PadActs.Switch, false)) : "E";
                if (app.Person.ComingOff) hint = "Coming off";
                else if (called) hint = $"Change! {off}: come off";
                else if (hint == "" && me.Energy < 40) hint = $"{off}: come off";
            }
            _hint.text = hint;
            _hint.EnableInClassList("hot", app.Person.OneTimerCalled || called);
            _power.Show(mine && charge > 0);
            var slap = charge >= 1;
            _powerText.text = slap ? "Slap shot" : "Wrist shot";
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
                _drawTitle.text = mine.SwungAt >= 0 ? d.Timed(mine.SwungAt) > 0 || mine.SwungAt >= d.DropTick ? "..." : "Too soon" : mine.Pick == DrawMove.None ? "Pick your draw" : d.Dropped ? "Go as it lands" : "Wait for it";
                _drawNote.text = $"{him.Setup.LastName} likes to {DrawState.Favourite(him) switch { DrawMove.Pull => "pull it back", DrawMove.TieUp => "tie up", _ => "sweep it" }}";
                return;
            }
            _drawTitle.text = d.Winner == side ? "Won the draw" : "Lost the draw";
            var met = DrawState.Beats(mine.Pick, theirs.Pick);
            var read = mine.Pick == DrawMove.None ? "you didn't pick a draw"
                : met > 0 ? $"your {Word(mine.Pick)} beat a {Word(theirs.Pick)}" : met < 0 ? $"your {Word(mine.Pick)} lost to a {Word(theirs.Pick)}" : $"both went for a {Word(mine.Pick)}";
            _drawNote.text = $"{When(mine, d)}; {read}";
        }

        private static string Title(DrawMove m) => m switch { DrawMove.Pull => "Pull back", DrawMove.TieUp => "Tie up", _ => "Sweep" };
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
            else if (m.InjuryEvents.Count == _hurt + 1) Injury(m, m.InjuryEvents[^1]);
            else if (m.Home.Goalie != _inGoal.Home && _inGoal.Home >= 0) Relief(m, m.Home);
            else if (m.Away.Goalie != _inGoal.Away && _inGoal.Away >= 0) Relief(m, m.Away);
            else if (f.Phase == MatchPhase.Stoppage && _phase != MatchPhase.Stoppage && f.Stoppage != StoppageReason.None && f.Stoppage != StoppageReason.Penalty) Say(Whistle(f.Stoppage));
            else if (f.Phase == MatchPhase.Shootout && _phase != MatchPhase.Shootout) Say("Shootout");
            else if (f.Period != _periodSeen && f.Period == _periodSeen + 1) Say(f.Period > m.Setup.Rules.Periods ? "Overtime" : $"{Hud.Period(f.Period, false)} period");
            (_goals, _penalties, _phase, _periodSeen) = (m.GoalEvents.Count, m.PenaltyEvents.Count, f.Phase, f.Period);
            (_hurt, _inGoal) = (m.InjuryEvents.Count, (m.Home.Goalie, m.Away.Goalie));
        }

        public static string Whistle(StoppageReason r) => r switch
        {
            StoppageReason.Offside => "Offside",
            StoppageReason.Icing => "Icing",
            StoppageReason.Frozen => "Goalie covers it",
            StoppageReason.OutOfPlay => "Out of play",
            StoppageReason.NetOff => "The net is off",
            _ => "Whistle",
        };

        private int _signed;

        private void Say(string text)
        {
            _toastText.text = text;
            _toastLeft = 1.8f;
        }

        private void Goal(CoreMatch m, GoalEvent g)
        {
            var team = g.TeamId == m.Setup.Home.Id ? m.Setup.Home : m.Setup.Away;
            var tag = g.Strength switch { "PP" => "power-play goal", "SH" => "short-handed goal", "EN" => "empty-net goal", _ => "goal" };
            var total = m.GoalEvents.Count(o => o.Scorer == g.Scorer);
            var sub = g.Assists.Count == 0 ? "Unassisted" : "From " + string.Join(" and ", g.Assists.Select(id => Name(m, id)));
            Raise(team, $"{team.City} {tag}", total == 3 ? $"{Name(m, g.Scorer)}: hat trick!" : total > 1 ? $"{Name(m, g.Scorer)} ({total})" : Name(m, g.Scorer), sub, 4.5f);
        }

        private void Penalty(CoreMatch m, PenaltyEvent p)
        {
            var team = p.TeamId == m.Setup.Home.Id ? m.Setup.Home : m.Setup.Away;
            Raise(team, $"{team.City} penalty", Name(m, p.PlayerId), $"{p.Minutes} minutes, {p.Infraction.ToLowerInvariant()}{(CoreMatch.WhatFor(p.Infraction) is { Length: > 0 } why ? ": " + why : "")}", 4f);
        }

        private void Injury(CoreMatch m, InjuryEvent e)
        {
            var team = e.TeamId == m.Setup.Home.Id ? m.Setup.Home : m.Setup.Away;
            Raise(team, $"{team.City} injury", Name(m, e.PlayerId), $"{e.Type}. He won't be back tonight", 3.2f);
        }

        private void Relief(CoreMatch m, TeamState t) => Raise(t.Setup, $"{t.Setup.City} change goalies", Name(m, m.Players[t.Goalie].Id), "He takes over in goal", 3.2f);

        private void Raise(TeamSetup team, string title, string main, string sub, float seconds)
        {
            (_bannerTitle.text, _bannerMain.text, _bannerSub.text) = (title, main, sub);
            var c = Ui.Colour(team, 0, Color.gray);
            _bannerStrip.style.backgroundColor = c;
            _bannerCrest.style.backgroundImage = Background.FromTexture2D(Designs.Logo(Designs.For(team)));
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
