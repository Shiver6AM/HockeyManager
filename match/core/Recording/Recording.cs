using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using HockeyGM.Match.Contract;
using HockeyGM.Match.Sim;

namespace HockeyGM.Match.Recording
{
    /// <summary>
    /// A recorded game: the setup, then for every tick the inputs that came from outside the sim
    /// and a hash of the state after it. Replaying the inputs on the same build gives the same
    /// hashes tick for tick, so a recording is both a replay and a determinism check, and a bug
    /// report is a recording and a tick number.
    ///
    /// Format (little-endian): "HGMREC" + format version, core version, setup JSON; then per tick
    /// a 0x01 tag, the changed intents, the scripted events and the state hash; then a 0x02 tag,
    /// the tick count and the final hash.
    /// </summary>
    public static class RecordingFormat
    {
        public const string Magic = "HGMREC";
        /// <summary>2: intents gained loft and an action request (core 0.3).</summary>
        public const int Version = 2;
        public const byte TickTag = 0x01;
        public const byte EndTag = 0x02;
    }

    public sealed class RecordingWriter : IDisposable
    {
        private readonly BinaryWriter _w;
        private int _ticks;

        public RecordingWriter(Stream stream, MatchSetup setup)
        {
            _w = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);
            _w.Write(Encoding.ASCII.GetBytes(RecordingFormat.Magic));
            _w.Write(RecordingFormat.Version);
            _w.Write(CoreInfo.Version);
            _w.Write(ContractJson.Write(setup));
        }

        public void WriteTick(TickInput input, ulong hash)
        {
            if (input.Intents.Count > ushort.MaxValue || input.Events.Count > byte.MaxValue) throw new InvalidOperationException("Too much input in one tick");
            _w.Write(RecordingFormat.TickTag);
            _w.Write((ushort)input.Intents.Count);
            foreach (var kv in input.Intents)
            {
                _w.Write(kv.Key);
                kv.Value.Write(_w);
            }
            _w.Write((byte)input.Events.Count);
            foreach (var e in input.Events) e.Write(_w);
            _w.Write(hash);
            _ticks++;
        }

        public void Finish(ulong finalHash)
        {
            _w.Write(RecordingFormat.EndTag);
            _w.Write(_ticks);
            _w.Write(finalHash);
            _w.Flush();
        }

        public void Dispose() => _w.Dispose();
    }

    public sealed class RecordingReader : IDisposable
    {
        private readonly BinaryReader _r;

        public string CoreVersion { get; }
        public string SetupJson { get; }
        public MatchSetup Setup { get; }
        /// <summary>Set once the end of the recording has been read.</summary>
        public int? TickCount { get; private set; }
        public ulong FinalHash { get; private set; }

        public RecordingReader(Stream stream)
        {
            _r = new BinaryReader(stream, Encoding.UTF8, leaveOpen: true);
            var magic = Encoding.ASCII.GetString(_r.ReadBytes(RecordingFormat.Magic.Length));
            if (magic != RecordingFormat.Magic) throw new FormatException("Not a match recording");
            var version = _r.ReadInt32();
            if (version != RecordingFormat.Version) throw new FormatException($"Recording format {version}; this build reads {RecordingFormat.Version}");
            CoreVersion = _r.ReadString();
            SetupJson = _r.ReadString();
            Setup = ContractJson.ReadSetup(SetupJson);
        }

        /// <summary>Read the next tick's input and hash; false at the end of the recording.</summary>
        public bool ReadTick(TickInput into, out ulong hash)
        {
            into.Clear();
            hash = 0;
            var tag = _r.ReadByte();
            if (tag == RecordingFormat.EndTag)
            {
                TickCount = _r.ReadInt32();
                FinalHash = _r.ReadUInt64();
                return false;
            }
            if (tag != RecordingFormat.TickTag) throw new FormatException($"Bad tick tag {tag}");
            var n = _r.ReadUInt16();
            for (var i = 0; i < n; i++)
            {
                var who = _r.ReadInt16();
                into.Intents.Add(new KeyValuePair<short, SkaterIntent>(who, SkaterIntent.Read(_r)));
            }
            var m = _r.ReadByte();
            for (var i = 0; i < m; i++) into.Events.Add(ScriptedEvent.Read(_r));
            hash = _r.ReadUInt64();
            return true;
        }

        public void Dispose() => _r.Dispose();
    }
}
