using System;
using System.Collections.Generic;
using System.IO;
using HockeyGM.Match.Contract;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Physics;
using HockeyGM.Match.Rink;

namespace HockeyGM.Match.Sim
{
    /// <summary>Penalties the core calls. The names are the stat sim's (sim-core game.ts).</summary>
    public enum Infraction : byte
    {
        Tripping,
        Hooking,
        Slashing,
        Holding,
        Interference,
        Roughing,
        HighSticking,
        CrossChecking,
        DelayOfGame,
        HoldingTheStick,
        Boarding,
        Charging,
        Fighting,
        Diving,
        Unsportsmanlike,
    }

    /// <summary>
    /// Stage 7: the rules. Offside (with delayed offside and tag-up), hybrid icing, penalties from
    /// contact and <c>discipline</c> (delayed until the offending team touches the puck), the
    /// penalty box, delay of game, fights, pucks frozen in a scrum, and where each faceoff goes.
    /// </summary>
    public sealed partial class Match
    {
        public static readonly string[] InfractionNames =
        {
            "Tripping", "Hooking", "Slashing", "Holding", "Interference", "Roughing", "High-sticking",
            "Cross-checking", "Delay of game", "Holding the stick", "Boarding", "Charging", "Fighting", "Embellishment", "Unsportsmanlike conduct",
        };

        /// <summary>The outer edge of a blue line, seen from the attacking side.</summary>
        public const double ZoneEdge = RinkGeometry.BlueLineX + RinkGeometry.LineWidth / 2;
        /// <summary>A skater is over the line (offside) once his centre is this far past its outer edge: both skates across.</summary>
        public const double OffsideMargin = 0.15;
        /// <summary>The end-zone dots' distance from centre ice, and the neutral-zone dots'.</summary>
        public const double EndDotX = 69 * RinkGeometry.Feet;
        public const double NeutralDotX = 20 * RinkGeometry.Feet;
        public const double DotY = 22 * RinkGeometry.Feet;
        /// <summary>A puck nobody can dig out of a scrum this long is whistled dead.</summary>
        public const int ScrumTicks = 4 * CoreInfo.TickRate;
        /// <summary>Overall rate of fouls (tuned so a team takes about three minors a game, as in the NHL).</summary>
        public const double FoulScale = 0.53;

        public IReadOnlyList<PenaltyEvent> PenaltyEvents => _penaltyEvents;
        /// <summary>Where the next faceoff will be.</summary>
        public Vec2 FaceoffSpot => _faceoffSpot;
        /// <summary>A side whose linesman has his arm up for a delayed offside (it must tag up), or null.</summary>
        /// <summary>During a delayed offside the attackers keep their sticks off the puck until they've all tagged up.</summary>
        public bool StaysOff(PlayerState p) => _delayedOffside == (int)p.Side && !p.IsGoalie;

        public Side? DelayedOffside => _delayedOffside < 0 ? (Side?)null : (Side)_delayedOffside;
        /// <summary>A side with a delayed penalty coming (play stops when it touches the puck), or null.</summary>
        public Side? DelayedPenalty => _pendingSide < 0 ? (Side?)null : (Side)_pendingSide;
        /// <summary>A side whose dump is an icing if nobody touches it, or null.</summary>
        public Side? IcingPending => _icingSide < 0 ? (Side?)null : (Side)_icingSide;

        private readonly List<PenaltyEvent> _penaltyEvents = new List<PenaltyEvent>();
        private readonly List<Penalty> _pending = new List<Penalty>();
        private Vec2 _faceoffSpot = RinkGeometry.CentreDot;
        private readonly bool[] _puckInZone = new bool[2];
        private int _delayedOffside = -1, _offsideTouch = -1;
        private int _icingSide = -1, _icingFrom = -1;
        private double _icingY;
        private int _pendingSide = -1;
        private int _cleanRelease = -1;
        private int _fightAfter = -1;
        private int _stillTicks, _deadTicks;

