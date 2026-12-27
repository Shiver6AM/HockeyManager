/**
 * Phase 55: league games played online (stage S15): two managers whose teams meet play it against each other, with friends on either side, and
 * the result counts once both have agreed to it.
 */
import { afterAll, beforeAll, describe, expect, it } from 'vitest';
import { buildMatchSetup, nextPlayable, statSimResult, type Contract, type League } from '@hockey-gm/sim-core';
import { contractValidators } from '../../../tools/check-match';
import { mutateLeague, Scheduler } from '../src/advance';
import { appRouter } from '../src/app';
import { userFromToken } from '../src/auth';
import { createDb, type Db } from '../src/db';
import { MIN_MATCH_VERSION } from '../src/play';
import { readLeague } from '../src/state';

let db: Db;
let scheduler: Scheduler;
async function caller(token: string | null = null) {
  return appRouter.createCaller({ db, scheduler, user: await userFromToken(db, token ?? undefined), sessionToken: token, setSession: () => {} });
}
const version = MIN_MATCH_VERSION;

function resultFor(L: League, setup: Contract.MatchSetup): Contract.MatchResult {
  const copy = structuredClone(L);
  buildMatchSetup(copy, setup.game.id);
  const r = structuredClone(statSimResult(copy, setup));
  r.producer = { name: 'match-core', version };
  r.box.injuries = [];
  return r;
}

