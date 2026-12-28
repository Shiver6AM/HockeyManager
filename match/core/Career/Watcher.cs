using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Rink;
using HockeyGM.Match.Sim;

namespace HockeyGM.Match.Career
{
    /// <summary>One thing the coach saw: what (see <see cref="Watcher"/>), when, and how much of it.</summary>
    public readonly struct Moment
    {
        public readonly string Kind;
        public readonly int Period, Second;
        public readonly double Value;
        public Moment(string kind, int period, int second, double value) => (Kind, Period, Second, Value) = (kind, period, second, value);
    }

    /// <summary>
    /// The coach's eyes on one man (a pro career's): it follows the match a tick at a time and keeps what a coach would have seen of him. It only
    /// looks. Nothing in the match knows it's there, so a game with it and one without are the same game.
    /// <para>Call <see cref="Look"/> after every step. What it saw goes back to the career as <see cref="Write"/>'s text.</para>
    /// </summary>
    public sealed class Watcher
    {
        /// <summary>A shift longer than this is too long, in seconds; and he has this long to get off once he's called.</summary>
        public const int LongShift = 75, SlowOff = 9;
        /// <summary>A pass is a setup if there's a shot off it within this, and a puck lost this soon after he had it is on him, in seconds.</summary>
        public const double SetUpWithin = 3, LostWithin = 2.5;
        /// <summary>Back in time: no further behind the puck than this when they bring it over our line, metres.</summary>
        public const double BackWithin = 6;
        private const int Most = 40;

        private readonly int _him;
        private readonly int _star;
        private readonly double _minutes;
        private readonly Dictionary<string, double> _n = new Dictionary<string, double>();
        private readonly List<Moment> _moments = new List<Moment>();

        private bool _on, _called;
        private int _shift, _late, _events, _goals;
        private int _carrier = -1, _hadIt = -100000, _passTick = -100000, _passTo = -1, _tookIt = -100000;
        private bool _shotLive, _passed, _inOurs;
        private int _lastShot = -1, _lastTick = -1, _attempts, _hits, _blocks, _won, _lost;

        /// <param name="star">The man he's out there against tonight, if the coach has given him one.</param>
        public Watcher(Sim.Match m, string player, string? star = null)
        {
            _him = m.IndexOf(player);
            _star = star == null ? -1 : m.IndexOf(star);
            _minutes = m.Setup.Rules.PeriodSeconds / 60.0;
        }

        public IReadOnlyDictionary<string, double> Numbers => _n;
        public IReadOnlyList<Moment> Moments => _moments;
        /// <summary>He's been told to come off and hasn't.</summary>
        public bool Called => _called;
        /// <summary>How long he's been out, in seconds.</summary>
        public int ShiftSeconds => _on ? _shift / CoreInfo.TickRate : 0;

        private void Add(string key, double x = 1) => _n[key] = (_n.TryGetValue(key, out var was) ? was : 0) + x;

        private void Saw(Sim.Match m, string kind, double value = 0)
        {
            if (_moments.Count < Most) _moments.Add(new Moment(kind, m.Period, m.PeriodTicks / CoreInfo.TickRate, value));
        }

        /// <summary>One look, after a step.</summary>
        public void Look(Sim.Match m)
        {
            if (_him < 0 || m.Tick == _lastTick) return;
            _lastTick = m.Tick;
            var p = m.Players[_him];
            Shifts(m, p);
            Goals(m, p);
            var play = m.Phase == MatchPhase.Play;
            if (play && p.OnIce) Add("ice", CoreInfo.Dt);
            Puck(m, p, play);
            Attempts(m, p);
            if (play) TheirRush(m, p);
            Count("hits", p.Hits, ref _hits);
            Count("blocks", p.Blocks, ref _blocks);
            Count("dives", p.Feats.Dives, ref _dives);
            Count("argued", p.Feats.Argued, ref _argued);
            Count("draws-won", p.FaceoffsWon, ref _won);
            Count("draws-lost", p.FaceoffsLost, ref _lost);
        }

        private void Count(string key, int now, ref int was)
        {
            if (now != was) Add(key, now - was);
            was = now;
        }

        private void Shifts(Sim.Match m, PlayerState p)
        {
            if (p.OnIce && !_on) (_on, _shift, _late, _called) = (true, 0, 0, false);
            if (!p.OnIce)
            {
                if (_on)
                {
                    var seconds = _shift / (double)CoreInfo.TickRate;
                    if (seconds > 3)
                    {
                        Add("shifts");
                        Add("shift-seconds", seconds);
                        if (seconds > LongShift)
                        {
                            Add("long-shifts");
                            Saw(m, "long-shift", seconds);
                        }
                    }
                }
                (_on, _called) = (false, false);
                return;
            }
            if (m.Phase != MatchPhase.Play) return;
            _shift++;
            if (p.Changing && m.Puck.Carrier != p.Index)
            {
                _called = true;
                if (++_late == SlowOff * CoreInfo.TickRate)
                {
                    Add("slow-off");
                    Saw(m, "slow-off", _shift / (double)CoreInfo.TickRate);
                }
            }
            else if (!p.Changing) _called = false;
        }

