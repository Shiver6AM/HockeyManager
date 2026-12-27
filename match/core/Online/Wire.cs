using System;
using System.Text;
using HockeyGM.Match.Maths;
using HockeyGM.Match.View;

namespace HockeyGM.Match.Online
{
    /// <summary>
    /// What one person's controller said in one tick, as it goes over the network: 14 bytes. Everybody's game is played from this,
    /// the host's too, so rounding it off changes nothing between them.
    /// </summary>
    public struct Pad : IEquatable<Pad>
    {
        [Flags]
        private enum Keys : ushort
        {
            StickMode = 1, FlickHits = 2, Shoot = 4, Pass = 8, Saucer = 16, Check = 32, Poke = 64, Lift = 128, Block = 256, Backskate = 512,
            Hustle = 1024, Protect = 2048, Toe = 4096, Call = 8192, Aims = 16384, Switch = 32768,
        }

        private Keys _keys;
        private sbyte _moveX, _moveY, _stickX, _stickY, _upX, _upY;
        private short _aimX, _aimY;

        /// <summary>He pressed for another skater.</summary>
        public bool Switch => (_keys & Keys.Switch) != 0;

        public static Pad Of(in PadState s, bool switchNow)
        {
            var k = (Keys)0;
            void On(bool on, Keys key)
            {
                if (on) k |= key;
            }
            On(s.StickMode, Keys.StickMode);
            On(s.FlickHits, Keys.FlickHits);
            On(s.Shoot, Keys.Shoot);
            On(s.Pass, Keys.Pass);
            On(s.Saucer, Keys.Saucer);
            On(s.Check, Keys.Check);
            On(s.Poke, Keys.Poke);
            On(s.Lift, Keys.Lift);
            On(s.Block, Keys.Block);
            On(s.Backskate, Keys.Backskate);
            On(s.Hustle, Keys.Hustle);
            On(s.Protect, Keys.Protect);
            On(s.Toe, Keys.Toe);
            On(s.CallForPuck, Keys.Call);
            On(switchNow, Keys.Switch);
            On(s.AimAt != null, Keys.Aims);
            var aim = s.AimAt ?? Vec2.Zero;
            return new Pad
            {
                _keys = k, _moveX = Small(s.Move.X), _moveY = Small(s.Move.Y), _stickX = Small(s.Stick.X), _stickY = Small(s.Stick.Y), _upX = Small(s.Up.X), _upY = Small(s.Up.Y),
                _aimX = Centimetres(aim.X), _aimY = Centimetres(aim.Y),
            };
        }

        private static sbyte Small(double x) => double.IsNaN(x) ? (sbyte)0 : (sbyte)Math.Round(Math.Max(-1, Math.Min(1, x)) * 127);
        private static short Centimetres(double x) => double.IsNaN(x) ? (short)0 : (short)Math.Round(Math.Max(-300, Math.Min(300, x)) * 100);
        private static Vec2 Large(sbyte x, sbyte y) => new Vec2(x / 127.0, y / 127.0).ClampLength(1);

        public PadState State
        {
            get
            {
                var k = _keys;
                bool On(Keys key) => (k & key) != 0;
                return new PadState
                {
                    Move = Large(_moveX, _moveY), Stick = Large(_stickX, _stickY), Up = Large(_upX, _upY),
                    AimAt = On(Keys.Aims) ? new Vec2(_aimX / 100.0, _aimY / 100.0) : (Vec2?)null,
                    StickMode = On(Keys.StickMode), FlickHits = On(Keys.FlickHits), Shoot = On(Keys.Shoot), Pass = On(Keys.Pass), Saucer = On(Keys.Saucer), Check = On(Keys.Check),
                    Poke = On(Keys.Poke), Lift = On(Keys.Lift), Block = On(Keys.Block), Backskate = On(Keys.Backskate), Hustle = On(Keys.Hustle), Protect = On(Keys.Protect),
                    Toe = On(Keys.Toe), CallForPuck = On(Keys.Call),
                };
            }
        }

        /// <summary>This one, with a switch asked for in one that's being skipped.</summary>
        internal Pad After(in Pad skipped)
        {
            var p = this;
            p._keys |= skipped._keys & Keys.Switch;
            return p;
        }

        /// <summary>The same still held a tick later. A press for another skater isn't.</summary>
        internal Pad Held()
        {
            var p = this;
            p._keys &= ~Keys.Switch;
            return p;
        }

        internal void Write(Writer w)
        {
            w.Short((ushort)_keys);
            foreach (var x in new[] { _moveX, _moveY, _stickX, _stickY, _upX, _upY }) w.Byte((byte)x);
            if ((_keys & Keys.Aims) == 0) return;
            w.Short((ushort)_aimX);
            w.Short((ushort)_aimY);
        }

