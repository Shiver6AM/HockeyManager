/* Generated from match/contract/match.schema.json by `npm run contract:types`. Do not edit by hand. */

/**
 * The two documents HockeyManager and the playable match exchange. MatchSetup goes from the server to the game; MatchResult comes back. This file is the source of truth: the TypeScript types are generated from it (npm run contract:types) and the C# classes in match/core/Contract mirror it.
 */
export type MatchContract = MatchSetup | MatchResult;
/**
 * Unsigned 32-bit seed.
 */
export type Seed = number;
export type Difficulty = 'rookie' | 'pro' | 'allstar' | 'superstar';
export type Side = 'home' | 'away';
/**
 * Everyone playing, on either side. Left out when controlledSide says it all: nobody, or one person who switches between skaters.
 */
export type People = Person[];
export type Color = string;
export type Unit = string[];
export type Position = 'C' | 'LW' | 'RW' | 'D' | 'G';
/**
 * #rrggbb, or a place in the palette (0 to 7).
 */
export type DesignColor = string;
export type Strength = 'EV' | 'PP' | 'SH' | 'EN';
export type InjurySeverity = 'day-to-day' | 'short-term' | 'medium-term' | 'long-term' | 'season-ending';

export interface MatchSetup {
  kind: 'MatchSetup';
  schemaVersion: 1;
  /**
   * Unique id for this match: league id, season and game id.
   */
  matchId: string;
  seed: Seed;
  league: {
    id: string;
    name: string;
    season: number;
    day: number;
  };
  game: {
    id: number;
    playoff: boolean;
    seriesId?: string;
    gameNumber?: number;
    /**
     * The building: a big league's, or the small one a farm team plays in. Without it, a big one.
     */
    venue?: 'arena' | 'small';
  };
  rules: Rules;
  difficulty: Difficulty;
  /**
   * The side a person controls; null for an AI-vs-AI game, and with people on both sides.
   */
  controlledSide: Side | null;
  people?: People;
  home: TeamSetup;
  away: TeamSetup;
  /**
   * Men with something to settle from another night. Left out when nobody has.
   */
  badBlood?: BadBlood[];
  start?: GameStart;
}
export interface Rules {
  periods: number;
  periodSeconds: number;
  overtime: {
    /**
     * Skaters a side at even strength: 3 in the regular season, 5 in the playoffs.
     */
    skaters: number;
    periodSeconds: number;
    /**
     * Overtime periods before a shootout; null means sudden death until someone scores.
     */
    maxPeriods: number | null;
  };
  /**
   * A tie after overtime goes to a shootout.
   */
  shootout: boolean;
  /**
   * The commissioner's game-play sliders (1 = normal).
   */
  sliders: {
    injuryRate: number;
    injuryLength: number;
    scoring: number;
    penalties: number;
    fights: number;
    homeIce: number;
    randomness: number;
    /**
     * How much sticks, arms and legs that meet do to each other: 0 lets them pass through. Left out, 1. The league's setting times the player's own.
     */
    contact?: number;
    /**
     * How hard body checks land. Left out, 1. The league's setting times the player's own.
     */
    hitting?: number;
    /**
     * How fast everybody skates. Left out, 1. The league's setting times the player's own.
     */
    skating?: number;
    /**
     * How hard shots leave the stick. Left out, 1. The league's setting times the player's own.
     */
    shotPower?: number;
    /**
     * How lively the boards and glass are. Left out, 1. The league's setting times the player's own.
     */
    bounce?: number;
    /**
     * How far a loose puck slides: 2 is half the friction. Left out, 1. The league's setting times the player's own.
     */
    glide?: number;
    /**
     * On top of the difficulty: how soon the computer's team against a person reacts and thinks. Left out, 1. The player's own setting; leagues don't send it.
     */
    opponents?: number;
    /**
     * On top of the difficulty: how well the goalie of the computer's team against a person reads the play. Left out, 1. The player's own setting; leagues don't send it.
     */
    opponentGoalie?: number;
    /**
     * How soon a person's computer teammates react and think, his goalie with them. Left out, 1. The player's own setting; leagues don't send it.
     */
    teammates?: number;
    /**
     * How much a person's shots and hits are steered at what he aims at: 0 is not at all. Left out, 1. The player's own setting; leagues don't send it.
     */
    aimHelp?: number;
    /**
     * How easily a net comes off its pegs: 0 is never. Left out, 1. The league's setting times the player's own.
     */
    nets?: number;
    /**
     * How much of a shot's way a man in front of it takes up. Left out, 1.
     */
    blocking?: number;
    /**
     * How well a team scores with more men on the ice. Left out, 1.
     */
    powerPlay?: number;
    /**
     * How much faceoff ratings decide a draw: 0 is not at all. Left out, 1.
     */
    faceoffs?: number;
    /**
     * How fast players tire: 0 is never. Left out, 1.
     */
    fatigue?: number;
  };
}
export interface Person {
  side: Side;
  name: string;
  /**
   * The position he keeps all game, whichever line is on; left out if he switches between skaters.
   */
  position?: 'LW' | 'C' | 'RW' | 'LD' | 'RD';
  /**
   * The one player he is all game, on the ice and on the bench (a pro career).
   */
  playerId?: string;
}
export interface TeamSetup {
  record?: TeamRecord;
  id: string;
  city: string;
  name: string;
  abbr: string;
  /**
   * Primary and secondary colour.
   *
   * @minItems 2
   * @maxItems 2
   */
  colors: [Color, Color];
  tactics: Tactics;
  lines: LinesSetup;
  startingGoalie: string;
  /**
   * Played yesterday: starts the game tired.
   */
  backToBack: boolean;
  players: PlayerSetup[];
  design?: TeamDesign;
}
/**
 * Its season so far. Left out when it isn't in one.
 */
