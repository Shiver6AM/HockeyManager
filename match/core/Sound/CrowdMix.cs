using System;

namespace HockeyGM.Match.Sound
{
    /// <summary>
    /// Keeps a crowd from ever being heard to go round. There are several long beds of it, none as long as another; two are
    /// up at any time, one to each side of the building, and every so often one gives way to another over some seconds.
    /// A bed that comes back starts from a new place, at a slightly new speed, so what's heard together never comes again.
    /// How loud they are between them never changes: that's for the game's mood.
    /// </summary>
    public sealed class CrowdMix
    {
        /// <summary>One bed: how it should be playing now.</summary>
        public sealed class Bed
        {
            public readonly double Seconds;
            /// <summary>Its share of the crowd: the squares of them all add up to one.</summary>
            public double Level { get; internal set; }
            /// <summary>-1 is left, 1 is right.</summary>
            public double Side { get; internal set; }
            public double Speed { get; internal set; } = 1;
            /// <summary>Where in it to start, in seconds, whenever <see cref="Entrances"/> goes up.</summary>
            public double From { get; internal set; }
            public int Entrances { get; internal set; }
            internal double Weight, Want, Up;

            internal Bed(double seconds) => Seconds = seconds;
        }

        /// <summary>How long one stays before another may take its place, and how long that takes, in seconds.</summary>
        public const double Shortest = 7, Longest = 19, Change = 4;

        public readonly Bed[] Beds;
        private uint _seed;
        private double _next, _drift;

        public CrowdMix(double[] seconds, uint seed)
        {
            _seed = seed % 2147483646 + 1;
            Beds = new Bed[seconds.Length];
            for (var i = 0; i < Beds.Length; i++) Beds[i] = new Bed(seconds[i]);
            for (var up = 0; up < Math.Min(2, Beds.Length); up++) Enter(Out()!, up == 0 ? -1 : 1).Weight = 1;
            _next = Between(Shortest, Longest);
            _drift = Between(0, 100);
            Share();
        }

        private double Between(double a, double b)
        {
            _seed = (uint)(_seed * 16807UL % 2147483647UL);
            return a + (b - a) * (_seed / 2147483647.0);
        }

        /// <summary>One of the beds that can't be heard, any of them.</summary>
        private Bed? Out()
        {
            Bed? one = null;
            var n = 0;
            foreach (var b in Beds)
                if (b.Want <= 0 && b.Weight <= 0 && Between(0, ++n) < 1) one = b;
            return one;
        }

        private Bed Enter(Bed b, double side)
        {
            b.Want = 1;
            b.From = Between(0, b.Seconds);
            b.Speed = Between(0.96, 1.04);
            // One bed on its own stands in the middle.
            b.Side = Beds.Length < 2 ? 0 : side * Between(0.35, 0.6);
            b.Entrances++;
            return b;
        }

        public void Tick(double dt)
        {
            if (dt <= 0) return;
            _drift += dt;
            if ((_next -= dt) <= 0 && Out() is Bed fresh)
            {
                _next = Between(Shortest, Longest);
                // The one that has been up longest goes: the other came in after it.
                Bed? old = null;
                foreach (var b in Beds)
                    if (b.Want > 0 && (old == null || b.Up > old.Up)) old = b;
                if (old != null)
                {
                    old.Want = 0;
                    Enter(fresh, Math.Sign(old.Side));
                }
            }
            foreach (var b in Beds)
            {
                b.Up = b.Want > 0 ? b.Up + dt : 0;
                b.Weight = b.Want > b.Weight ? Math.Min(b.Want, b.Weight + dt / Change) : Math.Max(b.Want, b.Weight - dt / Change);
            }
            Share();
        }

        private void Share()
        {
            var all = 0.0;
            for (var i = 0; i < Beds.Length; i++)
            {
                var b = Beds[i];
                // First one end of the building has more to say, then the other.
                b.Level = Math.Sin(Math.PI / 2 * b.Weight) * (1 + 0.3 * Math.Sin(_drift * (0.11 + 0.037 * i) + 2.1 * i));
                all += b.Level * b.Level;
            }
            all = Math.Sqrt(Math.Max(1e-9, all));
            foreach (var b in Beds) b.Level /= all;
        }
    }
}
