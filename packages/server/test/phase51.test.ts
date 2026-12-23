/**
 * Phase 51: what a player looks like in the 3D game. A look somebody chose is kept with the player and goes out with the
 * match; without one nothing is written, and the game works his looks out from who he is.
 */
import { describe, expect, it } from 'vitest';
import { buildMatchSetup, generateLeague, nextPlayable, type League } from '@hockey-gm/sim-core';
import { pack, unpack } from '../src/codec';

describe('phase 51: looks', () => {
  it('keeps a chosen look with the player and sends it with the match', async () => {
    const L = generateLeague({ seed: 51, name: 'Looks' });
    const team = Object.values(L.teams)[0];
    const next = nextPlayable(L, team.id)!;
    const before = buildMatchSetup(L, next.game.id);
    expect([...before.home.players, ...before.away.players].some((p) => 'look' in p)).toBe(false);

    const id = before[next.side].players[0].id;
    L.players[id].look = 'chosen';
    const again = JSON.parse(unpack(await pack(JSON.stringify(L)))) as League;
    const after = buildMatchSetup(again, next.game.id);
    expect([...after.home.players, ...after.away.players].filter((p) => p.look).map((p) => [p.id, p.look])).toEqual([[id, 'chosen']]);
  });
});
