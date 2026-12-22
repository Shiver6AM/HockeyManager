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
    }
}
