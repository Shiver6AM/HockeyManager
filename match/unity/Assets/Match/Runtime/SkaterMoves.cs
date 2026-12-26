#nullable enable
using HockeyGM.Match.Physics;
using HockeyGM.Match.Sim;
using UnityEngine;

namespace HockeyGM.Game
{
    /// <summary>
    /// What's been made by hand in the animation studio (<see cref="MoveSheet"/>), on top of how the game moves him: each movement counts for as much
    /// as he's doing it, so they run into each other the way his own do.
    /// </summary>
    public sealed partial class SkaterMotion
    {
        /// <summary>How near a shot has to be to the one a save was made for, metres: all of it, and none of it.</summary>
        public const float SaveNear = 0.20f, SaveFar = 0.45f;

        private readonly Posing _posing;
        private readonly MovePose _moved = new MovePose(), _part = new MovePose();
        private ActionKind _passKind;
        private float _passAt, _pass;
        /// <summary>How far the studio's part of a shot is in: all of it within three frames, so that a change to the first of the windup is seen there.</summary>
        private float _shotIn;
        private Move? _save;
        private float _saveAt, _saving, _saveFor;
        private Vector2 _saveMiss;

        /// <summary>The furthest a hand or a skate is short of where the studio's pose wants it, metres; and which.</summary>
        public float PoseGap => _posing.Gap;
        public Node PoseShort => _posing.Short;
        /// <summary>The save he's making, if it's one from the studio, and how much of him is making it.</summary>
        public Move? Save => _saving > 0 ? _save : null;
        public float SaveWeight => _saving;
        /// <summary>How far round his stride he is, 0 to 1, as the studio's movements count it.</summary>
        public float Phase => Mathf.Repeat(_clock + (_hand < 0 ? 0.5f : 0), 1);

        private void Forget() => (_passKind, _passAt, _pass, _shotIn, _save, _saveAt, _saving, _saveFor) = (ActionKind.None, 0, 0, 0, null, 0, 0, 0);

        private void Count(Move? m, float at, float by)
        {
            if (m == null || by < 0.002f || m.Moments.Count == 0) return;
            m.At(at, _part);
            _moved.Add(_part, by);
        }

        /// <summary>A skater, posed: now what's been changed about how he does what he's doing.</summary>
        private void Rework(in MotionInput i, float speed, float dt)
        {
            Posed = false;
            var sheet = MoveSheet.Now;
            var p = i.Progress;
            string? pass = null;
            foreach (var (kind, name) in MoveSheet.Passes)
                if (kind == i.Action) pass = name;
            if (pass != null)
            {
                var spec = ActionSpec.Of(i.Action);
                _passKind = i.Action;
                _passAt = (p < 1 ? (p - 1) * spec.Windup : p < 2 ? (p - 1) * spec.Release : spec.Release + (p - 2) * spec.Recovery) / 60f;
                _pass = Mathf.MoveTowards(_pass, 1, dt / 0.05f);
            }
            else if (_pass > 0)
            {
                _passAt += dt;
                _pass = Ease(_pass, 0, 9, dt);
                if (_pass < 0.004f) _pass = 0;
            }
            _shotIn = _shot > 0 && Shots.Has(i.Action) ? Mathf.MoveTowards(_shotIn, 1, dt / 0.05f) : _shot > 0 ? Mathf.MoveTowards(_shotIn, 0, dt / 0.12f) : 0;
            if (sheet.All.Count == 0 || i.Official || i.Down || _limp > 0 || _fall > 0.5f) return;
            _moved.Clear();
            var all = 1 - 2 * _fall;
            if (_shot > 0 && Shots.Name(_shotKind) is string shot) Count(sheet.Find(MoveGroup.Shot, shot), _shotAt, _shotIn * all);
            if (_pass > 0)
                foreach (var (kind, name) in MoveSheet.Passes)
                    if (kind == _passKind) Count(sheet.Find(MoveGroup.Pass, name), _passAt, _pass * (1 - _shotIn) * all);
            // The ways of skating, as much as he's doing each: they come to one between them.
            var skate = (1 - Mathf.Max(_shotIn, _pass)) * all;
            var stop = _stop;
            var back = _back * (1 - stop);
            var on = (1 - _back) * (1 - stop);
            var cross = Mathf.Abs(_cross) * on;
            var ahead = Mathf.Max(0, _stride - Mathf.Abs(_cross)) * on;
            var easy = Mathf.Max(0, on - cross - ahead);
            var moving = Smooth(0.5f, 2.5f, speed);
            var forehand = _cross * _hand < 0;
            var phase = _clock + (_hand < 0 ? 0.5f : 0);
            void Way(int k, float by)
            {
                if (by * skate > 0.002f) Count(sheet.Find(MoveGroup.Skate, MoveSheet.Skating[k]), phase, by * skate);
            }
            Way(0, easy * (1 - moving));
            Way(1, easy * moving);
            Way(2, ahead * (1 - _dash) * (1 - _sprint));
            Way(3, ahead * _dash);
            Way(4, ahead * (1 - _dash) * _sprint);
            Way(forehand ? 5 : 6, cross);
            Way(7, back);
            Way(8, stop);
            Pose(_free);
        }

        /// <summary>Something of the studio's is on him now.</summary>
        public bool Posed { get; private set; }

