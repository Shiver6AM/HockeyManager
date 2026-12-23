#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using HockeyGM.Match.Physics;
using HockeyGM.Match.Sim;
using UnityEngine;

namespace HockeyGM.Game
{
    /// <summary>
    /// Changing how a shot looks, one frame at a time: what the shot studio's handles and dials do to the poses. Any frame can be
    /// changed; it becomes a moment of its own then, and the curve goes through it. How he holds the stick isn't up for
    /// changing: his hands stay on it the way hands do, wherever they're put.
    /// </summary>
    public sealed class ShotDesk
    {
        public enum Grab { TopHand, LowHand, Blade, TopElbow, LowElbow }

        /// <summary>One number that can be set by hand.</summary>
        public readonly struct Setting
        {
            public readonly string Part, Name, Unit;
            public readonly int Index;
            public readonly float Low, High, Step, Times;
            public Setting(string part, string name, int index, float low, float high, float step, string unit = "°", float times = 1) =>
                (Part, Name, Index, Low, High, Step, Unit, Times) = (part, name, index, low, high, step, unit, times);
        }

        private static Setting Cm(string part, string name, int index, float low, float high) => new Setting(part, name, index, low, high, 1, " cm", 100);

        public static readonly Setting[] Settings =
        {
            Cm("Hands", "Top hand out", ShotSheet.Hand, -60, 60), Cm("Hands", "Top hand up", ShotSheet.Hand + 1, 50, 190), Cm("Hands", "Top hand ahead", ShotSheet.Hand + 2, -60, 120),
            Cm("Hands", "Hands apart", ShotSheet.Spread, 26, 90),
            new Setting("Elbows", "Top elbow out", ShotSheet.TopElbow, -90, 90, 1), new Setting("Elbows", "Low elbow out", ShotSheet.LowElbow, -90, 90, 1),
            Cm("Stick", "Blade out", ShotSheet.Blade, -150, 150), Cm("Stick", "Blade up", ShotSheet.Blade + 1, 0, 280), Cm("Stick", "Blade ahead", ShotSheet.Blade + 2, -160, 230),
            Cm("Stick", "Shaft bend", ShotSheet.Bow, 0, 20),
            new Setting("Body", "Chest turn", ShotSheet.Chest, -110, 110, 1), new Setting("Body", "Bent over", ShotSheet.Chest + 1, 0, 60, 1), new Setting("Body", "Lean at the net", ShotSheet.Chest + 2, -20, 30, 1),
            new Setting("Body", "Hips turn", ShotSheet.Hips, -100, 100, 1), Cm("Body", "Hips up", ShotSheet.Hips + 2, 60, 100), Cm("Body", "Hips ahead", ShotSheet.Hips + 3, -40, 60),
            Cm("Skates", "Front ahead", 10, -20, 90), Cm("Skates", "Front out", 8, -40, 40), new Setting("Skates", "Front turn", 11, -80, 80, 1),
            Cm("Skates", "Back ahead", 14, -90, 30), Cm("Skates", "Back out", 12, -40, 40), Cm("Skates", "Back up", 13, 0, 40), new Setting("Skates", "Back turn", 15, -100, 100, 1), new Setting("Skates", "Back toe down", 16, 0, 70, 1),
        };

        /// <summary>The blade to the hand on the knob.</summary>
        private const float Length = 1.47f;

        private readonly PlayerModel _m;
        private readonly Action<ShotSheet>? _keep;
        private readonly ArmCheck _arms;
        private readonly List<string> _past = new List<string>(), _next = new List<string>();
        private ShotRig _rig;
        /// <summary>A change under way: the shot as it was, and where everything was on him.</summary>
        private List<float[]>? _held;
        private string _before = "", _what = "";
        private Vector3 _top, _shaft, _blade;
        private float _apart, _weight;
        /// <summary>What's being dragged, how far, how much more than that it takes to get it there, and the nearest it's been.</summary>
        private Grab _grab;
        private Vector3 _by, _start, _more, _bestMore;
        private float _swing, _bestSwing, _miss, _share, _bestShare;

        public ShotSheet Sheet { get; private set; }
        public ActionKind Kind { get; private set; } = ActionKind.SlapShot;
        /// <summary>+1 shoots left.</summary>
        public int Hand { get; private set; }
        /// <summary>Seconds after the puck leaves.</summary>
        public float At => _rig.At;
        public float Pace => _rig.Pace;
        public ShotRig Rig => _rig;
        /// <summary>A change is made to all of the shot, not only this moment.</summary>
        public bool Whole;

