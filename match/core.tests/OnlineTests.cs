using HockeyGM.Match.Contract;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Online;
using HockeyGM.Match.Sim;
using HockeyGM.Match.View;
using Xunit;

namespace HockeyGM.Match.Tests
{
    /// <summary>Two or more computers playing one game (stage S13), over a pretend connection.</summary>
    public class OnlineTests
    {
        /// <summary>A connection with a delay, an uneven one, that loses and doubles packets. One end of it.</summary>
        private sealed class Wire : ILink
        {
            public static double Now;
            private readonly List<(double At, byte[] Packet)> _in = new List<(double, byte[])>();
            private readonly Rng _rng;
            public Wire Other = null!;
            public double Delay, Uneven, Lost;
            public bool Cut;
            public int Sent, Bytes, Largest;

            private Wire(uint seed) => _rng = new Rng(seed);

            public static (Wire, Wire) Pair(uint seed, double delay, double uneven, double lost)
            {
                Wire a = new Wire(seed) { Delay = delay, Uneven = uneven, Lost = lost }, b = new Wire(seed + 1) { Delay = delay, Uneven = uneven, Lost = lost };
                (a.Other, b.Other) = (b, a);
                return (a, b);
            }

            public void Send(byte[] packet)
            {
                (Sent, Bytes, Largest) = (Sent + 1, Bytes + packet.Length, Math.Max(Largest, packet.Length));
                if (Cut || _rng.Next() < Lost) return;
                for (var n = _rng.Next() < 0.02 ? 2 : 1; n > 0; n--) Other._in.Add((Now + Delay + _rng.Next() * Uneven, packet));
            }

            public byte[]? Receive()
            {
                var i = _in.FindIndex(x => x.At <= Now);
                if (i < 0) return null;
                var p = _in[i].Packet;
                _in.RemoveAt(i);
                return p;
            }
        }

        private static Vec2 Goal(Sim.Match m, Side side) => new Vec2(26 * m.AttackSign(side), 0);

        /// <summary>Somebody with a controller, going by what's on his own screen.</summary>
        private static Pad Hands(OnlineGame g, int person, Rng rng)
        {
            var m = g.Match;
            var who = g.People[person].Controlled;
            if (who < 0) return default;
            var me = m.Players[who];
            var has = m.Puck.Carrier == who;
            var to = (has ? Goal(m, me.Side) : m.Puck.Position.XY) - me.Position;
            var beat = g.Played % 97;
            return Pad.Of(new PadState
            {
                Move = to.Normalized(), Hustle = beat > 60, Shoot = has && to.Length < 14 && beat % 20 < 8, Pass = has && to.Length >= 14 && beat < 5, Poke = !has && to.Length < 2 && beat % 30 < 3,
            }, !has && rng.Next() < 0.01);
        }

        private static MatchSetup Setup(int seconds, params string[] sides)
        {
            var s = Fixtures.Setup("game-243");
            s.Rules.PeriodSeconds = seconds;
            s.ControlledSide = null;
            s.People = sides.Select((x, i) => new Person { Side = x, Name = "P" + i }).ToList();
            return s;
        }

        private const ulong Code = 0x1234_5678_9abc_def0;

        private sealed class Room
        {
            public readonly Host Host;
            public readonly Guest[] Guests;
            public readonly Wire[] Theirs;
            private readonly Rng[] _rngs;
            public readonly List<ulong>[] Hashes;
            public Action<int>? Drawn;

            public Room(MatchSetup setup, double delay, double uneven, double lost)
            {
                Wire.Now = 0;
                Host = new Host(setup, 0, Code);
                var n = Host.Game.People.Count - 1;
                (Guests, Theirs, _rngs, Hashes) = (new Guest[n], new Wire[n], new Rng[n + 1], new List<ulong>[n + 1]);
                for (var i = 0; i <= n; i++) (_rngs[i], Hashes[i]) = (new Rng((uint)(50 + i)), new List<ulong>());
                for (var i = 0; i < n; i++) Join(i, delay, uneven, lost);
            }

            public void Join(int i, double delay, double uneven, double lost)
            {
                var (here, there) = Wire.Pair((uint)(100 + 10 * i), delay, uneven, lost);
                Host.Seat(i + 1, here);
                (Guests[i], Theirs[i]) = (new Guest(there, Code), there);
                Hashes[i + 1].Clear();
            }

            /// <summary>One frame of a sixtieth of a second on every computer.</summary>
            public void Frame(bool play = true)
            {
                Wire.Now += CoreInfo.Dt;
                Host.Listen(CoreInfo.Dt);
                if (play)
                {
                    Host.Step(Hands(Host.Game, 0, _rngs[0]));
                    if (Host.Game.Played % 30 == 0) Hashes[0].Add(Host.Game.Match.StateHash());
                }
                for (var i = 0; i < Guests.Length; i++)
                {
                    var (g, k) = (Guests[i], i);
                    if (g.Game != null) g.Press(Hands(g.Game, i + 1, _rngs[i + 1]));
                    g.Update(CoreInfo.Dt, () =>
                    {
                        if (g.Game!.Played % 30 == 0) Hashes[k + 1].Add(g.Game.Match.StateHash());
                        Drawn?.Invoke(k);
                    });
                }
            }

            public void Until(Func<bool> done, bool play, int frames = 3000)
            {
                for (var n = 0; !done(); n++)
                {
                    Assert.True(n < frames);
                    Frame(play);
                }
            }

            public void Gather() => Until(() => Enumerable.Range(1, Guests.Length).All(Host.Here), false);

