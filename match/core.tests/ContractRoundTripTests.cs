using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using HockeyGM.Match.Contract;
using Xunit;

namespace HockeyGM.Match.Tests
{
    /// <summary>
    /// The fixtures in match/fixtures are written by tools/export-match.ts. Reading each into the
    /// C# classes and writing it back must give the same JSON: a field the classes miss, rename
    /// or mistype fails here.
    /// </summary>
    public class ContractRoundTripTests
    {
        private static string FixtureDir
        {
            get
            {
                var dir = new DirectoryInfo(AppContext.BaseDirectory);
                while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "fixtures"))) dir = dir.Parent;
                return dir == null ? throw new DirectoryNotFoundException("match/fixtures") : Path.Combine(dir.FullName, "fixtures");
            }
        }

        public static IEnumerable<object[]> Setups() =>
            Directory.GetFiles(FixtureDir, "*.setup.json").OrderBy(f => f).Select(f => new object[] { Path.GetFileName(f) });

        public static IEnumerable<object[]> Results() =>
            Directory.GetFiles(FixtureDir, "*.result.json").OrderBy(f => f).Select(f => new object[] { Path.GetFileName(f) });

        [Fact]
        public void ThereAreFixtures()
        {
            Assert.NotEmpty(Setups());
            Assert.NotEmpty(Results());
        }

        [Theory]
        [MemberData(nameof(Setups))]
        public void SetupRoundTrips(string file)
        {
            var json = File.ReadAllText(Path.Combine(FixtureDir, file));
            var setup = ContractJson.ReadSetup(json);
            AssertSameJson(json, ContractJson.Write(setup));
            Assert.Contains(setup.Home.Players, p => p.Id == setup.Home.StartingGoalie && p.IsGoalie);
        }

        [Theory]
        [MemberData(nameof(Results))]
        public void ResultRoundTrips(string file)
        {
            var json = File.ReadAllText(Path.Combine(FixtureDir, file));
            var result = ContractJson.ReadResult(json);
            AssertSameJson(json, ContractJson.Write(result));
            Assert.Equal(result.HomeScore, result.Box.Home.Goals);
        }

        [Fact]
        public void UnknownFieldsAreRejected()
        {
            var json = File.ReadAllText(Directory.GetFiles(FixtureDir, "*.setup.json").First());
            var node = JsonNode.Parse(json)!.AsObject();
            node["somethingNew"] = 1;
            Assert.ThrowsAny<JsonException>(() => ContractJson.ReadSetup(node.ToJsonString()));
        }

        [Fact]
        public void WrongKindOrVersionIsRejected()
        {
            var setupJson = File.ReadAllText(Directory.GetFiles(FixtureDir, "*.setup.json").First());
            var resultJson = File.ReadAllText(Directory.GetFiles(FixtureDir, "*.result.json").First());

            var mislabelled = JsonNode.Parse(resultJson)!.AsObject();
            mislabelled["kind"] = "MatchSetup";
            Assert.Throws<FormatException>(() => ContractJson.ReadResult(mislabelled.ToJsonString()));

            var newer = JsonNode.Parse(setupJson)!.AsObject();
            newer["schemaVersion"] = 2;
            Assert.Throws<FormatException>(() => ContractJson.ReadSetup(newer.ToJsonString()));
        }

        private static void AssertSameJson(string expected, string actual)
        {
            var diff = FirstDifference(JsonNode.Parse(expected), JsonNode.Parse(actual), "$");
            Assert.True(diff == null, diff);
        }

        /// <summary>Where two JSON values differ (numbers compared by value), or null if they don't.</summary>
        private static string? FirstDifference(JsonNode? a, JsonNode? b, string path)
        {
            if (a == null || b == null) return a == null && b == null ? null : $"{path}: {a?.ToJsonString() ?? "null"} vs {b?.ToJsonString() ?? "null"}";
            switch (a)
            {
                case JsonObject oa:
                    if (!(b is JsonObject ob)) return $"{path}: object vs {b.ToJsonString()}";
                    foreach (var kv in oa)
                    {
                        if (!ob.ContainsKey(kv.Key)) return $"{path}.{kv.Key}: missing after the round trip";
                        var d = FirstDifference(kv.Value, ob[kv.Key], $"{path}.{kv.Key}");
                        if (d != null) return d;
                    }
                    foreach (var kv in ob)
                        if (!oa.ContainsKey(kv.Key)) return $"{path}.{kv.Key}: added by the round trip";
                    return null;
                case JsonArray aa:
                    if (!(b is JsonArray ab)) return $"{path}: array vs {b.ToJsonString()}";
                    if (aa.Count != ab.Count) return $"{path}: {aa.Count} items vs {ab.Count}";
                    for (var i = 0; i < aa.Count; i++)
                    {
                        var d = FirstDifference(aa[i], ab[i], $"{path}[{i}]");
                        if (d != null) return d;
                    }
                    return null;
                default:
                    var va = a.AsValue();
                    var vb = b.AsValue();
                    if (va.TryGetValue<double>(out var na) && vb.TryGetValue<double>(out var nb))
                        return na == nb ? null : $"{path}: {na} vs {nb}";
                    return a.ToJsonString() == b.ToJsonString() ? null : $"{path}: {a.ToJsonString()} vs {b.ToJsonString()}";
            }
        }
    }
}
