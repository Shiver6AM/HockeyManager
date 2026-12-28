/**
 * The match contract: what the playable game is sent (MatchSetup) and what it
 * sends back (MatchResult). The shapes are generated from
 * match/contract/match.schema.json into ./contract.ts; this file builds a
 * setup from a league game, turns a stat-sim game into a result (the baseline
 * the playable game is calibrated against), and checks a result for values
 * that can't be right before it is recorded.
 */
import type { LinesSetup, MatchResult, MatchSetup, PlayerSetup, Rules, TeamSetup } from './contract';
import { bodyOf } from './body';
import { gameSeed, teamsPlayingOn, upcomingGames } from './league';
import { completeLines } from './lines';
import { age, overall } from './ratings';
import { deriveSeed, Rng } from './rng';
import { prepareTeamForGame } from './roster';
import { slider } from './sliders';
import { DEFAULT_TACTICS, roleSkills } from './systems';
import { simulateGame, TUNING } from './game';
import type { GameSummary, League, PlayableRules, Player, PlayEvent, ScheduledGame, Team } from './types';

export const MATCH_SCHEMA_VERSION = 1 as const;

export type Difficulty = MatchSetup['difficulty'];
export type MatchSide = 'home' | 'away';

export interface MatchSetupOptions {
  difficulty?: Difficulty;
  /** The side a person plays; null (the default) for AI against AI. */
  controlledSide?: MatchSide | null;
  /** Minutes in a period (a league game's 20 unless the player asks for a shorter one). */
  periodMinutes?: number;
}

export const DIFFICULTIES: Difficulty[] = ['rookie', 'pro', 'allstar', 'superstar'];
/** Period lengths the desktop app offers. */
export const PERIOD_MINUTES = [3, 5, 10, 20];
export const PLAYABLE_DEFAULTS: PlayableRules = { on: true, minDifficulty: 'rookie', minMinutes: 5, hours: 3, versusManagers: false };

export function playableRules(league: League): PlayableRules {
  return { ...PLAYABLE_DEFAULTS, ...(league.settings.playable ?? {}) };
}

export interface PlayableGame {
  game: ScheduledGame;
  side: MatchSide;
  /** Game days until the league gets to it; 0 is the next day to be simmed, the only one that can be played now. */
  inDays: number;
  /** Why it can't be played now, or null. */
  why: string | null;
}

/**
 * This team's next game, and whether its manager can play it himself now. Against another manager's team that takes the commissioner's leave,
 * unless the two of them play it together, online.
 */
export function nextPlayable(league: League, teamId: string, bothManagers = false): PlayableGame | null {
  const mine = (g: ScheduledGame) => g.home === teamId || g.away === teamId;
  let game = upcomingGames(league).find(mine) ?? null;
  if (!game && league.phase === 'regular-season') {
    for (const g of league.schedule) if (mine(g) && !g.result && g.day >= league.day && (!game || g.day < game.day)) game = g;
  }
  if (!game) return null;
  const side: MatchSide = game.home === teamId ? 'home' : 'away';
  const other = league.teams[side === 'home' ? game.away : game.home];
  const rules = playableRules(league);
  const inDays = game.day - league.day;
  const why = !rules.on
    ? 'The commissioner has turned played games off'
    : inDays > 0
      ? `The league gets to it in ${inDays} day${inDays === 1 ? '' : 's'}`
      : other.controller.kind === 'human' && !rules.versusManagers && !bothManagers
        ? `${other.city} has a manager too, so the sim plays this one`
        : league.presimmed?.some((x) => x.gameId === game.id && x.season === league.season && x.day === league.day)
          ? 'This game has already been played'
          : null;
  return { game, side, inDays, why };
}

export function matchIdFor(league: League, gameId: number): string {
  return `${league.id}:${league.season}:${gameId}`;
}

/** A game of this season: regular season, a playoff game already played, or the next day's playoff games. */
export function findGame(league: League, gameId: number): ScheduledGame | null {
  const g = league.schedule.find((x) => x.id === gameId) ?? upcomingGames(league).find((x) => x.id === gameId);
  if (g) return g;
  for (const round of league.playoffs?.rounds ?? []) {
    for (const s of round) {
      const pg = s.games.find((x) => x.id === gameId);
      if (pg) return pg;
    }
  }
  return null;
}