describe('phase 55: league games played online', () => {
  let pat: Awaited<ReturnType<typeof caller>>;
  let sam: Awaited<ReturnType<typeof caller>>;
  let kim: Awaited<ReturnType<typeof caller>>;
  let leagueId: string;
  const league = () => readLeague(db, leagueId);
  const day = () => pat.sim.advance({ leagueId, target: { days: 1 } });
  const next = async (c: typeof pat) => (await c.play.status({ leagueId })).next!;
  /** Pat's next game against Sam, on its day. (The schedule is a random one: the first day both teams play, they play each other.) */
  const meeting = async () => {
    for (let i = 0; i < 20; i++) {
      await mutateLeague(db, leagueId, (L) => {
        const today = (team: string) => L.schedule.find((g) => g.day === L.day && !g.result && [g.home, g.away].includes(team));
        const [a, b] = [today('HAL'), today('MON')];
        if (!a || !b || a === b) return;
        const from = a.home === 'HAL' ? 'away' : 'home';
        const to = b.home === 'MON' ? 'home' : 'away';
        [a[from], b[to]] = [b[to], a[from]];
      });
      const n = nextPlayable(await league(), 'HAL', true);
      if (n && !n.why && [n.game.home, n.game.away].includes('MON')) return n;
      await day();
    }
    throw new Error('they never met');
  };
  const places = (side: 'home' | 'away') => {
    const other = side === 'home' ? ('away' as const) : ('home' as const);
    return [{ side }, { side }, { side: other }, { side: other }];
  };

  beforeAll(async () => {
    db = await createDb('memory://');
    scheduler = new Scheduler(db);
    const c = await caller();
    const people = [];
    for (const n of ['Pat', 'Sam', 'Kim']) people.push(await caller((await c.auth.register({ username: `${n}55`, password: 'correct-horse', displayName: n })).token));
    [pat, sam, kim] = people;
    ({ id: leagueId } = await pat.leagues.create({ name: 'Online', start: 'season' }));
    await pat.leagues.claimTeam({ leagueId, teamId: 'HAL' });
    const { inviteCode } = await pat.leagues.overview({ leagueId });
    await sam.leagues.join({ inviteCode });
    await sam.leagues.claimTeam({ leagueId, teamId: 'MON' });
  }, 180_000);
  afterAll(async () => {
    scheduler.stop();
    await db.close();
  });

  it('is offered, joined, played and agreed to', async () => {
    const n = await meeting();
    const gameId = n.game.id;
    expect(await next(pat)).toMatchObject({ gameId, state: 'no', rival: 'Sam', online: true, room: null });
    await expect(pat.play.open({ leagueId, gameId, difficulty: 'pro', minutes: 20, version })).rejects.toThrow(/has a manager too/);
    await expect(pat.online.open({ version, addresses: [], seats: places(n.side), league: { leagueId, gameId } })).rejects.toThrow(/aren't playing/);

    const { setup } = await pat.play.open({ leagueId, gameId, difficulty: 'pro', minutes: 20, version, people: places(n.side) });
    const v = contractValidators();
    expect(v.setup(setup), JSON.stringify(v.setup.errors)).toBe(true);
    expect(setup.controlledSide).toBeNull();
    expect(setup.people!.map((p) => p.name)).toEqual(['Pat', '', '', '']);
    const room = await pat.online.open({ version, addresses: [], seats: places(n.side), league: { leagueId, gameId } });
    expect(await next(sam)).toMatchObject({ gameId, state: 'invited', room: room.room, why: expect.stringContaining('Pat wants to play') });
    await expect(day()).rejects.toThrow(/Pat is playing/);

    // Sam's place is Sam's, whoever comes first.
    const theirs = n.side === 'home' ? 'away' : 'home';
    const friend = await kim.online.join({ version, room: room.room, addresses: [], side: theirs });
    expect(friend).toMatchObject({ seat: 3, league: null });
    expect(room.league).toEqual({ leagueId, gameId, name: 'Online' });
    await expect(kim.online.sit({ room: room.room, seat: 2 })).rejects.toThrow("Sam's");
    expect(await sam.online.join({ version, room: room.room, addresses: [] })).toMatchObject({ seat: 2, league: { leagueId, gameId } });
    await pat.play.begin({ leagueId, gameId });

    // Both computers send the same result. The first waits for the second.
    const r = resultFor(await league(), setup);
    expect(await pat.play.submit({ leagueId, gameId, result: r })).toEqual({ ok: true, again: false, waiting: true });
    expect(await next(pat)).toMatchObject({ state: 'waiting' });
    expect(await next(sam)).toMatchObject({ state: 'agree', why: expect.stringContaining(n.side === 'home' ? `${r.awayScore}-${r.homeScore}` : `${r.homeScore}-${r.awayScore}`) });
    await expect(day()).rejects.toThrow(/Pat is playing/);
    await expect(kim.play.submit({ leagueId, gameId, result: r })).rejects.toThrow();
    expect(await sam.play.submit({ leagueId, gameId, result: r })).toEqual({ ok: true, again: false });
    expect(await next(pat)).toMatchObject({ state: 'played' });
    await day();
    expect((await league()).schedule.find((g) => g.id === gameId)!.result).toMatchObject({ homeScore: r.homeScore, awayScore: r.awayScore, played: { by: 'Pat and Sam' } });
  }, 300_000);

  it('can be called off before it starts, refused, or left unanswered', async () => {
    const n = await meeting();
    const gameId = n.game.id;
    const open = async (c = pat, side = n.side) => {
      const { setup } = await c.play.open({ leagueId, gameId, difficulty: 'pro', minutes: 20, version, people: places(side) });
      await c.online.open({ version, addresses: [], seats: places(side), league: { leagueId, gameId } });
      return setup;
    };
    // Leaving the room before the puck is dropped calls it off, and after that it only gives it to the sim if that's asked for.
    await open();
    await pat.play.release({ leagueId, gameId, unstarted: true });
    expect(await next(sam)).toMatchObject({ state: 'no', online: true, why: expect.stringContaining('Open the league in the game') });
    await pat.play.release({ leagueId, gameId, unstarted: true });

    // Sam doesn't feel like it: the game is as it was, and either of them can ask again.
    await open();
    await sam.play.release({ leagueId, gameId });
    expect(await next(pat)).toMatchObject({ state: 'no', online: true });
    const setup = await open(sam, n.side === 'home' ? 'away' : 'home');
    await expect(pat.play.open({ leagueId, gameId, difficulty: 'pro', minutes: 20, version, people: places(n.side) })).rejects.toThrow(/join it instead/);
    await sam.play.begin({ leagueId, gameId });
    await sam.play.release({ leagueId, gameId, unstarted: true });
    expect(await next(sam)).toMatchObject({ state: 'playing' });

    // Pat left before the end, so is asked; a made-up result of Pat's own isn't taken over the one that's there.
    const r = resultFor(await league(), setup);
    await sam.play.submit({ leagueId, gameId, result: r });
    await expect(sam.play.answer({ leagueId, gameId, agreed: true })).rejects.toThrow(/no result/);
    const other = structuredClone(r);
    other.box.home.hits += 1;
    await expect(pat.play.submit({ leagueId, gameId, result: other })).rejects.toThrow();

    // No answer by the deadline: it counts when the day sims.
    await db.query(`update played_games set deadline = now() - interval '1 minute' where status = 'open'`);
    await day();
    expect((await league()).schedule.find((g) => g.id === gameId)!.result).toMatchObject({ homeScore: r.homeScore, played: { by: 'Sam and Pat' } });
  }, 300_000);

  it('goes to the sim when the other manager says no to the result, and friends can come without a rival', async () => {
    const n = await meeting();
    const gameId = n.game.id;
    const { setup } = await pat.play.open({ leagueId, gameId, difficulty: 'pro', minutes: 20, version, people: places(n.side) });
    await pat.play.submit({ leagueId, gameId, result: resultFor(await league(), setup) });
    await sam.play.answer({ leagueId, gameId, agreed: false });
    expect(await next(pat)).toMatchObject({ state: 'given-up' });
    await day();
    expect((await league()).schedule.find((g) => g.id === gameId)!.result!.played).toBeUndefined();

    for (let i = 0; i < 20; i++) {
      const p = nextPlayable(await league(), 'HAL');
      if (!p || p.why) {
        await day();
        continue;
      }
      const mates = [{ side: p.side, position: 'C' as const }, { side: p.side, position: 'LW' as const }];
      await expect(pat.play.open({ leagueId, gameId: p.game.id, difficulty: 'pro', minutes: 20, version, people: places(p.side) })).rejects.toThrow(/nobody to play against/);
      const o = await pat.play.open({ leagueId, gameId: p.game.id, difficulty: 'pro', minutes: 20, version, people: mates });
      expect(o.setup).toMatchObject({ controlledSide: p.side, people: [{ position: 'C', name: 'Pat' }, { position: 'LW' }] });
      await pat.online.open({ version, addresses: [], seats: mates, league: { leagueId, gameId: p.game.id } });
      // (Played with friends, nobody else has to agree.)
      expect(await pat.play.submit({ leagueId, gameId: p.game.id, result: resultFor(await league(), o.setup) })).toEqual({ ok: true, again: false });
      return;
    }
    throw new Error('no game against the AI');
  }, 300_000);
});
