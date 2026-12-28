using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;

namespace HockeyGM.Match.Upkeep
{
    /// <summary>
    /// A file cut into pieces where its own contents say so, about 64 KB each: something put into the middle of a file changes the pieces round it,
    /// and the rest are the ones they were. What a version of the game is made of is a list of these (<see cref="Manifest"/>), and what a new one
    /// has to download is those that aren't here already.
    /// </summary>
    public static class Pieces
    {
        public const int Least = 16 * 1024, Most = 256 * 1024;
        /// <summary>One place in 64 KB has these bits all zero.</summary>
        private const ulong Mask = 0xFFFFUL << 48;
        private static readonly ulong[] Gear = MakeGear();

        /// <summary>A number for each byte, the same on every computer for good: versions cut in two ways would have no pieces in common.</summary>
        private static ulong[] MakeGear()
        {
            var g = new ulong[256];
            var x = 0x243F6A8885A308D3UL;
            for (var i = 0; i < g.Length; i++)
            {
                // (splitmix64)
                x += 0x9E3779B97F4A7C15UL;
                var z = x;
                z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
                z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
                g[i] = z ^ (z >> 31);
            }
            return g;
        }

        /// <summary>How long the piece is that starts here.</summary>
        public static int Cut(byte[] data, int from, int to)
        {
            var most = Math.Min(to - from, Most);
            if (most <= Least) return most;
            var h = 0UL;
            // (What's 64 bytes back has gone from the sum by then, so it doesn't matter that the first of them aren't looked at.)
            for (var i = Least - 64; i < most; i++)
            {
                h = (h << 1) + Gear[data[from + i]];
                if (i >= Least && (h & Mask) == 0) return i + 1;
            }
            return most;
        }

        /// <summary>Every piece of a file, in order.</summary>
        public static IEnumerable<(byte[] Data, int From, int Length)> Of(Stream file)
        {
            var room = new byte[Most * 16];
            int have = 0, at = 0;
            var end = false;
            while (true)
            {
                if (!end && have - at < Most)
                {
                    Buffer.BlockCopy(room, at, room, 0, have - at);
                    (have, at) = (have - at, 0);
                    while (have < room.Length)
                    {
                        var n = file.Read(room, have, room.Length - have);
                        if (n == 0)
                        {
                            end = true;
                            break;
                        }
                        have += n;
                    }
                }
                if (at == have) yield break;
                var length = Cut(room, at, have);
                yield return (room, at, length);
                at += length;
            }
        }

        /// <summary>A name for it that nothing else has: the first half of its SHA-256.</summary>
        public static string Name(byte[] data, int from, int length)
        {
            using var sha = SHA256.Create();
            return Hex(sha.ComputeHash(data, from, length), 16);
        }

        public static string Hex(byte[] b, int most = int.MaxValue)
        {
            const string digits = "0123456789abcdef";
            var c = new char[Math.Min(b.Length, most) * 2];
            for (var i = 0; i < c.Length / 2; i++) (c[2 * i], c[2 * i + 1]) = (digits[b[i] >> 4], digits[b[i] & 15]);
            return new string(c);
        }

        public static byte[] Pack(byte[] data, int from, int length)
        {
            using var o = new MemoryStream();
            using (var z = new DeflateStream(o, CompressionLevel.Optimal, true)) z.Write(data, from, length);
            return o.ToArray();
        }

        /// <summary>Unpacked again; it has to be this long and no other.</summary>
        public static byte[] Unpack(byte[] packed, int from, int length, int whole)
        {
            using var z = new DeflateStream(new MemoryStream(packed, from, length), CompressionMode.Decompress);
            var d = new byte[whole];
            var have = 0;
            while (have < whole)
            {
                var n = z.Read(d, have, whole - have);
                if (n == 0) throw new InvalidDataException("A piece is too short");
                have += n;
            }
            if (z.ReadByte() >= 0) throw new InvalidDataException("A piece is too long");
            return d;
        }
    }
}
