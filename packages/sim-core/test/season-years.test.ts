/** Whole years of a league, as the C# engine is tested against them, and what playing them in both engines turned up. */
import { readFileSync } from 'node:fs';
import { describe, expect, it } from 'vitest';
import {
  demoteToProspects, farmRoster, freeAgents, holdLottery, makePick, negotiateFreeAgent, nhlRoster, offseasonStep, onTheClock, promoteProspect, releasePlayer,
  advanceToEndOfSeason, generateLeague, availableProspects, askingContract, ensureBodies, ensureLeagueLife,
} from '../src/index';
import { YEAR } from '../../../tools/season-fixtures';
import { yearHashes } from '../../../tools/season-years';

describe('a year of a league', () => {
  it('plays out as the C# engine is tested against (npm run season:fixtures)', () => {
    const then = readFileSync(new URL('../../../season/fixtures/years.txt', import.meta.url), 'utf8').replace(/\r\n/g, '\n').split('\n');
    const now = yearHashes(YEAR).split('\n');
    expect(now.find((x, i) => x !== then[i])).toBeUndefined();
    expect(now.length).toBe(then.length);
  }, 90_000);
});

describe('the draft', () => {
  it('has no picks before the lottery is drawn', () => {
    const L = generateLeague({ seed: 5 });
    advanceToEndOfSeason(L);
    offseasonStep(L, { force: false, now: 0 });
    expect(L.offseason!.draft.lotteryHeld).toBe(false);
    const pick = () => makePick(L, onTheClock(L)!.teamId, availableProspects(L)[0].id);
    expect(pick).toThrow('The lottery has not been drawn yet');
    // (It used to go through, and then the lottery could never be drawn.)
    holdLottery(L);
    pick();
    expect(L.offseason!.draft.current).toBe(1);
  }, 60_000);
});

describe('a player who was on a farm team', () => {
  /** A new league with its farm teams filled. */
  const stocked = () => {
    const L = generateLeague({ seed: 6 });
    ensureLeagueLife(L);
    return L;
  };

  it('joins the NHL roster of the team that signs him', () => {
    const L = stocked();
    const [from, to] = Object.values(L.teams);
    L.settings.salaryCap *= 2;
    const p = farmRoster(L, from).find((x) => x.pos !== 'G')!;
    releasePlayer(L, from, p);
    expect(freeAgents(L)).toContain(p);
    const ask = askingContract(L, p);
    expect(negotiateFreeAgent(L, to, p, { salary: ask.salary * 2, years: ask.years }, ask).result).toBe('accept');
    expect(nhlRoster(L, to)).toContain(p);
  });

  it('comes back to the NHL roster when he is promoted from the prospects', () => {
    const L = stocked();
    const team = Object.values(L.teams)[0];
    const p = farmRoster(L, team).find((x) => x.contract?.kind === 'ELC')!;
    demoteToProspects(L, team, p);
    promoteProspect(L, team, p);
    expect(nhlRoster(L, team)).toContain(p);
  });

  it('can be called up by a team with nobody left', () => {
    const L = stocked();
    const [empty, ...others] = Object.values(L.teams);
    for (const id of [...empty.roster]) delete L.players[id];
    empty.roster = [];
    for (const t of others) for (const p of farmRoster(L, t)) releasePlayer(L, t, p);
    ensureBodies(L, empty); // (each of them used to land on the farm first, and it gave up before the lineup was full)
    expect(nhlRoster(L, empty).length).toBe(20);
  });
});
