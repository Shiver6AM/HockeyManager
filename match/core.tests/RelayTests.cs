using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using HockeyGM.Match.Contract;
using HockeyGM.Match.Online;
using HockeyGM.Match.Scripted;
using HockeyGM.Match.Maths;
using Xunit;

namespace HockeyGM.Match.Tests
{
    /// <summary>Playing by Unity Relay, over one on this computer that's as strict as the real one.</summary>
    public sealed class RelayTests : IDisposable
    {
        private readonly PretendRelay _relay = new PretendRelay();
        private readonly Door _here = new Door(), _there = new Door();
        private readonly List<IDisposable> _all = new List<IDisposable>();

        public void Dispose()
        {
            _all.ForEach(x => x.Dispose());
            _here.Dispose();
            _there.Dispose();
            _relay.Dispose();
        }

        private static MatchSetup Setup(int seconds, params string[] sides)
        {
            var s = Fixtures.Setup("game-243");
            s.Rules.PeriodSeconds = seconds;
            s.ControlledSide = null;
            s.People = sides.Select((x, i) => new Person { Side = x, Name = "P" + i }).ToList();
            return s;
        }

        private static T Now<T>(Task<T> t) => t.IsCompletedSuccessfully ? t.Result : throw t.Exception!.GetBaseException();
        private static List<IPEndPoint> At(Door d) => new List<IPEndPoint> { new IPEndPoint(IPAddress.Loopback, d.Port) };

        /// <summary>A host with a room, and what each frame does on his computer.</summary>
        private sealed class Hosting
        {
            private readonly Rng _rng = new Rng(1);
            public Lobby Lobby = null!;
            public OnlineMatch Match = null!;
            public RelayPlace Place = null!;

            public void Frame()
            {
                Lobby.Wait(CoreInfo.Dt);
                var seats = Lobby.News().Seats;
                for (var i = 1; i < seats.Count; i++) Match.Reach(i, seats[i].At, seats[i].Code);
                Match.Listen(CoreInfo.Dt);
                if (Match.Started) Match.Tick(OnlineTests.Hands(Match.Shown!, 0, _rng));
            }
        }

        private Hosting Host(bool direct, int seconds, params string[] sides)
        {
            var place = Now(_relay.Desk().Open(sides.Length + 1, "us-east1"));
            var lobby = new Lobby(place.Code, "Pat", sides.Select(s => (s, (string?)null)));
            if (direct) lobby.Host(At(_here));
            var match = new OnlineMatch(_here, Setup(seconds, sides), 0, lobby.News().Seats.Select(s => s.Code).ToList()) { Relay = new Relay(_here.To(place.At), place) };
            match.Relay.Desk = lobby.Hear;
            return new Hosting { Lobby = lobby, Match = match, Place = place };
        }

        private sealed class Guesting
        {
            private readonly Rng _rng = new Rng(2);
            public Door Door = null!;
            public Relay Relay = null!;
            public Caller Caller = null!;
            public OnlineMatch? Match;

            public void Frame()
            {
                if (Match == null)
                {
                    Door.Listen((_, _) => { });
                    Relay.Listen(CoreInfo.Dt, (_, _) => false);
                }
                else
                {
                    Match.Listen(CoreInfo.Dt);
                    if (Match.Started) Match.Tick(OnlineTests.Hands(Match.Shown!, Match.Person, _rng));
                }
                Caller.Wait(CoreInfo.Dt);
            }

            public void Into(RoomNews news) => Match = new OnlineMatch(Door, news.Seats[0].At, news.Seats[news.Seat].Code) { Relay = Relay };
        }

        private Guesting Guest(Door door, string code, string name, RelayDesk? desk = null)
        {
            var place = Now((desk ?? _relay.Desk()).Join(code));
            var relay = new Relay(door.To(place.At), place);
            var caller = new Caller(relay.ToHost!, place.Person, name);
            relay.Desk = (p, _) => caller.Hear(p);
            return new Guesting { Door = door, Relay = relay, Caller = caller };
        }

