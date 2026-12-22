/**
 * Phase 50: a league plays on the same after a restart. The server keeps the league in memory between days, so anything a
 * result depends on has to be in the saved document too. (The week's practice plans weren't: a restart mid-week made new ones.)
 */
import { describe, expect, it } from 'vitest';
import { advanceDays, generateLeague, resolvePlan, type League } from '@hockey-gm/sim-core';
import { pack, unpack } from '../src/codec';

const reopened = async (L: League) => JSON.parse(unpack(await pack(JSON.stringify(L)))) as League;

describe('phase 50: a league that is closed and opened again', () => {
  it('plays on exactly as one that was never closed', async () => {
    const open = generateLeague({ seed: 21, name: 'Never closed' });
    let closed = await reopened(open);
    // More than two weeks of practice, closed after every day.
    for (let day = 0; day < 17; day++) {
      advanceDays(open, 1);
      advanceDays(closed, 1);
      closed = await reopened(closed);
      expect(JSON.stringify(closed) === JSON.stringify(open), `day ${day + 1}`).toBe(true);
    }
    expect(Object.values(open.players).some((p) => p.trainingProgress)).toBe(true);
  });

  it('shows the plan the coaches are working to without changing the league', () => {
    const L = generateLeague({ seed: 5, name: 'Looked at' });
    advanceDays(L, 1);
    const team = Object.values(L.teams)[0];
    const plan = () => resolvePlan(L, team).map((x) => `${x.coach.id} ${x.player.id} ${x.skill}`);
    expect(plan().length).toBeGreaterThan(0);
    expect(plan()).toEqual(team.practice!.work);
    // Someone's gone, so there's a new plan to show. It's only kept once it's worked to.
    team.roster = team.roster.filter((id) => id !== team.practice!.work[0].split(' ')[1]);
    const before = JSON.stringify(L);
    expect(plan()).not.toEqual(team.practice!.work);
    expect(JSON.stringify(L) === before).toBe(true);
  });
});