        private void WriteRules(BinaryWriter w)
        {
            w.Write(_penaltyEvents.Count);
            w.Write(_injuries.Count);
            foreach (var x in HurtRisk) w.Write(x);
            w.Write(_pending.Count);
            foreach (var p in _pending) p.Write(w);
            w.Write(_faceoffSpot.X);
            w.Write(_faceoffSpot.Y);
            w.Write(_puckInZone[0]);
            w.Write(_puckInZone[1]);
            w.Write(_delayedOffside);
            w.Write(_offsideTouch);
            w.Write(_icingSide);
            w.Write(_icingFrom);
            w.Write(_icingY);
            w.Write(_pendingSide);
            w.Write(_cleanRelease);
            w.Write(_fightAfter);
            w.Write(_stillTicks);
            w.Write(_deadTicks);
        }

        private void ReadRules(BinaryReader r)
        {
            var events = r.ReadInt32();
            if (events > _penaltyEvents.Count) throw new InvalidOperationException("A snapshot can only be restored onto a match that has reached it");
            _penaltyEvents.RemoveRange(events, _penaltyEvents.Count - events);
            var hurt = r.ReadInt32();
            if (hurt > _injuries.Count) throw new InvalidOperationException("A snapshot can only be restored onto a match that has reached it");
            _injuries.RemoveRange(hurt, _injuries.Count - hurt);
            for (var i = 0; i < HurtRisk.Length; i++) HurtRisk[i] = r.ReadDouble();
            _pending.Clear();
            var n = r.ReadInt32();
            for (var i = 0; i < n; i++) _pending.Add(Penalty.Read(r));
            _faceoffSpot = new Vec2(r.ReadDouble(), r.ReadDouble());
            _puckInZone[0] = r.ReadBoolean();
            _puckInZone[1] = r.ReadBoolean();
            _delayedOffside = r.ReadInt32();
            _offsideTouch = r.ReadInt32();
            _icingSide = r.ReadInt32();
            _icingFrom = r.ReadInt32();
            _icingY = r.ReadDouble();
            _pendingSide = r.ReadInt32();
            _cleanRelease = r.ReadInt32();
            _fightAfter = r.ReadInt32();
            _stillTicks = r.ReadInt32();
            _deadTicks = r.ReadInt32();
        }

        // ------------------------------------------------------------------ faceoff spots

        /// <summary>An end-zone dot in <paramref name="defending"/>'s own zone, on the side of <paramref name="y"/>.</summary>
        public Vec2 EndDot(Side defending, double y) => new Vec2(-AttackSign(defending) * EndDotX, (y < 0 ? -1 : 1) * DotY);

        /// <summary>A neutral-zone dot just outside <paramref name="attacking"/>'s offensive blue line.</summary>
        public Vec2 NeutralDot(Side attacking, double y) => new Vec2(AttackSign(attacking) * NeutralDotX, (y < 0 ? -1 : 1) * DotY);

        /// <summary>The nearest dot other than centre ice.</summary>
        public static Vec2 NearestDot(Vec2 p)
        {
            var best = RinkGeometry.FaceoffDots[1];
            for (var i = 2; i < RinkGeometry.FaceoffDots.Length; i++)
                if (Vec2.Distance(p, RinkGeometry.FaceoffDots[i]) < Vec2.Distance(p, best)) best = RinkGeometry.FaceoffDots[i];
            return best;
        }

        // ------------------------------------------------------------------ stopping play

        /// <summary>Blow the whistle: the clock stops, any delayed penalty is called, and the faceoff goes to <paramref name="spot"/>.</summary>
        private void Stop(StoppageReason reason, Vec2 spot)
        {
            Phase = MatchPhase.Stoppage;
            Stoppage = reason;
            _phaseTicks = 0;
            Puck.Carrier = -1;
            _faceoffSpot = spot;
            _icingSide = -1;
            _delayedOffside = -1;
            _cleanRelease = -1;
            _stillTicks = _deadTicks = 0;
            if (_pending.Count > 0)
            {
                var offender = _players[_pending[0].Player].Side;
                AssessPending(waiveMinor: false);
                if (reason != StoppageReason.InNet) _faceoffSpot = EndDot(offender, Puck.Position.Y);
            }
            if (_fightAfter >= 0) Fight();
        }

        // ------------------------------------------------------------------ each tick of play