        private void Goals(Sim.Match m, PlayerState p)
        {
            for (; _goals < m.GoalEvents.Count; _goals++)
            {
                var g = m.GoalEvents[_goals];
                var ours = g.TeamId == m.Team(p.Side).Setup.Id;
                if (ours && g.Scorer == p.Id)
                {
                    Add("goals");
                    Saw(m, "goal");
                }
                else if (ours && g.Assists.Contains(p.Id))
                {
                    Add("assists");
                    Saw(m, "assist");
                }
                if (!_on || g.Strength != "EV") continue;
                Add(ours ? "goals-for" : "goals-against");
                if (ours) continue;
                var net = RinkGeometry.Net(-m.AttackSign(p.Side)).GoalCentre;
                var scorer = m.IndexOf(g.Scorer);
                var gave = m.Tick - _hadIt < 6 * CoreInfo.TickRate && _tookIt < _hadIt;
                var far = scorer >= 0 && Vec2.Distance(p.Position, net) > Vec2.Distance(m.Players[scorer].Position, net) + 9;
                var kind = gave ? "goal-off-giveaway" : _shift > LongShift * CoreInfo.TickRate ? "goal-tired" : far ? "goal-not-back" : "goal-against";
                if (kind != "goal-against") Add("on-him");
                Saw(m, kind, _shift / (double)CoreInfo.TickRate);
            }
        }

        private void Puck(Sim.Match m, PlayerState p, bool play)
        {
            var c = m.Puck.Carrier;
            if (!play)
            {
                (_carrier, _passed) = (c, false);
                return;
            }
            var ownEnd = p.Position.X * m.AttackSign(p.Side) < -Sim.Match.ZoneEdge;
            if (c == _him)
            {
                if (m.Tick - _hadIt > CoreInfo.TickRate) (_ahead, _beaten) = (0, 0);
                Beats(m, p);
                _hadIt = m.Tick;
                Add("puck", CoreInfo.Dt);
                if (_carrier != _him && _carrier != c && _lastCarrier >= 0 && m.Players[_lastCarrier].Side != p.Side && m.Tick - _lastHad < 3 * CoreInfo.TickRate)
                {
                    Add("takeaways");
                    _tookIt = m.Tick;
                    if (ownEnd) Saw(m, "takeaway");
                }
            }
            else if (_carrier == _him && c < 0 && Physics_IsPass(p))
            {
                (_passed, _passTick, _passTo) = (true, m.Tick, -1);
                Add("passes");
            }
            if (c >= 0 && c != _carrier && c != _him)
            {
                var ours = m.Players[c].Side == p.Side;
                if (_passed)
                {
                    if (ours)
                    {
                        Add("passes-made");
                        _passTo = c;
                    }
                    _passed = false;
                }
                if (!ours && !m.Players[c].IsGoalie && _lastCarrier == _him && m.Tick - _hadIt < LostWithin * CoreInfo.TickRate && !_shotLive)
                {
                    Add("giveaways");
                    if (_lostInOwnEnd)
                    {
                        Add("giveaways-own-end");
                        Saw(m, "giveaway");
                    }
                }
            }
            if (c == _him) _lostInOwnEnd = ownEnd;
            if (c >= 0) (_lastCarrier, _lastHad) = (c, m.Tick);
            _carrier = c;
        }

        private int _lastCarrier = -1, _lastHad = -100000;
        private bool _lostInOwnEnd;
        /// <summary>Men in front of him on this carry (by bit), and those he has left behind him.</summary>
        private ulong _ahead;
        private int _beaten, _dives, _argued;

        private void Beats(Sim.Match m, PlayerState p)
        {
            foreach (var q in m.Players)
            {
                if (q.Side == p.Side || q.IsGoalie || q.Index >= 64) continue;
                var (bit, ahead, far) = (1ul << q.Index, (q.Position.X - p.Position.X) * m.AttackSign(p.Side), Vec2.Distance(q.Position, p.Position));
                if (!q.OnIce || far > 7) _ahead &= ~bit;
                else if (ahead > 0.4 && far < 3.2) _ahead |= bit;
                else if (ahead < -0.6 && (_ahead & bit) != 0) (_ahead, _beaten) = (_ahead & ~bit, _beaten + 1);
            }
        }

        private static bool Physics_IsPass(PlayerState p) => p.Action != ActionKind.None && ActionSpec.Of(p.Action).IsPass;

