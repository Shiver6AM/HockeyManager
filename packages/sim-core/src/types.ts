import type { TeamDesign } from './contract';
import type { Role, Tactics } from './systems';
import type { SkillsCoach } from './skills';
import type { Scout, TeamScouting } from './scouting';

/**
 * Core data model. Everything here is plain JSON-serializable data so the
 * same objects can live in a browser, a Web Worker, or a Postgres JSONB column.
 */

export type Position = 'C' | 'LW' | 'RW' | 'D' | 'G';
export type PlayerId = string;
export type TeamId = string;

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

/** Traits the user never sees directly. Scouting will reveal them imperfectly. */
export interface HiddenTraits {
  /** Overall the player is trending toward at peak (40–99). */
  potential: number;
  /** 0–1: how much game-to-game performance varies (1 = very steady). */
  consistency: number;
  /** 0–1: likelihood of injury. */
  injuryProneness: number;
  personality: {
    greed: number; // cares about money
    loyalty: number; // prefers staying with current team
    ambition: number; // wants to win / play for a contender
  };
  /**
   * Sleeper: a late bloomer whose ceiling scouts badly underrate. The number is
   * how many points of potential they miss while he's a teenager (the disguise
   * fades by about 21, as he develops).
   */
  sleeper?: number;
}

export interface Contract {
  /** Annual cap hit in dollars. */
  salary: number;
  /** Seasons remaining including the current one. */
  yearsLeft: number;
  kind: 'ELC' | 'standard';
  /** Status when this deal expires. */
  expiresAs: 'RFA' | 'UFA';
  /**
   * Two-way deal: he earns `minorSalary` while in the AHL (one-way deals pay the
   * NHL salary wherever he plays). Missing on older saves: see isTwoWay().
   */
  twoWay?: boolean;
  minorSalary?: number;
}

export type InjurySeverity = 'day-to-day' | 'short-term' | 'medium-term' | 'long-term' | 'season-ending';

export interface Injury {
  /** e.g. "Upper-body", "Knee sprain". */
  type: string;
  severity: InjurySeverity;
  /** Calendar days until the player is healthy again. */
  daysLeft: number;
  /** Day the injury happened. */
  sinceDay: number;
}

export interface Player {
  id: PlayerId;
  firstName: string;
  lastName: string;
  pos: Position;
  /** Other positions he can play (skaters). Worked out once for older saves. */
  altPos?: Position[];
  shoots: 'L' | 'R';
  birthYear: number;
  nationality: string;
  archetype: string;
  teamId: TeamId | null;
  skater?: SkaterRatings;
  goalie?: GoalieRatings;
  hidden: HiddenTraits;
  contract: Contract | null;
  injury: Injury | null;
  /** Team holding this player's rights while he develops outside the NHL roster. */
  prospectOf?: TeamId;
  /** A new deal agreed in advance (extension or re-signing); replaces his contract when it expires. */
  extension?: ContractOffer;
  /** How the player entered the league, if through the draft. */
  draft?: { season: number; round: number; overall: number; teamId: TeamId };
  /** Draft year while he's an eligible, undrafted prospect. */
  draftClass?: number;
  /** Where he plays outside the NHL this season (junior, college, Europe, AHL). */
  minorTeam?: { season: number; league: string; team: string };
  /**
   * Natural development during the current regular season (see development.ts):
   * his overall when it began, how many overall points have arrived since, and
   * the fraction of a rating point still owed.
   */
  devSeason?: { season: number; start: number; applied: number; carry: number };
  /** Every injury he has had in a game since this was first recorded, oldest first. */
  injuryLog?: Array<{ season: number; day: number; type: string; severity: InjurySeverity; days: number }>;
  /** Signed but assigned to the team's AHL affiliate (farm team). */
  farm?: boolean;
  /** On waivers (off the active roster until he's claimed or clears). */
  onWaivers?: boolean;
  /** Last recalled from the farm (recent recalls go back down without waivers). */
  recalledOn?: { season: number; day: number };
  /** Called up to cover for an injury (goes back down when the regulars return, for auto-managed lineups). */
  injuryCallUp?: boolean;
  /** What he looks like, as the 3D game writes it, if somebody chose; otherwise it follows from who he is. */
  look?: string;
  /** Waiting to be picked in a new league's fantasy draft. */
  inFantasyPool?: boolean;
  /** Height in inches and weight in pounds (derived from his frame when missing; see body.ts). */
  height?: number;
  weight?: number;
  /** How much he gets out of coaching, 1–99 (derived from his id when missing; see skills.ts). */
  coachability?: number;
  /** Points added to situational skills by skills coaches. */
  roleTraining?: Partial<Record<Role, number>>;
  /** Fractional progress toward the next point, by skill. */
  trainingProgress?: Record<string, number>;
  /** Points gained from coaching this season, by skill. */
  trainingLog?: { season: number; gains: Record<string, number> };
  /** Rare badges (see traits.ts), by tier 1–4. Re-checked each season. */
  traits?: Partial<Record<import('./traits').TraitId, import('./traits').TraitTier>>;
  /** Season his traits were last worked out. */
  traitsSeason?: number;
}

/** Who makes decisions for a team. Adding human managers never changes the team count. */
export type TeamController =
  | { kind: 'ai'; strategy: 'contend' | 'balanced' | 'rebuild' }
  | { kind: 'human'; userId: string };

export interface Lines {
  /** 4 forward lines: [LW, C, RW]. */
  forwards: PlayerId[][];
  /** 3 defense pairs. */
  defense: PlayerId[][];
  /** [starter, backup] */
  goalies: PlayerId[];
  /** Power-play units: 5 skaters each. */
  pp: PlayerId[][];
  /** Penalty-kill units: 4 skaters each (2F, 2D). */
  pk: PlayerId[][];
  /** 4-on-4 units: [F, F, D, D]. (Optional fields: older saves are completed on first use.) */
  fourOnFour?: PlayerId[][];
  /** 3-on-3 (overtime) units: [F, F, D]. */
  threeOnThree?: PlayerId[][];
  /** 4-on-3 power play: [half wall, flank, bumper, point]. */
  pp4?: PlayerId[];
  /** 3-man penalty kill (5-on-3, 4-on-3): [F, D, D]. */
  pk3?: PlayerId[];
  /** Extra attacker when the goalie is pulled: 6 skaters. */
  extraAttacker?: PlayerId[];
  /** Shootout order (first five shooters). */
  shootout?: PlayerId[];
}

