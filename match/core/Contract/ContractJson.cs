using System;
#if UNITY_5_3_OR_NEWER || HGM_NEWTONSOFT
using System.Reflection;
using Newtonsoft.Json;
using Newtonsoft.Json.Serialization;
#else
using System.Text.Json;
using System.Text.Json.Serialization;
#endif

namespace HockeyGM.Match.Contract
{
    public static class ContractInfo
    {
        /// <summary>The contract version this build reads and writes (schemaVersion in both documents).</summary>
        public const int SchemaVersion = 1;
    }

    /// <summary>
    /// Reading and writing the contract's JSON. Unknown fields are an error, so a contract change
    /// can't be dropped silently. Under dotnet this is System.Text.Json; inside Unity, which doesn't
    /// ship it, the same rules run on Newtonsoft (match/core.compat.tests checks they agree).
    /// </summary>
    public static class ContractJson
    {
#if UNITY_5_3_OR_NEWER || HGM_NEWTONSOFT
        private sealed class Resolver : DefaultContractResolver
        {
            public Resolver()
            {
                // camelCase names like System.Text.Json; dictionary keys (player ids) stay as they are.
                NamingStrategy = new CamelCaseNamingStrategy { ProcessDictionaryKeys = false, OverrideSpecifiedNames = true };
            }

            protected override JsonProperty CreateProperty(MemberInfo member, MemberSerialization memberSerialization)
            {
                var p = base.CreateProperty(member, memberSerialization);
                var ignore = member.GetCustomAttribute<System.Text.Json.Serialization.JsonIgnoreAttribute>();
                if (ignore != null)
                {
                    if (ignore.Condition == System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull) p.NullValueHandling = NullValueHandling.Ignore;
                    else p.Ignored = true;
                }
                return p;
            }
        }

        /// <summary>Whole numbers without ".0", as System.Text.Json writes them.</summary>
        private sealed class DoubleConverter : JsonConverter
        {
            public override bool CanConvert(Type t) => t == typeof(double) || t == typeof(double?);
            public override bool CanRead => false;
            public override object ReadJson(JsonReader reader, Type t, object? existing, JsonSerializer serializer) => throw new NotSupportedException();

            public override void WriteJson(JsonWriter writer, object? value, JsonSerializer serializer)
            {
                if (value == null)
                {
                    writer.WriteNull();
                    return;
                }
                var d = (double)value;
                if (Math.Abs(d) < 1e15 && d == Math.Floor(d) && !(d == 0 && double.IsNegative(d))) writer.WriteValue((long)d);
                else writer.WriteValue(d);
            }
        }

        public static readonly JsonSerializerSettings Options = new JsonSerializerSettings
        {
            ContractResolver = new Resolver(),
            Converters = { new DoubleConverter() },
            MissingMemberHandling = MissingMemberHandling.Error,
            NullValueHandling = NullValueHandling.Include,
            Formatting = Formatting.Indented,
        };

        public static string Write(MatchSetup setup) => JsonConvert.SerializeObject(setup, Options);

        public static string Write(MatchResult result) => JsonConvert.SerializeObject(result, Options);

        /// <summary>Any piece of the contract, on one line.</summary>
        internal static string WriteAny(object piece) => JsonConvert.SerializeObject(piece, Formatting.None, Options);

        internal static T Read<T>(string json) where T : class =>
            JsonConvert.DeserializeObject<T>(json, Options) ?? throw new FormatException($"Empty {typeof(T).Name}");
#else
        public static readonly JsonSerializerOptions Options = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
            WriteIndented = true,
        };

        public static string Write(MatchSetup setup) => JsonSerializer.Serialize(setup, Options);

        public static string Write(MatchResult result) => JsonSerializer.Serialize(result, Options);

        private static readonly JsonSerializerOptions Tight = new JsonSerializerOptions(Options) { WriteIndented = false, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

        /// <summary>Any piece of the contract, on one line.</summary>
        internal static string WriteAny(object piece) => JsonSerializer.Serialize(piece, piece.GetType(), Tight);

        internal static T Read<T>(string json) where T : class =>
            JsonSerializer.Deserialize<T>(json, Options) ?? throw new FormatException($"Empty {typeof(T).Name}");
#endif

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

        /// <summary>A team's design on its own, for saving and sharing.</summary>
        public static string Write(TeamDesign design) => WriteAny(design);

        public static TeamDesign ReadDesign(string json) => Read<TeamDesign>(json);

        private static void CheckHeader(string kind, int version, string expected)
        {
            if (kind != expected) throw new FormatException($"Expected a {expected}, got {kind}");
            if (version != ContractInfo.SchemaVersion)
                throw new FormatException($"{expected} schemaVersion {version}; this build reads {ContractInfo.SchemaVersion}");
        }
    }
}