        internal static Pad Read(Reader r)
        {
            var p = new Pad
            {
                _keys = (Keys)r.Short(), _moveX = (sbyte)r.Byte(), _moveY = (sbyte)r.Byte(), _stickX = (sbyte)r.Byte(), _stickY = (sbyte)r.Byte(), _upX = (sbyte)r.Byte(), _upY = (sbyte)r.Byte(),
            };
            if ((p._keys & Keys.Aims) != 0) (p._aimX, p._aimY) = ((short)r.Short(), (short)r.Short());
            return p;
        }

        public bool Equals(Pad o) =>
            (_keys, _moveX, _moveY, _stickX, _stickY, _upX, _upY).Equals((o._keys, o._moveX, o._moveY, o._stickX, o._stickY, o._upX, o._upY)) && (_aimX, _aimY).Equals((o._aimX, o._aimY));

        public override bool Equals(object? o) => o is Pad p && Equals(p);
        public override int GetHashCode() => (_keys, _moveX, _moveY, _stickX, _stickY, _aimX, _aimY).GetHashCode();
    }

    /// <summary>One person's part of one tick: his controls, which of the ones he sent they are, and whether he's gone.</summary>
    public struct Share
    {
        public Pad Pad;
        /// <summary>The number of the last pad of his that's in it (see <see cref="Guest"/>).</summary>
        public int Upto;
        public bool Absent;
    }

    /// <summary>A packet that isn't right: it's thrown away.</summary>
    internal sealed class BadPacket : Exception
    {
    }

    /// <summary>Why nobody's game moves: it hasn't begun, somebody has paused it, or somebody's connection has gone quiet.</summary>
    public enum Halt : byte { None, Setting, Paused, Missing }

    internal enum Kind : byte { Hello = 1, Welcome, Refused, Piece, Pads, Ticks, Bye, Ask, Answer }

    /// <summary>A packet being written. The first bytes are always whose it is, what game, and what kind.</summary>
    internal sealed class Writer
    {
        /// <summary>What goes through any home router in one piece.</summary>
        public const int Most = 1150;
        public const int Header = 11;
        private readonly byte[] _b = new byte[Most + 100];
        public int Length { get; private set; }

        public Writer(Kind kind, ulong code)
        {
            Byte((byte)'H');
            Byte((byte)'G');
            Byte((byte)kind);
            Long(code);
        }

        public bool Room(int bytes) => Length + bytes <= Most;
        public void Byte(byte x) => _b[Length++] = x;

        public void Short(ushort x)
        {
            Byte((byte)x);
            Byte((byte)(x >> 8));
        }

        public void Int(int x)
        {
            Short((ushort)x);
            Short((ushort)(x >> 16));
        }

        public void Long(ulong x)
        {
            Int((int)x);
            Int((int)(x >> 32));
        }

        public void Bytes(byte[] from, int at, int count)
        {
            Buffer.BlockCopy(from, at, _b, Length, count);
            Length += count;
        }

        public void Text(string s)
        {
            var b = Encoding.UTF8.GetBytes(s);
            var n = Math.Min(b.Length, 200);
            Byte((byte)n);
            Bytes(b, 0, n);
        }

        /// <summary>Write over what's at a place already written.</summary>
        public void Patch(int at, byte x) => _b[at] = x;

        public byte[] Done()
        {
            var b = new byte[Length];
            Buffer.BlockCopy(_b, 0, b, 0, Length);
            return b;
        }
    }

    internal sealed class Reader
    {
        private readonly byte[] _b;
        private int _at;

        public Reader(byte[] b) => _b = b;
        public int Left => _b.Length - _at;

        /// <summary>What kind of packet it is, or null if it's somebody else's or for another game.</summary>
        public static Kind? Open(byte[] packet, ulong code, out Reader r)
        {
            r = new Reader(packet);
            if (packet.Length < Writer.Header || r.Byte() != 'H' || r.Byte() != 'G') return null;
            var kind = (Kind)r.Byte();
            return r.Long() == code ? kind : (Kind?)null;
        }

        public byte Byte() => _at < _b.Length ? _b[_at++] : throw new BadPacket();
        public ushort Short() => (ushort)(Byte() | Byte() << 8);
        public int Int() => Short() | Short() << 16;
        public ulong Long() => (uint)Int() | (ulong)(uint)Int() << 32;

        public byte[] Bytes(int count)
        {
            if (count < 0 || count > Left) throw new BadPacket();
            var b = new byte[count];
            Buffer.BlockCopy(_b, _at, b, 0, count);
            _at += count;
            return b;
        }

        public string Text() => Encoding.UTF8.GetString(Bytes(Byte()));
    }

    /// <summary>A way to somebody else's computer. Packets can be lost, late, twice or out of order.</summary>
    public interface ILink
    {
        void Send(byte[] packet);
        /// <summary>The next packet that has come, or null.</summary>
        byte[]? Receive();
    }
}