        /// <summary>The linesmen and referees, after the puck has moved.</summary>
        private void Officiate()
        {
            Offside();
            if (Phase != MatchPhase.Play) return;
            Icing();
            if (Phase != MatchPhase.Play) return;
            HookingAndHolding();
            if (Phase != MatchPhase.Play) return;
            DelayedPenaltyTick();
            if (Phase != MatchPhase.Play) return;
            Scrum();
            if (Phase != MatchPhase.Play) return;
            NetOff();
        }

        private void Offside()
        {
            var carrier = Puck.Carrier >= 0 ? _players[Puck.Carrier] : null;
            foreach (var t in new[] { Home, Away })
            {
                var s = (int)t.Side;
                var d = AttackSign(t.Side);
                var pu = Puck.Position.X * d;
                if (!_puckInZone[s])
                {
                    if (pu - PuckState.Radius <= ZoneEdge) continue;
                    _puckInZone[s] = true;
                    // Only the attacking team taking it in can be offside.
                    Side? by = carrier?.Side ?? (Puck.LastTouch >= 0 ? _players[Puck.LastTouch].Side : (Side?)null);
                    if (by != t.Side) continue;
                    var offside = false;
                    foreach (var p in _players)
                        if (p.OnIce && !p.IsGoalie && p.Side == t.Side && p.Index != Puck.Carrier && p.Position.X * d > ZoneEdge + OffsideMargin)
                            offside = true;
                    if (!offside) continue;
                    if (carrier != null)
                    {
                        CallOffside(t);
                        return;
                    }
                    _delayedOffside = s;
                    _offsideTouch = Puck.LastTouch;
                }
                else if (pu + PuckState.Radius < RinkGeometry.BlueLineX - RinkGeometry.LineWidth / 2)
                {
                    _puckInZone[s] = false;
                    if (_delayedOffside == s) _delayedOffside = -1;
                }
            }
            if (_delayedOffside < 0) return;
            var side = (Side)_delayedOffside;
            var team = Team(side);
            // Playing it is offside; a puck that merely glances off a man skating out to tag up is let go.
            if (carrier != null && carrier.Side == side)
            {
                CallOffside(team);
                return;
            }
            // Tag up: once every attacker is back on the line, play on.
            var sign = AttackSign(side);
            foreach (var p in _players)
                if (p.OnIce && !p.IsGoalie && p.Side == side && p.Position.X * sign > ZoneEdge) return;
            _delayedOffside = -1;
        }

        private void CallOffside(TeamState t)
        {
            t.Offsides++;
            Stop(StoppageReason.Offside, NeutralDot(t.Side, Puck.Position.Y));
        }

        /// <summary>A puck leaving a stick (a shot, pass, dump, chip): might it be an icing, or go over the glass?</summary>
        private void Released(PlayerState p)
        {
            _icingSide = -1;
            _cleanRelease = -1;
            if (Phase != MatchPhase.Play) return;
            var d = AttackSign(p.Side);
            var u = Puck.Position.X * d;
            if (u < 0 && SkatersFor(p.Side) >= SkatersFor(Opponent(p.Side).Side))
            {
                _icingSide = (int)p.Side;
                _icingFrom = p.Index;
                _icingY = Puck.Position.Y;
            }
            if (u < -RinkGeometry.BlueLineX) _cleanRelease = p.Index;
        }

        /// <summary>Hybrid icing: when the puck crosses the goal line untouched, whoever would reach the dots first decides it.</summary>
        private void Icing()
        {
            if (_icingSide < 0) return;
            if (Puck.Carrier >= 0 || Puck.InNet || Puck.LastTouch != _icingFrom)
            {
                _icingSide = -1;
                return;
            }
            var side = (Side)_icingSide;
            var d = AttackSign(side);
            if (Puck.Position.X * d < RinkGeometry.GoalLineX + PuckState.Radius) return;
            var attacker = Race(side, d);
            var defender = Race(Opponent(side).Side, d);
            _icingSide = -1;
            if (defender > attacker) return; // waved off: the attacker gets there first
            Team(side).Icings++;
            Team(side).NoChange = true;
            Stop(StoppageReason.Icing, EndDot(side, _icingY));
        }