        /// <param name="keep">Called with the poses each time they've changed.</param>
        public ShotDesk(PlayerModel m, int hand, ShotSheet sheet, Action<ShotSheet>? keep)
        {
            (_m, Hand, _keep, _arms) = (m, hand, keep, new ArmCheck(m));
            Sheet = Shots.Sheet = sheet;
            _rig = new ShotRig(m, hand);
            Open(ActionKind.SlapShot);
        }

        public ShotSheet.Shot Shot => Sheet[Shots.Name(Kind)!];
        /// <summary>The part of the shot there is to see: from when he starts it to when he's skating out of it.</summary>
        public float From => Mathf.Max(Shot.From, -ActionSpec.Of(Kind).Windup * ShotRig.Frame);
        public float To => Mathf.Min(Shot.To, Shots.Finish(Kind) + 0.12f);
        public int Frames => Mathf.RoundToInt((To - From) / ShotRig.Frame);
        public int Frame => Mathf.RoundToInt((At - From) / ShotRig.Frame);
        /// <summary>Which moment this frame is, or -1 if it's on the way from one to the next.</summary>
        public int Moment => Shot.Moments.FindIndex(m => Mathf.Abs(m[0] - At) < ShotRig.Frame * 0.5f);
        public bool OnPuck => Now()[ShotSheet.Free] < 0.5f;

        public void Open(ActionKind kind, int? hand = null, float? pace = null)
        {
            var share = Frames > 0 ? Frame / (float)Frames : 0;
            var same = kind == Kind;
            Kind = kind;
            var fast = pace ?? _rig.Pace;
            if (hand is int h && h != Hand) (Hand, _rig) = (h, new ShotRig(_m, h));
            _rig.Take(kind, fast);
            Go(same ? From + share * (To - From) : From);
        }

        public void Go(float at) => _rig.To(Mathf.Clamp(at, From, To));

        /// <summary>To the next moment or the one before.</summary>
        public void Hop(int by)
        {
            var some = Shot.Moments.Select(m => m[0]).Where(t => t > From - 0.001f && t < To + 0.001f && (by > 0 ? t > At + ShotRig.Frame * 0.6f : t < At - ShotRig.Frame * 0.6f)).ToList();
            if (some.Count > 0) Go(by > 0 ? some.Min() : some.Max());
            else Go(by > 0 ? To : From);
        }

        /// <summary>His pose now, as the numbers have it.</summary>
        public float[] Now()
        {
            var m = new float[ShotSheet.Width];
            Shot.At(At, m);
            return m;
        }

        // ------------------------------------------------------------------ where things are on him

        private Vector3 Shaft => _m.Stick.localRotation * Vector3.forward;
        private (Bone Arm, Bone Fore, Bone Hand) Limb(bool top) => top == Hand > 0 ? (Bone.UpperArmR, Bone.ForearmR, Bone.HandR) : (Bone.UpperArmL, Bone.ForearmL, Bone.HandL);

        /// <summary>Where a handle goes, in his own space.</summary>
        public Vector3 Place(Grab g)
        {
            switch (g)
            {
                case Grab.TopHand: return _m.Stick.localPosition + Shaft * 0.05f;
                case Grab.LowHand:
                    var top = Place(Grab.TopHand);
                    return top + Shaft * Vector3.Dot(_m.At(Limb(false).Hand) - top, Shaft);
                case Grab.Blade: return _rig.Motion.BladeAt;
                default: return _m.At(Limb(g == Grab.TopElbow).Fore);
            }
        }

        // ------------------------------------------------------------------ changing it

        /// <summary>Take hold of something. What follows is one step to undo; the same <paramref name="what"/> again carries on with it.</summary>
        public void Hold(string what = "")
        {
            _held = Shot.Moments.Select(m => (float[])m.Clone()).ToList();
            if (what == "" || what != _what) _before = Sheet.Write();
            else _before = "";
            _what = what;
            (_top, _shaft, _blade) = (Place(Grab.TopHand), Shaft, Place(Grab.Blade));
            _apart = Mathf.Max(0.2f, Vector3.Dot(Place(Grab.LowHand) - _top, _shaft));
            // Early in a wind-up he's still partly skating, and what's drawn moves less than the pose does.
            _weight = Mathf.Max(0.4f, _rig.Motion.ShotWeight);
            _miss = -1;
        }

