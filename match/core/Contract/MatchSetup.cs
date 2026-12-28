// Mirrors match/contract/match.schema.json (the source of truth). Keep the two in step:
// the round-trip tests in core.tests fail when a field is missing here.
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace HockeyGM.Match.Contract
{
    /// <summary>Everything the match needs to play one game; sent by the server.</summary>
    public sealed class MatchSetup
    {
        public string Kind { get; set; } = "MatchSetup";
        public int SchemaVersion { get; set; } = ContractInfo.SchemaVersion;
        public string MatchId { get; set; } = "";
        public uint Seed { get; set; }
        public LeagueInfo League { get; set; } = new LeagueInfo();
        public GameInfo Game { get; set; } = new GameInfo();
        public Rules Rules { get; set; } = new Rules();
        /// <summary>rookie | pro | allstar | superstar</summary>
        public string Difficulty { get; set; } = "pro";
        /// <summary>home | away, or null for AI against AI (and with people on both sides).</summary>
        public string? ControlledSide { get; set; }
        /// <summary>Everyone playing, on either side; null when <see cref="ControlledSide"/> says it all (nobody, or one person who switches).</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public List<Person>? People { get; set; }
        public TeamSetup Home { get; set; } = new TeamSetup();
        public TeamSetup Away { get; set; } = new TeamSetup();
        /// <summary>Men with something to settle from another night; null for nobody.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public List<BadBlood>? BadBlood { get; set; }
        /// <summary>Take the game up from here; null for the opening faceoff.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public GameStart? Start { get; set; }
    }

    /// <summary>One man has it in for another: at the first whistle with both of them out there, he goes over and asks.</summary>
    public sealed class BadBlood
    {
        public string By { get; set; } = "";
        public string On { get; set; } = "";
    }

    /// <summary>Where a game that is under way already is taken up: a simmed game somebody wants to see the rest of.</summary>
    public sealed class GameStart
    {
        public int Period { get; set; } = 1;
        /// <summary>Seconds into the period.</summary>
        public int Clock { get; set; }
        /// <summary>The box score so far, without decisions, stars or a winning goal.</summary>
        public BoxScore Box { get; set; } = new BoxScore();
        public SideStart Home { get; set; } = new SideStart();
        public SideStart Away { get; set; } = new SideStart();
        public List<PlayEvent> Events { get; set; } = new List<PlayEvent>();
    }

    public sealed class SideStart
    {
        /// <summary>Who is in the box, in the order they're served.</summary>
        public List<ServedPenalty> Penalties { get; set; } = new List<ServedPenalty>();
        /// <summary>Dressed players who are hurt and can't go on.</summary>
        public List<string> Out { get; set; } = new List<string>();
    }

    public sealed class ServedPenalty
    {
        public string PlayerId { get; set; } = "";
        public int Minutes { get; set; }
        /// <summary>Seconds left of it.</summary>
        public int Left { get; set; }
    }

    /// <summary>Somebody playing the game.</summary>
    public sealed class Person
    {
        /// <summary>home | away</summary>
        public string Side { get; set; } = "home";
        public string Name { get; set; } = "";
        /// <summary>LW | C | RW | LD | RD if he keeps one position all game; null if he switches.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? Position { get; set; }
        /// <summary>The one player he is all game, from his first shift to his last (a pro career). The AI plays while that man is on the bench.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? PlayerId { get; set; }
    }

    public sealed class LeagueInfo
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public int Season { get; set; }
        public int Day { get; set; }
    }

    public sealed class GameInfo
    {
        public int Id { get; set; }
        public bool Playoff { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? SeriesId { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public int? GameNumber { get; set; }
        /// <summary>"small" for a farm team's building.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? Venue { get; set; }
    }

    public sealed class Rules
    {
        public int Periods { get; set; } = 3;
        public int PeriodSeconds { get; set; } = 1200;
        public OvertimeRules Overtime { get; set; } = new OvertimeRules();
        public bool Shootout { get; set; }
        public Sliders Sliders { get; set; } = new Sliders();
    }

    public sealed class OvertimeRules
    {
        /// <summary>Skaters a side at even strength: 3 in the regular season, 5 in the playoffs.</summary>
        public int Skaters { get; set; }
        public int PeriodSeconds { get; set; }
        /// <summary>Overtime periods before a shootout; null = sudden death until a goal.</summary>
        public int? MaxPeriods { get; set; }
    }

    /// <summary>The commissioner's game-play sliders (1 = normal).</summary>
    public sealed class Sliders
    {
        public double InjuryRate { get; set; } = 1;
        public double InjuryLength { get; set; } = 1;
        public double Scoring { get; set; } = 1;
        public double Penalties { get; set; } = 1;
        public double Fights { get; set; } = 1;
        public double HomeIce { get; set; } = 1;
        public double Randomness { get; set; } = 1;
        /// <summary>How much sticks, arms and legs that meet do to each other, 0 (they pass through) to 2; null is 1.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public double? Contact { get; set; }
        /// <summary>The rest of the physics, the league's times the player's own, each 1 when it's left out: how hard body checks land (0 to 2),</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public double? Hitting { get; set; }
        /// <summary>how fast everybody skates (0.5 to 2),</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public double? Skating { get; set; }
        /// <summary>how hard shots leave the stick (0.5 to 2),</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public double? ShotPower { get; set; }
        /// <summary>how lively the boards and glass are (0 to 2),</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public double? Bounce { get; set; }
        /// <summary>and how far a loose puck slides (0.25 to 2: at 2 the ice has half the friction).</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public double? Glide { get; set; }
        /// <summary>How easily a net comes off its pegs (0, never, to 3),</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public double? Nets { get; set; }
        /// <summary>how much of a shot's way a man in front of it takes up (0 to 2),</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public double? Blocking { get; set; }
        /// <summary>how well a team scores with more men on the ice (0 to 2),</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public double? PowerPlay { get; set; }
        /// <summary>how much faceoff ratings decide a draw (0, not at all, to 3),</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public double? Faceoffs { get; set; }
        /// <summary>and how fast players tire (0, never, to 2).</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public double? Fatigue { get; set; }
        /// <summary>The player's own difficulty, on top of the level: how soon the computer's team against him reacts and thinks (0.5 to 2),</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public double? Opponents { get; set; }
        /// <summary>how well its goalie reads the play (0.5 to 2),</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public double? OpponentGoalie { get; set; }
        /// <summary>how soon his own computer teammates react and think, his goalie with them (0.5 to 2),</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public double? Teammates { get; set; }
        /// <summary>and how much his shots and hits are steered at what he aims at (0, not at all, to 2).</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public double? AimHelp { get; set; }
    }

    public sealed class TeamSetup
    {
        public string Id { get; set; } = "";
        public string City { get; set; } = "";
        public string Name { get; set; } = "";
        public string Abbr { get; set; } = "";
        /// <summary>Primary and secondary colour, as #rrggbb.</summary>
        public List<string> Colors { get; set; } = new List<string>();
        /// <summary>Its logo and uniforms, if it has made its own.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public TeamDesign? Design { get; set; }
        /// <summary>Its season so far; null when it isn't in one.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public TeamRecord? Record { get; set; }
        public Tactics Tactics { get; set; } = new Tactics();
        public LinesSetup Lines { get; set; } = new LinesSetup();
        public string StartingGoalie { get; set; } = "";
        public bool BackToBack { get; set; }
        public List<PlayerSetup> Players { get; set; } = new List<PlayerSetup>();
    }

    /// <summary>Won, lost, and lost in overtime or a shootout.</summary>
    public sealed class TeamRecord
    {
        public double W { get; set; }
        public double L { get; set; }
        public double Otl { get; set; }
    }

    /// <summary>A player's season so far: a skater's goals and assists, or what a goalie has done.</summary>
    public sealed class SeasonLine
    {
        public double Gp { get; set; }
        public double G { get; set; }
        public double A { get; set; }
        public double W { get; set; }
        public double L { get; set; }
        public double Otl { get; set; }
        /// <summary>Shutouts; shots faced and the goals on them; seconds in goal.</summary>
        public double So { get; set; }
        public double Sa { get; set; }
        public double Ga { get; set; }
        public double Toi { get; set; }
    }

    public sealed class Tactics
    {
        /// <summary>aggressive | balanced | trap</summary>
        public string Forecheck { get; set; } = "balanced";
        /// <summary>cycle | crash | perimeter | rush</summary>
        public string Offense { get; set; } = "cycle";
        /// <summary>umbrella | 1-3-1 | overload</summary>
        public string Pp { get; set; } = "umbrella";
        /// <summary>box | diamond | aggressive</summary>
        public string Pk { get; set; } = "box";
        /// <summary>balanced | top-heavy | top6 | top9 | roll4</summary>
        public string FUsage { get; set; } = "balanced";
        /// <summary>balanced | top2 | top4 | roll3</summary>
        public string DUsage { get; set; } = "balanced";
    }

    public sealed class LinesSetup
    {
        /// <summary>Forward lines: [LW, C, RW].</summary>
        public List<List<string>> Forwards { get; set; } = new List<List<string>>();
        public List<List<string>> Defense { get; set; } = new List<List<string>>();
        /// <summary>[starter, backup] as the coach has them.</summary>
        public List<string> Goalies { get; set; } = new List<string>();
        /// <summary>Power-play units, 5 skaters in the formation's slot order.</summary>
        public List<List<string>> Pp { get; set; } = new List<List<string>>();
        /// <summary>Penalty-kill units: [F, F, D, D].</summary>
        public List<List<string>> Pk { get; set; } = new List<List<string>>();
        /// <summary>4-on-4 units: [F, F, D, D].</summary>
        public List<List<string>> FourOnFour { get; set; } = new List<List<string>>();
        /// <summary>3-on-3 units: [F, F, D].</summary>
        public List<List<string>> ThreeOnThree { get; set; } = new List<List<string>>();
        /// <summary>4-on-3 power play: [half wall, flank, bumper, point].</summary>
        public List<string> Pp4 { get; set; } = new List<string>();
        /// <summary>3-man penalty kill: [F, D, D].</summary>
        public List<string> Pk3 { get; set; } = new List<string>();
        public List<string> ExtraAttacker { get; set; } = new List<string>();
        public List<string> Shootout { get; set; } = new List<string>();
    }

    public sealed class PlayerSetup
    {
        public string Id { get; set; } = "";
        public string FirstName { get; set; } = "";
        public string LastName { get; set; } = "";
        /// <summary>Jersey number; null until HockeyManager assigns them.</summary>
        public int? Number { get; set; }
        /// <summary>C | LW | RW | D | G</summary>
        public string Pos { get; set; } = "C";
        public List<string> AltPos { get; set; } = new List<string>();
        /// <summary>Skaters: blade side. Goalies: catching (glove) hand.</summary>
        public string Shoots { get; set; } = "L";
        public int Age { get; set; }
        public double HeightIn { get; set; }
        public double WeightLb { get; set; }
        public string Archetype { get; set; } = "";
        public double Overall { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public SkaterRatings? Skater { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public GoalieRatings? Goalie { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public Dictionary<string, double>? RoleSkills { get; set; }
        /// <summary>What he looks like, if somebody chose it (Design.Look reads it). Without it his looks follow from his id.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? Look { get; set; }
        /// <summary>A pro career's skills (Sim.SkillSet.Names), with how much of each he has. An empty list still says he's the man somebody's career is about.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public Dictionary<string, double>? Skills { get; set; }
        /// <summary>What he has done this season, to show before a game. Null before his first, and when nobody keeps it.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public SeasonLine? Season { get; set; }
        /// <summary>Badges by id, tier 1-4.</summary>
        public Dictionary<string, int> Traits { get; set; } = new Dictionary<string, int>();
        public HiddenValues Hidden { get; set; } = new HiddenValues();

        [JsonIgnore]
        public bool IsGoalie => Pos == "G";
    }

    /// <summary>Values the game uses but must never show.</summary>
    public sealed class HiddenValues
    {
        public double Consistency { get; set; }
        public double InjuryProneness { get; set; }
    }

    public sealed class SkaterRatings
    {
        public double Skating { get; set; }
        public double Shooting { get; set; }
        public double Passing { get; set; }
        public double Handling { get; set; }
        public double OffIQ { get; set; }
        public double DefIQ { get; set; }
        public double Checking { get; set; }
        public double Faceoffs { get; set; }
        public double Discipline { get; set; }
        public double Endurance { get; set; }
    }

    public sealed class GoalieRatings
    {
        public double Reflexes { get; set; }
        public double Positioning { get; set; }
        public double Rebounds { get; set; }
        public double Mental { get; set; }
    }
}
