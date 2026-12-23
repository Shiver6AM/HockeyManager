import { describe, expect, it } from 'vitest';
import { ranges, within } from './lines';
import { HOME, testOf } from './suites';

describe('which lines a test ran', () => {
  it('are kept as ranges and found again', () => {
    const r = ranges([5, 1, 2, 3, 9, 10]);
    expect(r).toBe('1-3,5,9-10');
    expect(within(r, 3, 4)).toBe(true);
    expect(within(r, 4, 4)).toBe(false);
    expect(within(r, 6, 8)).toBe(false);
    expect(within(r, 10, 40)).toBe(true);
  });
});

describe('what makes a whole suite run', () => {
  const whole = (file: string) => Object.entries(HOME).filter(([, h]) => h.everything.test(file)).map(([s]) => s);
  it('is what every one of its tests stands on, and nothing else', () => {
    expect(whole('packages/sim-core/src/trades.ts')).toEqual([]);
    expect(whole('packages/sim-core/test/trades.test.ts')).toEqual([]);
    expect(whole('match/core.tests/HitTests.cs')).toEqual([]);
    expect(whole('match/core/Physics/Skating.cs')).toEqual([]);
    expect(whole('package-lock.json')).toEqual(['sim', 'server']);
    expect(whole('match/core.tests/Fixtures.cs')).toEqual(['match']);
    expect(whole('season/fixtures/everything.json')).toEqual(['season']);
    expect(whole('match/unity/Packages/manifest.json')).toEqual(['unity']);
  });
  it('names a test the way its suite does', () => {
    expect(testOf('match', 'match/core.tests/HitTests.cs')).toBe('HitTests');
    expect(testOf('sim', 'packages/sim-core/test/trades.test.ts')).toBe('packages/sim-core/test/trades.test.ts');
  });
});
