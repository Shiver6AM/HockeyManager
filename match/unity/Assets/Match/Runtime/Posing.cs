#nullable enable
using UnityEngine;

namespace HockeyGM.Game
{
    /// <summary>
    /// Puts a <see cref="MovePose"/> on a man who has just been posed: every node goes from where it is to where it's wanted. His skates and his stick stay where
    /// they are while his body's moved, and his arms and legs bend to reach them; his hands go with the stick. No joint goes further
    /// than a joint goes, so what comes out may be short of what was asked (<see cref="Gap"/>).
    /// </summary>
    public sealed class Posing
    {
        private const float SkateHeight = 0.17f;

        private struct Limb
        {
            public Bone Upper, Lower, End;
            /// <summary>The end and the middle joint, and how the end is turned.</summary>
            public Vector3 At, Bend;
            public Quaternion Turn;
            public Vector3 Root;
            public (Quaternion, Quaternion) Roll;
        }

        private readonly PlayerModel _m;
        private readonly Limb[] _limbs = new Limb[4];
        private readonly (Vector3, Quaternion)[] _pads = new (Vector3, Quaternion)[2], _shins = new (Vector3, Quaternion)[2];
        private readonly Quaternion[] _girdle = new Quaternion[2];

        public Posing(PlayerModel m) => _m = m;

        /// <summary>The furthest a hand or a skate has ended up from where it was wanted, metres, and which.</summary>
        public float Gap { get; private set; }
        public Node Short { get; private set; }

        private Quaternion Facing(Bone b) => Quaternion.Inverse(_m.Root.rotation) * _m.Facing(b);

        private Limb Read(Bone upper, Bone lower, Bone end)
        {
            var o = new Limb { Upper = upper, Lower = lower, End = end, At = _m.At(end), Root = _m.At(upper), Turn = Facing(end), Roll = _m.Rolled(upper, lower, end) };
            o.Bend = _m.At(lower) - Along(o.Root, o.At, _m.At(lower));
            return o;
        }

        private static Vector3 Along(Vector3 from, Vector3 to, Vector3 p)
        {
            var d = to - from;
            return from + d * (d.sqrMagnitude > 1e-6f ? Vector3.Dot(p - from, d) / d.sqrMagnitude : 0);
        }

        /// <summary>
        /// The nodes as they'd be drawn: where each is on him now, in his own space.
        /// </summary>
        /// <param name="hand">+1 shoots left (his right hand is on top), -1 right.</param>
        public static Vector3 Where(PlayerModel m, int hand, Node n, Vector3 blade)
        {
            var top = hand > 0;
            switch (n)
            {
                case Node.Hips: return m.At(Bone.Hips);
                case Node.Chest: return Vector3.Lerp(m.At(Bone.Chest), m.At(Bone.Neck), 0.5f);
                case Node.Head: return m.At(Bone.Head) + Quaternion.Inverse(m.Root.rotation) * m.Facing(Bone.Head) * new Vector3(0, 0.10f, 0.02f);
                case Node.TopShoulder: return m.At(top ? Bone.UpperArmR : Bone.UpperArmL);
                case Node.LowShoulder: return m.At(top ? Bone.UpperArmL : Bone.UpperArmR);
                case Node.TopElbow: return m.At(top ? Bone.ForearmR : Bone.ForearmL);
                case Node.LowElbow: return m.At(top ? Bone.ForearmL : Bone.ForearmR);
                case Node.TopHand: return m.At(top ? Bone.HandR : Bone.HandL);
                case Node.LowHand: return m.At(top ? Bone.HandL : Bone.HandR);
                case Node.Stick: return Vector3.Lerp(m.Stick.localPosition, blade, 0.62f);
                case Node.Blade: return blade;
                case Node.LeftKnee: return m.At(Bone.ShinL);
                case Node.RightKnee: return m.At(Bone.ShinR);
                case Node.LeftSkate: return m.At(Bone.FootL) + Vector3.down * 0.08f;
                case Node.RightSkate: return m.At(Bone.FootR) + Vector3.down * 0.08f;
                default: return m.PadOnShin(n == Node.LeftPad ? 0 : 1).Middle;
            }
        }