export interface Team {
  id: TeamId;
  city: string;
  name: string;
  abbr: string;
  colors: [string, string];
  conference: string;
  division: string;
  controller: TeamController;
  roster: PlayerId[];
  /** Head coach, head scout and head trainer. */
  staff?: Record<StaffRole, StaffMember>;
  /** Market size: 0.7 (small) … 1.5 (big). Drives attendance, ticket prices and revenue. */
  market?: number;
  finances?: TeamFinances;
  financeHistory?: TeamFinances[];
  /** Cumulative profit since the league began. */
  cash?: number;
  owner?: OwnerState;
  /** Buyout charges: cap hits for players no longer on the team. Seasons inclusive. */
  deadCap?: Array<{ playerName: string; amount: number; fromSeason: number; untilSeason: number; retained?: boolean }>;
  /** Draft picks and young players developing outside the active roster (junior/minors). */
  prospects?: PlayerId[];
  lines: Lines;
  /**
   * Human teams only: let the assistant coach rebuild the lines before every
   * game (the same logic AI teams use). Turned off when the manager edits lines.
   */
  autoLines?: boolean;
  /**
   * Where the manager wants players used when the assistant coach builds the
   * lines: a line or group of lines, a position, or a healthy scratch.
   */
  linePins?: Record<PlayerId, LinePin>;
  /** Draft-eligible prospects the manager is keeping an eye on. */
  watchlist?: PlayerId[];
  /** Human managers' trade block (AI blocks are computed). */
  tradeBlock?: TradeBlock;
  /** Coaching systems (AI teams pick theirs to suit the roster). */
  tactics?: Tactics;
  /** The AHL affiliate's name. */
  affiliate?: { city: string; name: string };
  /** The farm team has been stocked with its first players. */
  farmStocked?: boolean;
  /** Area scouts (up to eight). */
  scouts?: Scout[];
  /** Skills coaches (up to three). */
  skillsCoaches?: SkillsCoach[];
  /** The goalie coach. */
  goalieCoach?: SkillsCoach;
  /** This week's practice plan, so a league plays on the same after a restart: who and what (coach, player and skill), and a hash of what it was made for. */
  practice?: { key: number; work: string[] };
  /** Games every two players (sorted ids joined by "|") have been linemates or partners for this team. Older leagues have whole lines here until their next game. */
  chemistry?: Record<string, number>;
}

export type PinSlot = 'L1' | 'L2' | 'L3' | 'L4' | 'top6' | 'top9' | 'bottom6' | 'P1' | 'P2' | 'P3' | 'top4' | 'G1' | 'G2' | 'scratch';
export interface LinePin {
  slot?: PinSlot;
  /** Forwards: the position to play. */
  pos?: 'C' | 'LW' | 'RW';
}

/**
 * How the league moves forward in time. The sim-core only knows how to
 * "advance N days"; deciding *when* to do that is the server's job.
 */
export type AdvanceMode =
  | { mode: 'commissioner' }
  | {
      mode: 'scheduled';
      /** Cron expression in the league's timezone, e.g. "0 23 * * *". */
      cron: string;
      timezone: string;
      /** Sim days to advance per scheduled tick. */
      daysPerTick: number;
      /** If true, a tick fires early once every human manager has readied up. */
      advanceEarlyWhenAllReady: boolean;
    };

export interface LeagueSettings {
  gamesPerTeam: number;
  salaryCap: number;
  salaryFloor: number;
  advance: AdvanceMode;
  /** Home-ice advantage multiplier on shot-attempt rate. */
  homeIce: number;
  /**
   * Mean overall of the league's best (roster-sized) group of players at creation.
   * Each summer ratings are nudged back toward it so talent can't slowly inflate or
   * deflate over decades, which would throw off the game-sim calibration.
   */
  talentAnchor?: number;
  /** Standard deviation of that same group at creation (keeps the star/depth spread stable). */
  talentSpread?: number;
  /** Commissioner sliders (multipliers; see sliders.ts). */
  sim?: Partial<Record<string, number>>;
  /**
   * The same anchors for skaters and goalies separately (the best 21 skaters and
   * 2 goalies per team). Goalies are anchored on their own so the size of the
   * goalie pool (AHL depth) can't push goaltending up or scoring down.
   */
  skaterAnchor?: { mean: number; sd: number };
  goalieAnchor?: { mean: number; sd: number };
  /** 'commissioner' = trades involving a human team wait for commissioner approval. */
  tradeReview?: 'none' | 'commissioner';
  /** Last regular-season day on which trades are allowed (default: ~78% of the season). */
  tradeDeadlineDay?: number;
  /** Rules for games managers play themselves in the desktop app (see playableRules in match.ts). */
  playable?: Partial<PlayableRules>;
}

/** The commissioner's rules for games managers play themselves. */
export interface PlayableRules {
  on: boolean;
  /** The easiest level a league game may be played on. */
  minDifficulty: 'rookie' | 'pro' | 'allstar' | 'superstar';
  /** The shortest periods, in minutes. A short game has fewer goals and shots than a simmed one. */
  minMinutes: number;
  /** How long the league waits for a game being played before it can sim it instead. */
  hours: number;
  /** May a manager play against another manager's team (which the AI then plays)? */
  versusManagers: boolean;
}

export type Strength = 'EV' | 'PP' | 'SH' | 'EN';

export interface GoalEvent {
  period: number; // 4 = OT
  time: number; // seconds into the period
  teamId: TeamId;
  scorer: PlayerId;
  assists: PlayerId[];
  strength: Strength;
}

