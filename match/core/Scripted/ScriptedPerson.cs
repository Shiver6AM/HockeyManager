using System;
using HockeyGM.Match.AI;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Rink;
using HockeyGM.Match.Sim;
using HockeyGM.Match.View;

namespace HockeyGM.Match.Scripted
{
    /// <summary>
    /// Stands in for a person in tests (stage 12): one skater at a time through the same
    /// <see cref="PadControl"/>, with control going to whoever gets the puck, and the team AI playing
    /// everyone else. He plays simple, sensible hockey and only looks up a few times a second: carry it
    /// at the net, pass when somebody's on him, shoot from close in, chase and poke without it.
    /// </summary>
    public sealed class ScriptedPerson : IInputSource
    {
        /// <summary>Ticks between looks: about a person's reaction time.</summary>
        public const int LookTicks = 18;

        public TeamAI Ai { get; }
        public Side Side { get; }
        public int Controlled => _person.Controlled;

        // What he was offered: for the "teammates ignore you" check.
        public int Looks, OpenMates, LooksWithNobody;
        /// <summary>The same for the other team's (AI) carriers, looked at as often.</summary>
        public int AiLooks, AiOpenMates, AiLooksWithNobody;

        /// <summary>Ticks of play he controlled someone, those with the man called to the bench, and the man's energy summed.</summary>
        public int Ticks, CalledOffTicks;
        public double EnergySum;

        private readonly Rng _rng;
        private readonly PersonControl _person;
        private PadState _state;
        private int _nextLook, _shoot, _pass, _nextPoke, _hadSince;
        private Vec2 _aim;

        public ScriptedPerson(TeamAI ai, Side side, uint seed) : this(ai, new PersonControl(ai, side), seed, "scripted-person") { }

        internal ScriptedPerson(TeamAI ai, PersonControl person, uint seed, string stream)
        {
            Ai = ai;
            Side = person.Side;
            _person = person;
            _rng = new Rng(Rng.DeriveSeed(seed, stream));
        }

        public void Produce(Sim.Match m, TickInput into)
        {
            var pad = React(m);
            _person.Produce(m, pad, into);
        }

        /// <summary>Picks his skater, and what he does with the controller this tick.</summary>
        internal PadState React(Sim.Match m)
        {
            if (_person.Choose(m, _person.Man == null && WantsSwitch(m)))
            {
                _state = default;
                _shoot = _pass = 0;
                _nextLook = m.Tick + LookTicks / 2;
                _hadSince = m.Tick;
            }
            Think(m);
            return _state;
        }

        /// <summary>What he does with the controller this tick.</summary>
        private void Think(Sim.Match m)
        {
            if (Controlled < 0) return;
            var me = m.Players[Controlled];
            if (m.Phase != MatchPhase.Play && m.Phase != MatchPhase.Shootout)
            {
                _state = default;
                if (m.Phase == MatchPhase.Faceoff) Draw(m);
                return;
            }
            Ticks++;
            EnergySum += me.Energy;
            if (me.Changing) CalledOffTicks++;
            Watch(m);
            if (_person.Receiving) OnTheWay(m, me);
            else if (m.Puck.Carrier == Controlled) WithPuck(m, me);
            else WithoutPuck(m, me);
        }

        private int _drawAt;
        private Vec2 _drawWay;

        /// <summary>He picks any draw, and goes for it about when the puck lands: within a few hundredths of a second, as a person does.</summary>
        private void Draw(Sim.Match m)
        {
            if (m.Draw.Ticks == 0)
            {
                _drawAt = m.Draw.LandTick + (int)Math.Round((_rng.Range(-1, 1) + _rng.Range(-1, 1)) * 5);
                _drawWay = m.DrawStick(Side, (DrawMove)_rng.Int(1, 4));
            }
            _state.Move = _drawWay;
            _state.Pass = m.Draw.Ticks + 1 == _drawAt;
        }

        /// <summary>He switches when the other team has it and he's clearly not the man nearest it.</summary>
        private bool WantsSwitch(Sim.Match m)
        {
            if (Controlled < 0 || m.Tick % LookTicks != 0 || m.Phase != MatchPhase.Play) return false;
            if (m.Puck.Carrier >= 0 && m.Players[m.Puck.Carrier].Side == Side) return false;
            var mine = Vec2.Distance(m.Players[Controlled].Position, m.Puck.Position.XY);
            foreach (var p in m.Players)
                if (p.OnIce && p.Side == Side && !p.IsGoalie && !p.Changing && Vec2.Distance(p.Position, m.Puck.Position.XY) < mine - 4) return true;
            return false;
        }

        private void Watch(Sim.Match m)
        {
            if (m.Tick % LookTicks != 0 || m.Puck.Carrier < 0 || m.InShootout) return;
            var c = m.Players[m.Puck.Carrier];
            if (c.IsGoalie) return;
            var open = Decisions.OpenMates(m, c);
            if (c.Side == Side)
            {
                Looks++;
                OpenMates += open;
                if (open == 0) LooksWithNobody++;
            }
            else
            {
                AiLooks++;
                AiOpenMates += open;
                if (open == 0) AiLooksWithNobody++;
            }
        }

