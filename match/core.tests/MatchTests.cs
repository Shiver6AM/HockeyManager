using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HockeyGM.Match.Contract;
using HockeyGM.Match.Recording;
using HockeyGM.Match.Rink;
using HockeyGM.Match.Scripted;
using HockeyGM.Match.Sim;
using Xunit;

namespace HockeyGM.Match.Tests
{
    public class MatchTests
    {
        private static IReadOnlyList<IInputSource> Sources(MatchSetup s) => new IInputSource[] { new WanderBot(s.Seed), new PlaceholderDirector(s.Seed) };

        private static (MatchRunner.Outcome outcome, byte[] recording) PlayRecorded(MatchSetup s)
        {
            using var ms = new MemoryStream();
            var o = MatchRunner.Play(s, Sources(s), ms);
            return (o, ms.ToArray());
        }

        /// <summary>Stage 2's exit check.</summary>
        [Fact]
        public void SameSeedGivesAByteIdenticalRecording()
        {
            var setup = Fixtures.Setup(Fixtures.Regular);
            var (a, recA) = PlayRecorded(setup);
            var (b, recB) = PlayRecorded(Fixtures.Setup(Fixtures.Regular));
            Assert.True(recA.SequenceEqual(recB), "recordings differ");
            Assert.Equal(a.FinalHash, b.FinalHash);
            Assert.Equal(ContractJson.Write(a.Result), ContractJson.Write(b.Result));
        }

        [Fact]
        public void ADifferentSeedGivesADifferentGame()
        {
            var setup = Fixtures.Setup(Fixtures.Regular);
            var (_, recA) = PlayRecorded(setup);
            setup.Seed ^= 0x5a5a5a5au;
            var (_, recB) = PlayRecorded(setup);
            Assert.False(recA.SequenceEqual(recB));
        }

        [Fact]
        public void ARecordingReplaysExactly()
        {
            var setup = Fixtures.Setup(Fixtures.Playoff);
            var (played, rec) = PlayRecorded(setup);
            var replayed = MatchRunner.Replay(new MemoryStream(rec));
            Assert.Equal(played.FinalHash, replayed.FinalHash);
            Assert.Equal(ContractJson.Write(played.Result), ContractJson.Write(replayed.Result));
        }

        [Fact]
        public void AChangedInputIsCaughtAtTheTickItChanged()
        {
            var setup = Fixtures.Setup(Fixtures.Regular);
            var (_, rec) = PlayRecorded(setup);
            // Find the first tick with an intent in it and flip one byte of that intent.
            using var reader = new RecordingReader(new MemoryStream(rec));
            var headerEnd = (int)FindFirstIntentOffset(rec, out var tick);
            rec[headerEnd] ^= 0x10;
            var e = Assert.Throws<ReplayMismatchException>(() => MatchRunner.Replay(new MemoryStream(rec)));
            Assert.Equal(tick, e.Tick);
        }

        /// <summary>Byte offset of the first intent's MoveX in a recording, and the tick it belongs to.</summary>
        private static long FindFirstIntentOffset(byte[] rec, out int tick)
        {
            var ms = new MemoryStream(rec);
            var reader = new RecordingReader(ms);
            var br = new BinaryReader(ms);
            tick = 0;
            while (true)
            {
                var tag = br.ReadByte();
                if (tag != RecordingFormat.TickTag) throw new InvalidOperationException("no intents in the recording");
                var n = br.ReadUInt16();
                if (n > 0)
                {
                    br.ReadInt16(); // player index
                    return ms.Position;
                }
                var m = br.ReadByte();
                ms.Position += m * ScriptedEvent.ByteSize + 8;
                tick++;
            }
        }

        [Fact]
        public void SnapshotsRestoreExactly()
        {
            var setup = Fixtures.Setup(Fixtures.Regular);
            var sources = Sources(setup);
            var a = new Sim.Match(setup);
            var input = new TickInput();
            var inputs = new List<TickInput>();
            for (var t = 0; t < 20000; t++)
            {
                input = new TickInput();
                foreach (var s in sources) s.Produce(a, input);
                inputs.Add(input);
                a.Step(input);
            }
            var snap = new MemoryStream();
            using (var w = new BinaryWriter(snap, System.Text.Encoding.UTF8, true)) a.WriteSnapshot(w);

            // Play a second match up to the same point, wander it off, then restore the snapshot.
            var b = new Sim.Match(setup);
            foreach (var i in inputs) b.Step(i);
            for (var t = 0; t < 500; t++) b.Step(new TickInput());
            Assert.NotEqual(a.StateHash(), b.StateHash());
            snap.Position = 0;
            using (var r = new BinaryReader(snap)) b.ReadSnapshot(r);
            Assert.Equal(a.StateHash(), b.StateHash());

            // Both continue identically from there.
            for (var t = 0; t < 5000; t++)
            {
                var next = new TickInput();
                foreach (var s in sources) s.Produce(a, next);
                a.Step(next);
                b.Step(next);
            }
            Assert.Equal(a.StateHash(), b.StateHash());
        }