export interface TeamRecord {
  w: number;
  l: number;
  otl: number;
}
export interface Tactics {
  forecheck: 'aggressive' | 'balanced' | 'trap';
  offense: 'cycle' | 'crash' | 'perimeter' | 'rush';
  pp: 'umbrella' | '1-3-1' | 'overload';
  pk: 'box' | 'diamond' | 'aggressive';
  fUsage: 'balanced' | 'top-heavy' | 'top6' | 'top9' | 'roll4';
  dUsage: 'balanced' | 'top2' | 'top4' | 'roll3';
}
/**
 * A team's units for this game. goalies: [starter, backup] as the coach has them. pp4: 4-on-3 power play: [half wall, flank, bumper, point]. pk3: 3-man penalty kill: [F, D, D]. extraAttacker: Six skaters with the goalie pulled. shootout: Shootout order.
 */
export interface LinesSetup {
  /**
   * Forward lines: [LW, C, RW].
   */
  forwards: Unit[];
  /**
   * Defence pairs.
   */
  defense: Unit[];
  goalies: Unit;
  /**
   * Power-play units, 5 skaters each, in the PP formation's slot order.
   */
  pp: Unit[];
  /**
   * Penalty-kill units: [F, F, D, D].
   */
  pk: Unit[];
  /**
   * 4-on-4 units: [F, F, D, D].
   */
  fourOnFour: Unit[];
  /**
   * 3-on-3 units: [F, F, D].
   */
  threeOnThree: Unit[];
  pp4: Unit;
  pk3: Unit;
  extraAttacker: Unit;
  shootout: Unit;
}
export interface PlayerSetup {
  season?: SeasonLine;
  id: string;
  firstName: string;
  lastName: string;
  /**
   * Jersey number; null until HockeyManager assigns them.
   */
  number: number | null;
  pos: Position;
  /**
   * What he looks like, if somebody chose it (match/core/Design/Look.cs reads it). Without it his looks follow from his id.
   */
  look?: string;
  altPos: Position[];
  /**
   * Skaters: the side of the stick blade. Goalies: the catching (glove) hand, as rosters list it.
   */
  shoots: 'L' | 'R';
  age: number;
  heightIn: number;
  weightLb: number;
  archetype: string;
  overall: number;
  skater?: SkaterRatings;
  goalie?: GoalieRatings;
  /**
   * Situational skills (point, net front, half wall...), skaters only.
   */
  roleSkills?: {
    [k: string]: number;
  };
  /**
   * A pro career's skills by id (match/core/Sim/Skills.cs), with how much of each he has. Empty: he's in a career and has none yet.
   */
  skills?: {
    [k: string]: number;
  };
  /**
   * Badges by id, tier 1-4.
   */
  traits: {
    [k: string]: number;
  };
  /**
   * Values the game uses but must not show.
   */
  hidden: {
    consistency: number;
    injuryProneness: number;
  };
}
/**
 * What he has done this season. Left out before his first game, and by whoever doesn't keep it.
 */
