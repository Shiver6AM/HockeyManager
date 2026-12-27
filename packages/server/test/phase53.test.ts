/** Phase 53: the desktop app's copy of a friends' league (stage S9): sent in pieces, and without what others keep to themselves. */
import type { League } from '@hockey-gm/sim-core';
import { afterAll, beforeAll, describe, expect, it } from 'vitest';
import { mutateLeague } from '../src/advance';
import { appRouter, buildApp } from '../src/app';
import { userFromToken } from '../src/auth';
import { createDb, type Db } from '../src/db';
import { pieces, seenBy } from '../src/mirror';
import { readLeague } from '../src/state';

let db: Db;
let app: Awaited<ReturnType<typeof buildApp>>;
const caller = async (token: string | null = null) =>
  appRouter.createCaller({ db, scheduler: app.scheduler, user: await userFromToken(db, token ?? undefined), sessionToken: token, setSession: () => {} });

describe("phase 53: a friends' league in the desktop app", () => {
  const tokens: string[] = [];
  let id = '';
  let [mine, theirs] = ['', ''];
  const ask = async (who: number, what: string, body: object) => {
    const r = await app.app.inject({ method: 'POST', url: `/api/leagues/${id}/${what}`, headers: { authorization: `Bearer ${tokens[who]}` }, payload: body });
    return { status: r.statusCode, body: r.json() };
  };
  const whole = (r: { pieces: string[]; text: Record<string, string> }, had: Record<string, string> = {}) =>
    JSON.parse(r.pieces.map((p) => r.text[p] ?? had[p]).join('')) as League;

  beforeAll(async () => {
    db = await createDb('memory://');
    app = await buildApp({ db });
    for (const n of ['boss53', 'pal53', 'other53']) tokens.push((await (await caller()).auth.register({ username: n, password: 'correct-horse', displayName: n })).token);
    const [boss, pal] = [await caller(tokens[0]), await caller(tokens[1])];
    id = (await boss.leagues.create({ name: 'Mirror', start: 're-sign' })).id;
    await pal.leagues.join({ inviteCode: (await boss.leagues.overview({ leagueId: id })).inviteCode });
    [mine, theirs] = Object.keys((await readLeague(db, id)).teams);
    await boss.leagues.claimTeam({ leagueId: id, teamId: mine });
    await pal.leagues.claimTeam({ leagueId: id, teamId: theirs });
  }, 120_000);
  afterAll(async () => {
    await app.app.close();
    await db.close();
  });

  it('sends the whole league once, and after that only what has changed', async () => {
    const first = (await ask(0, 'mirror', { have: [] })).body;
    const L = whole(first);
    const real = await readLeague(db, id);
    expect(L.players).toEqual(JSON.parse(JSON.stringify(real.players)));
    expect(L.schedule).toEqual(real.schedule);
    expect(L.teams[mine].controller).toEqual({ kind: 'human', userId: 'me' });
    expect(L.teams[theirs].controller).toEqual({ kind: 'human', userId: 'another' });
    expect(first.about).toMatchObject({ name: 'Mirror', commissioner: true, canAdvance: true, ready: false });
    expect(first.about.members).toHaveLength(2);

    await (await caller(tokens[0])).data.setAutoLines({ leagueId: id, enabled: false });
    const again = (await ask(0, 'mirror', { have: first.pieces })).body;
    expect(again.about.version).toBeGreaterThan(first.about.version);
    expect(Object.keys(again.text).length).toBeLessThan(4);
    expect(whole(again, first.text).teams[mine].autoLines).toBe(false);

    // Nothing new: only who's in it, and whether they're ready.
    await (await caller(tokens[1])).sim.setReady({ leagueId: id, ready: true });
    const same = (await ask(0, 'mirror', { have: again.pieces, version: again.about.version })).body;
    expect(same.pieces).toBeNull();
    expect(same.about.members.map((m: { ready: boolean; me: boolean }) => [m.ready, m.me])).toEqual([[false, true], [true, false]]);
  });

  it("keeps every manager's own business to himself", async () => {
    const [a, b] = Object.keys((await readLeague(db, id)).players);
    await mutateLeague(db, id, (L) => {
      const os = L.offseason!;
      L.teams[theirs].watchlist = [a];
      L.teams[theirs].linePins = { [a]: { slot: 'L1' } };
      os.bids = { [mine]: { [a]: { salary: 1_000_000, years: 2 } }, [theirs]: { [a]: { salary: 9_876_543, years: 7 } } };
      os.pendingOffers = { [b]: { teamId: theirs, offer: { salary: 8_765_432, years: 3 }, madeOn: 1 } };
      os.draftLists = { [theirs]: [b], [mine]: [a] };
      L.trades = [
        { id: 't1', season: L.season, day: 0, fromTeam: theirs, toTeam: Object.keys(L.teams)[5], give: [], get: [], status: 'pending', note: 'between us' },
        { id: 't2', season: L.season, day: 0, fromTeam: theirs, toTeam: mine, give: [], get: [], status: 'pending' },
      ];
    });
    const [ours, palHas] = [(await ask(0, 'mirror', { have: [] })).body, (await ask(1, 'mirror', { have: [] })).body];
    const text = Object.values(ours.text).join('');
    // (With the name in front: a league has so many long numbers that the bare digits turn up in one of them now and then.)
    for (const secret of ['"salary":9876543', '"salary":8765432', 'between us', 'lotteryPlan', 'pal53"}']) expect(text).not.toContain(secret);
    const L = whole(ours);
    expect(L.offseason!.bids![mine][a].salary).toBe(1_000_000);
    expect(Object.values(L.offseason!.bids!).filter((x) => a in x)).toHaveLength(2); // (how many offers he has isn't a secret)
    expect(L.offseason!.draftLists).toEqual({ [mine]: [a] });
    expect(L.trades!.map((t) => t.id)).toEqual(['t2']);
    expect(L.teams[theirs].watchlist).toBeUndefined();
    const P = whole(palHas);
    expect(P.offseason!.bids![theirs][a].salary).toBe(9_876_543);
    expect(P.offseason!.pendingOffers![b].offer.salary).toBe(8_765_432);
    expect(P.trades!.map((t) => t.id)).toEqual(['t1', 't2']);
    expect(palHas.about.canAdvance).toBe(false);
  });

  it('is only for members', async () => {
    expect((await ask(2, 'mirror', { have: [] })).status).toBe(403);
    expect((await ask(2, 'boxes', { season: 2026, games: [1] })).status).toBe(403);
    expect((await ask(0, 'boxes', { season: 2026, games: [] })).status).toBe(400);
    expect((await app.app.inject({ method: 'POST', url: `/api/leagues/${id}/mirror`, payload: {} })).statusCode).toBe(401);
  });

  it("lets a team decide only its own players' looks, and the commissioner the deadline", async () => {
    const [boss, pal] = [await caller(tokens[0]), await caller(tokens[1])];
    const his = (await readLeague(db, id)).teams[theirs].roster[0];
    await expect(boss.data.setLook({ leagueId: id, playerId: his, look: 'x' })).rejects.toThrow('own team');
    await pal.data.setLook({ leagueId: id, playerId: his, look: 'x' });
    expect((await readLeague(db, id)).players[his].look).toBe('x');
    await expect(pal.leagues.setDeadline({ leagueId: id, day: 50 })).rejects.toThrow('Commissioner');
    await expect(boss.leagues.setDeadline({ leagueId: id, day: 50 })).rejects.toThrow('next season');
  });

  it('cuts any league into pieces that make it again', async () => {
    const L = await readLeague(db, id);
    expect(JSON.parse(pieces(seenBy(L, null)).map((p) => p.text).join(''))).toEqual(JSON.parse(JSON.stringify(seenBy(L, null))));
    expect(pieces(seenBy(L, mine)).length).toBeLessThan(2000);
  });
});