            public void Finish()
            {
                Until(() => Host.Game.Match.IsOver, true, 400000);
                Until(() => Guests.All(g => g.Game!.Match.IsOver), false);
                foreach (var g in Guests) Assert.False(g.Differs);
                Assert.False(Host.Differs);
                for (var i = 0; i < Guests.Length; i++) Assert.Equal(Hashes[0], Hashes[i + 1]);
                var result = ContractJson.Write(ResultBuilder.Build(Host.Game.Match));
                foreach (var g in Guests) Assert.Equal(result, ContractJson.Write(ResultBuilder.Build(g.Game!.Match)));
            }
        }

        [Theory]
        [InlineData(0.01, 0.002, 0.0)]
        [InlineData(0.04, 0.02, 0.02)]
        [InlineData(0.1, 0.06, 0.1)]
        public void HeadToHeadIsTheSameGameOnBothComputers(double delay, double uneven, double lost)
        {
            var room = new Room(Setup(120, "home", "away"), delay, uneven, lost);
            room.Gather();
            room.Finish();
        }

        [Fact]
        public void FiveASideIsTheSameGameOnAllTen()
        {
            var room = new Room(Setup(60, "home", "home", "home", "home", "home", "away", "away", "away", "away", "away"), 0.04, 0.02, 0.03);
            room.Gather();
            room.Finish();
            Assert.All(room.Theirs, w => Assert.InRange(w.Other.Largest, 1, 1200));
        }

        [Fact]
        public void WhoeverGoesIsPlayedByTheAiUntilHesBack()
        {
            var room = new Room(Setup(120, "home", "home"), 0.03, 0.01, 0.01);
            room.Gather();
            for (var i = 0; i < 1200; i++) room.Frame();
            room.Theirs[0].Cut = room.Theirs[0].Other.Cut = true;
            for (var i = 0; i < 90; i++) room.Frame();
            Assert.True(room.Host.Holding);
            for (var i = 0; i < 900; i++) room.Frame();
            Assert.False(room.Host.Holding);
            Assert.False(room.Host.Here(1));
            Assert.Equal(-1, room.Host.Game.People[1].Controlled);
            room.Theirs[0].Cut = room.Theirs[0].Other.Cut = false;
            room.Until(() => room.Host.Here(1) && room.Host.Game.People[1].Controlled >= 0, true);

            // Closed and opened again, he's told everything from the start.
            room.Join(0, 0.03, 0.01, 0.01);
            room.Until(() => room.Guests[0].Game is { } g && g.Played > 2500 && !room.Guests[0].CatchingUp, true);
            room.Finish();
        }

        [Fact]
        public void RubbishAndStrangersAreIgnored()
        {
            var room = new Room(Setup(30, "home", "away"), 0.02, 0.01, 0);
            room.Gather();
            var rng = new Rng(4);
            for (var i = 0; i < 2000; i++)
            {
                var junk = new byte[(int)(rng.Next() * 60)];
                for (var n = 0; n < junk.Length; n++) junk[n] = (byte)(rng.Next() * 256);
                // Half of it looks right at the start.
                if (i % 2 == 0 && junk.Length > 12)
                {
                    (junk[0], junk[1], junk[2]) = ((byte)'H', (byte)'G', (byte)(1 + i / 2 % 6));
                    BitConverter.GetBytes(Code).CopyTo(junk, 3);
                    if (junk[2] is 1 or 4) junk[2] = 6; // (somebody with the invitation could say hello)
                }
                room.Theirs[0].Send(junk);
                room.Frame();
            }
            room.Finish();

            var (here, there) = Wire.Pair(9, 0, 0, 0);
            var stranger = new Guest(there, Code + 1);
            room.Host.Seat(1, here);
            for (var i = 0; i < 60; i++)
            {
                Wire.Now += CoreInfo.Dt;
                stranger.Update(CoreInfo.Dt);
                room.Host.Listen(CoreInfo.Dt);
            }
            Assert.Null(stranger.Game);
        }

        /// <summary>The trial with made-up lag: how far a guest's own skater is ahead of the game, and how much he has to be put right.</summary>
        internal static (double Behind, double Moved, double Usual, double Worst, double KBytes) Trial(double delay, double uneven, double lost)
        {
            var room = new Room(Setup(300, "home", "away"), delay, uneven, lost);
            room.Gather();
            var (ahead, frame) = (new Ahead(), new MatchFrame());
            var (late, moved, wrong) = (new List<double>(), new List<double>(), new List<double>());
            room.Drawn = k =>
            {
                var g = room.Guests[k];
                frame.Capture(g.Game!.Match);
                var who = g.Game.People[g.Person].Controlled;
                var was = who < 0 ? Vec2.Zero : frame.Players[who].Position;
                ahead.Draw(g, frame);
                if (who < 0 || g.Game.Match.Phase != MatchPhase.Play) return;
                late.Add(g.Unplayed.Count * CoreInfo.Dt * 1000);
                moved.Add(Vec2.Distance(was, frame.Players[who].Position));
                wrong.Add(ahead.Corrected);
            };
            var (start, before) = (room.Host.Game.Played, room.Theirs[0].Other.Bytes);
            for (var i = 0; i < 7200; i++) room.Frame();
            Assert.False(room.Guests[0].Differs);
            wrong.Sort();
            return (late.Average(), moved.Average(), wrong[wrong.Count / 2], wrong[wrong.Count * 99 / 100], (room.Theirs[0].Other.Bytes - before) / 1024.0 / 120);
        }

        [Fact]
        public void YourOwnSkaterAnswersAtOnce()
        {
            var t = Trial(0.04, 0.015, 0.01);
            Assert.InRange(t.Behind, 60, 220);
            Assert.True(t.Usual < 0.02, $"usually put right by {t.Usual:0.000} m a tick");
        }
    }
}
