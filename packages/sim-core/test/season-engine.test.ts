/** What the C# season engine (season/) shares with this one: the maths, the random draws and the shape of a league. */
import { readdirSync, readFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import { gunzipSync } from 'node:zlib';
import { describe, expect, it } from 'vitest';
import { cos, exp, log, pow, sin } from '../src/detmath';
import { roleSkills } from '../src/index';
import { seasonHashes, startingLeague } from '../../../tools/season-games';
import { reference } from '../../../tools/season-fixtures';
import { canonical, generate, generateNames, NAMES_OUT, OUT, sample } from '../../../tools/season-types';

const fixture = (name: string) => readFileSync(new URL(`../../../season/fixtures/${name}`, import.meta.url), 'utf8').replace(/\r\n/g, '\n');

describe('shared maths', () => {
  it('is as good as the built-in kind', () => {
    const near = (a: number, b: number) => expect(Math.abs(a - b)).toBeLessThanOrEqual(Math.abs(b) * 4.5e-16);
    for (let i = 1; i < 2000; i++) {
      const x = i * 0.01237;
      near(exp(x - 12), Math.exp(x - 12));
      near(log(x), Math.log(x));
      near(sin(x), Math.sin(x));
      near(cos(x), Math.cos(x));
      near(pow(x, 1.7), Math.pow(x, 1.7));
      near(pow(x, -3), Math.pow(x, -3));
    }
    expect([exp(0), exp(1), log(1), sin(0), cos(0), pow(3, 2), pow(9, 0.5), pow(0, 0)]).toEqual([1, Math.E, 0, 0, 1, 9, 3, 1]);
  });

  it('is what the sim uses, so that a league plays out the same everywhere', () => {
    const src = fileURLToPath(new URL('../src/', import.meta.url));
    // Drawings only (its C# twin is in match/core), and the shared maths itself.
    const own = ['design.ts', 'detmath.ts'];
    for (const f of readdirSync(src).filter((x) => x.endsWith('.ts') && !own.includes(x))) {
      const found = readFileSync(src + f, 'utf8').match(/Math\.(exp|expm1|log|log2|log10|log1p|pow|sin|cos|tan|atan|atan2|asin|acos|sinh|cosh|tanh|cbrt|hypot)\b|[\w)\]] \*\* (?!2\b)/g);
      expect(found, `${f}: use ./detmath`).toBeNull();
    }
  });
});

describe('the C# engine', () => {
  it('has up-to-date types (npm run season:types)', () => {
    expect(readFileSync(OUT, 'utf8').replace(/\r\n/g, '\n') === generate()).toBe(true);
    expect(readFileSync(NAMES_OUT, 'utf8').replace(/\r\n/g, '\n') === generateNames()).toBe(true);
  });

  it('is tested against up-to-date answers and documents (npm run season:fixtures)', () => {
    expect(fixture('reference.txt') === reference()).toBe(true);
    expect(fixture('everything.json') === `${JSON.stringify(canonical(sample('full')))}\n`).toBe(true);
    expect(fixture('bare.json') === `${JSON.stringify(canonical(sample('bare')))}\n`).toBe(true);
  });

  it('is tested against a season as it plays out now (npm run season:fixtures)', () => {
    const L = startingLeague(77);
    expect(gunzipSync(readFileSync(new URL('../../../season/fixtures/start.json.gz', import.meta.url))).toString('utf8') === JSON.stringify(L)).toBe(true);
    const [now, then] = [seasonHashes(L).split('\n'), fixture('season.txt').split('\n')];
    expect(now.find((x, i) => x !== then[i])).toBeUndefined();
    expect(now.length).toBe(then.length);
  }, 60_000);

  it('works role skills out again when any rating changes', () => {
    const p = Object.values(startingLeague(5).players).find((x) => x.pos === 'C')!;
    p.skater!.skating = 60;
    p.skater!.shooting = 60;
    const before = roleSkills(p).transition;
    // (Three up and one down used to look like no change at all.)
    p.skater!.skating += 6;
    p.skater!.shooting -= 2;
    expect(roleSkills(p).transition).toBeGreaterThan(before);
  });
});