        private void Attempts(Sim.Match m, PlayerState p)
        {
            var live = m.Shot.Active;
            if (live && (!_shotLive || m.Shot.Tick != _lastShot))
            {
                _lastShot = m.Shot.Tick;
                var ours = m.Shot.Side == p.Side;
                if (p.OnIce) Add(ours ? "tries-for" : "tries-against");
                if (ours && m.Shot.Shooter != _him && m.Shot.Shooter == _passTo && m.Tick - _passTick < SetUpWithin * CoreInfo.TickRate) Add("set-ups");
                if (m.Shot.Shooter == _star && p.OnIce) Add("star-tries");
            }
            _shotLive = live;
            if (p.Attempts > _attempts) Add("tries", p.Attempts - _attempts);
            _attempts = p.Attempts;
            Refusals(m);
            for (; _events < m.Events.Count; _events++)
            {
                var e = m.Events[_events];
                if (e.Player == p.Id && (e.Type == "shot" || e.Type == "goal"))
                {
                    Add("shots");
                    // (Where he puts them: that's what goalies learn about him.)
                    Add("spot-" + Sim.Match.SpotOf(m.Shot.TargetY, m.Shot.TargetZ, m.AttackSign(p.Side)), e.Type == "goal" ? 3 : 1);
                    if (e.Type == "goal" && _beaten >= 2 && m.Tick - _hadIt < 2 * CoreInfo.TickRate)
                    {
                        Add("beauties");
                        Saw(m, "beauty", _beaten);
                    }
                }
                if (e.Type == "hit" && e.Other == p.Id) Add("taken");
                if (e.Type == "fight" && (e.Player == p.Id || e.Other == p.Id))
                {
                    Add("fights");
                    var by = m.Team(p.Side).Score - m.Opponent(p.Side).Score;
                    if (m.Fight.Jumped && m.Fight.A.Man == _him)
                    {
                        Add("jumped");
                        Saw(m, "jumped");
                    }
                    else if (by < 0) Saw(m, "fight-behind");
                    else if (by > 0 && by < 3 && m.Period >= m.Setup.Rules.Periods) Saw(m, "fight-ahead");
                }
                if (e.Type == "fight-over" && e.Side != null)
                {
                    if (e.Player == p.Id) Add("fights-won");
                    else if (e.Other == p.Id) Add("fights-lost");
                }
                if (e.Player == p.Id && e.Type == "penalty")
                {
                    Add("penalties");
                    Saw(m, "penalty");
                }
                if (e.Type == "goal" && _star >= 0 && e.Player == m.Players[_star].Id) Add(p.OnIce ? "star-goals-on" : "star-goals-off");
            }
        }

        private int _refusedAt = -100000;

        /// <summary>Somebody wanted a word about something he did, and he wouldn't.</summary>
        private void Refusals(Sim.Match m)
        {
            var f = m.Fight;
            if (f.RefusedTick == _refusedAt) return;
            _refusedAt = f.RefusedTick;
            if (f.RefusedBy == _him && f.Cause != FightCause.Asked) Add("turned-down");
        }

        /// <summary>They carry it over our line: is he back?</summary>
        private void TheirRush(Sim.Match m, PlayerState p)
        {
            var sign = m.AttackSign(p.Side);
            var c = m.Puck.Carrier;
            var ours = m.Puck.Position.X * sign < -RinkGeometry.BlueLineX;
            if (ours && !_inOurs && c >= 0 && m.Players[c].Side != p.Side && p.OnIce && !p.Changing && _shift > 3 * CoreInfo.TickRate)
            {
                var behind = (p.Position.X - m.Puck.Position.X) * sign;
                Add("rushes");
                if (behind < BackWithin) Add("back");
                else if (behind > 14) Saw(m, "not-back", behind);
            }
            _inOurs = ours;
        }

        /// <summary>What it saw, for the career: {"minutes":5,"n":{"shifts":21,...},"m":[["long-shift",2,341,92],...]}.</summary>
        public string Write()
        {
            var s = new StringBuilder("{\"minutes\":").Append(_minutes.ToString(CultureInfo.InvariantCulture)).Append(",\"n\":{");
            var first = true;
            foreach (var kv in _n)
            {
                if (!first) s.Append(',');
                first = false;
                s.Append('"').Append(kv.Key).Append("\":").Append(Math.Round(kv.Value, 1).ToString(CultureInfo.InvariantCulture));
            }
            s.Append("},\"m\":[");
            for (var i = 0; i < _moments.Count; i++)
            {
                var m = _moments[i];
                if (i > 0) s.Append(',');
                s.Append("[\"").Append(m.Kind).Append("\",").Append(m.Period).Append(',').Append(m.Second).Append(',').Append(Math.Round(m.Value).ToString(CultureInfo.InvariantCulture)).Append(']');
            }
            return s.Append("]}").ToString();
        }
    }
}
