/**
 * A season's games played out step by step, for comparing the two engines. season/core/ReferenceSeason.cs is its twin and
 * has to do the same things in the same order. Only what stage S2 of the port covers happens in it: games, lineups,
 * injuries, waivers and call-ups.
 */
import {
  aiRosterMoves,
  altPositions,
  askingContract,
  balanceRoster,
  buildSchedule,
  buyoutTerms,
  ensureLeagueLife,
  freeAgents,
  generateLeague,
  generatePlayer,
  healInjuries,
  lastDay,
  marketValue,
  playAndRecord,
  prepareTeamForGame,
  processWaivers,
  qualifyingOffer,
  refreshTraits,
  returnInjuryCallUps,
  Rng,
  ROLES,
  roleSkills,
  salaryPaid,
  simulateGame,
  standings,
  teamsPlayingOn,
  type GameSummary,
  type League,
  type PlayEvent,
  type Position,
} from '../packages/sim-core/src/index';
import { hashString } from '../packages/sim-core/src/rng';
import { canonical, type Shape } from './season-types';

const as = (name: string): Shape => ({ kind: 'object', name });
const list = (xs: unknown[], name: string) => JSON.stringify(xs.map((x) => canonical(x, as(name))));

/**
 * A league about to start, in canonical form (so both engines start from the very same document). `sim` is the commissioner's
 * sliders; a league with some has no free agents either, so that teams run out of players and have to make some up.
 */
export function startingLeague(seed: number, sim?: Record<string, number>): League {
  const L = generateLeague({ seed, name: 'Reference season', humans: { HAL: 'user-1', QUE: 'user-2', VIC: 'user-3' } });
  ensureLeagueLife(L);
  // One manager sets his own lines, badly, with systems of his own and special units still to be filled in...
  const own = L.teams.HAL;
  own.tactics = { forecheck: 'aggressive', offense: 'rush', pp: '1-3-1', pk: 'diamond', fUsage: 'top-heavy', dUsage: 'top2' };
  const [first, second] = own.lines.forwards;
  [first[0], second[1]] = [second[1], first[0]];
  own.lines = { forwards: own.lines.forwards, defense: own.lines.defense, goalies: own.lines.goalies, pp: own.lines.pp, pk: own.lines.pk };
  // ...one leaves them to his assistant coach but places some players himself...
  const coached = L.teams.QUE;
  coached.autoLines = true;
  coached.tactics = { forecheck: 'trap', offense: 'crash', pp: 'overload', pk: 'aggressive', fUsage: 'roll4', dUsage: 'top4' };
  const at = (pos: string, i: number) => coached.roster.filter((id) => L.players[id].pos === pos && !L.players[id].farm)[i];
  coached.linePins = { [at('C', 0)]: { slot: 'bottom6' }, [at('LW', 1)]: { slot: 'scratch' }, [at('D', 1)]: { slot: 'P3' }, [at('C', 1)]: { pos: 'RW', slot: 'top6' }, [at('G', 1)]: { slot: 'G1' } };
  // ...and VIC's is as it was generated. The AI has the rest.
  if (sim) {
    L.settings.sim = sim;
    for (const p of freeAgents(L)) delete L.players[p.id];
  }
  return JSON.parse(JSON.stringify(canonical(L))) as League;
}

function day(L: League): GameSummary[] {
  if (L.day > 0) {
    const back = healInjuries(L);
    processWaivers(L);
    for (const t of Object.values(L.teams)) {
      returnInjuryCallUps(L, t, back.filter((p) => p.teamId === t.id && !p.farm));
      balanceRoster(L, t);
    }
  }
  const yesterday = teamsPlayingOn(L, L.day - 1);
  const results = L.schedule.filter((g) => g.day === L.day && !g.result).map((g) => playAndRecord(L, g, false, yesterday).res);
  if (L.day % 7 === 6) for (const t of Object.values(L.teams)) aiRosterMoves(L, t);
  L.day++;
  return results;
}

/** Each step's name and what came of it, as a canonical document. The league is played to the end of its schedule. */
export function* seasonSteps(L: League): Generator<[string, string]> {
  yield ['schedule', list(buildSchedule(Object.values(L.teams), new Rng(L.seed + 5)), 'ScheduledGame')];
  yield ['players', list(Array.from({ length: 400 }, (_, i) => {
    const p = generatePlayer(new Rng(L.seed + i), (['C', 'LW', 'RW', 'D', 'G'] as Position[])[i % 5], 45 + (i % 53), L.season, i % 4 === 0 ? 18 + (i % 21) : undefined, i % 40 === 1 ? 'Generational' : undefined);
    p.id = `x${i}`;
    p.altPos = altPositions(L, p);
    refreshTraits(p);
    return p;
  }), 'Player')];
  yield ['skills', JSON.stringify(Object.values(L.players).map((p) => {
    const roles = roleSkills(p);
    const ask = askingContract(L, p);
    return [...ROLES.map((r) => roles[r]), marketValue(p, L.season), ask.salary, ask.years, salaryPaid(p), buyoutTerms(L, p)?.perSeason ?? 0, qualifyingOffer(p, L).salary];
  }))];
  for (const last = lastDay(L); L.day <= last; ) {
    const name = `day ${L.day}`;
    yield [name, list(day(L), 'GameSummary')];
  }
  yield ['standings', JSON.stringify(standings(L).map((r) => [r.teamId, r.streak, r.last10, r.gp, r.w, r.l, r.otl, r.pts, r.rw, r.row, r.gf, r.ga, r.pointsPct]))];
  for (const t of Object.values(L.teams)) prepareTeamForGame(L, t);
  yield ['league', JSON.stringify(canonical(L))];

  // Games that count for nothing, with a play-by-play: every other one by play-off rules.
  const teams = Object.values(L.teams);
  for (let i = 0; i < 60; i++) {
    const pbp: PlayEvent[] = [];
    const res = simulateGame(L, teams[i % 32], teams[(i * 7 + 5) % 32], 1000 + i, { playoff: i % 2 === 0, homeBackToBack: i % 3 === 0, awayBackToBack: i % 5 === 0, pbp });
    yield [`game ${i}`, JSON.stringify([canonical(res, as('GameSummary')), ...pbp.map((e) => canonical(e, as('PlayEvent')))])];
  }
}

/** The steps as they're kept for the tests: each one's name and a hash of it. */
export const seasonHashes = (L: League): string => [...seasonSteps(L)].map(([name, text]) => `${name}\t${hashString(text)}\n`).join('');