        /// <summary>
        /// Move what's held by this much from where it was, in his own space. His arms take the easiest hold there is near where
        /// the pose has his hands, so it takes a few goes to get one just there: <see cref="Closer"/> has another.
        /// </summary>
        public void Drag(Grab g, Vector3 by)
        {
            if (_held == null) return;
            if (_miss < 0 || g != _grab) (_grab, _start, _more, _swing) = (g, Place(g), Vector3.zero, 0);
            (_by, _miss, _share) = (by, float.MaxValue, 1);
            Pull(by + _more, _swing);
            Closer();
        }

        /// <summary>What's being dragged has been pulled further than it goes.</summary>
        public bool Stretched => _held != null && _miss is > 0.03f and < 9 && !(_grab is Grab.TopElbow or Grab.LowElbow && _miss < 0.08f);

        /// <summary>One more go at having what's dragged where it was dragged to. False once it's there, or as near as he gets.</summary>
        public bool Closer()
        {
            if (_held == null || _miss < 0) return false;
            var off = _start + _by - Place(_grab);
            var elbow = _grab is Grab.TopElbow or Grab.LowElbow;
            var turn = 0f;
            if (elbow)
            {
                var l = Limb(_grab == Grab.TopElbow);
                var (shoulder, axis) = (_m.At(l.Arm), (_m.At(l.Hand) - _m.At(l.Arm)).normalized);
                turn = Vector3.SignedAngle(Vector3.ProjectOnPlane(_m.At(l.Fore) - shoulder, axis), Vector3.ProjectOnPlane(_start + _by - shoulder, axis), axis);
            }
            var miss = elbow ? Mathf.Abs(turn) / 300 : off.magnitude;
            if (miss < _miss) (_miss, _bestMore, _bestSwing, _bestShare) = (miss, _more, _swing, _share);
            if (miss < 0.004f) return false;
            // Further than he can reach a hand slides off somewhere else: part of the way, then, or not at all.
            if (!elbow && _share > 0 && miss > 0.9f * _by.magnitude)
            {
                (_share, _more) = (_share > 0.3f ? _share - 0.3f : 0, Vector3.zero);
                Pull(_by * _share, 0);
                return true;
            }
            if (!elbow && _bestShare < 1) return false;
            _more = Vector3.ClampMagnitude(_bestMore + 0.7f * off, 0.10f + 1.5f * _by.magnitude);
            _swing = Mathf.Clamp(_bestSwing + 0.7f * turn, -120, 120);
            Pull(_by + _more, _swing);
            return true;
        }

        private void Pull(Vector3 by, float swing)
        {
            var g = _grab;
            Vector3 Out(Vector3 v) => new Vector3(-Hand * v.x, v.y, v.z);
            Edit(m =>
            {
                Vector3 V(int k) => new Vector3(m[k], m[k + 1], m[k + 2]);
                void Set(int k, Vector3 v) => (m[k], m[k + 1], m[k + 2]) = (v.x, v.y, v.z);
                void Tip(Vector3 d)
                {
                    var hand = V(ShotSheet.Hand);
                    var tip = hand + (V(ShotSheet.Blade) - hand).normalized * Length + Out(d) / _weight;
                    tip.y = Mathf.Max(0, tip.y);
                    Set(ShotSheet.Blade, tip);
                }
                var loose = m[ShotSheet.Free] > 0.5f;
                switch (g)
                {
                    case Grab.TopHand:
                        Set(ShotSheet.Hand, V(ShotSheet.Hand) + Out(by) / _weight);
                        break;
                    case Grab.Blade:
                        if (loose) Tip(by);
                        break;
                    case Grab.LowHand:
                        // Along the shaft it slides; across it, it steers: the stick goes round the top hand, or round the blade if that's on the puck.
                        var along = Vector3.Dot(by, _shaft);
                        var across = by - _shaft * along;
                        m[ShotSheet.Spread] = Mathf.Clamp(m[ShotSheet.Spread] + along / _weight, 0.26f, 0.90f);
                        if (loose) Tip(across * (Length / _apart));
                        else Set(ShotSheet.Hand, V(ShotSheet.Hand) + Out(across * (Length / Mathf.Max(0.4f, Length - _apart))) / _weight);
                        break;
                    default:
                        var top = g == Grab.TopElbow;
                        var k = top ? ShotSheet.TopElbow : ShotSheet.LowElbow;
                        m[k] = Mathf.Clamp(m[k] + (top ? Hand : -Hand) * swing / _weight, -90, 90);
                        break;
                }
            });
        }

