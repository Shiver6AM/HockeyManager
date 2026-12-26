#nullable enable
using HockeyGM.Match.Physics;
using UnityEngine;

namespace HockeyGM.Game
{
    /// <summary>One man doing one thing, a sixtieth of a second at a time, stopped anywhere in it.</summary>
    public interface IMoveRig
    {
        SkaterMotion Motion { get; }
        /// <summary>Where he is in it, as its moments are timed, and where it starts and ends.</summary>
        float At { get; }
        float From { get; }
        float To { get; }
        /// <summary>Seconds from one end to the other.</summary>
        float Length { get; }
        /// <summary>It goes round and round.</summary>
        bool Round { get; }
        Vector3 Puck { get; }
        bool PuckSeen { get; }
        void Go(float at);
        void Step();
    }

    /// <summary>A man skating one way for good, once round his stride (<see cref="MoveSheet.Skating"/>).</summary>
    public sealed class SkateRig : IMoveRig
    {
        /// <summary>Long enough to be well into it.</summary>
        private const int Settle = 75;

        private readonly PlayerModel _m;
        private readonly int _hand, _way;
        private readonly bool _puck;
        private float _was;

        public SkaterMotion Motion { get; private set; }
        public float At => Motion.Phase;
        public float From => 0;
        public float To => 1;
        public float Length { get; private set; } = 1;
        public bool Round => true;
        public Vector3 Puck { get; private set; }
        public bool PuckSeen => _puck;

        public SkateRig(PlayerModel m, int hand, int way, bool puck)
        {
            (_m, _hand, _way, _puck) = (m, hand, way, puck);
            Motion = null!;
            Begin();
        }

        private void Begin()
        {
            Motion = new SkaterMotion(_m, _hand);
            Motion.Reset();
            for (var k = 0; k < Settle; k++) Step();
            for (var k = 0; k < 200 && !Turned(); k++) Step();
        }

        private bool Turned() => Motion.Phase < _was;

        public void Go(float at)
        {
            var each = ShotRig.Frame / Mathf.Max(0.2f, Length);
            at = Mathf.Clamp(at, 0, 1 - each);
            if (at < Motion.Phase - 1e-4f) Begin();
            while (Motion.Phase < at - each * 0.5f) Step();
        }

        public void Step()
        {
            _was = Motion.Phase;
            var forehand = _hand > 0 ? -1f : 1f;
            var side = _way == 5 ? forehand : -forehand;
            var (go, push, hustle) = _way switch
            {
                0 => (0f, Vector3.zero, false), 1 => (5, Vector3.zero, false), 2 => (6, new Vector3(0, 0, 2.5f), false), 3 => (1.5f, new Vector3(0, 0, 8), true),
                4 => (8.5f, new Vector3(0, 0, 2.5f), true), 7 => (-4, new Vector3(0, 0, -1.5f), false), 8 => (5, new Vector3(0, 0, -12), false), _ => (6, new Vector3(side * 6.5f, 0, 1), false),
            };
            Puck = new Vector3(-_hand * 0.45f, 0, 1.0f);
            Motion.Step(new MotionInput
            {
                Velocity = new Vector3(0, 0, go), Push = push, Driving = _way != 0 && _way != 1 && _way != 8, Hustle = hustle, Spin = _way == 5 || _way == 6 ? side * 6.5f / 6 * Mathf.Rad2Deg : 0,
                Blade = Puck, Carrying = _puck, Watch = _puck ? Puck : new Vector3(0, 0, 9), Dt = ShotRig.Frame,
            });
            var on = Mathf.Repeat(Motion.Phase - _was, 1);
            if (on > 1e-5f) Length = ShotRig.Frame / on;
        }
    }

    /// <summary>A goalie making one save, with the puck coming at the place it was made for.</summary>
    public sealed class SaveRig : IMoveRig
    {
        public const float First = -0.60f;
        /// <summary>The shot: from this far out, this fast (m/s).</summary>
        private const float Out = 11, Fast = 28;

        private readonly PlayerModel _m;
        private readonly Move _save;
        private int _tick;

        public SkaterMotion Motion { get; private set; }
        public float At => First + _tick * ShotRig.Frame;
        public float From => First;
        public float To => Mathf.Max(0.6f, _save.To + 0.05f);
        public float Length => To - From;
        public bool Round => false;
        public Vector3 Puck { get; private set; }
        public bool PuckSeen => true;

        public SaveRig(PlayerModel m, Move save)
        {
            (_m, _save) = (m, save);
            Motion = null!;
            Begin();
        }

        private void Begin()
        {
            Motion = new SkaterMotion(_m, 1);
            Motion.Reset();
            _tick = -15;
            while (_tick < 0) Step();
        }

        public void Go(float at)
        {
            var tick = Mathf.Max(0, Mathf.RoundToInt((at - First) / ShotRig.Frame));
            if (tick <= _tick) Begin();
            while (_tick < tick) Step();
        }

        public void Step()
        {
            _tick++;
            var t = At;
            var aim = new Vector3(_save.Aim.x, _save.Aim.y, 0.30f);
            var from = new Vector3(0, 0.02f, Out);
            var takes = Out / Fast;
            if (t <= 0)
            {
                var u = Mathf.Clamp01(1 + t / takes);
                Puck = Vector3.Lerp(from, aim, u) + Vector3.up * (4.9f * takes * takes * u * (1 - u));
            }
            var keeper = new GoalieBody();
            keeper.Reset();
            var down = _save.FromDown;
            (keeper.Stance, keeper.Down) = (down ? GoalieStance.Butterfly : GoalieStance.Stand, down ? 1 : 0);
            (keeper.Glove, keeper.Blocker) = GoalieGear.Hands(keeper.Stance, 0);
            Motion.Step(new MotionInput { Keeper = keeper, Blade = new Vector3(0, 0, 0.5f), Watch = Puck, Dt = ShotRig.Frame, Save = _save, SaveAt = t });
            if (t <= 0) return;
            // Stopped: in his glove, dead against him, or off to the side it came from.
            var side = Mathf.Sign(_save.Aim.x + 0.001f);
            var glove = Quaternion.Inverse(_m.Root.rotation) * _m.Facing(Bone.HandL);
            Puck = _save.With switch
            {
                StopWith.Glove => _m.At(Bone.HandL) + glove * new Vector3(-0.09f, -0.09f, 0.02f),
                StopWith.Body => new Vector3(aim.x, Mathf.Max(0.02f, aim.y - 4.9f * t * t), aim.z + 0.25f * Mathf.Min(1, 3 * t)),
                _ => aim + new Vector3(side * 5 * t, Mathf.Max(-aim.y, 1.2f * t - 4.9f * t * t), 5 * t),
            };
        }
    }
}
