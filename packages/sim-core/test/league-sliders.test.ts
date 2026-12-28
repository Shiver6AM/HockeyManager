import { readFileSync } from 'node:fs';
import { describe, expect, it } from 'vitest';
import {
  advanceDays,
  aiMargin,
  apparentPotential,
  askingContract,
  capGrowth,
  generateDraftClass,
  generateLeague,
  matchRules,
  scoutedPotential,
  SIM_SLIDERS,
  type League,
  type SimSliders,
} from '../src/index';

const league = (sim: SimSliders = {}, humans?: Record<string, string>): League => {
  const L = generateLeague({ seed: 5901, humans });
  L.settings.sim = sim;
  return L;
};

/** What happens in the first days of a season, both teams together, per game. */
function played(sim: SimSliders, days = 25) {
  const L = league(sim);
  const games = advanceDays(L, days).games.map((g) => g.result!.box);
  const per = (f: (t: (typeof games)[0]['home']) => number) => games.reduce((s, b) => s + f(b.home) + f(b.away), 0) / games.length;
  return { hits: per((t) => t.hits), blocks: per((t) => t.blocks), attempts: per((t) => t.attempts), pp: per((t) => t.ppGoals) / per((t) => t.ppOpps) };
}

describe('league sliders', () => {
  it('are the same in both engines, each with a group, an explanation and 1 within its limits', () => {
    const cs = readFileSync(new URL('../../../season/core/Engine/Sliders.cs', import.meta.url), 'utf8');
    const theirs = [...cs.matchAll(/new Def\("(\w+)", "([^"]+)", "([^"]+)", ([\d.]+), ([\d.]+), ([\d.]+), "([^"]+)"\)/g)].map((m) => [m[1], m[2], m[3], +m[4], +m[5], +m[6], m[7]]);
    expect(theirs).toEqual(Object.entries(SIM_SLIDERS).map(([k, d]) => [k, d.label, d.group, d.min, d.max, d.step, d.help]));
    const groups = Object.values(SIM_SLIDERS).map((d) => d.group as string);
    expect(groups.filter((g, i) => g !== groups[i - 1])).toHaveLength(new Set(groups).size); // each group's together
    for (const d of Object.values(SIM_SLIDERS)) {
      expect(d.min).toBeLessThan(1);
      expect(d.max).toBeGreaterThan(1);
      expect(d.help.length, d.label).toBeLessThan(95); // one line in the game's settings
    }
  });

  it('change simulated games the way they say', () => {
    const usual = played({});
    const other = played({ hitting: 2, blocking: 0.5, powerPlay: 1.5 });
    expect(other.hits / usual.hits).toBeGreaterThan(1.8);
    expect(other.blocks / usual.blocks).toBeLessThan(0.65);
    expect(other.pp / usual.pp).toBeGreaterThan(1.2);
    expect(played({ hitting: 0 }, 8).hits).toBe(0);
    expect(played({ pace: 1.2 }).attempts / usual.attempts).toBeGreaterThan(1.12);
  });

  it('go to a played game: injuries there on their own, and only what was changed', () => {
    expect(Object.keys(matchRules(league(), false).sliders)).toEqual(['injuryRate', 'injuryLength', 'scoring', 'penalties', 'fights', 'homeIce', 'randomness']);
    const s = matchRules(league({ injuryRate: 2, matchInjuries: 0.5, nets: 0, pace: 1.1, hitting: 1.4 }), false).sliders;
    expect(s).toMatchObject({ injuryRate: 1, nets: 0, skating: 1.1, hitting: 1.4 });
    expect(s).not.toHaveProperty('fatigue');
  });

  it('move the money: what players ask for, and how the cap grows', () => {
    const [L, dear] = [league(), league({ asking: 1.3, capGrowth: 0 })];
    const p = Object.values(L.players).filter((x) => x.teamId && x.contract!.salary > 3_000_000 && x.contract!.salary < 6_000_000)[0];
    expect(askingContract(dear, dear.players[p.id]).salary / askingContract(L, p).salary).toBeCloseTo(1.3, 1);
    expect([capGrowth(L), capGrowth(dear)]).toEqual([1.025, 1]);
  });

  it('make trades dearer for managers only', () => {
    const L = league({ tradePrice: 1.4 }, { HAL: 'me' });
    expect(aiMargin(L, 'HAL') / aiMargin(L, 'QUE')).toBeCloseTo(1.4);
    expect(aiMargin(L, null)).toBe(aiMargin(L, 'QUE'));
    L.settings.sim = {};
    expect(aiMargin(L, 'HAL')).toBe(aiMargin(L, 'QUE'));
  });

  it('change draft classes and how well scouts see', () => {
    const good = (L: League) => generateDraftClass(L, 2030).filter((p) => p.hidden.potential >= 74 && !p.hidden.sleeper).length;
    expect(good(league({ draftDepth: 3 }))).toBeGreaterThan(1.5 * good(league()));
    expect(good(league({ draftDepth: 0.2 }))).toBeLessThan(0.6 * good(league()));
    const L = league({ scoutErrors: 0 });
    for (const p of Object.values(L.players).slice(0, 50)) expect(scoutedPotential(L, 'HAL', p)).toBe(Math.round(apparentPotential(L, p)));
  });

  it('stop waiver claims and trade calls at 0', () => {
    const L = league({ waiverClaims: 0, tradeCalls: 0 }, { HAL: 'me' });
    advanceDays(L, 60);
    expect(L.transactions.filter((t) => t.type === 'waiver-claim')).toHaveLength(0);
    expect((L.trades ?? []).filter((t) => t.ai)).toHaveLength(0);
  });
});