export interface PenaltyEvent {
  period: number;
  time: number;
  teamId: TeamId;
  playerId: PlayerId;
  minutes: number;
  infraction: string;
}

export interface SkaterGameLine {
  g: number;
  a: number;
  pm: number;
  pim: number;
  sog: number;
  att: number; // shot attempts
  ppg: number;
  ppa: number;
  shg: number;
  hits: number;
  blk: number;
  fow: number;
  fol: number;
  toi: number; // seconds
}

export interface GoalieGameLine {
  sa: number;
  ga: number;
  toi: number;
  decision: 'W' | 'L' | 'OTL' | null;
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
  periodGoals: number[];
}

export interface InjuryEvent {
  period: number;
  time: number;
  teamId: TeamId;
  playerId: PlayerId;
  type: string;
  severity: InjurySeverity;
  days: number;
}

export interface BoxScore {
  home: TeamGameLine;
  away: TeamGameLine;
  overtime: boolean;
  shootout: boolean;
  goals: GoalEvent[];
  penalties: PenaltyEvent[];
  injuries: InjuryEvent[];
  /** Who dressed for each side (skaters and goalies). */
  rosters: { home: PlayerId[]; away: PlayerId[] };
  skaters: Record<PlayerId, SkaterGameLine>;
  goalies: Record<PlayerId, GoalieGameLine>;
  /** Player credited with the game-winning goal (not in shootouts). */
  gwg: PlayerId | null;
  stars: PlayerId[];
}

export interface ScheduledGame {
  id: number;
  day: number;
  home: TeamId;
  away: TeamId;
  result: GameSummary | null;
  /** Set for playoff games. */
  seriesId?: string;
  gameNumber?: number;
}

export interface PlayoffSeries {
  id: string; // e.g. "R1-East-1"
  round: number; // 1..4 (4 = final)
  conference: string | null; // null for the final
  /** Higher seed has home ice. */
  high: TeamId;
  low: TeamId;
  highWins: number;
  lowWins: number;
  games: ScheduledGame[];
  winner: TeamId | null;
}

export interface Playoffs {
  rounds: PlayoffSeries[][];
  /** Day the current round's game 1 is played. */
  roundStartDay: number;
  champion: TeamId | null;
}

export interface AwardWinner {
  playerId: PlayerId | null;
  teamId: TeamId;
  /** Short, human-readable reason, e.g. "132 PTS". */
  note: string;
}

export interface SeasonRecord {
  season: number;
  champion: TeamId | null;
  runnerUp: TeamId | null;
  awards: Record<string, AwardWinner>;
}

export interface Transaction {
  day: number;
  season: number;
  type:
    | 'call-up'
    | 'send-down'
    | 'injury'
    | 'return'
    | 'draft'
    | 're-sign'
    | 'signing'
    | 'departure'
    | 'release'
    | 'promotion'
    | 'retirement'
    | 'buyout'
    | 'extension'
    | 'qualifying-offer'
    | 'offer-sheet'
    | 'arbitration'
    | 'trade'
    | 'waivers'
    | 'waiver-claim';
  teamId: TeamId;
  playerId: PlayerId;
  note: string;
  /** A trade: every player in it, and both teams. */
  playerIds?: PlayerId[];
  teamIds?: TeamId[];
}

/** One play in a game's play-by-play (recorded only when a game is simcast). */
export interface PlayEvent {
  /** Seconds since the opening faceoff. */
  t: number;
  period: number;
  /** Seconds into the period. */
  clock: number;
  type: 'period-start' | 'period-end' | 'faceoff' | 'shot' | 'miss' | 'block' | 'goal' | 'penalty' | 'penalty-over' | 'fight' | 'hit' | 'injury' | 'goalie-pulled' | 'goalie-back' | 'goalie-change' | 'shootout' | 'final';
  side: 'home' | 'away' | null;
  player?: PlayerId;
  /** The goalie who saved it, the blocker, the player hit, the other fighter, a new goalie. */
  other?: PlayerId;
  assists?: PlayerId[];
  strength?: Strength;
  rebound?: boolean;
  /** Where the shot was taken, in feet from center ice (x toward the far goal, y across). */
  x?: number;
  y?: number;
  text?: string;
  homeScore: number;
  awayScore: number;
  homeShots: number;
  awayShots: number;
  /** Penalty time left (seconds) for each player in the box, when anyone is. */
  box?: { home: number[]; away: number[] };
  /** A team playing with its goalie pulled. */
  pulled?: 'home' | 'away';
}

export interface GameSummary {
  homeScore: number;
  awayScore: number;
  overtime: boolean;
  shootout: boolean;
  box: BoxScore;
  /**
   * Each side's team totals, kept with the result (the full box score moves to
   * its own table once the game is saved): for team stats and trends.
   */
  teams?: { home: TeamGameTotals; away: TeamGameTotals };
  /** Set when a manager played this game himself: who, for which side, and on what level. */
  played?: { by: string; side: 'home' | 'away'; difficulty: string };
}

/** One team's totals for one game. */
export interface TeamGameTotals {
  /** Shots on goal. */
  sog: number;
  /** Power-play goals and power-play opportunities. */
  ppg: number;
  ppo: number;
  pim: number;
  /** Faceoffs won. */
  fow: number;
}

export interface SkaterSeasonStats extends SkaterGameLine {
  gp: number;
  gwg: number;
}

export interface GoalieSeasonStats {
  gp: number;
  gs: number;
  w: number;
  l: number;
  otl: number;
  sa: number;
  ga: number;
  so: number;
  toi: number;
}

