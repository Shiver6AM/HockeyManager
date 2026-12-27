#nullable enable
using System.Collections.Generic;
using UnityEngine;

namespace HockeyGM.Game
{
    /// <summary>How far an arm has gone into the body it hangs from, measured on the model as it's drawn: sweater, pants and pads.</summary>
    public sealed class ArmCheck
    {
        /// <summary>How thick a sleeve is round the bone.</summary>
        private const float Sleeve = 0.045f;
        private const float Slice = 0.035f;

        private readonly PlayerModel _m;
        private readonly List<int> _trunk = new List<int>();
        private readonly List<Vector3> _at = new List<Vector3>();
        private readonly Mesh _mesh = new Mesh();

        public ArmCheck(PlayerModel m)
        {
            _m = m;
            var skin = m.Skin!;
            var bones = skin.bones;
            var weights = skin.sharedMesh.boneWeights;
            var trunk = new HashSet<Transform> { m[Bone.Hips], m[Bone.Spine], m[Bone.Chest] };
            for (var k = 0; k < weights.Length; k += 2)
                if (weights[k].weight0 > 0.6f && trunk.Contains(bones[weights[k].boneIndex0])) _trunk.Add(k);
        }

        /// <summary>The deepest any of an arm is in his body, metres (0: clear of it), and where on the arm: 1 to 2 is the forearm, elbow to wrist; less than 1 the upper arm.</summary>
        public (float Deep, float Where) Look(int side)
        {
            var skin = _m.Skin!;
            skin.BakeMesh(_mesh, true);
            _mesh.GetVertices(_at);
            var toMan = _m.Root.worldToLocalMatrix * skin.transform.localToWorldMatrix;
            var trunk = new Vector3[_trunk.Count];
            for (var k = 0; k < trunk.Length; k++) trunk[k] = toMan.MultiplyPoint3x4(_at[_trunk[k]]);
            var up = (_m.At(Bone.Neck) - _m.At(Bone.Hips)).normalized;
            Vector3 a = _m.At(side > 0 ? Bone.UpperArmR : Bone.UpperArmL), b = _m.At(side > 0 ? Bone.ForearmR : Bone.ForearmL), c = _m.At(side > 0 ? Bone.HandR : Bone.HandL);
            var worst = (Deep: 0f, Where: 0f);
            for (var s = 0.70f; s <= 2.001f; s += 0.10f)
            {
                var p = s < 1 ? Vector3.Lerp(a, b, s) : Vector3.Lerp(b, c, s - 1);
                var deep = Depth(trunk, up, p);
                if (deep > worst.Deep) worst = (deep, s);
            }
            return worst;
        }

        private static float Depth(Vector3[] trunk, Vector3 up, Vector3 p)
        {
            var middle = Vector3.zero;
            var n = 0;
            foreach (var v in trunk)
                if (Mathf.Abs(Vector3.Dot(v - p, up)) < Slice) (middle, n) = (middle + v, n + 1);
            if (n < 12) return 0; // above his collar, or below his pants
            middle /= n;
            var out_ = Vector3.ProjectOnPlane(p - middle, up);
            var far = out_.magnitude;
            var way = far > 1e-3f ? out_ / far : Vector3.forward;
            var skin = 0f;
            foreach (var v in trunk)
            {
                if (Mathf.Abs(Vector3.Dot(v - p, up)) >= Slice) continue;
                var q = Vector3.ProjectOnPlane(v - middle, up);
                if (Vector3.Dot(q.normalized, way) > 0.95f) skin = Mathf.Max(skin, q.magnitude);
            }
            return Mathf.Max(0, skin + Sleeve - far);
        }
    }
}
