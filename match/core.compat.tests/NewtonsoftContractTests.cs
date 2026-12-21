using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HockeyGM.Match.Contract;
using HockeyGM.Match.Recording;
using HockeyGM.Match.Scripted;
using HockeyGM.Match.Sim;
using Newtonsoft.Json.Linq;
using Xunit;

namespace HockeyGM.Match.CompatTests
{
    /// <summary>
    /// Unity reads and writes the contract with Newtonsoft. The fixtures were written by the
    /// server, and System.Text.Json round-trips them exactly (core.tests); this path must too.
    /// </summary>
    public class NewtonsoftContractTests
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

        public static IEnumerable<object[]> Files(string pattern) =>
            Directory.GetFiles(FixtureDir, pattern).OrderBy(f => f, StringComparer.Ordinal).Select(f => new object[] { Path.GetFileName(f) });

        public static IEnumerable<object[]> Setups() => Files("*.setup.json");
        public static IEnumerable<object[]> Results() => Files("*.result.json");

        private static void AssertSameJson(string expected, string actual)
        {
            var a = JToken.Parse(expected);
            var b = JToken.Parse(actual);
            Assert.True(JToken.DeepEquals(a, b), "JSON differs after a Newtonsoft round trip: " + FirstDifference(a, b));
        }

        /// <summary>The path of the first place two JSON trees differ, with both values.</summary>
        private static string FirstDifference(JToken a, JToken b)
        {
            if (a.Type == JTokenType.Object && b.Type == JTokenType.Object)
            {
                var ao = (JObject)a;
                var bo = (JObject)b;
                foreach (var p in ao.Properties())
                {
                    if (!bo.TryGetValue(p.Name, out var bv)) return $"{p.Path}: missing after round trip";
                    if (!JToken.DeepEquals(p.Value, bv)) return FirstDifference(p.Value, bv);
                }
                foreach (var p in bo.Properties()) if (!ao.ContainsKey(p.Name)) return $"{p.Path}: added by round trip";
            }
            if (a.Type == JTokenType.Array && b.Type == JTokenType.Array)
            {
                var aa = (JArray)a;
                var ba = (JArray)b;
                if (aa.Count != ba.Count) return $"{a.Path}: {aa.Count} items vs {ba.Count}";
                for (var i = 0; i < aa.Count; i++) if (!JToken.DeepEquals(aa[i], ba[i])) return FirstDifference(aa[i], ba[i]);
            }
            return $"{a.Path}: {a.ToString(Newtonsoft.Json.Formatting.None)} vs {b.ToString(Newtonsoft.Json.Formatting.None)}";
        }

        [Theory]
        [MemberData(nameof(Setups))]
        public void SetupRoundTrips(string file)
        {
            var json = File.ReadAllText(Path.Combine(FixtureDir, file));
            AssertSameJson(json, ContractJson.Write(ContractJson.ReadSetup(json)));
        }

        [Theory]
        [MemberData(nameof(Results))]
        public void ResultRoundTrips(string file)
        {
            var json = File.ReadAllText(Path.Combine(FixtureDir, file));
            AssertSameJson(json, ContractJson.Write(ContractJson.ReadResult(json)));
        }

        [Fact]
        public void UnknownFieldsAreRejected()
        {
            var json = File.ReadAllText(Path.Combine(FixtureDir, "game-243.setup.json"));
            var o = JObject.Parse(json);
            o["surprise"] = 1;
            Assert.ThrowsAny<Exception>(() => ContractJson.ReadSetup(o.ToString()));
        }

        [Fact]
        public void AMatchCoreResultReadsBack()
        {
            var setup = ContractJson.ReadSetup(File.ReadAllText(Path.Combine(FixtureDir, "game-243.setup.json")));
            var o = MatchRunner.Play(setup, new IInputSource[] { new WanderBot(setup.Seed), new PlaceholderDirector(setup.Seed) });
            var json = ContractJson.Write(o.Result);
            AssertSameJson(json, ContractJson.Write(ContractJson.ReadResult(json)));
            Assert.DoesNotContain("\"IsGoalie\"", json);
        }
    }
}