export interface League {
  id: string;
  name: string;
  seed: number;
  season: number; // e.g. 2026 for 2026-27
  /** Next sim day to be played (0-based). */
  day: number;
  phase: 'regular-season' | 'playoffs' | 'offseason';
  settings: LeagueSettings;
  teams: Record<TeamId, Team>;
  players: Record<PlayerId, Player>;
  schedule: ScheduledGame[];
  skaterStats: Record<PlayerId, SkaterSeasonStats>;
  goalieStats: Record<PlayerId, GoalieSeasonStats>;
  playoffs: Playoffs | null;
  playoffSkaterStats: Record<PlayerId, SkaterSeasonStats>;
  playoffGoalieStats: Record<PlayerId, GoalieSeasonStats>;
  /** Awards for the current season as they're decided. */
  awards: Record<string, AwardWinner>;
  history: SeasonRecord[];
  transactions: Transaction[];
  offseason?: OffseasonState | null;
  /** Coaches, scouts and trainers looking for work. */
  staffPool?: StaffMember[];
  skillsCoachPool?: SkillsCoach[];
  goalieCoachPool?: SkillsCoach[];
  /** Players on waivers right now. */
  waivers?: import('./waivers').WaiverEntry[];
  /** Next draft's class, generated when the season starts so scouts can watch it. */
  draftClass?: { season: number; ids: PlayerId[] };
  /** Central Scouting's latest published list (see css.ts). */
  css?: { season: number; index: number; ranks: Record<PlayerId, number>; prev?: Record<PlayerId, number> };
  /** A new league's fantasy draft (see start.ts). */
  fantasy?: FantasyDraft;
  /** Created at an offseason start: no season has been played yet (no books to close). */
  freshStart?: boolean;
  /** Scouting knowledge by team (see scouting.ts). */
  scouting?: Record<TeamId, TeamScouting>;
  /** Area scouts on the job market. */
  scoutPool?: Scout[];
  /** This season's junior/AHL stats for prospects. */
  prospectStats?: Record<PlayerId, MinorLine>;
  /** Games already played out for a simcast, used when their day is simmed. */
  presimmed?: PresimmedGame[];
  news?: NewsItem[];
  /** Bookkeeping for news generation (streaks, processed transactions). */
  newsState?: { txCursor: number; streaks: Record<TeamId, number>; nextId: number };
  hallOfFame?: HallOfFamer[];
  /** Draft pick ownership by pick key "season:round:originalTeam". Missing = original team. */
  pickOwners?: Record<string, TeamId>;
  trades?: TradeProposal[];
  /** Ongoing contract talks (reset each season/team). */
  negotiations?: Record<PlayerId, NegotiationState>;
  /** One line per player per season they appeared in. */
  careerStats?: Record<PlayerId, CareerLine[]>;
  retired?: Record<PlayerId, RetiredPlayer>;
  /** Logos and uniforms managers have designed (see design.ts), kept with the archive: they're big and seldom change. */
  designs?: Record<TeamId, TeamDesign>;
  /** Goes up whenever a design changes, so pages know to fetch the logos again. */
  designsRev?: number;
  /** One player's story, in a league the AI runs (docs/pro-career-plan.md). Only the standalone game has these. */
  career?: Career;
  /** Whoever had one here before, the first one first. */
  before?: CareerPast[];
}

/** A career that's over, in a league that went on. */
export interface CareerPast {
  playerId: PlayerId;
  name: string;
  number: number;
  pos: Position;
  end: CareerEnd;
  /** What people think of him still. */
  people: Record<PlayerId, number>;
  /** The team he manages now. */
  chair?: TeamId;
}

/** A pro career: everything about it that isn't the player himself, who is one of the league's. */
export interface Career {
  playerId: PlayerId;
  /** Where he comes from: 'rink-rat', 'name', 'late-start' or 'import'. */
  opening: string;
  /** How highly he was picked: 'undrafted' (or none), 'late' or 'top'. */
  way?: string;
  /** The number on his back, wherever he plays. */
  number: number;
  /** How his games are played: the level, and minutes a period. */
  level: string;
  minutes: number;
  /** 'camp' until opening night of his first season. */
  stage: 'camp' | 'season';
  campGames: number;
  /** What he has learned in all, and points that didn't come from levels. */
  xp: number;
  extra: number;
  /** Points he may still take back this year. */
  back: number;
  /** Nodes of the skill web, in the order he took them, the start first. */
  taken: string[];
  /** One Spot: which of the five he chose. */
  spot?: number;
  /** The Shadow: the opponent he follows. Nobody Touches Him: the teammate he looks after. (None leaves it to the match: their best.) */
  shadow?: PlayerId;
  ward?: PlayerId;
  /** Everybody he has ever played beside. */
  mates?: PlayerId[];
  /** What the coach thinks of him, 0 to 100. */
  trust: number;
  /** The team he's with, and where he played last: 'L4', 'P2', 'scratch'. */
  teamId: TeamId;
  line: string;
  /** Games in a row he has sat, games sat this season, and games in a row on the same line. */
  sat: number;
  rested: number;
  same: number;
  /** He has asked the coach to sit him. */
  resting?: boolean;
  /** Hits he has given, for a man who pays for them. */
  wear: number;
  /** Games against each team this season. */
  met: Record<TeamId, number>;
  /** What the match saw of the game he has just played, until its day is over. */
  watched?: string;
  /** His last games, the newest last. */
  games: CareerGame[];
  /** What has happened to him that stays: they go in the sockets of the skill web. */
  marks?: CareerMark[];
  /** Callings he has earned, and the one he answered. */
  called?: string[];
  calling?: CareerCalling;
  /** The deals he can choose from, when his is up. */
  offers?: CareerOffer[];
  /** What has happened to him, the newest last. */
  story: Array<{ season: number; day: number; text: string }>;
  /** Everything off the ice. (Careers begun before there was any have none until their next day.) */
  life?: CareerLife;
  business?: CareerBusiness;
  /** Where he plays while it isn't in the big league, and what he has done there before, the newest last. */
  away?: CareerAway;
  spells?: CareerSpell[];
  /** The season he has said is his last. */
  last?: number;
  /** When he became another kind of player, and what he was before. */
  changed?: CareerChange[];
  /** He has stopped. */
  ended?: CareerEnd;
}