        private void WithPuck(Sim.Match m, PlayerState me)
        {
            var f = new AttackFrame(m.AttackSign(Side));
            var net = f.TheirNet;
            _state.Poke = _state.CallForPuck = false;
            _state.AimAt = _aim;
            // A button down stays down until he lets it go.
            if (_shoot > 0)
            {
                _state.Shoot = --_shoot > 0;
                return;
            }
            if (_pass > 0)
            {
                _state.Pass = --_pass > 0;
                return;
            }
            if (m.Tick < _nextLook || me.Action != ActionKind.None) return;
            _nextLook = m.Tick + LookTicks;

            var toNet = net - me.Position;
            var dist = toNet.Length;
            var angle = Math.Abs(DetMath.Atan2(toNet.Y, toNet.X * f.Sign));
            var space = Decisions.Space(m, Side, me.Position);
            var held = (m.Tick - _hadSince) * CoreInfo.Dt;
            if (!me.IsGoalie && dist < 12 && angle < 0.9 && Decisions.SkaterLane(m, me, net) > 0.5 && (dist < 7 || _rng.Chance(0.3)))
            {
                _aim = net + new Vec2(0.6 * f.Sign, _rng.Chance(0.5) ? 0.6 : -0.6); // the net itself, not the ice under it
                _state.AimAt = _aim;
                _state.Shoot = true;
                _shoot = 8;
                return;
            }
            if (me.IsGoalie || space < 3.5 || held > 3)
            {
                PlayerState? to = null;
                var best = 0.0;
                foreach (var q in m.Players)
                {
                    if (q.Side != Side || q == me || !Decisions.IsOpen(m, me, q)) continue;
                    var gain = 10 + f.U(q.Position) - f.U(me.Position) + 0.5 * Math.Min(8, Decisions.Space(m, Side, q.Position));
                    if (gain <= best) continue;
                    best = gain;
                    to = q;
                }
                if (to != null)
                {
                    _aim = Decisions.Lead(me, to, ActionKind.ForehandPass).To;
                    _state.AimAt = _aim;
                    _state.Pass = true;
                    _pass = 4;
                    return;
                }
            }
            if (me.IsGoalie)
            {
                // Nobody to give it to: a person's goalie doesn't go up the ice with it. He covers it, or fires it out if he's too far from home to.
                _aim = me.Position + new Vec2(9 * f.Sign, me.Position.Y >= 0 ? 8 : -8);
                _state.AimAt = _aim;
                if (space > 6 && held < 1.5) return;
                if (Vec2.Distance(me.Position, f.OwnNet) < 2.6) _state.Protect = true;
                else (_state.Shoot, _shoot) = (true, 3);
                return;
            }
            // At the net, round whoever is in the way.
            var way = toNet.Normalized();
            foreach (var q in m.Players)
            {
                if (!q.OnIce || q.Side == Side || q.IsGoalie) continue;
                var d = q.Position - me.Position;
                if (d.Length > 5 || Vec2.Dot(d.Normalized(), way) < 0.6) continue;
                var left = new Vec2(-way.Y, way.X);
                way = (way + left * (Vec2.Dot(d, left) > 0 ? -0.8 : 0.8)).Normalized();
                break;
            }
            _state.Move = way;
            _state.Hustle = dist > 12 && space > 4;
            _state.Protect = space < 1.8;
        }

        /// <summary>His pass is on its way: from a good spot he wants it one-timed.</summary>
        private void OnTheWay(Sim.Match m, PlayerState me)
        {
            var net = new AttackFrame(m.AttackSign(Side)).TheirNet;
            var toNet = net - me.Position;
            _state = default;
            if (toNet.Length > 12 || Math.Abs(DetMath.Atan2(toNet.Y, toNet.X * m.AttackSign(Side))) > 1.0) return;
            _state.Shoot = true;
            _state.AimAt = net + new Vec2(0.6 * m.AttackSign(Side), me.Position.Y > 0 ? -0.6 : 0.6);
        }

        private void WithoutPuck(Sim.Match m, PlayerState me)
        {
            _hadSince = m.Tick;
            _shoot = _pass = 0;
            _state.Shoot = _state.Pass = _state.Protect = _state.Poke = false;
            _state.AimAt = null;
            var carrier = m.Puck.Carrier >= 0 ? m.Players[m.Puck.Carrier] : null;
            if (carrier != null && carrier.Side != Side && Vec2.Distance(me.Blade, m.Puck.Position.XY) < 1.2 && m.Tick >= _nextPoke)
            {
                _nextPoke = m.Tick + 50;
                _state.Poke = true;
                _state.AimAt = m.Puck.Position.XY;
            }
            if (m.Tick % 6 != 0) return;
            Vec2 to;
            var near = Ai.RoleOf(me.Index, Side);
            if (carrier == null && (near == Role.Pressure || near == Role.Retrieve || Ai.Loose.SecondsFor(me.Index) < 1.2)) to = Ai.Loose.AtFor(me.Index);
            else if (carrier != null && carrier.Side != Side && !carrier.IsGoalie && (near == Role.Pressure || Vec2.Distance(me.Position, carrier.Position) < 5))
            {
                var f = new AttackFrame(m.AttackSign(Side));
                to = carrier.Position + carrier.Velocity * 0.4;
                to += (f.OwnNet - to).Normalized() * 1.0;
            }
            else to = Ai.Brain(Side).Anchor(m, Ai.RoleOf(me.Index, Side), Ai.Loose, me);
            var d = to - me.Position;
            _state.Move = d.Length < 0.7 ? Vec2.Zero : d.Normalized() * Math.Min(1, d.Length / 3);
            _state.Hustle = d.Length > 5 && me.Energy > 30 && (carrier == null || carrier.Side != Side);
        }
    }
}