/** Sliders only sent when they're changed, and what the match calls them. */
const MATCH_SLIDERS = [
  ['contact', 'contact'], ['hitting', 'hitting'], ['pace', 'skating'], ['shotPower', 'shotPower'], ['bounce', 'bounce'], ['glide', 'glide'],
  ['nets', 'nets'], ['blocking', 'blocking'], ['powerPlay', 'powerPlay'], ['faceoffs', 'faceoffs'], ['fatigue', 'fatigue'],
] as const;

/** The rules a game is played under, from its type and the commissioner's sliders. */
export function matchRules(league: League, playoff: boolean): Rules {
  // How the match itself plays: only what the commissioner has changed is sent.
  const played: Partial<Rules['sliders']> = {};
  for (const [from, to] of MATCH_SLIDERS) {
    const v = slider(league, from);
    if (v !== 1) played[to] = v;
  }
  return {
    periods: 3,
    periodSeconds: 1200,
    // Regular season: one 5-minute 3-on-3 period, then a shootout. Playoffs: 20-minute 5-on-5 periods until a goal.
    overtime: playoff ? { skaters: 5, periodSeconds: 1200, maxPeriods: null } : { skaters: 3, periodSeconds: 300, maxPeriods: 1 },
    shootout: !playoff,
    sliders: {
      injuryRate: slider(league, 'injuryRate') * slider(league, 'matchInjuries'),
      injuryLength: slider(league, 'injuryLength'),
      scoring: slider(league, 'scoring'),
      penalties: slider(league, 'penalties'),
      fights: slider(league, 'fights'),
      homeIce: slider(league, 'homeIce'),
      randomness: slider(league, 'randomness'),
      ...played,
    },
  };
}

function playerSetup(league: League, p: Player): PlayerSetup {
  const body = bodyOf(p, league.season);
  const out: PlayerSetup = {
    id: p.id,
    firstName: p.firstName,
    lastName: p.lastName,
    number: null,
    pos: p.pos,
    altPos: p.altPos ?? [],
    shoots: p.shoots,
    age: age(p, league.season),
    heightIn: body.height,
    weightLb: body.weight,
    archetype: p.archetype,
    overall: overall(p),
    traits: { ...(p.traits ?? {}) },
    hidden: { consistency: p.hidden.consistency, injuryProneness: p.hidden.injuryProneness },
  };
  if (p.skater) {
    out.skater = { ...p.skater };
    out.roleSkills = roleSkills(p);
  }
  if (p.goalie) out.goalie = { ...p.goalie };
  if (p.look) out.look = p.look;
  return out;
}

function teamSetup(league: League, team: Team, seed: number, side: MatchSide, playoff: boolean, backToBack: boolean): TeamSetup {
  const tactics = { ...DEFAULT_TACTICS, ...(team.tactics ?? {}) };
  const dressedSkaters = [...team.lines.forwards.flat(), ...team.lines.defense.flat()].map((id) => league.players[id]);
  const L = completeLines(team.lines, dressedSkaters, tactics);
  const lines: LinesSetup = {
    forwards: L.forwards.map((u) => [...u]),
    defense: L.defense.map((u) => [...u]),
    goalies: [...L.goalies],
    pp: L.pp.map((u) => [...u]),
    pk: L.pk.map((u) => [...u]),
    fourOnFour: (L.fourOnFour ?? []).map((u) => [...u]),
    threeOnThree: (L.threeOnThree ?? []).map((u) => [...u]),
    pp4: [...(L.pp4 ?? [])],
    pk3: [...(L.pk3 ?? [])],
    extraAttacker: [...(L.extraAttacker ?? [])],
    shootout: [...(L.shootout ?? [])],
  };
  // Who starts in goal: the same odds the stat sim uses, drawn from the match seed.
  const rng = new Rng(deriveSeed(seed, `starting-goalie:${side}`));
  const backupStarts = !playoff && L.goalies.length > 1 && rng.chance(backToBack ? TUNING.backupStartBackToBack : TUNING.backupStartChance);
  const ids = [...new Set([...dressedSkaters.map((p) => p.id), ...L.goalies])];
  return {
    id: team.id,
    city: team.city,
    name: team.name,
    abbr: team.abbr,
    colors: [team.colors[0], team.colors[1]],
    ...(league.designs?.[team.id] ? { design: league.designs[team.id] } : {}),
    tactics: {
      forecheck: tactics.forecheck,
      offense: tactics.offense,
      pp: tactics.pp,
      pk: tactics.pk,
      fUsage: tactics.fUsage ?? 'balanced',
      dUsage: tactics.dUsage ?? 'balanced',
    },
    lines,
    startingGoalie: backupStarts ? L.goalies[1] : L.goalies[0],
    backToBack,
    players: ids.map((id) => playerSetup(league, league.players[id])),
  };
}

