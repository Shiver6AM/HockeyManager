#nullable enable
using UnityEngine;

namespace HockeyGM.Game
{
    /// <summary>A piece of somebody else, as a rounded post: his body, or one of his shins. What a man's own arms and feet keep out of.</summary>
    public struct Post
    {
        public Vector3 Low, High;
        public float Radius;
        public bool Shin;

        /// <summary>How many a man is made of.</summary>
        public const int EachMan = 3;

        public Vector3 Nearest(Vector3 to)
        {
            var along = High - Low;
            return Low + along * Mathf.Clamp01(Vector3.Dot(to - Low, along) / Mathf.Max(1e-6f, along.sqrMagnitude));
        }

        /// <summary>How deep a place is in it, metres; 0 outside.</summary>
        public float Deep(Vector3 at) => Mathf.Max(0, Radius - (at - Nearest(at)).magnitude);

        /// <summary>A man as he was last drawn, in the world.</summary>
        public static void Of(PlayerModel m, Post[] into, ref int count)
        {
            into[count++] = new Post { Low = m.Where(Bone.Hips), High = m.Where(Bone.Neck), Radius = 0.18f };
            into[count++] = new Post { Low = m.Where(Bone.FootL), High = m.Where(Bone.ShinL), Radius = 0.075f, Shin = true };
            into[count++] = new Post { Low = m.Where(Bone.FootR), High = m.Where(Bone.ShinR), Radius = 0.075f, Shin = true };
        }
    }
}
