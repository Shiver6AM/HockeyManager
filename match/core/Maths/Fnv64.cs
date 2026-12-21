namespace HockeyGM.Match.Maths
{
    /// <summary>64-bit FNV-1a, for hashing state snapshots.</summary>
    public static class Fnv64
    {
        public const ulong Offset = 0xcbf29ce484222325UL;

        public static ulong Hash(byte[] data, int count, ulong h = Offset)
        {
            unchecked
            {
                for (var i = 0; i < count; i++)
                {
                    h ^= data[i];
                    h *= 0x100000001b3UL;
                }
                return h;
            }
        }
    }
}
