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
import type { GameSummary, League, Player, PlayEvent, ScheduledGame, Team } from './types';

export const MATCH_SCHEMA_VERSION = 1 as const;

export type Difficulty = MatchSetup['difficulty'];
export type MatchSide = 'home' | 'away';

export interface MatchSetupOptions {
  difficulty?: Difficulty;
  /** The side a person plays; null (the default) for AI against AI. */
  controlledSide?: MatchSide | null;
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

/** The rules a game is played under, from its type and the commissioner's sliders. */
export function matchRules(league: League, playoff: boolean): Rules {
  return {
    periods: 3,
    periodSeconds: 1200,
    // Regular season: one 5-minute 3-on-3 period, then a shootout. Playoffs: 20-minute 5-on-5 periods until a goal.
    overtime: playoff ? { skaters: 5, periodSeconds: 1200, maxPeriods: null } : { skaters: 3, periodSeconds: 300, maxPeriods: 1 },
    shootout: !playoff,
    sliders: {
      injuryRate: slider(league, 'injuryRate'),
      injuryLength: slider(league, 'injuryLength'),
      scoring: slider(league, 'scoring'),
      penalties: slider(league, 'penalties'),
      fights: slider(league, 'fights'),
      homeIce: slider(league, 'homeIce'),
      randomness: slider(league, 'randomness'),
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
    rules: matchRules(league, playoff),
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
