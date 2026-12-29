/** Phase 59: what only the website had, for the desktop app: a simcast watched together, and trades that wait for the commissioner. */
import type { League } from '@hockey-gm/sim-core';
import { afterAll, beforeAll, describe, expect, it } from 'vitest';
import { appRouter, buildApp } from '../src/app';
import { userFromToken } from '../src/auth';
import { createDb, type Db } from '../src/db';
import { seenBy } from '../src/mirror';
import { readLeague } from '../src/state';

let db: Db;
let app: Awaited<ReturnType<typeof buildApp>>;
const caller = async (token: string | null = null) =>
  appRouter.createCaller({ db, scheduler: app.scheduler, user: await userFromToken(db, token ?? undefined), sessionToken: token, setSession: () => {} });

describe("phase 59: a friends' league in the app has what the website has", () => {
  const tokens: string[] = [];
  let id = '';
  beforeAll(async () => {
    db = await createDb('memory://');
    app = await buildApp({ db });
    for (const n of ['boss59', 'pal59']) tokens.push((await (await caller()).auth.register({ username: n, password: 'correct-horse', displayName: n })).token);
    const [boss, pal] = [await caller(tokens[0]), await caller(tokens[1])];
    id = (await boss.leagues.create({ name: 'Together', start: 'season' })).id;
    await pal.leagues.join({ inviteCode: (await boss.leagues.overview({ leagueId: id })).inviteCode });
  }, 120_000);
  afterAll(async () => {
    await app.app.close();
    await db.close();
  });

  it('tells the app who did what in a simcast, only as far as it has been shown', async () => {
    const [boss, pal] = [await caller(tokens[0]), await caller(tokens[1])];
    const about = async () => (await app.app.inject({ method: 'POST', url: `/api/leagues/${id}/mirror`, headers: { authorization: `Bearer ${tokens[1]}` }, payload: { have: [] } })).json().about;
    expect((await about()).simcast).toBeNull();
    const game = (await boss.simcast.games({ leagueId: id })).games[0];
    await boss.simcast.start({ leagueId: id, gameId: game.id });
    expect((await about()).simcast).toMatchObject({ gameId: game.id, host: 'boss59', live: true });

    const first = (await pal.simcast.state({ leagueId: id, app: true }))!;
    expect(first.box).toBeNull();
    expect(first.app!.dressed!.home.length).toBeGreaterThan(18);
    expect(first.app!.who).toHaveLength(first.plays.length);
    expect([first.app!.pace, first.app!.ended]).toEqual([8, null]);

    await boss.simcast.control({ leagueId: id, action: 'skip-end' });
    const rest = (await pal.simcast.state({ leagueId: id, app: true, sid: first.sid, after: first.total }))!;
    expect(rest.app!.dressed).toBeNull();
    expect(rest.app!.who).toHaveLength(rest.plays.length);
    // Added up, the goals are the final's, and everybody who scored one was dressed.
    const goals = rest.plays.map((p, i) => ({ p, who: rest.app!.who[i] })).filter((x) => x.p.type === 'goal');
    const last = rest.plays.at(-1)!;
    expect(Math.abs(goals.length - (last.homeScore + last.awayScore))).toBeLessThan(2); // (a shootout's deciding goal isn't a play)
    for (const g of goals) expect([...first.app!.dressed!.home, ...first.app!.dressed!.away]).toContain(g.who.by);
    expect(rest.app!.ended!.length).toBeGreaterThan(30);

    // The website's own page is sent what it always was.
    const web = (await pal.simcast.state({ leagueId: id }))!;
    expect(web.app).toBeNull();
    expect(web.box!.final).toBe(true);
  }, 60_000);

  it("tells the app who's who and when the league moves on", async () => {
    const boss = await caller(tokens[0]);
    const about = async () => (await app.app.inject({ method: 'POST', url: `/api/leagues/${id}/mirror`, headers: { authorization: `Bearer ${tokens[0]}` }, payload: { have: [] } })).json().about;
    const before = await about();
    expect(before.clock).toBeNull();
    expect(before.members.map((m: { name: string; boss: boolean; helps: boolean }) => [m.name, m.boss, m.helps])).toEqual([['boss59', true, false], ['pal59', false, false]]);
    await boss.leagues.setCoCommissioner({ leagueId: id, userId: before.members[1].id, value: true });
    await boss.leagues.updateAdvance({ leagueId: id, advance: { mode: 'scheduled', cron: '0 20 * * 0', timezone: 'Etc/GMT+3', daysPerTick: 7, advanceEarlyWhenAllReady: true } });
    const after = await about();
    expect(after.members[1].helps).toBe(true);
    expect(after.clock).toMatchObject({ cron: '0 20 * * 0', daysPerTick: 7 });
    await boss.leagues.updateAdvance({ leagueId: id, advance: { mode: 'commissioner' } });
  });

  it('shows trades that wait for his word to the commissioner alone', async () => {
    const L = await readLeague(db, id);
    const [a, b, c] = Object.keys(L.teams);
    const waiting = { ...L, trades: [{ id: 'T1', status: 'awaiting-approval', fromTeam: a, toTeam: b }, { id: 'T2', status: 'pending', fromTeam: a, toTeam: b }] } as unknown as League;
    const seen = (team: string | null, boss: boolean) => seenBy(waiting, team, boss).trades!.map((t) => t.id);
    expect(seen(c, true)).toEqual(['T1']); // (an offer that hasn't been answered is still between the two)
    expect(seen(c, false)).toEqual([]);
    expect(seen(a, false)).toEqual(['T1', 'T2']);
  });
});