        /// <summary>Seconds until this side's quickest skater reaches the line through the end-zone dots at the +d end.</summary>
        private double Race(Side side, int d)
        {
            var best = double.MaxValue;
            foreach (var p in _players)
            {
                if (!p.OnIce || p.IsGoalie || p.Side != side || p.DownTicks > 0 || p.Changing) continue;
                var left = Math.Max(0, EndDotX - p.Position.X * d);
                var t = left / (0.85 * p.Skating.TopSpeed) - Math.Max(0, p.Velocity.X * d) * 0.05;
                best = Math.Min(best, t);
            }
            return best;
        }

        // ------------------------------------------------------------------ penalties

        /// <summary>Missed pokes are common, so each one is called less often.</summary>
        private const double StickFoulScale = 0.21;

        /// <summary>How likely this player is to take a penalty: <c>discipline</c>, and the commissioner's slider.</summary>
        private double FoulRate(PlayerState p) =>
            FoulScale * Setup.Rules.Sliders.Penalties * (1.6 - 1.2 * ActionSpec.Scale(p.Ratings?.Discipline ?? 60)) * Watched(p);

        /// <summary>
        /// A referee's arm goes up. Play stops at once if the offending team has the puck; otherwise
        /// it's a delayed penalty, called when they touch it or play stops.
        /// </summary>
        internal void CallFoul(PlayerState offender, Infraction infraction, int minutes = 2)
        {
            if (Phase != MatchPhase.Play || offender.IsGoalie) return;
            foreach (var p in _pending) if (p.Player == offender.Index) return; // one at a time
            if (minutes == 2 && offender.Can(Skill.TheEar) && !offender.Feats.EarUsed)
            {
                offender.Feats.EarUsed = true;
                return;
            }
            _pending.Add(new Penalty { Player = offender.Index, Minutes = minutes, Infraction = (byte)infraction, Counts = true });
            var both = _pendingSide >= 0 && _pendingSide != (int)offender.Side;
            _pendingSide = (int)offender.Side;
            if (both || (Puck.Carrier >= 0 && _players[Puck.Carrier].Side == offender.Side))
                Stop(StoppageReason.Penalty, EndDot(offender.Side, Puck.Position.Y));
        }

        /// <summary>A delayed penalty: whistle when the offending team gets the puck; the other team pulls its goalie meanwhile.</summary>
        private void DelayedPenaltyTick()
        {
            if (_pendingSide < 0 || Puck.Carrier < 0) return;
            var c = _players[Puck.Carrier];
            if ((int)c.Side == _pendingSide)
            {
                Stop(StoppageReason.Penalty, EndDot(c.Side, Puck.Position.Y));
                return;
            }
            var t = Team(c.Side);
            if (!t.GoaliePulled && !Options.EmptyNets && !c.IsGoalie)
            {
                t.GoaliePulled = true;
                Emit("goalie-pulled", t.Side, _players[t.Goalie].Id, text: "delayed penalty");
            }
        }

        /// <summary>Call the penalties waiting. <paramref name="waiveMinor"/>: a goal against the offending team wipes out one minor.</summary>
        private void AssessPending(bool waiveMinor)
        {
            var edge = SkatersFor(Side.Home) - SkatersFor(Side.Away);
            foreach (var pen in _pending)
            {
                var p = _players[pen.Player];
                var waived = waiveMinor && pen.Minutes == 2;
                if (waived) waiveMinor = false;
                Assess(p, (Infraction)pen.Infraction, pen.Minutes, pen.Counts, waived);
            }
            _pending.Clear();
            _pendingSide = -1;
            CountPowerPlay(edge);
        }

        /// <summary>
        /// Someone gained a man since the home side's edge was <paramref name="before"/>: that's a power play for them,
        /// whether the other side was penalized or their own man came back while both were short.
        /// </summary>
        private void CountPowerPlay(int before)
        {
            var now = SkatersFor(Side.Home) - SkatersFor(Side.Away);
            if (now > 0 && now > before) Home.PpOpps += now - Math.Max(0, before);
            if (now < 0 && now < before) Away.PpOpps += Math.Min(0, before) - now;
        }

