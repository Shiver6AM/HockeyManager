using System.IO;
using System.Linq;
using HockeyGM.Season;
using NUnit.Framework;
using UnityEngine;

namespace HockeyGM.Game.Tests
{
    /// <summary>
    /// The season engine (season/core) inside Unity, which compiles and runs C# with a runtime of its own: the same answers
    /// and the same documents as under dotnet (season/core.tests) and in the TypeScript engine.
    /// </summary>
    public sealed class SeasonTests
    {
        private static string Fixture(string name) => Path.Combine(Application.dataPath, "../../../season/fixtures", name);

        [Test]
        public void ArithmeticAgreesWithTheWebsitesEngine()
        {
            var wrong = Reference.Check(File.ReadAllText(Fixture("reference.txt")), out var checks);
            Assert.That(wrong, Is.Empty, $"{wrong.Count} of {checks} differ, first: {wrong.FirstOrDefault()}");
            Assert.That(checks, Is.GreaterThan(5000));
        }

        [TestCase("everything.json")]
        [TestCase("bare.json")]
        [TestCase("league.json.gz")]
        public void ALeagueComesBackUnchanged(string name)
        {
            var json = LeagueFile.Unpack(File.ReadAllBytes(Fixture(name))).TrimEnd('\n', '\r');
            var league = LeagueFile.Parse(json, out var notes);
            Assert.That(notes, Is.Empty);
            Assert.That(LeagueFile.ToJson(league) == json, Is.True);
            Assert.That(LeagueFile.ToJson(LeagueFile.Load(LeagueFile.Save(league))) == json, Is.True);
        }

        [Test]
        public void ASeasonPlaysOutAsOnTheWebsite()
        {
            var wanted = File.ReadAllText(Fixture("season.txt")).Replace("\r", "").TrimEnd('\n').Split('\n');
            var i = 0;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            foreach (var (name, text) in ReferenceSeason.Play(LeagueFile.Load(File.ReadAllBytes(Fixture("start.json.gz")))))
                Assert.That($"{name}\t{Rng.HashString(text)}", Is.EqualTo(wanted[i++]));
            Assert.That(i, Is.EqualTo(wanted.Length));
            Debug.Log($"A season's games in {clock.Elapsed.TotalSeconds:0.0} s");
        }

        [Test]
        public void AYearWithManagersPlaysOutAsOnTheWebsite()
        {
            var wanted = File.ReadAllText(Fixture("years.txt")).Replace("\r", "").TrimEnd('\n').Split('\n');
            var i = 0;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            foreach (var (name, text) in ReferenceYears.Play(ReferenceYears.Fixture))
                Assert.That($"{name}\t{Rng.HashString(text)}", Is.EqualTo(wanted[i++]));
            Assert.That(i, Is.EqualTo(wanted.Length));
            Debug.Log($"A year of a league in {clock.Elapsed.TotalSeconds:0.0} s");
        }
    }
}
