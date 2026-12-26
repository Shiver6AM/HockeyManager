/**
 * Phase 45: the playable-match contract (build plan stage 1). MatchSetup and
 * MatchResult are defined by match/contract/match.schema.json; sim-core builds
 * setups from league games, turns stat-sim games into results, and checks
 * results before they could be recorded.
 */
import { readdirSync, readFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import { describe, expect, it } from 'vitest';
import {
  advanceDays,
  advanceToPlayoffs,
  buildMatchSetup,
  generateLeague,
  matchResultToSummary,
  statSimResult,
  upcomingGames,
  validateMatchResult,
  type Contract,
} from '@hockey-gm/sim-core';
import { matchResultSchema } from '../src/play';
import { generateContractTypes } from '../../../tools/contract-types';
import { checkMatches, contractValidators } from '../../../tools/check-match';

const root = fileURLToPath(new URL('../../../', import.meta.url));
const fixtures = `${root}match/fixtures`;
const v = contractValidators();
const clone = <T>(x: T): T => JSON.parse(JSON.stringify(x));

function setupAndResult(seed: number, days = 5) {
  const L = generateLeague({ seed });
  advanceDays(L, days);
  const g = upcomingGames(L)[0];
  const setup = buildMatchSetup(L, g.id);
  const result = statSimResult(L, setup);
  return { L, g, setup, result };
}

describe('phase 45: match contract', () => {
  it('keeps the generated TypeScript types in step with the schema', async () => {
    // Compare without line endings: a Windows checkout (core.autocrlf) has CRLF, the generator writes LF.
    const lf = (t: string) => t.replace(/\r\n/g, '\n');
    const current = readFileSync(`${root}packages/sim-core/src/contract.ts`, 'utf8');
    expect(lf(await generateContractTypes())).toBe(lf(current));
  });

  it('has fixtures that match the schema and pass the result checks', () => {
    const files = readdirSync(fixtures).filter((f) => f.endsWith('.result.json'));
    expect(files.length).toBeGreaterThanOrEqual(3);
    for (const f of files) {
      const result = JSON.parse(readFileSync(`${fixtures}/${f}`, 'utf8'));
      const setup = JSON.parse(readFileSync(`${fixtures}/${f.replace('.result.', '.setup.')}`, 'utf8'));
      expect(v.setup(setup), JSON.stringify(v.setup.errors)).toBe(true);
      expect(v.result(result), JSON.stringify(v.result.errors)).toBe(true);
      expect(validateMatchResult(setup, result)).toEqual([]);
    }
    const out = checkMatches([fixtures], { quiet: true });
    expect(out.problems).toEqual([]);
    expect(out.files).toBe(files.length);
  });

  it('takes a list of the people playing, and does without one', () => {
    const { setup, result } = setupAndResult(4501);
    expect('people' in setup || 'people' in result).toBe(false);
    const people: Contract.Person[] = [{ side: 'home', name: 'Ann' }, { side: 'away', name: 'Bob', position: 'LD' }];
    const s = { ...setup, controlledSide: null, people };
    const r = { ...result, controlledSide: null, people: clone(people) };
    expect(v.setup(s), JSON.stringify(v.setup.errors)).toBe(true);
    expect(v.result(r), JSON.stringify(v.result.errors)).toBe(true);
    expect(matchResultSchema.safeParse(r).success).toBe(true);
    expect(matchResultSchema.safeParse(result).success).toBe(true);
    expect(validateMatchResult(s, r)).toEqual([]);
    expect(v.setup({ ...s, people: [{ side: 'home', name: 'Ann', position: 'G' }] })).toBe(false);
  });

  it('builds a setup that has every player its lines name', () => {
    const { setup } = setupAndResult(4501);
    expect(v.setup(setup), JSON.stringify(v.setup.errors)).toBe(true);
    for (const side of ['home', 'away'] as const) {
      const t = setup[side];
      const ids = new Set(t.players.map((p) => p.id));
      const named = [
        ...t.lines.forwards.flat(), ...t.lines.defense.flat(), ...t.lines.goalies, ...t.lines.pp.flat(), ...t.lines.pk.flat(),
        ...t.lines.fourOnFour.flat(), ...t.lines.threeOnThree.flat(), ...t.lines.pp4, ...t.lines.pk3, ...t.lines.extraAttacker, ...t.lines.shootout,
      ];
      for (const id of named) expect(ids.has(id), `${side} ${id}`).toBe(true);
      expect(t.players.filter((p) => p.pos === 'G').length).toBe(2);
      expect(t.players.length).toBe(20);
      expect(t.lines.goalies).toContain(t.startingGoalie);
      for (const p of t.players) {
        expect(p.heightIn).toBeGreaterThan(60);
        if (p.pos === 'G') expect(p.goalie).toBeDefined();
        else expect(p.skater && p.roleSkills).toBeTruthy();
      }
    }
    expect(setup.rules.overtime).toEqual({ skaters: 3, periodSeconds: 300, maxPeriods: 1 });
    expect(setup.rules.shootout).toBe(true);
  });

  it('builds the same setup from the same league every time', () => {
    const a = setupAndResult(4502, 12);
    const b = setupAndResult(4502, 12);
    expect(JSON.stringify(b.setup)).toBe(JSON.stringify(a.setup));
    expect(JSON.stringify(b.result)).toBe(JSON.stringify(a.result));
  });

  it('sets playoff games up with sudden-death overtime and no shootout', () => {
    const L = generateLeague({ seed: 4503 });
    advanceToPlayoffs(L);
    // The first playoff game day may be a day or two away.
    for (let i = 0; i < 5 && upcomingGames(L).length === 0; i++) advanceDays(L, 1);
    const g = upcomingGames(L)[0];
    const setup = buildMatchSetup(L, g.id, { controlledSide: 'away', difficulty: 'superstar' });
    expect(v.setup(setup), JSON.stringify(v.setup.errors)).toBe(true);
    expect(setup.game.playoff).toBe(true);
    expect(setup.game.seriesId).toBe(g.seriesId);
    expect(setup.rules.overtime).toEqual({ skaters: 5, periodSeconds: 1200, maxPeriods: null });
    expect(setup.rules.shootout).toBe(false);
    expect(setup.controlledSide).toBe('away');
  });

  it('passes every stat-sim game of a day through the checks', () => {
    const L = generateLeague({ seed: 4504 });
    advanceDays(L, 20);
    let n = 0;
    for (let day = 0; day < 4; day++) {
      for (const g of upcomingGames(L)) {
        const setup = buildMatchSetup(L, g.id);
        const result = statSimResult(L, setup);
        expect(v.result(result), JSON.stringify(v.result.errors)).toBe(true);
        expect(validateMatchResult(setup, result)).toEqual([]);
        n++;
      }
      advanceDays(L, 1);
    }
    expect(n).toBeGreaterThan(20);
  });

  it('gives the stat sim the same result the day sim records', () => {
    const { L, g, result } = setupAndResult(4505, 8);
    advanceDays(L, 1);
    const played = L.schedule.find((x) => x.id === g.id)!.result!;
    const summary = matchResultToSummary(result);
    expect([summary.homeScore, summary.awayScore, summary.overtime]).toEqual([played.homeScore, played.awayScore, played.overtime]);
    expect(summary.box.skaters).toEqual(played.box.skaters);
  });

  it('rejects results that cannot be right', () => {
    const { setup, result } = setupAndResult(4506);
    const broken = (fn: (r: Contract.MatchResult) => void) => {
      const r = clone(result);
      fn(r);
      return validateMatchResult(setup, r);
    };
    expect(broken((r) => (r.matchId = 'other'))).not.toEqual([]);
    expect(broken((r) => (r.homeScore += 1))).not.toEqual([]);
    expect(broken((r) => {
      r.awayScore = r.homeScore;
      r.box.away.goals = r.homeScore;
    })).not.toEqual([]);
    expect(broken((r) => (r.people = [{ side: 'home', name: 'Someone' }]))).not.toEqual([]);
    // A goal credited to a player from the other team.
    expect(broken((r) => {
      const g = r.box.goals[0];
      if (!g) throw new Error('need a goal');
      const sideOfGoal = g.teamId === setup.home.id ? 'away' : 'home';
      g.scorer = setup[sideOfGoal].players.find((p) => p.pos !== 'G')!.id;
    }).some((m) => m.includes('other team'))).toBe(true);
    // Someone who was never in the setup.
    expect(broken((r) => (r.box.stars[0] = 'nobody')).some((m) => m.includes('not in the setup'))).toBe(true);
    // A skater who played longer than a game can last.
    expect(broken((r) => {
      const id = r.box.rosters.home[0];
      r.box.skaters[id].toi = 99_999;
    }).some((m) => m.includes('longer than the game'))).toBe(true);
    // A shootout in a playoff game.
    const playoffSetup = clone(setup);
    playoffSetup.rules.shootout = false;
    const so = clone(result);
    so.overtime = so.shootout = so.box.overtime = so.box.shootout = true;
    expect(validateMatchResult(playoffSetup, so).some((m) => m.includes('rules that have none'))).toBe(true);
  });
});