/** How it ended, and what's left of it. */
export interface CareerEnd {
  season: number;
  day: number;
  /** 'chosen', 'head' (the doctor wouldn't sign), or 'cut' (nobody had room for him). */
  how: string;
  age: number;
  /** Where he played last. */
  teamId: TeamId;
  seasons: number;
  gp: number;
  g: number;
  a: number;
  cups: number;
  /** The Hall of Fame. */
  hall?: boolean;
  /** The team that put his number in the rafters. */
  raised?: TeamId;
  /** What became of everybody. */
  fates: CareerFate[];
  /** The one he didn't choose, played out. */
  other?: CareerOther;
}

/** What the league would have done if he'd signed the other thing. */
export interface CareerOther {
  /** The summer it was, and who wanted him. */
  season: number;
  teamId: TeamId;
  lines: string[];
}

/** What became of somebody he knew. */
export interface CareerFate {
  id?: PlayerId;
  name: string;
  was: string;
  text: string;
}

/** The summer he became another kind of player, and what he was until then. */
export interface CareerChange {
  season: number;
  pos: Position;
  archetype: string;
}

/** A league he plays in that isn't the big one. Its teams are made when they're needed; this is what has to be remembered. */
export interface CareerAway {
  /** 'farm', 'junior', 'europe', or two weeks with his country: 'juniors' (under twenty) and 'country'. */
  kind: string;
  season: number;
  /** His team there, by the team it belongs to. */
  team: TeamId;
  /** What the coach upstairs thought of him when he left. */
  trust: number;
  /** The first day of the season that hasn't been played there yet, and the games since he came. */
  next: number;
  games: number;
  table: Record<TeamId, CareerAwayRow>;
  stats: SkaterSeasonStats;
  /** Their play-offs, while they last. */
  run?: CareerAwayRun;
  /** With his country: the day he left, where he'll go back to if it isn't the big team, and what was on his mind there. */
  since?: number;
  back?: CareerAway;
  /** Whose player he was, or had been. */
  from?: TeamId;
  promises?: CareerPromise[];
  clocks?: CareerClock[];
  effects?: CareerEffect[];
}

export interface CareerAwayRow {
  w: number;
  l: number;
  otl: number;
  gf: number;
  ga: number;
}

/** Four rounds, best of five. */
export interface CareerAwayRun {
  round: number;
  against: TeamId;
  wins: number;
  losses: number;
  /** Everybody they've met in it. */
  met: TeamId[];
}

/** Time spent in another league: one line of his record. */
export interface CareerSpell {
  season: number;
  kind: string;
  /** What the team was called. */
  team: string;
  gp: number;
  g: number;
  a: number;
  pm: number;
  pim: number;
  /** They won it, with him. */
  won?: boolean;
}

/** What his career has made of him (docs/pro-career-plan.md, "Callings"): one, for good. */
export interface CareerCalling {
  /** 'captain', 'villain', 'showman', 'ghost', 'professor', 'iron'. */
  id: string;
  season: number;
  /** The ones of its three skills he has, by name. */
  skills: string[];
  /** Signature: the two moves it's made of, counted from 1, and what he calls it. */
  first?: number;
  second?: number;
  name?: string;
  /** Teach It: whom, and what (a node of the skill web). */
  who?: PlayerId;
  lesson?: string;
}

/** What he earns, who speaks for him, and what his body has been through. */
export interface CareerBusiness {
  /** 'friend', 'firm' or 'self'. */
  agent: string;
  /** What he has put away, and what he has been paid in all. */
  saved: number;
  earned: number;
  /** The season he was last paid for, and the one whose summer he has given to something. */
  paid?: number;
  summer?: number;
  /** In his contract: nobody trades him without asking; so many goals or points in a season pay him more. */
  noTrade?: boolean;
  bonus?: CareerBonus;
  /** What each part of him has been through, for life, 0 to 100: 'legs', 'hands', 'frame', 'head'. */
  wear: Record<string, number>;
  /** A year in Europe that he has signed for: with whom, and what it pays. */
  abroad?: CareerAbroad;
  /** Talks about his next contract, while they last: the deals are in Career.offers. */
  talks?: CareerTalks;
}

export interface CareerAbroad {
  team: string;
  salary: number;
}

export interface CareerBonus {
  /** 'goals' or 'points'. */
  of: string;
  need: number;
  pays: number;
  /** The season he last got there in. */
  got?: number;
}

export interface CareerTalks {
  /** 'week' with his own team only, 'open' to anybody, or 'restricted': they have the last word on him. */
  stage: string;
  day: number;
  days: number;
  /** What came of what he did last. */
  said: string;
  /** He has asked for somebody outside to decide. */
  filed?: boolean;
  /** A rival's sheet has been on the table. */
  sheet?: boolean;
}

/** Something that happened to him, and where on the skill web he has put it. */
export interface CareerMark {
  /** 'been-there', 'overtime', 'bad-wrist', 'press-box', 'song', 'stick', 'grudge', 'kid', 'knew'. */
  id: string;
  season: number;
  /** The player or the team it's about. */
  who?: PlayerId;
  team?: TeamId;
  /** The socket it's in, and the named skill it's for. */
  at?: string;
  skill?: string;
  /** He has made up for it. */
  done?: boolean;
}