        /// <summary>Book a penalty: minutes and the box.</summary>
        private void Assess(PlayerState p, Infraction infraction, int minutes, bool counts, bool waived = false)
        {
            var t = Team(p.Side);
            var o = Opponent(p.Side);
            var wasEven = SkatersFor(o.Side) == SkatersFor(t.Side);
            p.Pim += minutes;
            t.Pim += minutes;
            t.Penalties++;
            var name = InfractionNames[(int)infraction];
            _penaltyEvents.Add(new PenaltyEvent
            {
                Period = Period,
                Time = PeriodTicks / CoreInfo.TickRate,
                TeamId = t.Setup.Id,
                PlayerId = p.Id,
                Minutes = minutes,
                Infraction = name,
            });
            if (infraction != Infraction.Fighting) Emit("penalty", p.Side, p.Id, text: $"{name}, {minutes} minutes");
            if (waived) return;
            t.Box.Add(new Penalty { Player = p.Index, Minutes = minutes, Infraction = (byte)infraction, Counts = counts, TicksLeft = minutes * 60 * CoreInfo.TickRate });
            if (counts && wasEven)
            {
                t.SpecialUnit = o.SpecialUnit = 0;
                t.SpecialTicks = o.SpecialTicks = 0;
            }
            if (p.OnIce || !InPenaltyBox(p)) PutInBox(p);
        }

        /// <summary>Penalty clocks run with the game clock; only two that count run at once.</summary>
        private void PenaltyClocks()
        {
            var edge = SkatersFor(Side.Home) - SkatersFor(Side.Away);
            foreach (var t in new[] { Home, Away })
            {
                var running = 0;
                for (var i = 0; i < t.Box.Count; i++)
                {
                    var b = t.Box[i];
                    if (b.Counts && ++running > 2) continue;
                    if (--b.TicksLeft > 0) continue;
                    t.Box.RemoveAt(i--);
                    if (b.Counts) running--;
                    ReleaseFromBox(t, _players[b.Player]);
                }
            }
            if (Phase == MatchPhase.Play) CountPowerPlay(edge);
        }

        /// <summary>A penalty is over: back on from the box door if his team is a man short, else to the bench.</summary>
        private void ReleaseFromBox(TeamState t, PlayerState p)
        {
            Emit("penalty-over", t.Side, p.Id);
            if (t.InBox(p.Index)) return; // another one to serve
            var onIce = 0;
            foreach (var q in _players) if (q.OnIce && !q.IsGoalie && q.Side == t.Side) onIce++;
            if (Phase == MatchPhase.Play && onIce < SkatersAllowed(t.Side) && !t.IsHurt(p.Index))
            {
                var (from, to) = t.Side == Side.Home ? RinkGeometry.HomePenaltyBox : RinkGeometry.AwayPenaltyBox;
                ComeOn(p, new Vec2((from + to) / 2, -RinkGeometry.HalfWidth + 0.9), new Vec2(0, 2.0));
            }
            else PutOnBench(p);
        }

        /// <summary>A goal on a power play ends the shortest minor being served against the scorers.</summary>
        private void EndMinorOnGoal(TeamState shorthanded)
        {
            Penalty? first = null;
            var running = 0;
            foreach (var b in shorthanded.Box)
            {
                if (!b.Counts) continue;
                if (++running > 2) break;
                if (b.Minutes != 2 && b.Minutes != 4) continue;
                if (first == null || b.TicksLeft < first.TicksLeft) first = b;
            }
            if (first == null) return;
            var half = 2 * 60 * CoreInfo.TickRate;
            if (first.Minutes == 4 && first.TicksLeft > half)
            {
                first.TicksLeft = half; // the first half of a double minor ends
                return;
            }
            shorthanded.Box.Remove(first);
            Emit("penalty-over", shorthanded.Side, _players[first.Player].Id);
            if (!shorthanded.InBox(first.Player)) PutOnBench(_players[first.Player]);
        }

        private bool InPenaltyBox(PlayerState p) => !p.OnIce && p.Position.Y < 0;

        private void PutInBox(PlayerState p)
        {
            var (from, to) = p.Side == Side.Home ? RinkGeometry.HomePenaltyBox : RinkGeometry.AwayPenaltyBox;
            if (Puck.Carrier == p.Index) Puck.Carrier = -1;
            p.OnIce = false;
            p.Changing = false;
            p.Position = new Vec2((from + to) / 2, -RinkGeometry.HalfWidth - 1.0);
            p.Velocity = Vec2.Zero;
            ResetBody(p);
        }

