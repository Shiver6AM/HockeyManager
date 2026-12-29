import { describe, expect, it } from 'vitest';
import { advanceDays, familiarity, forgetGone, gamesTogether, generateLeague, pairGames, recordChemistry, splitLines, unitKey } from '../src/index';

/** Games together add up over careers: for every two players, whoever else is on the line and whichever team it's for. */
describe('games together', () => {
  const start = () => {
    const L = generateLeague({ seed: 8 });
    const [t, u] = Object.values(L.teams);
    return { L, t, u, line: [...t.lines.forwards[0]], other: [...t.lines.forwards[1]] };
  };

  it('stay when the lines are shuffled', () => {
    const { L, t, line, other } = start();
    for (let i = 0; i < 40; i++) recordChemistry(t);
    expect(gamesTogether(L, line[0], line[1])).toBe(40);
    expect(familiarity(L, line)).toBe(1);
    // A man from the second line for a season: the two who stay still know each other, and the third is as he was when he's back.
    t.lines.forwards[0] = [line[0], line[1], other[2]];
    t.lines.forwards[1] = [other[0], other[1], line[2]];
    expect(familiarity(L, t.lines.forwards[0])).toBeCloseTo(1 / 3);
    for (let i = 0; i < 82; i++) recordChemistry(t);
    expect(gamesTogether(L, line[0], line[1])).toBe(122);
    expect(gamesTogether(L, line[2], line[0])).toBe(40);
    expect(familiarity(L, line)).toBe(1);
  });

  it('count for whichever team they were played', () => {
    const { L, t, u, line } = start();
    for (let i = 0; i < 9; i++) recordChemistry(t);
    u.lines.forwards[0] = line;
    for (let i = 0; i < 3; i++) recordChemistry(u);
    expect(gamesTogether(L, line[1], line[0])).toBe(12);
    expect(pairGames(L, line)[unitKey([line[0], line[2]])]).toBe(12);
  });

  it('of whole lines, as older leagues have them, go to every two on them', () => {
    const { L, t, line, other } = start();
    t.chemistry = { [unitKey(line)]: 20, [unitKey([line[0], line[1], other[0]])]: 5, [unitKey(t.lines.defense[0])]: 7 };
    const before = pairGames(L, [...line, ...other, ...t.lines.defense[0]]);
    splitLines(t);
    expect(pairGames(L, [...line, ...other, ...t.lines.defense[0]])).toEqual(before);
    expect(gamesTogether(L, line[0], line[1])).toBe(25);
    expect(gamesTogether(L, t.lines.defense[0][0], t.lines.defense[0][1])).toBe(7);
    expect(Object.keys(t.chemistry).every((k) => k.split('|').length === 2)).toBe(true);
  });

  it('are forgotten when one of them is gone for good', () => {
    const { L, t, line } = start();
    recordChemistry(t);
    delete L.players[line[0]];
    forgetGone(L);
    expect(Object.keys(t.chemistry!).some((k) => k.split('|').includes(line[0]))).toBe(false);
    expect(gamesTogether(L, line[1], line[2])).toBe(1);
  });

  it('only grow over a season', () => {
    const L = generateLeague({ seed: 12 });
    advanceDays(L, 25);
    const before = Object.values(L.teams).map((t) => ({ ...t.chemistry }));
    advanceDays(L, 25);
    Object.values(L.teams).forEach((t, i) => {
      for (const [k, games] of Object.entries(before[i])) expect(t.chemistry![k]).toBeGreaterThanOrEqual(games);
    });
  });
});