        /// <summary>Set one number, from a dial.</summary>
        public void Set(in Setting s, float value)
        {
            Hold($"{s.Index} {At}");
            var (index, to) = (s.Index, value / s.Times);
            Edit(m => m[index] = to);
            Release();
        }

        private void Edit(Action<float[]> change)
        {
            if (_held == null) return;
            _next.Clear();
            var at = At;
            var shot = Shot;
            shot.Moments.Clear();
            shot.Moments.AddRange(_held.Select(m => (float[])m.Clone()));
            // A moment at the edge of what's seen may be a hair off this frame.
            var k = Moment >= 0 ? Moment : shot.Hold(at);
            var was = (float[])shot.Moments[k].Clone();
            change(shot.Moments[k]);
            if (Whole)
                for (var j = 0; j < shot.Moments.Count; j++)
                    if (j != k)
                        for (var n = 1; n < ShotSheet.Width; n++)
                            if (n != ShotSheet.Free) shot.Moments[j][n] += shot.Moments[k][n] - was[n];
            Again();
        }

        /// <summary>Let go: the change is made.</summary>
        public void Release()
        {
            if (_held != null && _miss >= 0) Pull(_by * _bestShare + _bestMore, _bestSwing);
            _held = null;
            if (_before != "" && _before != Sheet.Write())
            {
                _past.Add(_before);
                _next.Clear();
            }
            _before = "";
            _keep?.Invoke(Sheet);
        }

        /// <summary>Him at this frame again, after a change.</summary>
        private void Again()
        {
            var at = At;
            _rig.Take(Kind, _rig.Pace);
            _rig.To(at);
        }

        public bool CanUndo => _past.Count > 0;
        public bool CanRedo => _next.Count > 0;
        public void Undo() => Back(_past, _next);
        public void Redo() => Back(_next, _past);

        private void Back(List<string> from, List<string> to)
        {
            if (from.Count == 0) return;
            to.Add(Sheet.Write());
            Use(ShotSheet.Read(from[from.Count - 1]));
            from.RemoveAt(from.Count - 1);
        }

        private void Use(ShotSheet sheet)
        {
            Sheet = Shots.Sheet = sheet;
            _what = "";
            Again();
            _keep?.Invoke(Sheet);
        }

        public bool CanDrop => Moment is var k && k >= 0 && Shot.CanDrop(k);

        /// <summary>Take this moment out: he goes straight from the one before to the one after.</summary>
        public void Drop()
        {
            if (!CanDrop) return;
            Hold();
            Shot.Moments.RemoveAt(Moment);
            Again();
            Release();
        }

        /// <summary>Whether this shot is as the game came with it.</summary>
        public bool Original => Same(Shot, Shots.Built()[Shot.Name]);
        public bool AllOriginal => Shots.Built() is var b && Shots.Names.All(n => Same(Sheet[n], b[n]));

        private static bool Same(ShotSheet.Shot a, ShotSheet.Shot b) => a.Moments.Count == b.Moments.Count && a.Moments.Zip(b.Moments, (x, y) => x.Zip(y, (p, q) => Mathf.Abs(p - q) < 0.0011f).All(z => z)).All(z => z);

        /// <summary>This shot back to how the game came with it. It can be undone.</summary>
        public void Reset()
        {
            Hold();
            var made = Shots.Built()[Shot.Name].Moments;
            Shot.Moments.Clear();
            Shot.Moments.AddRange(made);
            Again();
            Release();
        }

        /// <summary>What's wrong with him at this frame, if anything: an arm in his body, or a hand that can't get there.</summary>
        public string Trouble()
        {
            if (_rig.Motion.HandGap > 0.03f) return $"He can't reach that: a hand is {_rig.Motion.HandGap * 100:0} cm off the stick";
            var worst = (Over: 0f, Words: "");
            foreach (var top in new[] { true, false })
            {
                var (deep, where) = _arms.Look(top ? Hand : -Hand);
                var over = deep - (where < 0.95f ? 0.13f : 0.07f);
                if (over > worst.Over) worst = (over, $"His {(top ? "top" : "low")} {(where < 0.95f ? "upper arm" : "forearm")} is {deep * 100:0} cm into his body");
            }
            if (worst.Words != "") return worst.Words;
            foreach (var (arm, name) in new[] { (_rig.Motion.TopArm, "top"), (_rig.Motion.LowArm, "low") })
                if (arm.Wrist > 62) return $"His {name} wrist is bent further than one goes";
            return "";
        }
    }
}