export interface SeasonLine {
  gp: number;
  g: number;
  a: number;
  w: number;
  l: number;
  otl: number;
  /**
   * Shutouts.
   */
  so: number;
  /**
   * Shots he has faced, and the goals on them.
   */
  sa: number;
  ga: number;
  /**
   * Seconds in goal.
   */
  toi: number;
}
export interface SkaterRatings {
  skating: number;
  shooting: number;
  passing: number;
  handling: number;
  offIQ: number;
  defIQ: number;
  checking: number;
  faceoffs: number;
  discipline: number;
  endurance: number;
}
export interface GoalieRatings {
  reflexes: number;
  positioning: number;
  rebounds: number;
  mental: number;
}
/**
 * A team's logo and uniforms as data (docs in match/README.md). Drawn from match/art/build_parts.py's library by the web app and by Unity.
 */
export interface TeamDesign {
  version: 1;
  /**
   * The team's colour scheme, 2 to 8 colours. Everything else can refer to these by position.
   */
  palette: Color[];
  /**
   * @maxItems 40
   */
  logo: DesignLayer[];
  /**
   * The second logo, for shoulders and so on.
   *
   * @maxItems 40
   */
  alt?: DesignLayer[];
  home: Uniform;
  away: Uniform;
  third: Uniform;
}
/**
 * One shape, mark or piece of text. A logo is 100 x 100 with y down; on cloth the units are centimetres.
 */
export interface DesignLayer {
  /**
   * A shape's id, mark.XXX for a team's mark, or text.
   */
  shape: string;
  text?: string;
  /**
   * A font's id.
   */
  font?: string;
  /**
   * How far round a circle text, a shape or a mark is bent, degrees; up in the middle when positive.
   */
  bend?: number;
  x: number;
  y: number;
  w: number;
  h: number;
  /**
   * Turned clockwise, degrees.
   */
  r?: number;
  flipX?: boolean;
  flipY?: boolean;
  /**
   * Drawn again on the other side of the middle.
   */
  mirror?: boolean;
  fill: DesignFill;
  line?: DesignLine;
  opacity?: number;
  /**
   * Layers with the same number move together in the editor.
   */
  group?: number;
  /**
   * Jersey art: where it is. x and y start from the middle of the front or back at the collar, or the outside of the sleeve at the shoulder.
   */
  on?: 'front' | 'back' | 'sleeves';
}
/**
 * A colour or a gradient of two.
 */
export interface DesignFill {
  kind: 'solid' | 'linear' | 'radial' | 'none';
  a: DesignColor;
  b?: DesignColor;
  /**
   * Linear: which way it runs, degrees clockwise from left to right.
   */
  angle?: number;
  aOpacity?: number;
  bOpacity?: number;
}
/**
 * An outline.
 */
export interface DesignLine {
  color: DesignColor;
  width: number;
}
/**
 * Everything a team wears for one game.
 */