        // ------------------------------------------------------------------ fouls from play

        // Every call is for something he did that can be seen, and only then is there any luck in it: whether the referee
        // called it, by the offender's discipline and the penalties slider. What each is for is in <see cref="WhatFor"/>.

        /// <summary>Going this fast into him himself (m/s), it's a run at him: over a couple of strides more it's always one.</summary>
        public const double RunAt = 7.4;

        /// <summary>
        /// A body check landed. Interference: he hadn't had the puck for a while, and it wasn't near. Boarding: from behind, into the
        /// boards. Charging: a run at him, by the hitter's own speed (a man standing still can't charge). Cross-checking: in the back.
        /// Roughing: he was already going down. And sometimes a fight after.
        /// </summary>
        private void HitFoul(PlayerState hitter, PlayerState target, double own, bool falling, bool down)
        {
            var k = FoulRate(hitter) * Seen(target);
            var fromBehind = Vec2.Dot((target.Position - hitter.Position).Normalized(), Vec2.FromAngle(target.Facing)) > 0.75;
            var carrying = Tick - target.HadIt <= FinishWithin;
            if (Late(target) && (hitter.Feats.Flying || _rng.Chance(0.4 * k))) CallFoul(hitter, Infraction.Interference);
            else if (fromBehind && RinkGeometry.BoardDistance(target.Position) > -1.2 && own > 2.5 && _rng.Chance(0.35 * k)) CallFoul(hitter, Infraction.Boarding);
            else if (own > RunAt && _rng.Chance(Math.Min(0.8, 0.45 * (own - RunAt)) * k)) CallFoul(hitter, Infraction.Charging);
            else if (falling && _rng.Chance(0.25 * k)) CallFoul(hitter, Infraction.Roughing);
            else if (fromBehind && own > 2.5 && _rng.Chance((carrying ? 0.12 : 0.25) * k)) CallFoul(hitter, Infraction.CrossChecking);
            if (down && _fightAfter < 0 && _rng.Chance(0.03 * Setup.Rules.Sliders.Fights)) _fightAfter = hitter.Index;
        }

        /// <summary>
        /// A poke that missed the puck and caught the man. From behind there's no way to the puck but through him, so it's far likelier to be
        /// a penalty: his feet are taken from him, or the stick hooks him and he's slowed. From in front it's a slash if it's anything.
        /// </summary>
        private void StickFoul(PlayerState p, PlayerState carrier)
        {
            var behind = Behind(p, carrier);
            var k = FoulRate(p) * StickFoulScale * Seen(carrier) * (behind ? 1.7 : 0.7);
            if (_rng.Chance(0.25 * k))
            {
                carrier.DownTicks = KnockdownTicks / 2;
                carrier.StumbleTicks = 0;
                // His feet are taken from under him: he goes the way he was going.
                carrier.Knock = new Knock { Kind = KnockKind.Fall, Push = carrier.Velocity * 0.15, Force = 1 };
                carrier.Action = ActionKind.None;
                KnockLoose(carrier.Velocity * 0.5, p.Index);
                CallFoul(p, Infraction.Tripping);
            }
            else if (behind && _rng.Chance(0.25 * k))
            {
                carrier.Velocity *= 0.75;
                CallFoul(p, Infraction.Hooking);
            }
            else if (!behind && _rng.Chance(0.12 * k)) CallFoul(p, _rng.Chance(0.6) ? Infraction.Slashing : Infraction.HighSticking);
            else GoesDown(carrier, p);
        }

        /// <summary>Lifting the stick of a man who hasn't the puck, or just had it, and isn't near it: holding the stick. Of one who has, it's a good play.</summary>
        private void LiftFoul(PlayerState p, PlayerState target)
        {
            if (Late(target) && _rng.Chance(0.35 * FoulRate(p))) CallFoul(p, Infraction.HoldingTheStick);
        }

