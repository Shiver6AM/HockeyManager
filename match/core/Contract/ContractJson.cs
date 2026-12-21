using System;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace HockeyGM.Match.Contract
{
    public static class ContractInfo
    {
        /// <summary>The contract version this build reads and writes (schemaVersion in both documents).</summary>
        public const int SchemaVersion = 1;
    }

    /// <summary>Reading and writing the contract's JSON. Unknown fields are an error, so a contract change can't be dropped silently.</summary>
    public static class ContractJson
    {
        public static readonly JsonSerializerOptions Options = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
            WriteIndented = true,
        };

        public static MatchSetup ReadSetup(string json)
        {
            var doc = Read<MatchSetup>(json);
            CheckHeader(doc.Kind, doc.SchemaVersion, "MatchSetup");
            return doc;
        }

        public static MatchResult ReadResult(string json)
        {
            var doc = Read<MatchResult>(json);
            CheckHeader(doc.Kind, doc.SchemaVersion, "MatchResult");
            return doc;
        }

        public static string Write(MatchSetup setup) => JsonSerializer.Serialize(setup, Options);

        public static string Write(MatchResult result) => JsonSerializer.Serialize(result, Options);

        private static T Read<T>(string json) where T : class =>
            JsonSerializer.Deserialize<T>(json, Options) ?? throw new FormatException($"Empty {typeof(T).Name}");

        private static void CheckHeader(string kind, int version, string expected)
        {
            if (kind != expected) throw new FormatException($"Expected a {expected}, got {kind}");
            if (version != ContractInfo.SchemaVersion)
                throw new FormatException($"{expected} schemaVersion {version}; this build reads {ContractInfo.SchemaVersion}");
        }
    }
}