        /// <param name="blade">Where his blade is; it's moved with the stick.</param>
        /// <param name="shaft">His stick's length from the butt to the heel.</param>
        /// <param name="free">How much his low hand is off the stick already.</param>
        public void Apply(MovePose p, int hand, ref Vector3 blade, float shaft, float free = 0)
        {
            Gap = 0;
            var swings = _m.Swings;
            _m.Swings = Vector4.zero;
            var top = hand > 0;
            for (var k = 0; k < 4; k++)
            {
                var (u, l, e) = PlayerModel.Limbs[k];
                _limbs[k] = Read(u, l, e);
            }
            for (var k = 0; k < 2 && _m.Goalie; k++)
            {
                var shin = k == 0 ? Bone.ShinL : Bone.ShinR;
                (_pads[k], _shins[k]) = (_m.PadAt(k), (_m.At(shin), Facing(shin)));
            }

            // ---- his body ----
            Quaternion Of(Node n) => Quaternion.Euler(p.Turn(n));
            // Moved, a chest swings on the hips and a head on the shoulders: that's all a spine lets them do.
            Quaternion Swung(Vector3 arm, Vector3 by) => by.sqrMagnitude < 1e-8f ? Quaternion.identity : Quaternion.FromToRotation(arm, arm + by);
            var hips = _m.At(Bone.Hips) + p.Move(Node.Hips);
            var hipTurn = Of(Node.Hips);
            var (chest, head) = (Where(_m, hand, Node.Chest, blade), Where(_m, hand, Node.Head, blade));
            // (Half of it's done lower down his back, where it moves the rest less.)
            var chestBy = Swung(chest - _m.At(Bone.Hips), 1.45f * p.Move(Node.Chest)) * Of(Node.Chest);
            var headBy = Swung(head - _m.At(Bone.Neck), p.Move(Node.Head)) * Of(Node.Head);
            var (turnHips, turnSpine, turnChest, turnNeck, turnHead) = (Facing(Bone.Hips), Facing(Bone.Spine), Facing(Bone.Chest), Facing(Bone.Neck), Facing(Bone.Head));
            (_girdle[0], _girdle[1]) = (Facing(Bone.ShoulderL), Facing(Bone.ShoulderR));
            var trunk = chestBy * hipTurn;
            _m.MoveHips(hips);
            _m.Turn(Bone.Hips, hipTurn * turnHips);
            _m.Turn(Bone.Spine, Quaternion.Slerp(Quaternion.identity, chestBy, 0.5f) * hipTurn * turnSpine);
            _m.Turn(Bone.Chest, trunk * turnChest);
            _m.Turn(Bone.Neck, Quaternion.Slerp(trunk, headBy, 0.45f) * turnNeck);
            _m.Turn(Bone.Head, headBy * turnHead);
            for (var k = 0; k < 2; k++)
            {
                var n = k == 0 == top ? Node.LowShoulder : Node.TopShoulder;
                var bone = k == 0 ? Bone.ShoulderL : Bone.ShoulderR;
                var arm = _m.Rest(k == 0 ? Bone.UpperArmL : Bone.UpperArmR) - _m.Rest(bone);
                var turn = trunk * _girdle[k];
                _m.Turn(bone, Swung(turn * arm, p.Move(n)) * Of(n) * turn);
            }

            if (p.Any(Node.Chest)) Missed(Node.Chest, Mathf.Sin(Mathf.Min(90, _m.Asked[(int)Bone.Spine] + _m.Asked[(int)Bone.Chest]) * Mathf.Deg2Rad) * 0.3f);
            if (p.Any(Node.Head)) Missed(Node.Head, Mathf.Sin(Mathf.Min(90, _m.Asked[(int)Bone.Neck] + _m.Asked[(int)Bone.Head]) * Mathf.Deg2Rad) * 0.2f);

            // ---- his legs ----
            for (var k = 0; k < 2; k++)
            {
                var (skate, knee) = k == 0 ? (Node.LeftSkate, Node.LeftKnee) : (Node.RightSkate, Node.RightKnee);
                ref var l = ref _limbs[2 + k];
                var turn = Of(skate) * l.Turn;
                // It's turned about the blade on the ice, not about his ankle.
                var sole = l.At - l.Turn * new Vector3(0, SkateHeight, 0);
                var at = sole + p.Move(skate) + turn * new Vector3(0, SkateHeight, 0);
                var low = Mathf.Min((at + turn * new Vector3(0, -SkateHeight, 0.17f)).y, (at + turn * new Vector3(0, -SkateHeight, -0.11f)).y);
                if (low < 0 && !(_m.Goalie && l.At.y < 0.12f)) at.y -= low;
                Bend(l, at, turn, p.Move(knee), skate);
                if (!_m.Goalie) continue;
                var (middle, padTurn) = _pads[k];
                var (was, wasTurn) = _shins[k];
                var by = Facing(l.Lower) * Quaternion.Inverse(wasTurn);
                var pad = k == 0 ? Node.LeftPad : Node.RightPad;
                _m.LayPad(k, _m.At(l.Lower) + by * (middle - was) + p.Move(pad), Of(pad) * by * padTurn);
            }

            // ---- the stick, and his hands on it ----
            var butt = _m.Stick.localPosition;
            var way = _m.Stick.localRotation * Vector3.forward;
            var roll = _m.Stick.localRotation;
            var (hi, lo) = top ? (1, 0) : (0, 1);
            var held = Mathf.Clamp(Vector3.Dot(_limbs[hi].At - butt, way), 0, shaft);
            var knob = butt + way * held;
            var heel = butt + way * shaft;
            var newKnob = knob + p.Move(Node.Stick) + p.Move(Node.TopHand);
            var line = (heel + p.Move(Node.Stick) + p.Move(Node.Blade) - newKnob).normalized;
            var aimed = Quaternion.FromToRotation(way, line);
            var level = Vector3.Cross(Vector3.up, line);
            level = level.sqrMagnitude > 1e-4f ? level.normalized : Vector3.right;
            var turns = p.Turn(Node.Stick) + p.Turn(Node.TopHand);
            var spun = Quaternion.AngleAxis(turns.y, Vector3.up) * Quaternion.AngleAxis(turns.x, level);
            var end = (spun * line).normalized;
            var stick = Quaternion.AngleAxis(turns.z, end) * spun * aimed;
            var newHeel = newKnob + end * (shaft - held);
            // The blade doesn't go through the ice; his hand comes up instead.
            var under = 0.045f - newHeel.y;
            if (under > 0 && heel.y > 0.02f) (newKnob, newHeel) = (newKnob + Vector3.up * under, newHeel + Vector3.up * under);
            blade = newHeel + stick * (blade - heel);
            _m.Stick.localRotation = stick * roll;
            _m.Stick.localPosition = newKnob - end * held;
            Vector3 Carried(Vector3 v) => newKnob + stick * (v - knob);

            Bend(_limbs[hi], Carried(_limbs[hi].At), stick * _limbs[hi].Turn, p.Move(Node.TopElbow), Node.TopHand);
            if (_m.Goalie) Bend(_limbs[lo], _limbs[lo].At + p.Move(Node.LowHand), Of(Node.LowHand) * _limbs[lo].Turn, p.Move(Node.LowElbow), Node.LowHand);
            else
            {
                // A loose ring round the shaft: it goes where the stick goes, up and down it, but doesn't roll with it.
                var on = Mathf.Clamp(Vector3.Dot(_limbs[lo].At - butt, way), 0, shaft);
                var slid = Mathf.Clamp(on + p.V[MovePose.Slide], held + 0.10f, shaft - 0.12f) - on;
                var ring = Quaternion.FromToRotation(way, end);
                var grip = _m.Stick.localPosition + end * (on + slid);
                var own = Of(Node.LowHand);
                var round = grip + own * ring * (_limbs[lo].At - butt - way * on);
                var off = Mathf.Max(Mathf.Clamp01(p.V[MovePose.Off]), free);
                // Off the stick it goes wherever it's put.
                var put = _limbs[lo].At + p.Move(Node.LowHand);
                Bend(_limbs[lo], Vector3.Lerp(round, put, off), Quaternion.Slerp(own * ring, own, off) * _limbs[lo].Turn, p.Move(Node.LowElbow), Node.LowHand);
            }
            _m.Swings = swings;
        }

        private void Bend(in Limb l, Vector3 at, Quaternion turn, Vector3 middle, Node node)
        {
            var root = _m.At(l.Upper);
            // His elbow or knee stays on the side it was on, moved as asked.
            var pole = Quaternion.FromToRotation(l.At - l.Root, at - root) * l.Bend + middle;
            var got = _m.Reach(l.Upper, l.Lower, l.End, at, pole, turn, true, l.Roll);
            _m.Turn(l.End, turn);
            Missed(node, (got - at).magnitude + 0.10f * Mathf.Sin(Mathf.Clamp(_m.Asked[(int)l.End] - 25, 0, 90) * Mathf.Deg2Rad));
        }

        private void Missed(Node node, float gap)
        {
            if (gap > Gap) (Gap, Short) = (gap, node);
        }
    }
}