        private void Pose(float free)
        {
            Posed = _moved.Moves;
            if (!Posed) return;
            if (_hand < 0) _moved.Mirror();
            var blade = BladeAt;
            _posing.Apply(_moved, _hand, ref blade, _goalie ? GoalieStickLength : StickLength, free);
            BladeAt = blade;
        }

        /// <summary>
        /// A shot's coming: if there's a save made for one about there, he makes it. It's timed by when the puck gets to him, and what he stops
        /// it with goes to where this puck really is.
        /// </summary>
        private void Saving(ref GoalieBody g, in MotionInput i, float dt)
        {
            if (i.Save != null) (_save, _saveAt, _saving, _saveMiss) = (i.Save, i.SaveAt, 1, Vector2.zero);
            else
            {
                var can = (g.Stance == GoalieStance.Stand || g.Stance == GoalieStance.Butterfly) && g.Hold != HoldKind.Cover && i.Joy <= 0 && i.Gloom <= 0 && _fall < 0.1f;
                var coming = i.Coming is Vector3 ? -i.Coming.Value.z : 0;
                if (can && i.Coming is Vector3 c)
                {
                    var on = _save != null && _saving > 0 && _saveAt < 0.10f;
                    if (!on)
                    {
                        Move? best = null;
                        var near = SaveFar;
                        foreach (var m in MoveSheet.Now.All)
                        {
                            if (m.Group != MoveGroup.Save || !m.Used || m.FromDown != g.Down > 0.5 || coming < m.From) continue;
                            var off = (m.Aim - new Vector2(c.x, c.y)).magnitude;
                            // The match has him reach for one that's away from his body with a hand: that's what stops it here too, unless there's nothing made for it.
                            var hand = m.With == StopWith.Glove || m.With == StopWith.Blocker;
                            if (c.y > 0.34f && c.y < 1.2f && hand != Mathf.Abs(c.x) > 0.30f) off += 0.18f;
                            if (off < near) (best, near) = (m, off);
                        }
                        // He has to have the time to get into it.
                        if (best != null && coming < -0.03f && coming < 0.5f * best.From) (_save, _saveAt, _saveFor) = (best, coming, Smooth(SaveFar, SaveNear, near));
                    }
                    if (_save != null && _saveAt < 0.10f && _saveFor > 0)
                    {
                        _saveAt = Mathf.Max(_saveAt, coming);
                        _saveMiss = Vector2.ClampMagnitude(new Vector2(c.x, c.y) - _save.Aim, SaveFar);
                    }
                }
                else if (_save != null)
                {
                    if (_saveAt < -0.06f) _saveFor = 0; // it never got to him
                    _saveAt += dt;
                }
                if (!can || _save != null && _saveAt > _save.To - 0.15f) _saveFor = 0;
                _saving = Mathf.MoveTowards(_saving, _saveFor, dt / (_saveFor > 0 ? 0.08f : 0.22f));
                if (_saving <= 0 && _saveFor <= 0) _save = null;
            }
            _moved.Clear();
            Posed = false;
            if (_save == null || _saving <= 0) return;
            var w = Mathf.SmoothStep(0, 1, _saving);
            _save.At(_saveAt, _moved);
            var v = _moved.V;
            var meet = Smooth(-0.16f, -0.02f, _saveAt) * Smooth(0.30f, 0.10f, _saveAt);
            var miss = new Vector3(_saveMiss.x, _saveMiss.y, 0) * meet;
            void Shift(Node n, Vector3 by) => _moved.Put(MovePose.At(n), _moved.Move(n) + by);
            switch (_save.With)
            {
                case StopWith.Glove: _moved.Put(MovePose.Glove, _moved.Place(MovePose.Glove) + miss); break;
                case StopWith.Blocker: _moved.Put(MovePose.Blocker, _moved.Place(MovePose.Blocker) + miss); break;
                case StopWith.LeftPad: Shift(Node.LeftSkate, new Vector3(Mathf.Clamp(miss.x, -0.2f, 0.2f), 0, 0)); break;
                case StopWith.RightPad: Shift(Node.RightSkate, new Vector3(Mathf.Clamp(miss.x, -0.2f, 0.2f), 0, 0)); break;
                case StopWith.Stick: Shift(Node.Blade, new Vector3(Mathf.Clamp(miss.x, -0.3f, 0.3f), 0, 0)); break;
                default: Shift(Node.Hips, new Vector3(Mathf.Clamp(0.6f * miss.x, -0.12f, 0.12f), 0, 0)); break;
            }
            // The stance is the save's own, not the one the match has him in, and the rest is counted from that.
            g.Down = Mathf.Lerp((float)g.Down, Mathf.Clamp01(v[MovePose.Down]), w);
            g.Kick = Mathf.Lerp((float)g.Kick, -v[MovePose.Pad], w);
            (g.Glove, g.Blocker) = (Vec3Of(g.Glove, _moved.Place(MovePose.Glove), w), Vec3Of(g.Blocker, _moved.Place(MovePose.Blocker), w));
            if (w > 0.5f) (g.Stance, g.Move, g.Hold) = (v[MovePose.Down] > 0.05f ? GoalieStance.Butterfly : GoalieStance.Stand, GoalieMove.Set, HoldKind.None);
            for (var k = 0; k < MovePose.Down; k++) v[k] *= w;
        }
    }
}