/** A career off the ice: who's on his side, what he has promised, what's coming, and what he has to meet it with. */
export interface CareerLife {
  /** Days lived since camp. */
  day: number;
  /** 0 to 100. Bad nights wear it down, rest and people bring it back, and asking for things spends it. */
  nerve: number;
  /** 'hot', 'open', 'team' and 'reckless', each -100 to 100: they move with what he does. */
  nature: Record<string, number>;
  /** What people think of him, -100 to 100: players by id, and 'gm', 'press', 'trainer', 'home'. */
  people: Record<string, number>;
  /** Last names of those who aren't players: 'gm', 'press', 'trainer', 'agent'. */
  names: Record<string, string>;
  /** The man for his job. */
  rival?: PlayerId;
  promises: CareerPromise[];
  /** Promises kept and broken in all. */
  kept: number;
  broken: number;
  clocks: CareerClock[];
  effects: CareerEffect[];
  /** What's waiting for an answer. */
  scene?: CareerMoment;
  /** The day each scene was last played. */
  seen: Record<string, number>;
  /** Small things scenes remember. */
  facts: Record<string, number>;
  /** What he chose, the newest last. */
  choices: CareerChoice[];
  /** What his evenings go to: 'rest', 'extra', 'video', 'mate', 'clock', 'home'; with whom, or on what. */
  plan: string;
  planWho?: string;
  /** His people, five at most, and what each of them wants. */
  friends?: CareerFriend[];
  /** What was lit years ago and hasn't gone off. */
  fuses?: CareerFuse[];
  /** What the room is deciding. */
  vote?: CareerVote;
  /** What somebody is teaching him, and what he has been taught. */
  lesson?: CareerLesson;
  taught?: CareerLesson[];
  /** Who wears the C on his team, and what he wears himself. */
  captain?: PlayerId;
  letter?: 'A' | 'C';
  /** The player drafted next to him: they're compared all their lives. */
  beside?: PlayerId;
  /** Everybody who meant something, for good or bad: they're asked after at the end. */
  known?: CareerKnown[];
  /** What he has written up in his stall that he wants, three at a time, and what came of the others. */
  wants?: CareerWant[];
  /** What he always does before a game, and what he did before the last good one. */
  routine?: string[];
  nextStep?: string;
}

/** Something he wants. */
export interface CareerWant {
  /** What it is and whom it's about: 'win:HAL', 'never:QUE', 'terms'. */
  id: string;
  text: string;
  season: number;
  state: 'open' | 'done' | 'gone' | 'dropped';
  /** The season it was settled in. */
  ended?: number;
}

/** Somebody he'll want to know about when it's over. */
export interface CareerKnown {
  id: PlayerId;
  name: string;
  /** 'friend', 'beside', 'kid', 'vet', 'secret' or 'hurt'. */
  as: string;
  season: number;
}

/** One of his people. */
export interface CareerFriend {
  id: PlayerId;
  /** The season it began. */
  since: number;
  /** What he wants, how far that has got, and from which day it can go on. */
  want: string;
  step: number;
  next: number;
  /** How it came out. */
  end?: 'well' | 'badly';
}

/** Something he did that comes back years later. */
export interface CareerFuse {
  id: string;
  /** When it was lit, and the season it goes off. */
  season: number;
  day: number;
  due: number;
  who?: PlayerId;
  /** What he did, as it's told when it comes back. */
  text: string;
}

/** A thing the room votes on. */
export interface CareerVote {
  /** 'coach' or 'letter', and whom it's about. */
  about: string;
  who?: PlayerId;
  /** 1 if he's for it, -1 if he's against. */
  side: number;
  /** Days until it's counted. */
  days: number;
  /** Which way each man leans, -100 to 100, and how he has been spoken to. */
  lean: Record<PlayerId, number>;
  talked: Record<PlayerId, string>;
}

/** A skill no point could buy. */
export interface CareerLesson {
  skill: string;
  who: PlayerId;
  name: string;
  season: number;
  /** Games until he has it. */
  left: number;
}

/** Something he said he'd do, counted game by game. */
export interface CareerPromise {
  /** The scene and the answer it was made in: what follows from it is written there. */
  scene: string;
  answer: number;
  who: Record<string, string>;
  /** 'coach', or a player's id. */
  to: string;
  text: string;
  kind: string;
  games: number;
  need: number;
  played: number;
  done: number;
}

/** Trouble on its way. */
export interface CareerClock {
  id: string;
  name: string;
  /** What happens when it's full. */
  text: string;
  at: number;
  of: number;
  who?: string;
}

/** Something that's different for some games. */
export interface CareerEffect {
  /** 'line', 'mate', 'rating', 'job', 'learn'. */
  kind: string;
  who?: string;
  key?: string;
  by: number;
  games: number;
  text: string;
}

export interface CareerMoment {
  id: string;
  who: Record<string, string>;
  /** The one he rang about it, what was said, and the answer that was meant. */
  rang?: string;
  said?: string;
  advice?: number;
  /** What it comes from, years ago. */
  from?: string;
}

export interface CareerChoice {
  season: number;
  day: number;
  scene: string;
  title: string;
  /** What he said or did, and what came of it there and then. */
  answer: string;
  after: string;
  /** Whom he rang first, and whether he did as they said. */
  rang?: string;
  took?: boolean;
}

export interface CareerGame {
  season: number;
  day: number;
  /** The game's id, or none in camp. */
  id?: number;
  opponent: TeamId;
  home: boolean;
  /** 'W 3-2', 'L 1-4 OT'. */
  score: string;
  /** 'played', 'simmed', 'scratched', 'hurt', 'camp'. */
  how: string;
  line: string;
  goals: number;
  assists: number;
  toi: number;
  xp: number;
  /** What the coach thought of him before and after. */
  before: number;
  after: number;
  /** What he was asked to do, and whether he did. */
  job?: string;
  done?: boolean;
  /** Only the last few games keep these: what he learned, and what the coach had to say. */
  learned?: Array<{ text: string; xp: number }>;
  notes?: Array<{ text: string; good: boolean }>;
}

export interface CareerOffer {
  teamId: TeamId;
  salary: number;
  years: number;
  /** Where they see him: 'L3'. */
  line: string;
  /** What they say. */
  pitch: string;
  /** 'deal', 'qualifying' (one year, take it or leave it), 'sheet' (his own team may match it) or 'abroad' (a year in Europe). */
  kind?: string;
  /** A year's pay before clauses and years, what it could come to, and how often he may still ask. (Not for him to see.) */
  base?: number;
  most?: number;
  patience?: number;
  longest?: number;
  /** Clauses asked for. */
  noTrade?: boolean;
  bonus?: CareerBonus;
  /** Whose contract is up too, what he'd have to leave on the table to keep him, and whether he does. */
  friend?: PlayerId;
  cut?: number;
  keeps?: boolean;
}

