#nullable enable
using HockeyGM.Match.Physics;
using HockeyGM.Match.Sim;
using UnityEngine;

namespace HockeyGM.Game
{
    /// <summary>
    /// One man taking one shot (or making one pass) over and over, a sixtieth of a second at a time, stopped at any frame: for the animation studio and for
    /// checking the poses. He's moved just as he is in a match, with the puck where the core would have it.
    /// </summary>
    public sealed class ShotRig : IMoveRig
    {
        public const float Frame = 1 / 60f;
        /// <summary>He stands this long with the puck first, so he comes into it as he would.</summary>
        private const float Before = 0.7f;

        private readonly PlayerModel _m;
        private readonly int _hand;
        private ActionSpec _spec = ActionSpec.Of(ActionKind.SlapShot);
        private int _tick;
        private float _pull, _wide;

        public SkaterMotion Motion { get; private set; }
        public ActionKind Kind { get; private set; } = ActionKind.SlapShot;
        /// <summary>How fast he's skating, m/s.</summary>
        public float Pace { get; private set; }
        /// <summary>Seconds after the puck left the blade.</summary>
        public float At => (_tick - _spec.Windup) * Frame;
        /// <summary>Where the puck is, in his own space.</summary>
        public Vector3 Puck { get; private set; }
        public bool PuckSeen => true;
        public float From => -_spec.Windup * Frame;
        /// <summary>When he's skating out of it.</summary>
        public float To => Shots.Has(Kind) ? Shots.Finish(Kind) + 0.12f : (_spec.Release + _spec.Recovery) * Frame;
        public float Length => To - From;
        public bool Round => false;

        /// <param name="hand">+1 shoots left, -1 right.</param>
        public ShotRig(PlayerModel m, int hand)
        {
            (_m, _hand) = (m, hand);
            Motion = new SkaterMotion(m, hand);
        }

        public void Take(ActionKind kind, float pace = 0)
        {
            (Kind, Pace, _spec) = (kind, pace, ActionSpec.Of(kind));
            Motion = new SkaterMotion(_m, _hand);
            Motion.Reset();
            _tick = -Mathf.RoundToInt(Before / Frame);
            (_pull, _wide) = (0.72f, 0.67f);
            Step();
        }

        /// <summary>To the frame nearest this time, from the beginning if that's gone by.</summary>
        public void Go(float at)
        {
            var tick = Mathf.RoundToInt(at / Frame) + _spec.Windup;
            if (tick < _tick || _tick > tick) Take(Kind, Pace);
            while (_tick < tick) Step();
        }

        public void Step()
        {
            _tick++;
            var (k, n) = (_tick, _spec);
            var timer = Kind == ActionKind.OneTimer;
            var back = Kind == ActionKind.Backhand || Kind == ActionKind.BackhandPass;
            if (back) _wide = Mathf.MoveTowards(_wide, k > 0 ? 0.72f : 0.67f, 5 * Frame);
            else if (Kind == ActionKind.WristShot && Pace < 3 && k > 0) _pull = Mathf.MoveTowards(_pull, k < 0.55f * n.Windup ? 0.1f : 0.72f, 7 * Frame);
            var blade = back ? new Vector3(_hand * _wide, 0, 0.8f) : new Vector3(-_hand * 0.78f, 0, _pull);
            var i = new MotionInput
            {
                Velocity = new Vector3(0, 0, Pace), Driving = Pace > 5, Push = new Vector3(0, 0, Pace > 5 ? 0.6f : 0), Blade = blade, Watch = new Vector3(0, 0, 9), Dt = Frame,
                Cocked = timer && k < 0 && k > -24, Carrying = !timer && k < n.Windup,
            };
            if (k >= 0 && k < n.Total)
            {
                i.Action = Kind;
                i.Struck = k >= n.Windup;
                i.Progress = k < n.Windup ? k / (float)n.Windup : k < n.Windup + n.Release ? 1 + (k - n.Windup) / (float)n.Release : 2 + (k - n.Windup - n.Release) / (float)n.Recovery;
            }
            // Off the blade it goes at the net; before a one-timer it's on its way to him.
            var t = At;
            var (up, away) = _spec.IsShot ? (2.2f, 30f) : Kind == ActionKind.SaucerPass || Kind == ActionKind.Chip ? (2.6f, 12f) : Kind == ActionKind.Dump ? (4f, 22f) : (0, 17f);
            Puck = t > 0 ? blade + new Vector3(0, _spec.IsShot ? up * t : Mathf.Max(0, up * t - 4.9f * t * t), away * t) : timer ? blade + new Vector3(-_hand * -14 * t, 0, -4 * t) : blade;
            Motion.Step(i);
        }
    }
}