/**
 * Everything the playable game needs to play one of this season's games.
 * Like the day's sim, this first gets both teams ready (healthy lineups, AI
 * lines), which changes the league: call it on a copy unless the game is
 * really about to be played.
 */
export function buildMatchSetup(league: League, gameId: number, opts: MatchSetupOptions = {}): MatchSetup {
  const g = findGame(league, gameId);
  if (!g) throw new Error(`No game ${gameId} this season`);
  if (g.result) throw new Error(`Game ${gameId} has already been played`);
  const playoff = !!g.seriesId;
  const home = league.teams[g.home];
  const away = league.teams[g.away];
  prepareTeamForGame(league, home);
  prepareTeamForGame(league, away);
  const yesterday = teamsPlayingOn(league, g.day - 1);
  const seed = gameSeed(league, g.id) >>> 0;
  return {
    kind: 'MatchSetup',
    schemaVersion: MATCH_SCHEMA_VERSION,
    matchId: matchIdFor(league, g.id),
    seed,
    league: { id: league.id, name: league.name, season: league.season, day: g.day },
    game: { id: g.id, playoff, ...(g.seriesId ? { seriesId: g.seriesId, gameNumber: g.gameNumber } : {}) },
    rules: { ...matchRules(league, playoff), ...(opts.periodMinutes ? { periodSeconds: opts.periodMinutes * 60 } : {}) },
    difficulty: opts.difficulty ?? 'pro',
    controlledSide: opts.controlledSide ?? null,
    home: teamSetup(league, home, seed, 'home', playoff, yesterday.has(g.home)),
    away: teamSetup(league, away, seed, 'away', playoff, yesterday.has(g.away)),
  };
}

/**
 * Play a set-up game with the statistical sim and report it as a MatchResult:
 * the baseline the playable game's results are compared with. The league must
 * be the one the setup was built from, with both teams still prepared.
 */
export function statSimResult(league: League, setup: MatchSetup): MatchResult {
  const events: PlayEvent[] = [];
  const res = simulateGame(league, league.teams[setup.home.id], league.teams[setup.away.id], setup.seed, {
    playoff: setup.game.playoff,
    homeBackToBack: setup.home.backToBack,
    awayBackToBack: setup.away.backToBack,
    pbp: events,
  });
  return {
    kind: 'MatchResult',
    schemaVersion: MATCH_SCHEMA_VERSION,
    matchId: setup.matchId,
    seed: setup.seed,
    producer: { name: 'stat-sim', version: '1' },
    difficulty: setup.difficulty,
    controlledSide: setup.controlledSide,
    ...(setup.people ? { people: setup.people } : {}),
    homeScore: res.homeScore,
    awayScore: res.awayScore,
    overtime: res.overtime,
    shootout: res.shootout,
    box: res.box as MatchResult['box'],
    events: events as MatchResult['events'],
  };
}

/** A result in the shape a simmed game's result is stored in. */
export function matchResultToSummary(r: MatchResult): GameSummary {
  return { homeScore: r.homeScore, awayScore: r.awayScore, overtime: r.overtime, shootout: r.shootout, box: r.box as GameSummary['box'] };
}