        /// <summary>
        /// A defender beaten and hanging on behind the carrier: hooking or holding. The computer's men do it to slow him down; a person's
        /// man only skates behind him, unless the person does something with his stick (<see cref="StickFoul"/>).
        /// </summary>
        private void HookingAndHolding()
        {
            if (Puck.Carrier < 0) return;
            var c = _players[Puck.Carrier];
            var speed = c.Velocity.Length;
            if (c.IsGoalie || speed < 2.5) return;
            var dir = c.Velocity / speed;
            foreach (var q in _players)
            {
                if (!q.OnIce || q.IsGoalie || q.Side == c.Side || q.DownTicks > 0 || q.Intent.Has(IntentButtons.Person)) continue;
                var rel = q.Position - c.Position;
                if (rel.Length > 1.2 || Vec2.Dot(rel, dir) > -0.2) continue;
                if (!_rng.Chance(0.06 * FoulRate(q) * Seen(c) * CoreInfo.Dt)) continue;
                c.Velocity *= 0.7;
                CallFoul(q, _rng.Chance(0.55) ? Infraction.Hooking : Infraction.Holding);
                return;
            }
        }

        /// <summary>What a call is for, in a few words, for the banner.</summary>
        public static string WhatFor(string infraction) => infraction switch
        {
            "Tripping" => "took his feet out from under him",
            "Hooking" => "hooked him from behind",
            "Holding" => "held on to him from behind",
            "Slashing" => "missed the puck and got the man",
            "High-sticking" => "missed the puck and caught him high",
            "Interference" => "hit a man who didn't have the puck",
            "Roughing" => "hit him again on his way down",
            "Cross-checking" => "hit him in the back",
            "Boarding" => "from behind, into the boards",
            "Charging" => "took a run at him",
            "Holding the stick" => "lifted his stick away from the puck",
            "Delay of game" => "over the glass from his own end",
            _ => "",
        };

        /// <summary>Two players drop the gloves at the next whistle after a big hit: five minutes each, no power play.</summary>
        private void Fight()
        {
            var a = _players[_fightAfter];
            _fightAfter = -1;
            PlayerState? b = null;
            foreach (var q in _players)
                if (q.OnIce && !q.IsGoalie && q.Side != a.Side && (b == null || Vec2.Distance(q.Position, a.Position) < Vec2.Distance(b.Position, a.Position)))
                    b = q;
            if (a.Feats.Tester > 0 && _players[a.Feats.Tester - 1].OnIce) b = _players[a.Feats.Tester - 1];
            a.Feats.Tester = 0;
            if (b == null || !a.OnIce) return;
            Emit("fight", a.Side, a.Id, b.Id, text: "Fighting, 5 minutes each");
            Assess(a, Infraction.Fighting, 5, counts: false);
            Assess(b, Infraction.Fighting, 5, counts: false);
        }

        /// <summary>A puck nobody can dig out (pinned in a scrum, or dead with nobody near) is whistled down.</summary>
        private void Scrum()
        {
            var pxy = Puck.Position.XY;
            var moving = Puck.Carrier >= 0 ? _players[Puck.Carrier].Velocity.Length : Puck.Velocity.XY.Length;
            if (moving < 0.6)
            {
                var home = false;
                var away = false;
                var anyone = false;
                foreach (var p in _players)
                {
                    if (!p.OnIce || p.IsGoalie) continue;
                    var d = Vec2.Distance(p.Position, pxy);
                    if (d < 2.0)
                    {
                        if (p.Side == Side.Home) home = true;
                        else away = true;
                    }
                    if (d < 6.0) anyone = true;
                }
                // A loose puck pinned under bodies goes quickly; a carried one when he's pinned on it a while.
                _stillTicks = home && away ? _stillTicks + (Puck.Carrier < 0 ? 2 : 1) : 0;
                _deadTicks = anyone ? 0 : _deadTicks + 1;
            }
            else _stillTicks = _deadTicks = 0;
            if (_stillTicks > 2 * ScrumTicks || _deadTicks > 5 * ScrumTicks) Stop(StoppageReason.Scrum, NearestDot(pxy));
        }

        /// <summary>The puck went over the glass: delay of game if it was fired straight out from the shooter's own zone.</summary>
        private void OverTheGlass(bool deflected)
        {
            var spot = NearestDot(Puck.Position.XY);
            if (_cleanRelease >= 0 && !deflected) CallFoul(_players[_cleanRelease], Infraction.DelayOfGame);
            Stop(StoppageReason.OutOfPlay, spot);
        }
    }
}