export interface Uniform {
  name: string;
  jersey: JerseyDesign;
  socks: SockDesign;
  /**
   * Side: a stripe down the outside of the leg.
   */
  pants: {
    base: DesignFill;
    side?: DesignFill;
  };
  /**
   * Rolls: the padding across the fingers.
   */
  gloves: {
    base: DesignColor;
    cuff: DesignColor;
    rolls: DesignColor;
  };
  helmet: DesignColor;
  skates: DesignColor;
  holders: DesignColor;
  /**
   * Shaft and blade tape.
   */
  stick: {
    shaft: DesignColor;
    tape: DesignColor;
  };
  goalie: GoalieDesign;
}
/**
 * The jersey, in centimetres on the cloth.
 */
export interface JerseyDesign {
  base: DesignFill;
  sleeves?: DesignFill;
  collar: DesignColor;
  /**
   * The shoulders in another colour.
   */
  yoke?: {
    /**
     * A yoke's id.
     */
    style: string;
    fill: DesignFill;
  };
  /**
   * At most 16.
   */
  stripes: DesignStripe[];
  pattern?: DesignPattern;
  /**
   * On the chest.
   */
  crest: {
    art: 'logo' | 'alt' | 'name' | 'none';
    size: number;
    y: number;
    line?: DesignLine;
  };
  /**
   * Patches.
   */
  shoulders: {
    art: 'logo' | 'alt' | 'none';
    size: number;
  };
  /**
   * On the back, and the sleeves if asked.
   */
  number: {
    /**
     * A font's id.
     */
    font: string;
    fill: DesignFill;
    line?: DesignLine;
    line2?: DesignLine;
    /**
     * Height on the back, cm.
     */
    size: number;
    sleeves: boolean;
  };
  /**
   * Across the shoulders.
   */
  name: {
    /**
     * A font's id.
     */
    font: string;
    fill: DesignColor;
    line?: DesignLine;
    size: number;
  };
  /**
   * @maxItems 24
   */
  art?: DesignLayer[];
}
/**
 * A band round the cloth.
 */
export interface DesignStripe {
  on: 'body' | 'sleeves';
  /**
   * Its middle, per cent of the way up from the hem or cuff.
   */
  at: number;
  /**
   * Centimetres.
   */
  size: number;
  fill: DesignFill;
}
/**
 * A repeated tile.
 */
export interface DesignPattern {
  /**
   * A pattern's id.
   */
  id: string;
  on: 'body' | 'sleeves' | 'all';
  size: number;
  angle: number;
  fill: DesignFill;
  opacity?: number;
}
/**
 * Socks.
 */
export interface SockDesign {
  base: DesignFill;
  /**
   * At most 16.
   */
  stripes?: DesignStripe[];
  pattern?: DesignPattern;
}
/**
 * What only the goalie wears.
 */
export interface GoalieDesign {
  /**
   * A pad style's id.
   */
  style: string;
  base: DesignColor;
  one: DesignColor;
  two: DesignColor;
  cage: DesignColor;
  /**
   * Art: a logo on both sides. Layers: anything else, centimetres from the middle of the crown.
   */
  mask: {
    base: DesignFill;
    chin: DesignColor;
    art: 'logo' | 'alt' | 'none';
    pattern?: DesignPattern;
    /**
     * At most 16.
     */
    layers?: DesignLayer[];
  };
}
/**
 * One man has it in for another: at the first whistle with both of them on the ice, he goes over and asks him to fight.
 */
export interface BadBlood {
  by: string;
  on: string;
}
/**
 * Take the game up from here. Without it, it starts with the opening faceoff.
 */
export interface GameStart {
  period: number;
  /**
   * Seconds into the period.
   */
  clock: number;
  box: BoxScore;
  home: SideStart;
  away: SideStart;
  /**
   * What has happened so far.
   */
  events: PlayEvent[];
}
/**
 * The box score so far, without decisions, stars or a winning goal.
 */