export type OffseasonStage = 'fantasy-draft' | 'draft' | 're-sign' | 'free-agency' | 'training-camp';

/** A new league's fantasy draft: every signed player in one pool, snake order. */
export interface FantasyDraft {
  /** The commissioner has started it (picks run until a manager is on the clock). */
  started: boolean;
  /** Round-1 order (reversed in even rounds). */
  order: TeamId[];
  picks: Array<{ round: number; overall: number; teamId: TeamId; playerId: PlayerId | null }>;
  current: number;
  /** Everyone who went into the pool. */
  pool: PlayerId[];
  /** Where the league goes after the last pick. */
  then: 're-sign' | 'draft' | 'season';
  /** Managers who let the AI pick for them. */
  auto: Record<TeamId, boolean>;
  /** Managers' ranked wish lists (used when they're picked for). */
  lists?: Record<TeamId, PlayerId[]>;
  done?: boolean;
}

export interface DraftPick {
  round: number;
  overall: number;
  /** Team that currently owns the pick (picks become tradeable in Phase 5). */
  teamId: TeamId;
  originalTeamId: TeamId;
  playerId: PlayerId | null;
}

export interface DraftState {
  season: number;
  /** Prospect ids in the class (drafted or not). */
  classIds: PlayerId[];
  picks: DraftPick[];
  /** Index into picks of the pick on the clock; picks.length when done. */
  current: number;
  /** Teams that moved up in the lottery: [teamId, from, to]. */
  lottery: Array<[TeamId, number, number]>;
  /** False until the lottery is drawn (left out: already drawn, as in older saves). */
  lotteryHeld?: boolean;
  /** Lottery teams worst first, with their odds (%) of winning a draw. */
  lotteryOdds?: Array<[TeamId, number]>;
  /** The draw's result, decided when the draft was created and applied when it's held. Never shown before then. */
  lotteryPlan?: { order: TeamId[]; lottery: Array<[TeamId, number, number]> };
  /** When the draw was shown live (ms since epoch): clients reveal it pick by pick from then. */
  lotteryShow?: number;
  /** The draft clock. Absent until the draft is started (or when it's simmed straight through). */
  clock?: DraftClock;
}

/** A game already played out for a simcast; the day's sim uses this result. */
export interface PresimmedGame {
  season: number;
  day: number;
  gameId: number;
  result: GameSummary;
  events?: PlayEvent[];
}

export interface DraftClock {
  /** Time allowed per pick (ms). */
  perPick: number;
  /** The pick (index into picks) and team the clock is running for. */
  pick: number;
  teamId: TeamId;
  /** When the manager on the clock runs out of time (his scouts' choice is taken). */
  deadline: number;
  /** When an AI team on the clock makes its pick. */
  aiAt: number | null;
  /** Paused: the time that was left (ms), and for an AI team, until its pick. */
  paused?: { left: number; aiLeft: number | null };
}

export interface ContractOffer {
  salary: number;
  years: number;
  /** Two-way (a lower AHL salary while in the minors). Left out, the usual default applies (see defaultTwoWay). */
  twoWay?: boolean;
}

export interface OffseasonState {
  /** The season that just ended. */
  season: number;
  stage: OffseasonStage;
  draft: DraftState;
  /** Players whose contracts end this summer, with what they're asking for. */
  expiring: Record<PlayerId, ContractOffer>;
  /** Explicit human decisions on expiring players: false = let him go. (Deals live on player.extension.) */
  resign: Record<PlayerId, boolean>;
  /** RFAs whose team extended a qualifying offer (keeps his rights on a 1-year deal). */
  qualified?: Record<PlayerId, boolean>;
  /** Old saves: free agency ran in three bidding rounds (now days; see faDay). */
  faRound?: number;
  /** Free agency day (1-based, up to FA_DAYS). */
  faDay?: number;
  /** Sealed offers by team. They stand until the player decides (or the team withdraws). */
  bids?: Record<TeamId, Record<PlayerId, ContractOffer>>;
  /** The day each free agent with offers on the table will decide (he listens 3–5 days from the first offer). */
  faClock?: Record<PlayerId, number>;
  /** How many times each free agent has turned down every offer (he lowers his sights each time). */
  faHoldouts?: Record<PlayerId, number>;
  faLog?: FaResult[];
  /** Free agents who turned down every offer they had. */
  faHoldoutLog?: FaHoldout[];
  /** Asking prices for this summer's free agents. */
  freeAgentAsks: Record<PlayerId, ContractOffer>;
  /** Each human team's ranked draft list, used when they're auto-picked for. */
  draftLists?: Record<TeamId, PlayerId[]>;
  /** Rating changes from this summer's development: [before, after]. */
  development: Record<PlayerId, [number, number]>;
  /**
   * How the season just played went for each qualified player: [standard deviations vs. expectation, overall
   * points it added, and (skaters) each part's standing in the order of performance.ts's parts].
   */
  performance?: Record<PlayerId, [number, number] | [number, number, Array<number | null>]>;
  /** Qualified RFAs without a deal: offer sheets during free agency, then arbitration. */
  rfa?: Record<PlayerId, RfaCase>;
  /** Offer sheets tendered this bidding round, by offering team. */
  sheets?: Record<TeamId, Record<PlayerId, ContractOffer>>;
  /** Day of the re-signing week (1–7); free agency opens after day 7. */
  resignDay?: number;
  /** Offers to expiring players, answered on the next day. */
  pendingOffers?: Record<PlayerId, PendingOffer>;
  /** The latest answer from each player a team made an offer to. */
  responses?: Record<PlayerId, OfferResponse>;
  /** Expiring players AI teams have already decided on this week. */
  aiDecided?: Record<PlayerId, boolean>;
}

