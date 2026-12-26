using System;
using System.IO;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Physics;
using HockeyGM.Match.Rink;

namespace HockeyGM.Match.Sim
{
    /// <summary>
    /// Stage 7: the shootout, played out. Each attempt is one shooter from <c>Lines.shootout</c>
    /// with the puck at centre ice against the other goalie: three rounds, then sudden death. No
    /// rebounds; an attempt also ends if the puck stops going toward the net. Shootout shots
    /// aren't in the box score.
    /// </summary>
    public sealed partial class Match
    {
        public const int ShootoutAttemptTicks = 12 * CoreInfo.TickRate;
        public const int ShootoutPauseTicks = 90;
        public const int ShootoutMaxRounds = 30;

        private int _soRound, _soTurn, _soTicks, _soShooter = -1;
        private bool _soShot, _soPause;
        private readonly int[] _soMade = new int[2];
        private readonly int[] _soTaken = new int[2];

        public bool InShootout => Phase == MatchPhase.Shootout;
        /// <summary>Shootout goals and attempts so far, per side.</summary>
        public (int HomeMade, int HomeTaken, int AwayMade, int AwayTaken) ShootoutScore => (_soMade[0], _soTaken[0], _soMade[1], _soTaken[1]);
        /// <summary>The skater taking the current shootout attempt, or -1.</summary>
        public int ShootoutShooter => InShootout && !_soPause ? _soShooter : -1;

        private void WriteShootout(BinaryWriter w)
        {
            w.Write(_soRound);
            w.Write(_soTurn);
            w.Write(_soTicks);
            w.Write(_soShooter);
            w.Write(_soShot);
            w.Write(_soPause);
            foreach (var x in _soMade) w.Write(x);
            foreach (var x in _soTaken) w.Write(x);
        }

        private void ReadShootout(BinaryReader r)
        {
            _soRound = r.ReadInt32();
            _soTurn = r.ReadInt32();
            _soTicks = r.ReadInt32();
            _soShooter = r.ReadInt32();
            _soShot = r.ReadBoolean();
            _soPause = r.ReadBoolean();
            for (var i = 0; i < 2; i++) _soMade[i] = r.ReadInt32();
            for (var i = 0; i < 2; i++) _soTaken[i] = r.ReadInt32();
        }

        private Side ShootingSide => _soTurn == 0 ? Side.Home : Side.Away;

        public void StartShootout()
        {
            Phase = MatchPhase.Shootout;
            _soRound = _soTurn = 0;
            _soMade[0] = _soMade[1] = _soTaken[0] = _soTaken[1] = 0;
            foreach (var t in new[] { Home, Away })
            {
                t.GoaliePulled = false;
                RelieveGoalie(t);
                t.Box.Clear();
            }
            _pending.Clear();
            _pendingSide = -1;
            SetUpAttempt();
        }

        private void SetUpAttempt()
        {
            var side = ShootingSide;
            var t = Team(side);
            var o = Opponent(side);
            var order = Array.FindAll(t.ShootoutOrder, i => !t.IsHurt(i));
            var shooter = _players[order[_soRound % order.Length]];
            foreach (var p in _players) if (p != shooter && p.Index != o.Goalie && (p.OnIce || p.Position.Y < 0)) PutOnBench(p);
            double d = AttackSign(side);
            var g = _players[o.Goalie];
            g.OnIce = true;
            ResetBody(g);
            g.Position = new Vec2(d * (RinkGeometry.GoalLineX - 1.0), 0);
            g.Velocity = Vec2.Zero;
            g.Facing = d > 0 ? Math.PI : 0;
            g.Track = RinkGeometry.CentreDot;
            g.Blade = Stick.Target(g);
            shooter.OnIce = true;
            ResetBody(shooter);
            shooter.Position = new Vec2(-d * 1.0, 0);
            shooter.Velocity = Vec2.Zero;
            shooter.Facing = d > 0 ? 0 : Math.PI;
            shooter.Blade = Stick.Target(shooter);
            shooter.Energy = 100;
            ResetPuck(new Vec3(RinkGeometry.CentreDot, 0));
            TakePuck(shooter);
            Shot.Active = false;
            ClearTouches();
            _soShooter = shooter.Index;
            _soShot = false;
            _soPause = false;
            _soTicks = 0;
        }

        private void ShootoutTick()
        {
            if (_soPause)
            {
                if (++_soTicks >= ShootoutPauseTicks) NextAttempt();
                return;
            }
            _soTicks++;
            var s = _players[_soShooter];
            var g = _players[Opponent(s.Side).Goalie];
            StepAction(s);
            Skating.Step(s, SpeedScale(s), CoreInfo.Dt);
            GoalieTick(g);
            Collide();
            Grip.Step(this, s);
            Stick.Step(s, CoreInfo.Dt, Puck.Carrier < 0 && Puck.Position.Z < StickHeight ? Puck.Position.XY : (Vec2?)null, Puck.Carrier == s.Index);
            Stick.Step(g, CoreInfo.Dt);
            if (Shot.Active) _soShot = true;
            if (!MovePuck()) return; // over: in the net or out of play
            if (Shot.Active) _soShot = true;

            var d = AttackSign(s.Side);
            var made = false;
            var over = _soTicks >= ShootoutAttemptTicks
                || Puck.Carrier == g.Index
                || (_soShot && !Shot.Active)
                || (Puck.Carrier < 0 && !Shot.Active && Puck.Velocity.X * d < 0.5);
            if (over) AttemptOver(made);
        }

        /// <summary>The puck went in or out during a shootout attempt (from <see cref="MovePuck"/>).</summary>
        private void ShootoutPuckDead() => AttemptOver(Puck.InNet);

        private void AttemptOver(bool made)
        {
            var side = ShootingSide;
            _soTaken[(int)side]++;
            if (made) _soMade[(int)side]++;
            var shooter = _players[_soShooter];
            var goalie = _players[Opponent(side).Goalie];
            Emit("shootout", side, shooter.Id, goalie.Id, text: made ? "scores" : "stopped");
            Shot.Active = false;
            Puck.Carrier = -1;
            _soPause = true;
            _soTicks = 0;
        }

        private void NextAttempt()
        {
            int h = _soMade[0], a = _soMade[1], th = _soTaken[0], ta = _soTaken[1];
            var decided = false;
            if (th <= 3 && ta <= 3) decided = h + (3 - th) < a || a + (3 - ta) < h;
            if (th == ta && th >= 3 && h != a) decided = true;
            if (decided || (th == ta && th >= ShootoutMaxRounds))
            {
                var winner = h > a ? Side.Home : a > h ? Side.Away : (_rng.Chance(0.5) ? Side.Home : Side.Away);
                ShootoutWinner = winner;
                Team(winner).Score++;
                Emit("shootout", winner, text: "wins the shootout");
                Finish();
                return;
            }
            _soTurn ^= 1;
            if (_soTurn == 0) _soRound++;
            SetUpAttempt();
        }
    }
}