export interface BoxScore {
  home: TeamGameLine;
  away: TeamGameLine;
  overtime: boolean;
  shootout: boolean;
  goals: GoalEvent[];
  penalties: PenaltyEvent[];
  injuries: InjuryEvent[];
  rosters: {
    home: Unit;
    away: Unit;
  };
  skaters: {
    [k: string]: SkaterGameLine;
  };
  goalies: {
    [k: string]: GoalieGameLine;
  };
  gwg: string | null;
  stars: Unit;
}
export interface TeamGameLine {
  goals: number;
  shots: number;
  attempts: number;
  hits: number;
  blocks: number;
  pim: number;
  ppGoals: number;
  ppOpps: number;
  fow: number;
  /**
   * Goals in each regulation period (overtime goals are not here).
   */
  periodGoals: number[];
}
export interface GoalEvent {
  period: number;
  time: number;
  teamId: string;
  scorer: string;
  /**
   * At most two.
   */
  assists: string[];
  strength: Strength;
}
export interface PenaltyEvent {
  period: number;
  time: number;
  teamId: string;
  playerId: string;
  minutes: number;
  infraction: string;
}
export interface InjuryEvent {
  period: number;
  time: number;
  teamId: string;
  playerId: string;
  type: string;
  severity: InjurySeverity;
  days: number;
}
export interface SkaterGameLine {
  g: number;
  a: number;
  pm: number;
  pim: number;
  sog: number;
  att: number;
  ppg: number;
  ppa: number;
  shg: number;
  hits: number;
  blk: number;
  fow: number;
  fol: number;
  /**
   * Seconds.
   */
  toi: number;
}
export interface GoalieGameLine {
  sa: number;
  ga: number;
  toi: number;
  decision: 'W' | 'L' | 'OTL' | null;
}
export interface SideStart {
  /**
   * Who is in the box, in the order they are served.
   */
  penalties: ServedPenalty[];
  /**
   * Dressed players who are hurt and can't go on.
   */
  out: string[];
}
export interface ServedPenalty {
  playerId: string;
  minutes: number;
  /**
   * Seconds left of it.
   */
  left: number;
}
export interface PlayEvent {
  /**
   * Seconds since the opening faceoff.
   */
  t: number;
  period: number;
  /**
   * Seconds into the period.
   */
  clock: number;
  type:
    | 'period-start'
    | 'period-end'
    | 'faceoff'
    | 'shot'
    | 'miss'
    | 'block'
    | 'goal'
    | 'penalty'
    | 'penalty-over'
    | 'fight'
    | 'fight-over'
    | 'hit'
    | 'injury'
    | 'goalie-pulled'
    | 'goalie-back'
    | 'goalie-change'
    | 'shootout'
    | 'final';
  side: 'home' | 'away' | null;
  player?: string;
  other?: string;
  assists?: string[];
  strength?: Strength;
  rebound?: boolean;
  /**
   * Feet from centre ice toward the far goal.
   */
  x?: number;
  /**
   * Feet from centre ice across the rink.
   */
  y?: number;
  text?: string;
  homeScore: number;
  awayScore: number;
  homeShots: number;
  awayShots: number;
  box?: {
    home: number[];
    away: number[];
  };
  pulled?: Side;
}
export interface MatchResult {
  kind: 'MatchResult';
  schemaVersion: 1;
  matchId: string;
  seed: Seed;
  /**
   * What played the game: the playable match core and its build, or the statistical sim.
   */
  producer: {
    name: 'match-core' | 'stat-sim';
    version: string;
    /**
     * Hash of the recorded inputs, for replays.
     */
    inputHash?: string;
  };
  difficulty: Difficulty;
  controlledSide: Side | null;
  people?: People;
  homeScore: number;
  awayScore: number;
  overtime: boolean;
  shootout: boolean;
  box: BoxScore1;
  events: PlayEvent[];
}
export interface BoxScore1 {
  home: TeamGameLine;
  away: TeamGameLine;
  overtime: boolean;
  shootout: boolean;
  goals: GoalEvent[];
  penalties: PenaltyEvent[];
  injuries: InjuryEvent[];
  rosters: {
    home: Unit;
    away: Unit;
  };
  skaters: {
    [k: string]: SkaterGameLine;
  };
  goalies: {
    [k: string]: GoalieGameLine;
  };
  gwg: string | null;
  stars: Unit;
}