        private void Until(Func<bool> done, string what, Action frame, double seconds = 60)
        {
            for (var i = 0; !done(); i++)
            {
                Assert.True(i < seconds * 60, "waited too long for " + what);
                _relay.Step(CoreInfo.Dt);
                frame();
                if (i % 30 == 0) Thread.Sleep(1);
            }
        }

        private T Until<T>(Task<T> t, string what, Action frame)
        {
            Until(() => t.IsCompleted, what, frame);
            return Now(t);
        }

        /// <summary>Two people whose routers won't let each other in: the whole game goes by the relay, and it's the same game on both.</summary>
        [Theory]
        [InlineData(0, 0, 0)]
        [InlineData(0.03, 0.02, 0.03)]
        public void AWholeGameByTheRelay(double delay, double uneven, double lost)
        {
            (_relay.Delay, _relay.Uneven, _relay.Lost) = (delay, uneven, lost);
            var host = Host(false, 20, "home", "away");
            var guest = Guest(_there, host.Place.Code.ToLowerInvariant(), "Sam");
            void Frame()
            {
                host.Frame();
                guest.Frame();
            }
            var news = Until(guest.Caller.Join(At(new Door())), "an answer", Frame);
            Assert.Equal((1, "Pat", "Sam", ""), (news.Seat, news.Seats[0].Name, news.Seats[1].Name, news.Room));
            Assert.Equal((0ul, 0), (news.Seats[0].Code, news.Seats[0].At.Count)); // (the host's own invitation is nobody's business)
            guest.Into(news);
            Until(() => host.Match.Here(1), "him to be in", Frame);
            Assert.True(guest.Match!.ByRelay);
            host.Match.Start();
            Until(() => host.Match.Game!.Match.IsOver && guest.Match.Game!.Match.IsOver, "the end", Frame, 1200);
            Assert.Equal(host.Match.Game!.Match.StateHash(), guest.Match.Game!.Match.StateHash());
            Assert.Null(guest.Match.Trouble);
            Assert.Equal(0, _relay.Refused);
            host.Match.Leave();
            Until(() => guest.Match.Trouble != null, "the host to be gone", Frame);
            Assert.Contains("host has left", guest.Match.Trouble);
        }

