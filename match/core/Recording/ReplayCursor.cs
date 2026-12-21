using System;
using System.Collections.Generic;
using System.IO;
using HockeyGM.Match.Sim;

namespace HockeyGM.Match.Recording
{
    /// <summary>
    /// A recording loaded for viewing: seek to any tick, forward or back. Going forward replays the
    /// recorded inputs; going back restores the nearest earlier keyframe (a snapshot taken every
    /// <see cref="KeyframeInterval"/> ticks on the way through) and replays from there. Every tick
    /// stepped is checked against the recording's hash.
    /// </summary>
    public sealed class ReplayCursor
    {
        public const int KeyframeInterval = 600;

        private readonly List<TickInput> _inputs = new List<TickInput>();
        private readonly List<ulong> _hashes = new List<ulong>();
        private readonly Dictionary<int, byte[]> _keyframes = new Dictionary<int, byte[]>();

        public Sim.Match Match { get; }
        public string CoreVersion { get; }
        /// <summary>Ticks in the recording; <see cref="Seek"/> takes 0..TickCount.</summary>
        public int TickCount => _inputs.Count;
        /// <summary>Ticks played so far: the match shows the state after this many.</summary>
        public int Tick => Match.Tick;

        public ReplayCursor(Stream recording)
        {
            using var reader = new RecordingReader(recording);
            CoreVersion = reader.CoreVersion;
            while (true)
            {
                var input = new TickInput();
                if (!reader.ReadTick(input, out var hash)) break;
                _inputs.Add(input);
                _hashes.Add(hash);
            }
            Match = new Sim.Match(reader.Setup);
            _keyframes[0] = Snapshot();
        }

        /// <summary>Move to the state after <paramref name="tick"/> ticks.</summary>
        public void Seek(int tick)
        {
            tick = Math.Max(0, Math.Min(TickCount, tick));
            if (tick < Match.Tick)
            {
                var key = tick / KeyframeInterval * KeyframeInterval;
                while (!_keyframes.ContainsKey(key)) key -= KeyframeInterval;
                Restore(_keyframes[key]);
            }
            while (Match.Tick < tick) StepOne();
        }

        /// <summary>Advance one tick (false at the end of the recording).</summary>
        public bool Step()
        {
            if (Match.Tick >= TickCount) return false;
            StepOne();
            return true;
        }

        private void StepOne()
        {
            var t = Match.Tick;
            Match.Step(_inputs[t]);
            if (Match.StateHash() != _hashes[t]) throw new ReplayMismatchException(t, CoreVersion);
            if (Match.Tick % KeyframeInterval == 0 && !_keyframes.ContainsKey(Match.Tick)) _keyframes[Match.Tick] = Snapshot();
        }

        private byte[] Snapshot()
        {
            using var ms = new MemoryStream();
            using (var w = new BinaryWriter(ms)) Match.WriteSnapshot(w);
            return ms.ToArray();
        }

        private void Restore(byte[] snap)
        {
            using var r = new BinaryReader(new MemoryStream(snap));
            Match.ReadSnapshot(r);
        }
    }
}