/** What the league books for a game a manager has played: the day's sim uses it instead of simming the game. */
export function bookPlayedGame(league: League, gameId: number, r: MatchResult, by: string): void {
  league.presimmed = [
    ...(league.presimmed ?? []).filter((x) => x.season === league.season && x.day === league.day && x.gameId !== gameId),
    {
      season: league.season,
      day: league.day,
      gameId,
      result: { ...matchResultToSummary(r), played: { by, side: r.controlledSide ?? 'home', difficulty: r.difficulty } },
      events: r.events as PlayEvent[], // (so the league can watch it as a simcast)
    },
  ];
}

/** Longest a game under these rules can last, in seconds. */
export function maxGameSeconds(rules: Rules): number {
  const otPeriods = rules.overtime.maxPeriods ?? 10;
  return rules.periods * rules.periodSeconds + otPeriods * rules.overtime.periodSeconds;
}

/**
 * Problems with a result, checked against the setup it was played from: an
 * empty list means it can be recorded. Catches results that don't add up, list
 * players who weren't dressed, or are impossible for a hockey game.
 */
export function validateMatchResult(setup: MatchSetup, r: MatchResult): string[] {
  const out: string[] = [];
  const bad = (msg: string) => out.push(msg);
  if (r.matchId !== setup.matchId) bad(`matchId ${r.matchId} is not ${setup.matchId}`);
  if (r.seed !== setup.seed) bad('seed does not match the setup');
  if (r.difficulty !== setup.difficulty) bad('difficulty does not match the setup');
  if (r.controlledSide !== setup.controlledSide) bad('controlled side does not match the setup');
  const who = (m: { people?: MatchSetup['people'] }) => JSON.stringify((m.people ?? []).map((p) => [p.side, p.name, p.position ?? null]));
  if (who(r) !== who(setup)) bad('the people playing do not match the setup');

  const b = r.box;
  const teamOf = new Map<string, MatchSide>();
  for (const side of ['home', 'away'] as const) for (const p of setup[side].players) teamOf.set(p.id, side);
  const teamIdOf = { home: setup.home.id, away: setup.away.id };
  const sideOfTeam = (teamId: string): MatchSide | null => (teamId === setup.home.id ? 'home' : teamId === setup.away.id ? 'away' : null);
  const known = (id: string, where: string, side?: MatchSide) => {
    const s = teamOf.get(id);
    if (!s) bad(`${where}: ${id} is not in the setup`);
    else if (side && s !== side) bad(`${where}: ${id} plays for the other team`);
  };

  // Scores, overtime and shootout.
  if (r.homeScore !== b.home.goals || r.awayScore !== b.away.goals) bad('score does not match the box score');
  if (r.overtime !== b.overtime || r.shootout !== b.shootout) bad('overtime / shootout flags do not match the box score');
  if (r.homeScore === r.awayScore) bad('the game ended tied');
  if (r.shootout && !r.overtime) bad('a shootout without overtime');
  if (r.shootout && !setup.rules.shootout) bad('a shootout under rules that have none');
  if (r.shootout && Math.abs(r.homeScore - r.awayScore) !== 1) bad('a shootout win is by exactly one');
  if (r.overtime && !r.shootout && Math.abs(r.homeScore - r.awayScore) !== 1) bad('an overtime win is by exactly one');
  const soWinner: MatchSide | null = r.shootout ? (r.homeScore > r.awayScore ? 'home' : 'away') : null;

  // Goals add up: events, period totals, skater lines (a shootout adds one goal with no event).
  for (const side of ['home', 'away'] as const) {
    const line = b[side];
    const played = line.goals - (soWinner === side ? 1 : 0);
    const events = b.goals.filter((g) => g.teamId === teamIdOf[side]).length;
    if (events !== played) bad(`${side}: ${events} goal events for ${played} goals`);
    // periodGoals counts regulation periods only.
    const regulation = b.goals.filter((g) => g.teamId === teamIdOf[side] && g.period <= setup.rules.periods).length;
    const periodSum = line.periodGoals.reduce((a, x) => a + x, 0);
    if (line.periodGoals.length !== setup.rules.periods) bad(`${side}: periodGoals has ${line.periodGoals.length} periods`);
    if (periodSum !== regulation) bad(`${side}: period goals add up to ${periodSum}, not ${regulation}`);
    const skaterGoals = b.rosters[side].reduce((a, id) => a + (b.skaters[id]?.g ?? 0), 0);
    if (skaterGoals > played) bad(`${side}: skaters have ${skaterGoals} goals, the team ${played}`);
    if (played > line.shots) bad(`${side}: more goals than shots`);
    if (line.shots > line.attempts) bad(`${side}: more shots than attempts`);
    if (line.ppGoals > line.ppOpps) bad(`${side}: more power-play goals than power plays`);
    if (line.shots > 90) bad(`${side}: ${line.shots} shots is not believable`);
  }

  // Each skater's goals and assists are the ones in the goal list, and one goalie a side has the decision.
  const tally = new Map<string, { g: number; a: number }>();
  const credit = (id: string, k: 'g' | 'a') => {
    const t = tally.get(id) ?? { g: 0, a: 0 };
    t[k]++;
    tally.set(id, t);
  };
  for (const g of b.goals) {
    credit(g.scorer, 'g');
    for (const a of g.assists) credit(a, 'a');
  }
  for (const [id, s] of Object.entries(b.skaters)) {
    const t = tally.get(id) ?? { g: 0, a: 0 };
    if (s.g !== t.g || s.a !== t.a) bad(`skater ${id} has ${s.g} goals and ${s.a} assists, the goal list ${t.g} and ${t.a}`);
  }
  for (const side of ['home', 'away'] as const) {
    const won = side === 'home' ? r.homeScore > r.awayScore : r.awayScore > r.homeScore;
    const decisions = Object.entries(b.goalies).flatMap(([id, g]) => (teamOf.get(id) === side && g.decision ? [g.decision] : []));
    if (decisions.length !== 1 || (decisions[0] === 'W') !== won) bad(`${side}: goalie decisions are ${decisions.join(', ') || 'missing'}`);
  }

  // Everyone in the box score was dressed for the right team.
  for (const side of ['home', 'away'] as const) for (const id of b.rosters[side]) known(id, `${side} roster`, side);
  const dressed = new Set([...b.rosters.home, ...b.rosters.away]);
  const longest = maxGameSeconds(setup.rules);
  for (const [id, s] of Object.entries(b.skaters)) {
    if (!dressed.has(id)) bad(`skater ${id} has a line but was not dressed`);
    if (s.toi > longest) bad(`skater ${id} played ${s.toi}s, longer than the game can last`);
    if (s.sog > s.att) bad(`skater ${id} has more shots than attempts`);
  }
  for (const [id, g] of Object.entries(b.goalies)) {
    if (!dressed.has(id)) bad(`goalie ${id} has a line but was not dressed`);
    if (g.ga > g.sa) bad(`goalie ${id} allowed more goals than shots`);
    if (g.toi > longest) bad(`goalie ${id} played longer than the game can last`);
  }
  for (const g of b.goals) {
    const side = sideOfTeam(g.teamId);
    if (!side) {
      bad(`goal by unknown team ${g.teamId}`);
      continue;
    }
    known(g.scorer, 'goal scorer', side);
    for (const a of g.assists) known(a, 'assist', side);
    if (g.assists.length > 2) bad('a goal with more than two assists');
    if (g.assists.includes(g.scorer) || new Set(g.assists).size !== g.assists.length) bad('a goal assisted by its scorer or twice by one player');
    if (g.period > setup.rules.periods + (setup.rules.overtime.maxPeriods ?? 10)) bad(`goal in period ${g.period}`);
  }
  for (const p of b.penalties) {
    const side = sideOfTeam(p.teamId);
    if (!side) bad(`penalty to unknown team ${p.teamId}`);
    else known(p.playerId, 'penalty', side);
  }
  for (const i of b.injuries) {
    const side = sideOfTeam(i.teamId);
    if (!side) bad(`injury on unknown team ${i.teamId}`);
    else known(i.playerId, 'injury', side);
  }
  if (b.gwg) known(b.gwg, 'game-winning goal');
  for (const s of b.stars) known(s, 'star');
  return out;
}