export interface PendingOffer {
  teamId: TeamId;
  offer: ContractOffer;
  /** Offseason step (re-sign day) when it was made. */
  madeOn: number;
  /** He asked for an extra day to think it over. */
  delayed?: boolean;
}

export interface OfferResponse {
  teamId: TeamId;
  offer: ContractOffer;
  /** Re-sign day the answer arrived. */
  day: number;
  result: 'accept' | 'counter' | 'reject' | 'refuse' | 'considering';
  counter?: ContractOffer;
  message: string;
}

export interface OfferSheet {
  fromTeam: TeamId;
  offer: ContractOffer;
  /** Draft picks (keys) the original team receives if it doesn't match. */
  compensation: string[];
  /** The original team's decision; undecided sheets are settled at the next advance. */
  decision?: 'match' | 'decline';
  round: number;
}

export interface RfaCase {
  teamId: TeamId;
  qualifyingOffer: ContractOffer;
  /** He filed for salary arbitration (heard at the end of free agency). */
  arbitration: boolean;
  status: 'unsigned' | 'signed' | 'awarded' | 'walked' | 'departed';
  award?: ContractOffer;
  sheet?: OfferSheet;
}

/** A player (the team sending him may retain part of his salary: 0 to 0.5) or a draft pick. */
export type TradeAsset = { kind: 'player'; id: PlayerId; retain?: number } | { kind: 'pick'; key: string };

export interface TradeProposal {
  id: string;
  season: number;
  day: number;
  fromTeam: TeamId;
  toTeam: TeamId;
  /** Assets going from fromTeam to toTeam. */
  give: TradeAsset[];
  /** Assets going from toTeam to fromTeam. */
  get: TradeAsset[];
  status: 'pending' | 'awaiting-approval' | 'completed' | 'rejected' | 'withdrawn' | 'vetoed' | 'invalid';
  note?: string;
  resolvedDay?: number;
  /** Set on an offer an AI front office made to a manager. */
  ai?: {
    /** The offer clock (see offerClock) when it was made, and the last day it stands. */
    clock: number;
    expires: number;
    /** The player the call was about. */
    headline: PlayerId;
    /** What their GM said. */
    pitch: string;
  };
}

export type StaffRole = 'coach' | 'scout' | 'trainer';

export interface StaffMember {
  id: string;
  name: string;
  role: StaffRole;
  /** 40 (poor) … 95 (elite). */
  rating: number;
  salary: number;
  yearsLeft: number;
}

export interface TeamFinances {
  season: number;
  homeGames: number;
  attendance: number;
  gate: number;
  media: number;
  sponsorship: number;
  playoffGate: number;
  salaries: number;
  staff: number;
  operations: number;
  /** Running record, used for fan demand. */
  gp: number;
  pts: number;
}

export type OwnerGoal = 'win-now' | 'make-playoffs' | 'develop-youth' | 'turn-profit';

export interface OwnerState {
  goal: OwnerGoal;
  /** 0 … 100. */
  confidence: number;
  lastReview: string | null;
}

export type NewsKind = 'game' | 'milestone' | 'streak' | 'trade' | 'signing' | 'injury' | 'award' | 'playoffs' | 'draft' | 'retirement' | 'hof' | 'owner' | 'staff';

export interface NewsItem {
  id: number;
  season: number;
  day: number;
  kind: NewsKind;
  headline: string;
  teamIds: TeamId[];
  playerIds: PlayerId[];
}

export interface HallOfFamer {
  playerId: PlayerId;
  name: string;
  pos: Position;
  inducted: number;
  seasons: number;
  lastTeamId: TeamId | null;
  summary: string;
}

export interface FaHoldout {
  day: number;
  playerId: PlayerId;
  /** Teams that had offers in (they come off the table). */
  teamIds: TeamId[];
}

export interface FaResult {
  /** Free agency day he signed (older saves: the bidding round). */
  round: number;
  playerId: PlayerId;
  teamId: TeamId;
  offer: ContractOffer;
  /** How many teams had offers in when he decided. */
  bidders: number;
}

export interface NegotiationState {
  season: number;
  teamId: TeamId;
  attempts: number;
  /** Raised by insulting offers. */
  annoyance: number;
}

export interface CareerLine {
  season: number;
  teamId: TeamId | null;
  age: number;
  overall: number;
  skater: SkaterSeasonStats | null;
  goalie: GoalieSeasonStats | null;
  playoffSkater: SkaterSeasonStats | null;
  playoffGoalie: GoalieSeasonStats | null;
  /** A season in junior or the AHL (prospects). */
  minor?: MinorLine | null;
  /** Organization holding his rights that season, for minor-league seasons. */
  orgId?: TeamId | null;
}

/** A prospect's season in junior or the AHL. Goalie fields only for goalies. */
export interface MinorLine {
  league: string;
  /** Club within that league (e.g. "Kingston" in the OHL, or the AHL affiliate). */
  team?: string;
  gp: number;
  g: number;
  a: number;
  pim: number;
  pm: number;
  w?: number;
  l?: number;
  sa?: number;
  ga?: number;
  so?: number;
}

export interface RetiredPlayer {
  id: PlayerId;
  name: string;
  pos: Position;
  birthYear: number;
  retiredAfter: number;
  lastTeamId: TeamId | null;
  peakOverall: number;
  career: CareerLine[];
}

export interface StandingsRow {
  teamId: TeamId;
  gp: number;
  w: number;
  l: number;
  otl: number;
  pts: number;
  rw: number; // regulation wins
  row: number; // regulation + OT wins
  gf: number;
  ga: number;
  pointsPct: number;
  streak: string;
  last10: string;
}

export type NeedTag = 'C' | 'W' | 'D' | 'G' | 'young' | 'prospects' | 'picks' | 'veteran' | 'cap-space';

/** Players and picks a team is shopping, and what it wants back. */
export interface TradeBlock {
  players: PlayerId[];
  picks: string[];
  needs: NeedTag[];
  note?: string;
}
