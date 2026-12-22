using System;
using System.Collections.Generic;
using System.IO;
using HockeyGM.Match.Contract;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Sim;

namespace HockeyGM.Match.Recording
{
    /// <summary>Plays a whole game from input sources, optionally recording it, and replays recordings.</summary>
    public static class MatchRunner
    {
        /// <summary>Longest a game may run, stoppages included, before it is treated as stuck (about 4 hours of game time).</summary>
        public const int MaxTicks = 4 * 3600 * CoreInfo.TickRate;

        public sealed class Outcome
        {
            public Sim.Match Match { get; }
            public MatchResult Result { get; }
            public ulong FinalHash { get; }

            public Outcome(Sim.Match match, MatchResult result, ulong finalHash)
            {
                Match = match;
                Result = result;
                FinalHash = finalHash;
            }
        }

        public static Outcome Play(MatchSetup setup, IReadOnlyList<IInputSource> sources, Stream? recording = null)
        {
            var match = new Sim.Match(setup);
            var input = new TickInput();
            var writer = recording == null ? null : new RecordingWriter(recording, setup);
            ulong inputHash = Fnv64.Offset;
            var buffer = new MemoryStream();
            var bw = new BinaryWriter(buffer);
            try
            {
                while (!match.IsOver)
                {
                    if (match.Tick >= MaxTicks) throw new InvalidOperationException("The game ran too long");
                    input.Clear();
                    foreach (var s in sources) s.Produce(match, input);
                    inputHash = HashInput(input, inputHash, buffer, bw);
                    match.Step(input);
                    if (writer != null) writer.WriteTick(input, match.StateHash());
                }
                var final = match.StateHash();
                writer?.Finish(final);
                return new Outcome(match, ResultBuilder.Build(match, inputHash.ToString("x16")), final);
            }
            finally
            {
                writer?.Dispose();
            }
        }

        /// <summary>
        /// Replay a recording. Throws with the first tick whose state hash differs, which means
        /// this build doesn't play the game the way the recording's build did.
        /// </summary>
        public static Outcome Replay(Stream recording)
        {
            using var reader = new RecordingReader(recording);
            var match = new Sim.Match(reader.Setup);
            var input = new TickInput();
            ulong inputHash = Fnv64.Offset;
            var buffer = new MemoryStream();
            var bw = new BinaryWriter(buffer);
            while (reader.ReadTick(input, out var expected))
            {
                inputHash = HashInput(input, inputHash, buffer, bw);
                match.Step(input);
                var actual = match.StateHash();
                if (actual != expected)
                    throw new ReplayMismatchException(match.Tick - 1, reader.CoreVersion);
            }
            if (!match.IsOver) throw new UnfinishedGameException(match.Tick);
            return new Outcome(match, ResultBuilder.Build(match, inputHash.ToString("x16")), match.StateHash());
        }

        private static ulong HashInput(TickInput input, ulong h, MemoryStream buffer, BinaryWriter w)
        {
            buffer.SetLength(0);
            foreach (var kv in input.Intents)
            {
                w.Write(kv.Key);
                kv.Value.Write(w);
            }
            foreach (var e in input.Events) e.Write(w);
            w.Write((byte)0xFE);
            w.Flush();
            return Fnv64.Hash(buffer.GetBuffer(), (int)buffer.Length, h);
        }
    }

    /// <summary>Every tick replayed exactly, but whoever played it quit before the end.</summary>
    public sealed class UnfinishedGameException : InvalidOperationException
    {
        public UnfinishedGameException(int ticks) : base($"The recording ends before the game does; its {ticks} ticks replay exactly") { }
    }

    public sealed class ReplayMismatchException : Exception
    {
        public int Tick { get; }

        public ReplayMismatchException(int tick, string recordedWith)
            : base($"Replay differs from the recording at tick {tick} (recorded with core {recordedWith}, replaying with {CoreInfo.Version})")
        {
            Tick = tick;
        }
    }
}