        [Fact]
        public void SkatersStayOnTheIceAndTheClockRunsByTheRules()
        {
            var setup = Fixtures.Setup(Fixtures.Regular);
            var sources = Sources(setup);
            var m = new Sim.Match(setup);
            var input = new TickInput();
            var maxOnIce = 0;
            while (!m.IsOver)
            {
                input.Clear();
                foreach (var s in sources) s.Produce(m, input);
                m.Step(input);
                foreach (var p in m.Players.Where(p => p.OnIce))
                    Assert.True(RinkGeometry.BoardDistance(p.Position) <= -p.Radius + 1e-9, $"{p.Id} is through the boards at tick {m.Tick}");
                foreach (var side in new[] { Side.Home, Side.Away })
                    maxOnIce = Math.Max(maxOnIce, m.OnIce(side).Count());
            }
            Assert.Equal(6, maxOnIce);
            var regulation = setup.Rules.Periods * setup.Rules.PeriodSeconds;
            var r = ResultBuilder.Build(m);
            var last = r.Events.Last();
            Assert.Equal("final", last.Type);
            if (!r.Overtime) Assert.Equal(regulation, (int)last.T);
            else Assert.True(last.T <= regulation + setup.Rules.Overtime.PeriodSeconds);
            Assert.Equal(new[] { 1, 2, 3 }, r.Events.Where(e => e.Type == "period-start").Select(e => e.Period).Take(3));
        }

        [Fact]
        public void ResultsAddUp()
        {
            foreach (var name in new[] { Fixtures.Regular, Fixtures.Playoff })
            {
                var setup = Fixtures.Setup(name);
                var r = MatchRunner.Play(setup, Sources(setup)).Result;
                Assert.NotEqual(r.HomeScore, r.AwayScore);
                Assert.Equal(r.HomeScore, r.Box.Home.Goals);
                var soBonus = r.Shootout && r.HomeScore > r.AwayScore ? 1 : 0;
                Assert.Equal(r.HomeScore - soBonus, r.Box.Goals.Count(g => g.TeamId == setup.Home.Id));
                Assert.Equal(r.Box.Home.Shots, r.Box.Rosters.Home.Sum(id => r.Box.Skaters.TryGetValue(id, out var s) ? s.Sog : 0));
                // Shots into an empty net (a goalie pulled late or for a delayed penalty) count for the team, not against him.
                Assert.InRange(r.Box.Home.Shots - r.Box.Goalies[setup.Away.StartingGoalie].Sa, 0, 6);
                Assert.Equal(36, r.Box.Skaters.Count);
                Assert.Equal(3, r.Box.Stars.Count);
                Assert.Equal("match-core", r.Producer.Name);
                Assert.Equal(CoreInfo.Version, r.Producer.Version);
                if (setup.Game.Playoff) Assert.False(r.Shootout);
                // Everyone in the lineup took a shift.
                Assert.All(r.Box.Skaters.Values, s => Assert.True(s.Toi > 0));
            }
        }

        [Fact]
        public void SuddenDeathOvertimeEndsOnTheGoal()
        {
            // Look for a seed whose game goes to overtime and check the last goal ends it.
            var setup = Fixtures.Setup(Fixtures.Playoff);
            for (uint k = 0; k < 40; k++)
            {
                setup.Seed = 1000 + k;
                var o = MatchRunner.Play(setup, Sources(setup));
                if (!o.Result.Overtime) continue;
                var goal = o.Result.Box.Goals.Last();
                Assert.True(goal.Period > setup.Rules.Periods);
                var final = o.Result.Events.Last();
                Assert.Equal(goal.Period, final.Period);
                Assert.Equal(goal.Time, final.Clock);
                return;
            }
            throw new Exception("no overtime game in 40 seeds");
        }
    }
}
