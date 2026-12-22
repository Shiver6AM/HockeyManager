using System;

namespace HockeyGM.Match.View
{
    /// <summary>The last few seconds of a game as it was drawn, for showing a goal again without touching the match.</summary>
    public sealed class FrameTape
    {
        private readonly MatchFrame[] _frames;
        private int _next;

        public FrameTape(int ticks)
        {
            _frames = new MatchFrame[Math.Max(2, ticks)];
            for (var i = 0; i < _frames.Length; i++) _frames[i] = new MatchFrame();
        }

        public int Count { get; private set; }
        public int First => Count > 0 ? At(0).Tick : 0;
        public int Last => Count > 0 ? At(Count - 1).Tick : 0;

        private MatchFrame At(int i) => _frames[(_next - Count + i + 2 * _frames.Length) % _frames.Length];

        public void Clear() => (_next, Count) = (0, 0);

        /// <summary>Keep a frame. One that doesn't follow the last starts the tape again.</summary>
        public void Add(MatchFrame f)
        {
            if (Count > 0 && f.Tick != Last + 1) Clear();
            _frames[_next].CopyFrom(f);
            _next = (_next + 1) % _frames.Length;
            Count = Math.Min(Count + 1, _frames.Length);
        }

        /// <summary>The two frames either side of a moment, and how far between them it is. False if it isn't on the tape.</summary>
        public bool Read(double tick, out MatchFrame a, out MatchFrame b, out double t)
        {
            (a, b, t) = (_frames[0], _frames[0], 0);
            if (Count < 2 || tick < First || tick > Last) return false;
            var i = Math.Min(Count - 2, (int)Math.Floor(tick - First));
            (a, b, t) = (At(i), At(i + 1), tick - First - i);
            return true;
        }
    }
}