        /// <summary>When they can reach each other straight, the relay only introduces them. When that way breaks in the middle of a game, it goes on by the relay.</summary>
        [Fact]
        public void TheStraightWayFirstAndTheRelayWhenItBreaks()
        {
            var host = Host(true, 60, "home", "away");
            var guest = Guest(_there, host.Place.Code, "Sam");
            void Frame()
            {
                host.Frame();
                guest.Frame();
            }
            guest.Into(Until(guest.Caller.Join(At(_there)), "an answer", Frame));
            Until(() => host.Match.Here(1), "him to be in", Frame);
            host.Match.Start();
            Until(() => guest.Match!.Game?.Played > 300, "some of the game", Frame);
            Assert.False(guest.Match!.ByRelay);
            var before = _relay.Carried;
            Assert.InRange(before, 2, 20);

            // His router shuts the straight way: here his address changes to one nobody answers at.
            var cut = typeof(Search).GetField("_ways", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
            var search = typeof(OnlineMatch).GetField("_search", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(guest.Match);
            ((List<(IPEndPoint, ILink)>)cut.GetValue(search)!).Clear();
            var at = host.Match.Game!.Played;
            Until(() => host.Match.Game.Played > at + 600 && guest.Match.Game!.Played > at + 600, "the game to go on", Frame);
            Assert.True(guest.Match.ByRelay && _relay.Carried > before + 500);
            Assert.Null(guest.Match.Trouble);
        }

        /// <summary>The relay forgets where they are, or somebody's computer stands still for a while: they say who they are again and the game goes on.</summary>
        [Fact]
        public void ItComesBackAfterAnInterruption()
        {
            var host = Host(false, 60, "home", "away");
            var guest = Guest(_there, host.Place.Code, "Sam");
            void Frame()
            {
                host.Frame();
                guest.Frame();
            }
            guest.Into(Until(guest.Caller.Join(At(_there)), "an answer", Frame));
            Until(() => host.Match.Here(1), "him to be in", Frame);
            host.Match.Start();
            Until(() => guest.Match!.Game?.Played > 200, "some of the game", Frame);
            _relay.Forget();
            var at = host.Match.Game!.Played;
            Until(() => guest.Match!.Game!.Played > at + 300, "the game after another port", Frame);
            // Twelve seconds in which the guest's computer does nothing: the relay drops him, and the AI has had his place for a while.
            for (var i = 0; i < 12 * 60; i++)
            {
                _relay.Step(CoreInfo.Dt);
                host.Frame();
            }
            at = host.Match.Game.Played;
            Until(() => guest.Match!.Game!.Played > at + 300 && host.Match.Halt == Halt.None, "the game after standing still", Frame);
            // And the relay itself is away for a moment.
            _relay.Down = true;
            for (var i = 0; i < 5 * 60; i++)
            {
                _relay.Step(CoreInfo.Dt);
                Frame();
            }
            _relay.Down = false;
            at = host.Match.Game.Played;
            Until(() => guest.Match!.Game!.Played > at + 300, "the game after the relay was away", Frame);
            Assert.Null(guest.Match!.Trouble);
        }

        /// <summary>The room at the host's: places, moving, a full game, coming back, and somebody who has gone quiet.</summary>
        [Fact]
        public void TheHostKeepsTheRoom()
        {
            var host = Host(false, 60, "home", "home", "away");
            using var third = new Door();
            using var fourth = new Door();
            var desk = _relay.Desk();
            var (sam, kim, lou) = (Guest(_there, host.Place.Code, "  Sam\n", desk), Guest(third, host.Place.Code, new string('K', 40)), Guest(fourth, host.Place.Code, ""));
            void Frame()
            {
                host.Frame();
                foreach (var g in new[] { sam, kim, lou }) g.Frame();
            }
            var news = Until(sam.Caller.Join(At(_there)), "Sam", Frame);
            Assert.Equal((1, "home", "Sam"), (news.Seat, news.Seats[1].Side, news.Seats[1].Name));
            var first = news.Seats[1].Code;
            news = Until(sam.Caller.Sit(2, At(_there)), "his other place", Frame);
            Assert.Equal((2, "away", "", "Sam"), (news.Seat, news.Seats[2].Side, news.Seats[1].Name, news.Seats[2].Name));
            Assert.NotEqual(first, news.Seats[2].Code);
            Assert.NotEqual(first, host.Lobby.News().Seats[1].Code); // (nobody gets in with an invitation that has been left)
            news = Until(kim.Caller.Join(At(third)), "Kim", Frame);
            Assert.Equal((1, 20), (news.Seat, news.Seats[1].Name.Length));
            Assert.Equal("Somebody has that place already", Assert.Throws<RoomException>(() => Until(kim.Caller.Sit(2, At(third)), "no", Frame)).Message);
            Assert.Equal("The game is full", Assert.Throws<RoomException>(() => Until(lou.Caller.Join(At(fourth)), "no", Frame)).Message);
            Assert.Equal("You're not in that game any more", Assert.Throws<RoomException>(() => Until(lou.Caller.Look(At(fourth)), "no", Frame)).Message);

            // Sam starts his game again: he's known, and has his place back.
            using var again = new Door();
            var back = Guest(again, host.Place.Code, "Sam", desk);
            news = Until(back.Caller.Join(At(again)), "Sam again", () =>
            {
                Frame();
                back.Frame();
            });
            Assert.Equal(2, news.Seat);
            // Kim leaves, and then there's room.
            kim.Caller.Leave();
            Until(() => host.Lobby.News().Seats[1].Name == "", "Kim to be gone", Frame);
            Assert.Equal(1, Until(lou.Caller.Join(At(fourth)), "Lou", Frame).Seat);
            Assert.Equal("Player", host.Lobby.News().Seats[1].Name);
            host.Lobby.Wait(31);
            Assert.Equal(new[] { true, false, false }, host.Lobby.News().Seats.Select(s => s.Here));

            // Somebody whose program has died doesn't keep others out of a full game, and his invitation is no good after that.
            using var fifth = new Door();
            var (max, before) = (Guest(fifth, host.Place.Code, "Max"), host.Lobby.News().Seats[1].Code);
            news = Until(max.Caller.Join(At(fifth)), "Max", () =>
            {
                Frame();
                max.Frame();
            });
            Assert.Equal((1, "Max"), (news.Seat, news.Seats[1].Name));
            Assert.NotEqual(before, news.Seats[1].Code);
        }

        /// <summary>Another version is told so, and a host who's gone doesn't answer.</summary>
        [Fact]
        public void WhatCantBeDoneIsSaidPlainly()
        {
            var host = Host(false, 60, "home", "away");
            Assert.Equal(RelayDesk.NoGame, Assert.Throws<RoomException>(() => Now(_relay.Desk().Join("BCDFGH"))).Message);
            Assert.Equal(RelayDesk.NoGame, Assert.Throws<RoomException>(() => Now(_relay.Desk().Join("aeiou1"))).Message);
            foreach (var (status, says) in new[] { (0, "internet connection"), (429, "Wait a minute"), (503, "isn't working"), (403, "said no (403)") })
            {
                var desk = new RelayDesk("p", (_, _, _, _) => Task.FromResult((status, "{}")), () => null, _ => { });
                Assert.Contains(says, Assert.Throws<RoomException>(() => Now(desk.Open(2, "us-east1"))).Message);
            }
            var guest = Guest(_there, host.Place.Code, "Sam");
            Assert.Contains("doesn't answer", Assert.Throws<RoomException>(() => Until(guest.Caller.Join(At(_there)), "nobody", guest.Frame)).Message);
        }

        /// <summary>Unity's number for this computer is kept and used again; one it doesn't know any more is let go; and a pass that has run out is got again.</summary>
        [Fact]
        public void TheSamePersonEachTime()
        {
            string? kept = null;
            var now = new DateTime(2026, 12, 27);
            RelayDesk Desk() => new RelayDesk("p", _relay.Web, () => kept, s => kept = s, () => now);
            var one = Now(Desk().Open(2, "us-east1"));
            var desk = Desk();
            Assert.Equal(one.Person, Now(desk.Open(2, "us-east1")).Person);
            Assert.Equal(new[] { "anonymous", "allocate", "joincode", "session-token", "allocate", "joincode" }, _relay.Asked);
            now = now.AddHours(2);
            Now(desk.Join(one.Code));
            Assert.Equal(new[] { "session-token", "join" }, _relay.Asked.Skip(6));
            Assert.NotEqual(one.Person, Now(_relay.Desk().Open(2, "us-east1")).Person);
            var refused = new List<string>();
            var old = new RelayDesk("p", (m, u, h, b) =>
            {
                refused.Add(u);
                return u.EndsWith("session-token", StringComparison.Ordinal) ? Task.FromResult((401, "{}")) : _relay.Web(m, u, h, b);
            }, () => "gone", _ => { });
            Now(old.Open(2, "us-east1"));
            Assert.Equal(4, refused.Count);
            Assert.Equal(("us-east1", "us-west1", "us-central1", "us-east1", "europe-west4", "australia-southeast1"),
                (RelayDesk.Near(-5) == "us-east1" ? RelayDesk.Near(-4) : "", RelayDesk.Near(-8), RelayDesk.Near(-6), RelayDesk.Near(-3.5), RelayDesk.Near(0), RelayDesk.Near(10)));
        }
    }
}
