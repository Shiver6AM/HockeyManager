using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using HockeyGM.Match.Contract;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Online;
using HockeyGM.Match.Physics;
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
        internal static Pad Hands(OnlineGame g, int person, Rng rng)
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
                var n = setup.People!.Count - 1;
                Host = new Host(setup, 0, Enumerable.Range(0, n + 1).Select(i => Code + (ulong)i).ToList());
                (Guests, Theirs, _rngs, Hashes) = (new Guest[n], new Wire[n], new Rng[n + 1], new List<ulong>[n + 1]);
                for (var i = 0; i <= n; i++) (_rngs[i], Hashes[i]) = (new Rng((uint)(50 + i)), new List<ulong>());
                for (var i = 0; i < n; i++) Join(i, delay, uneven, lost);
            }

            public void Join(int i, double delay, double uneven, double lost)
            {
                var (here, there) = Wire.Pair((uint)(100 + 10 * i), delay, uneven, lost);
                Host.Seat(i + 1, here);
                (Guests[i], Theirs[i]) = (new Guest(there, Code + (ulong)i + 1), there);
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
            var room = new Room(Setup(20, "home", "home", "home", "home", "home", "away", "away", "away", "away", "away"), 0.04, 0.02, 0.03);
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

        /// <summary>
        /// Stage S14's check: three a side and one place nobody has taken, each keeping a position. One goes without a word, and the others
        /// aren't kept waiting long; he comes back into it, somebody else comes late, and it ends the same for all of them.
        /// </summary>
        [Fact]
        public void ThreeASideIsFinishedWithSomeoneGoingAndComingBack()
        {
            var setup = Setup(60, "home", "home", "home", "home", "away", "away", "away");
            var places = new[] { "C", "LW", "RW", "LD", "C", "LW", "RW" };
            for (var i = 0; i < places.Length; i++) setup.People![i].Position = places[i];
            var room = new Room(setup, 0.04, 0.02, 0.02);
            // The third guest's place is empty until later.
            void Cut(int guest, bool cut) => room.Theirs[guest].Cut = room.Theirs[guest].Other.Cut = cut;
            Cut(2, true);
            room.Until(() => new[] { 1, 2, 4, 5, 6 }.All(room.Host.Here), false);
            for (var i = 0; i < 600; i++) room.Frame();
            Assert.Equal(-1, room.Host.Game.People[3].Controlled);
            for (var i = 0; i < setup.People!.Count; i++)
                if (room.Host.Game.People[i].Controlled is >= 0 and var man)
                {
                    var m = room.Host.Game.Match;
                    Assert.Equal(places[i], m.Team(m.Players[man].Side).SlotOf(m.Players[man]).ToString());
                }

            Cut(4, true);
            var waited = 0;
            for (var i = 0; i < 600; i++)
            {
                room.Frame();
                if (room.Host.Holding) waited++;
            }
            Assert.InRange(waited / 60.0, 1, Host.GoneFromMany);
            Assert.False(room.Host.Here(5));
            Cut(4, false);
            Cut(2, false);
            room.Until(() => room.Host.Here(5) && room.Host.Here(3), true);
            Assert.Equal((0, 0), (Enumerable.Range(0, 7).Count(i => room.Host.Game.People[i].Absent), room.Guests.Count(g => g.Differs)));
            room.Finish();
        }

        /// <summary>One person's pause doesn't keep five others for good. Two people wait for each other as long as it takes.</summary>
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void APauseEndsByItselfWhenThereAreMany(bool many)
        {
            var room = new Room(many ? Setup(60, "home", "home", "away") : Setup(60, "home", "away"), 0.02, 0, 0);
            room.Gather();
            for (var i = 0; i < 60; i++) room.Frame();
            room.Guests[0].Pauses = true;
            for (var i = 0; i < 60; i++) room.Frame(false);
            Assert.Equal(1, room.Host.Pausing);
            for (var i = 0; i < 60 * (Host.PauseOfMany + 1); i++) room.Frame(false);
            Assert.Equal(many ? -1 : 1, room.Host.Pausing);
        }

        /// <summary>Before the game somebody takes another place: he comes the same way, with that place's invitation.</summary>
        [Fact]
        public void SomebodyCanMoveToAnotherPlace()
        {
            var room = new Room(Setup(20, "home", "home", "away"), 0.02, 0, 0);
            room.Theirs[1].Cut = room.Theirs[1].Other.Cut = true;
            room.Until(() => room.Host.Here(1), false);
            room.Guests[0].Leave();
            room.Guests[0] = new Guest(room.Theirs[0], Code + 2);
            room.Until(() => room.Host.Here(2) && !room.Host.Here(1), false);
            Assert.Equal(2, room.Guests[0].Person);
        }

        /// <summary>
        /// Somebody leaves the lobby and comes back, or another sits where he was: the website has given the place a new invitation by then, and
        /// the old one is no good. Both may come by a way the host knows already.
        /// </summary>
        [Fact]
        public void APlaceThatWasLeftCanBeTakenAgain()
        {
            var room = new Room(Setup(20, "home", "home", "away"), 0.02, 0, 0);
            room.Gather();
            var old = room.Guests[0];
            room.Host.Invite(1, Code + 50);
            Assert.False(room.Host.Here(1));
            for (var i = 0; i < 60; i++) room.Frame(false);
            Assert.False(room.Host.Here(1));
            room.Guests[0] = new Guest(room.Theirs[0], Code + 50);
            room.Until(() => room.Host.Here(1) && room.Host.Here(2), false);
            Assert.Equal(1, room.Guests[0].Person);
            Assert.NotSame(old.Game, room.Guests[0].Game);
            for (var i = 0; i < 60; i++) room.Frame();
            Assert.Equal(-1, room.Host.Missing);
        }

        /// <summary>Somebody whose game came out different, or who says so: the others play on, and the AI has his place. With two it's over.</summary>
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void OneWhoseGameDiffersDoesntEndItForTheRest(bool three)
        {
            var room = new Room(three ? Setup(60, "home", "home", "away") : Setup(60, "home", "away"), 0.02, 0, 0);
            room.Gather();
            for (var i = 0; i < 60; i++) room.Frame();
            typeof(Guest).GetProperty(nameof(Guest.Differs))!.SetValue(room.Guests[0], true);
            for (var i = 0; i < 120; i++) room.Frame();
            Assert.Equal(!three, room.Host.Differs);
            Assert.False(room.Host.Here(1));
            Assert.True(room.Host.Game.People[1].Absent);
            if (three) Assert.True(room.Host.Here(2) && !room.Host.Game.People[2].Absent);
        }

        /// <summary>Someone with an invitation says he has more pieces of the setup than there are.</summary>
        [Fact]
        public void ANumberThatCantBeIsIgnored()
        {
            var room = new Room(Setup(60, "home", "away"), 0.02, 0, 0);
            room.Gather();
            var have = typeof(Guest).GetField("_have", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
            var was = have.GetValue(room.Guests[0]);
            foreach (var wrong in new[] { int.MaxValue, -5 })
            {
                have.SetValue(room.Guests[0], wrong);
                for (var i = 0; i < 20; i++) room.Frame();
            }
            have.SetValue(room.Guests[0], was);
            for (var i = 0; i < 60; i++) room.Frame();
            Assert.True(room.Host.Here(1));
            Assert.Equal(-1, room.Host.Missing);
        }

        /// <summary>What the host's computer and connection have to do for nine others: read it with a detailed logger.</summary>
        [Fact]
        public void TenPeopleAreNotTooManyForOneHost()
        {
            var room = new Room(Setup(60, "home", "home", "home", "home", "home", "away", "away", "away", "away", "away"), 0.05, 0.02, 0.01);
            room.Gather();
            var before = room.Theirs.Sum(w => w.Other.Bytes + 28 * w.Other.Sent);
            var host = new System.Diagnostics.Stopwatch();
            const int seconds = 30;
            var rng = new Rng(5);
            for (var i = 0; i < seconds * 60; i++)
            {
                Wire.Now += CoreInfo.Dt;
                host.Start();
                room.Host.Listen(CoreInfo.Dt);
                room.Host.Step(Hands(room.Host.Game, 0, rng));
                host.Stop();
                foreach (var g in room.Guests)
                {
                    g.Press(Hands(g.Game!, g.Person, rng));
                    g.Update(CoreInfo.Dt, null);
                }
            }
            // (With 28 bytes of address on every packet.)
            var up = (room.Theirs.Sum(w => w.Other.Bytes + 28 * w.Other.Sent) - before) * 8 / 1e6 / seconds;
            var tick = host.Elapsed.TotalMilliseconds / (seconds * 60);
            _out.WriteLine($"ten people: {up:0.00} Mbit/s up from the host, {tick:0.00} ms of its time a tick");
            Assert.InRange(up, 0.1, 5);
            Assert.InRange(tick, 0, 8);
        }

        private readonly Xunit.Abstractions.ITestOutputHelper _out;
        public OnlineTests(Xunit.Abstractions.ITestOutputHelper output) => _out = output;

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
                    BitConverter.GetBytes(Code + 1).CopyTo(junk, 3);
                    if (junk[2] is 1 or 4) junk[2] = 6; // (somebody with the invitation could say hello)
                }
                room.Theirs[0].Send(junk);
                room.Frame();
            }
            room.Finish();

            var (here, there) = Wire.Pair(9, 0, 0, 0);
            var stranger = new Guest(there, Code + 77);
            room.Host.Seat(1, here);
            for (var i = 0; i < 60; i++)
            {
                Wire.Now += CoreInfo.Dt;
                stranger.Update(CoreInfo.Dt);
                room.Host.Listen(CoreInfo.Dt);
            }
            Assert.Null(stranger.Game);
        }

        /// <summary>What a trial with made-up lag found: see the README.</summary>
        internal sealed class Found
        {
            /// <summary>Milliseconds from his press to it being in the host's game. (He sees it at once.)</summary>
            public double InGame;
            /// <summary>Metres: how wrong the guesses were, half the time and one time in a hundred.</summary>
            public double Man, ManWorst, Puck, PuckWorst;
            /// <summary>His own shots and passes that he saw, and those the host didn't have after all.</summary>
            public int Plays, Undone;
            public double KBytes;
        }

        internal static Found Trial(double delay, double uneven, double lost, int frames = 14400)
        {
            var room = new Room(Setup(1200, "home", "away"), delay, uneven, lost);
            room.Gather();
            var guest = room.Guests[0];
            var frame = new MatchFrame();
            var (late, man, puck) = (new List<double>(), new List<double>(), new List<double>());
            var (seen, real) = (new List<int>(), new List<int>());
            void Note(OnlineGame g, List<int> into)
            {
                // The tick one of his men's shots or passes leaves the stick.
                foreach (var p in g.Match.Players)
                    if (p.Side == Side.Away && p.Index == g.People[1].Controlled && p.Action != ActionKind.None && p.ActionLanded && (ActionSpec.Of(p.Action).IsShot || ActionSpec.Of(p.Action).IsPass)
                        && (into.Count == 0 || g.Played - into[into.Count - 1] > 30)) into.Add(g.Played);
            }
            room.Drawn = _ => Note(guest.Game!, real);
            var before = room.Theirs[0].Other.Bytes;
            for (var i = 0; i < frames; i++)
            {
                room.Frame();
                if (guest.Shown == guest.Game) continue;
                Note(guest.Shown!, seen);
                guest.Draw(frame);
                late.Add(guest.Unplayed.Count * CoreInfo.Dt * 1000);
                man.Add(guest.WrongMan);
                puck.Add(guest.WrongPuck);
            }
            Assert.False(guest.Differs);
            man.Sort();
            puck.Sort();
            return new Found
            {
                InGame = late.Average(), Man = man[man.Count / 2], ManWorst = man[man.Count * 99 / 100], Puck = puck[puck.Count / 2], PuckWorst = puck[puck.Count * 99 / 100],
                Plays = seen.Count, Undone = seen.Count(x => !real.Any(y => Math.Abs(x - y) < 20)), KBytes = (room.Theirs[0].Other.Bytes - before) / 1024.0 / (frames / 60.0),
            };
        }

        [Fact]
        public void WhatYouDoHappensAtOnce()
        {
            var t = Trial(0.04, 0.015, 0.01);
            Assert.InRange(t.InGame, 80, 160);
            Assert.InRange(t.Plays, 10, 10000);
            Assert.True(t.Undone < t.Plays * 0.15, $"{t.Undone} of {t.Plays} shots and passes weren't so");
            Assert.True(t.Man < 0.02, $"skaters are usually put right by {t.Man:0.000} m");
        }

        /// <summary>A copy of a game goes on exactly as the game does, from anywhere in it.</summary>
        [Fact]
        public void ACopyGoesOnTheSame()
        {
            var (a, b) = (new OnlineGame(Setup(120, "home", "away", "away")), new OnlineGame(Setup(120, "home", "away", "away")));
            var rngs = new[] { new Rng(1), new Rng(2), new Rng(3) };
            var shares = new Share[3];
            var wild = new Rng(9);
            while (!a.Match.IsOver)
            {
                // b goes its own way for a while, and is brought back.
                for (var i = 0; i < 40 && !b.Match.IsOver; i++)
                {
                    for (var p = 0; p < 3; p++) shares[p] = new Share { Pad = Hands(b, 2 - p, wild), Absent = wild.Next() < 0.01 };
                    b.Step(shares);
                }
                b.CopyFrom(a);
                for (var i = 0; i < 100 && !a.Match.IsOver; i++)
                {
                    for (var p = 0; p < 3; p++) shares[p] = new Share { Pad = Hands(a, p, rngs[p]) };
                    a.Step(shares);
                    b.Step(shares);
                    Assert.Equal(a.Match.StateHash(), b.Match.StateHash());
                }
            }
            Assert.Equal(ContractJson.Write(ResultBuilder.Build(a.Match)), ContractJson.Write(ResultBuilder.Build(b.Match)));
        }

        /// <summary>If this fails, something new isn't copied: `npm run match -- copies match/core/Online/Copies.g.cs`.</summary>
        [Fact]
        public void ACopyHasEverything()
        {
            var (a, b) = (new OnlineGame(Setup(300, "home", "away")), new OnlineGame(Setup(300, "home", "away")));
            var (one, two) = (new Rng(1), new Rng(2));
            for (var i = 0; i < 4000; i++) a.Step(new[] { new Share { Pad = Hands(a, 0, one) }, new Share { Pad = Hands(a, 1, two) } });
            b.CopyFrom(a);
            Same(a, b, "game", new HashSet<object>(ReferenceEqualityComparer.Instance));
        }

        private static void Same(object? a, object? b, string where, HashSet<object> seen)
        {
            if (a == null || b == null)
            {
                Assert.True(a == null && b == null, where);
                return;
            }
            var t = a.GetType();
            if (t.IsPrimitive || t.IsEnum || a is string)
            {
                Assert.True(a.Equals(b), $"{where}: {a} and {b}");
                return;
            }
            // (Setups are the same by being read from the same text; the rest is room to work in.)
            if (t.Namespace == "HockeyGM.Match.Contract" && a is not PlayEvent and not GoalEvent and not PenaltyEvent || a is Stream or TickInput) return;
            if (!t.IsValueType && !seen.Add(a)) return;
            if (a is System.Collections.IEnumerable all)
            {
                var (x, y) = (all.Cast<object?>().ToList(), ((System.Collections.IEnumerable)b).Cast<object?>().ToList());
                Assert.True(x.Count == y.Count, $"{where}: {x.Count} and {y.Count} of them");
                for (var i = 0; i < x.Count; i++) Same(x[i], y[i], $"{where}[{i}]", seen);
                return;
            }
            foreach (var f in t.GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic))
                if (a is not OnlineGame || f.Name != "_pads") Same(f.GetValue(a), f.GetValue(b), $"{where}.{f.Name}", seen);
        }

        /// <summary>Real packets, between two doors on this computer.</summary>
        [Fact]
        public void TwoComputersFindEachOther()
        {
            using var home = new Door();
            using var away = new Door();
            var host = new Host(Setup(60, "home", "away"), 0, new ulong[] { 1, Code });
            var there = new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, home.Port);
            // One of the addresses he was given is no good: he tries them all.
            var search = new Search(away, new[] { new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, 9), there });
            var guest = new Guest(search, Code);
            var (one, two) = (new Rng(1), new Rng(2));
            for (var i = 0; i < 200000 && !(host.Game.Match.IsOver && guest.Game?.Match.IsOver == true); i++)
            {
                home.Listen(host.Knock);
                away.Listen((_, _) => { });
                host.Listen(CoreInfo.Dt);
                if (host.Here(1)) host.Step(Hands(host.Game, 0, one));
                if (guest.Game != null) guest.Press(Hands(guest.Game, 1, two));
                guest.Update(CoreInfo.Dt);
                if (i % 50 == 0) Thread.Sleep(1);
            }
            Assert.True(host.Game.Match.IsOver && guest.Game!.Match.IsOver);
            Assert.Equal(host.Game.Match.StateHash(), guest.Game!.Match.StateHash());
            Assert.Equal(there, search.Found);
        }

        /// <summary>A way out over two networks: everything goes by both until one answers, and then by that one only (as <see cref="Search"/> does).</summary>
        private sealed class Both : ILink
        {
            private readonly List<ILink> _ways;
            public Both(params ILink[] ways) => _ways = ways.ToList();
            public void Send(byte[] packet) => _ways.ForEach(w => w.Send(packet));

            public byte[]? Receive()
            {
                foreach (var w in _ways)
                    if (w.Receive() is byte[] packet)
                    {
                        _ways.RemoveAll(x => x != w);
                        return packet;
                    }
                return null;
            }
        }

        /// <summary>On a computer with two networks (a VPN is one) a guest's first packets come from two addresses, and he stays with whichever answers first.</summary>
        [Fact]
        public void AGuestWithTwoWaysToTheHostGetsIn()
        {
            Wire.Now = 0;
            var ((here1, there1), (here2, there2)) = (Wire.Pair(1, 0.02, 0, 0), Wire.Pair(5, 0.02, 0, 0));
            var host = new Host(Setup(60, "home", "away"), 0, new ulong[] { 1, Code });
            var guest = new Guest(new Both(there1, there2), Code);
            var known = new HashSet<ILink>();
            for (var i = 0; i < 300 && !host.Here(1); i++)
            {
                Wire.Now += CoreInfo.Dt;
                foreach (var way in new ILink[] { here1, here2 })
                    if (!known.Contains(way) && way.Receive() is byte[] packet && host.Knock(packet, way)) known.Add(way);
                host.Listen(CoreInfo.Dt);
                guest.Idle();
                guest.Update(CoreInfo.Dt);
            }
            Assert.Equal((2, true), (known.Count, host.Here(1)));
        }

        /// <summary>A whole game as the screens run it: waiting for the start, a pause from either side, leaving.</summary>
        [Fact]
        public void AMatchIsStartedPausedPlayedAndLeft()
        {
            using var host = new OnlineMatch(new Door(), Setup(20, "home", "away"), 0, new ulong[] { 1, Code });
            using var there = new Door();
            using var guest = new OnlineMatch(there, new[] { new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, DoorOf(host).Port) }, Code);
            host.Reach(1, new[] { new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, there.Port) }, Code);
            var (one, two) = (new Rng(1), new Rng(2));
            var heard = 0;
            void Frame()
            {
                foreach (var m in new[] { host, guest })
                {
                    m.Listen(CoreInfo.Dt);
                    if (m.Started) m.Tick(Hands(m.Shown!, m.Person, m == host ? one : two), () => heard += m == guest ? 1 : 0);
                }
            }
            void Until(Func<bool> done, string what)
            {
                for (var i = 0; i < 40000 && !done(); i++)
                {
                    Frame();
                    if (i % 20 == 0) Thread.Sleep(1);
                }
                Assert.True(done(), what);
            }
            Until(() => host.Here(1), "he gets in");
            Assert.Equal((Halt.Setting, false, false, 0), (guest.Halt, host.Started, guest.Started, host.Game!.Played));
            host.Start();
            Until(() => guest.Started && guest.Game!.Played > 200, "it's going");
            Assert.Equal((0, 1, Halt.None), (host.Person, guest.Person, host.Halt));
            guest.Pauses = true;
            Until(() => guest.Halt == Halt.Paused, "his pause");
            var at = host.Game.Played;
            for (var i = 0; i < 100; i++) Frame();
            Assert.Equal((at, Halt.Paused, 1), (host.Game.Played, host.Halt, guest.Who));
            guest.Pauses = false;
            Until(() => host.Game.Played > at + 60, "on again");
            Until(() => host.Game.Match.IsOver && guest.Game!.Match.IsOver, "the end");
            Assert.Equal(host.Game.Match.StateHash(), guest.Game!.Match.StateHash());
            Assert.InRange(heard, guest.Game.Played - 120, guest.Game.Played);
            Assert.Null(guest.Trouble);
            host.Leave();
            Until(() => guest.Trouble != null, "the host has gone");
            Assert.Contains("host has left", guest.Trouble);
        }

        private static Door DoorOf(OnlineMatch m) => (Door)typeof(OnlineMatch).GetField("_door", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(m)!;

        [Fact]
        public void TheDoorLearnsItsAddressFromOutside()
        {
            using var door = new Door();
            using var teller = new System.Net.Sockets.UdpClient(new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, 0));
            door.Ask((System.Net.IPEndPoint)teller.Client.LocalEndPoint!);
            var from = new System.Net.IPEndPoint(System.Net.IPAddress.Any, 0);
            var asked = teller.Receive(ref from);
            Assert.Equal(20, asked.Length);
            // The answer as RFC 5389 has it: 203.0.113.7, port 40000, mixed with the magic cookie.
            var answer = new List<byte> { 1, 1, 0, 12 };
            answer.AddRange(asked.Skip(4));
            answer.AddRange(new byte[] { 0, 0x20, 0, 8, 0, 1, 0, 0 });
            var (ip, port) = (new byte[] { 203, 0, 113, 7 }, 40000 ^ 0x2112);
            (answer[26], answer[27]) = ((byte)(port >> 8), (byte)port);
            var cookie = new byte[] { 0x21, 0x12, 0xA4, 0x42 };
            for (var i = 0; i < 4; i++) answer.Add((byte)(ip[i] ^ cookie[i]));
            teller.Send(answer.ToArray(), answer.Count, new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, door.Port));
            for (var i = 0; i < 100 && door.Outside == null; i++)
            {
                door.Listen((_, _) => { });
                Thread.Sleep(2);
            }
            Assert.Equal("203.0.113.7:40000", door.Outside?.ToString());
        }
    }
}
