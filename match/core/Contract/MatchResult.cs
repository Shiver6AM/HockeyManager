// Mirrors match/contract/match.schema.json (the source of truth).
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace HockeyGM.Match.Contract
{
    /// <summary>A played game, sent back to the server; the box score has the same shape as a simmed game's.</summary>
    public sealed class MatchResult
    {
        public string Kind { get; set; } = "MatchResult";
        public int SchemaVersion { get; set; } = ContractInfo.SchemaVersion;
        public string MatchId { get; set; } = "";
        public uint Seed { get; set; }
        public Producer Producer { get; set; } = new Producer();
        public string Difficulty { get; set; } = "pro";
        public string? ControlledSide { get; set; }
        /// <summary>Everyone playing, on either side; null when <see cref="ControlledSide"/> says it all (nobody, or one person who switches).</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public List<Person>? People { get; set; }
        public int HomeScore { get; set; }
        public int AwayScore { get; set; }
        public bool Overtime { get; set; }
        public bool Shootout { get; set; }
        public BoxScore Box { get; set; } = new BoxScore();
        public List<PlayEvent> Events { get; set; } = new List<PlayEvent>();
    }

    public sealed class Producer
    {
        /// <summary>match-core | stat-sim</summary>
        public string Name { get; set; } = "match-core";
        public string Version { get; set; } = "";
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? InputHash { get; set; }
    }

    public sealed class BoxScore
    {
        public TeamGameLine Home { get; set; } = new TeamGameLine();
        public TeamGameLine Away { get; set; } = new TeamGameLine();
        public bool Overtime { get; set; }
        public bool Shootout { get; set; }
        public List<GoalEvent> Goals { get; set; } = new List<GoalEvent>();
        public List<PenaltyEvent> Penalties { get; set; } = new List<PenaltyEvent>();
        public List<InjuryEvent> Injuries { get; set; } = new List<InjuryEvent>();
        public Rosters Rosters { get; set; } = new Rosters();
        public Dictionary<string, SkaterGameLine> Skaters { get; set; } = new Dictionary<string, SkaterGameLine>();
        public Dictionary<string, GoalieGameLine> Goalies { get; set; } = new Dictionary<string, GoalieGameLine>();
        public string? Gwg { get; set; }
        public List<string> Stars { get; set; } = new List<string>();
    }

    public sealed class Rosters
    {
        public List<string> Home { get; set; } = new List<string>();
        public List<string> Away { get; set; } = new List<string>();
    }

    public sealed class TeamGameLine
    {
        public int Goals { get; set; }
        public int Shots { get; set; }
        public int Attempts { get; set; }
        public int Hits { get; set; }
        public int Blocks { get; set; }
        public int Pim { get; set; }
        public int PpGoals { get; set; }
        public int PpOpps { get; set; }
        public int Fow { get; set; }
        /// <summary>Goals in each regulation period.</summary>
        public List<int> PeriodGoals { get; set; } = new List<int>();
    }

    public sealed class SkaterGameLine
    {
        public int G { get; set; }
        public int A { get; set; }
        public int Pm { get; set; }
        public int Pim { get; set; }
        public int Sog { get; set; }
        public int Att { get; set; }
        public int Ppg { get; set; }
        public int Ppa { get; set; }
        public int Shg { get; set; }
        public int Hits { get; set; }
        public int Blk { get; set; }
        public int Fow { get; set; }
        public int Fol { get; set; }
        /// <summary>Seconds.</summary>
        public double Toi { get; set; }
    }

    public sealed class GoalieGameLine
    {
        public int Sa { get; set; }
        public int Ga { get; set; }
        public double Toi { get; set; }
        /// <summary>W | L | OTL | null</summary>
        public string? Decision { get; set; }
    }

    public sealed class GoalEvent
    {
        public int Period { get; set; }
        public double Time { get; set; }
        public string TeamId { get; set; } = "";
        public string Scorer { get; set; } = "";
        public List<string> Assists { get; set; } = new List<string>();
        /// <summary>EV | PP | SH | EN</summary>
        public string Strength { get; set; } = "EV";
    }

    public sealed class PenaltyEvent
    {
        public int Period { get; set; }
        public double Time { get; set; }
        public string TeamId { get; set; } = "";
        public string PlayerId { get; set; } = "";
        public int Minutes { get; set; }
        public string Infraction { get; set; } = "";
    }

    public sealed class InjuryEvent
    {
        public int Period { get; set; }
        public double Time { get; set; }
        public string TeamId { get; set; } = "";
        public string PlayerId { get; set; } = "";
        public string Type { get; set; } = "";
        public string Severity { get; set; } = "";
        public int Days { get; set; }
    }

    /// <summary>One play in the event log, in the same shape as the web app's simcast plays.</summary>
    public sealed class PlayEvent
    {
        /// <summary>Seconds since the opening faceoff.</summary>
        public double T { get; set; }
        public int Period { get; set; }
        /// <summary>Seconds into the period.</summary>
        public double Clock { get; set; }
        public string Type { get; set; } = "";
        /// <summary>home | away | null</summary>
        public string? Side { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? Player { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? Other { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public List<string>? Assists { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? Strength { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public bool? Rebound { get; set; }
        /// <summary>Feet from centre ice toward the far goal.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public double? X { get; set; }
        /// <summary>Feet from centre ice across the rink.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public double? Y { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? Text { get; set; }
        public int HomeScore { get; set; }
        public int AwayScore { get; set; }
        public int HomeShots { get; set; }
        public int AwayShots { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public PenaltyBox? Box { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? Pulled { get; set; }
    }

    /// <summary>Penalty time left (seconds) for each player in the box.</summary>
    public sealed class PenaltyBox
    {
        public List<double> Home { get; set; } = new List<double>();
        public List<double> Away { get; set; } = new List<double>();
    }
}
