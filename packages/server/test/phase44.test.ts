import { gunzipSync } from 'node:zlib';
import { afterAll, beforeAll, describe, expect, it, vi } from 'vitest';
import { Scheduler } from '../src/advance';
import { appRouter, buildApp } from '../src/app';
import { userFromToken } from '../src/auth';
import { createDb, type Db } from '../src/db';
import { startKeepalive } from '../src/keepalive';
import { readLeague } from '../src/state';

let db: Db;
let scheduler: Scheduler;
async function caller(token: string | null = null) {
  return appRouter.createCaller({ db, scheduler, user: await userFromToken(db, token ?? undefined), sessionToken: token, setSession: () => {} });
}

describe('phase 44: importing a league from its export', () => {
  let token: string;
  let other: string;
  let leagueId: string;
  let app: Awaited<ReturnType<typeof buildApp>>['app'];
  let file: Buffer;
  beforeAll(async () => {
    db = await createDb('memory://');
    scheduler = new Scheduler(db);
    token = (await (await caller()).auth.register({ username: 'import44', password: 'correct-horse', displayName: 'I' })).token;
    other = (await (await caller()).auth.register({ username: 'later44', password: 'correct-horse', displayName: 'L' })).token;
    const c = await caller(token);
    ({ id: leagueId } = await c.leagues.create({ name: 'Original League', start: 'season' }));
    await c.leagues.claimTeam({ leagueId, teamId: 'HAL' });
    await c.sim.advance({ leagueId, target: { days: 6 } });
    ({ app } = await buildApp({ db, scheduler }));
    const res = await app.inject({ method: 'GET', url: `/api/leagues/${leagueId}/export`, headers: { cookie: `hgm_session=${token}` } });
    expect(res.statusCode).toBe(200);
    file = res.rawPayload;
  }, 180_000);
  afterAll(async () => {
    await app.close();
    scheduler.stop();
    await db.close();
  });

  it('rebuilds the league from the downloaded file, owned by whoever imports it', async () => {
    const res = await app.inject({
      method: 'POST',
      url: '/api/leagues/import?name=Restored%20League',
      headers: { cookie: `hgm_session=${other}`, 'content-type': 'application/octet-stream' },
      payload: file,
    });
    expect(res.statusCode).toBe(200);
    const { id, name, hadManagers } = res.json() as { id: string; name: string; hadManagers: number };
    expect(name).toBe('Restored League');
    expect(hadManagers).toBe(1);
    const A = await readLeague(db, leagueId);
    const B = await readLeague(db, id);
    expect(B.id).toBe(id);
    expect([B.season, B.day, B.phase]).toEqual([A.season, A.day, A.phase]);
    expect(Object.keys(B.players).length).toBe(Object.keys(A.players).length);
    expect(B.schedule.filter((g) => g.result).length).toBe(A.schedule.filter((g) => g.result).length);
    expect(B.skaterStats).toEqual(A.skaterStats);
    expect(B.careerStats).toEqual(A.careerStats);
    // Nobody manages a team yet; the importer is the commissioner and can take one.
    expect(Object.values(B.teams).every((t) => t.controller.kind === 'ai')).toBe(true);
    const c = await caller(other);
    const ov = await c.leagues.overview({ leagueId: id });
    expect(ov.isCommissioner).toBe(true);
    await c.leagues.claimTeam({ leagueId: id, teamId: 'HAL' });
    // And it plays on.
    await c.sim.advance({ leagueId: id, target: { days: 1 } });
    expect((await readLeague(db, id)).day).toBe(A.day + 1);
    // The original is untouched.
    expect((await readLeague(db, leagueId)).teams.HAL.controller.kind).toBe('human');
  }, 120_000);

  it('takes the file unzipped too, and refuses what isn’t a league or a guest', async () => {
    const plain = gunzipSync(file);
    const ok = await app.inject({ method: 'POST', url: '/api/leagues/import', headers: { cookie: `hgm_session=${token}`, 'content-type': 'application/json' }, payload: plain });
    expect(ok.statusCode).toBe(200);
    expect((ok.json() as { name: string }).name).toBe('Original League');
    const bad = await app.inject({ method: 'POST', url: '/api/leagues/import', headers: { cookie: `hgm_session=${token}`, 'content-type': 'application/octet-stream' }, payload: Buffer.from('{"hello":1}') });
    expect(bad.statusCode).toBe(400);
    expect((bad.json() as { error: string }).error).toMatch(/isn't a league export/);
    const guest = await app.inject({ method: 'POST', url: '/api/leagues/import', headers: { 'content-type': 'application/octet-stream' }, payload: file });
    expect(guest.statusCode).toBe(401);
  });
});

describe('phase 44: keeping a free Supabase project awake', () => {
  it('asks Postgres something small every few hours (and leaves the embedded database alone)', async () => {
    vi.useFakeTimers();
    try {
      const queries: string[] = [];
      const fake = { kind: 'postgres', query: async (sql: string) => (queries.push(sql), [{ n: 3 }]) } as unknown as Db;
      const logs: string[] = [];
      const stop = startKeepalive(fake, (m) => logs.push(m), 6);
      await vi.advanceTimersByTimeAsync(6 * 3_600_000 + 10);
      await vi.advanceTimersByTimeAsync(6 * 3_600_000);
      expect(queries).toHaveLength(2);
      expect(logs[0]).toMatch(/3 leagues/);
      stop();
      await vi.advanceTimersByTimeAsync(24 * 3_600_000);
      expect(queries).toHaveLength(2);
      const lite = { kind: 'pglite', query: async () => (queries.push('x'), []) } as unknown as Db;
      startKeepalive(lite, () => {}, 6);
      await vi.advanceTimersByTimeAsync(24 * 3_600_000);
      expect(queries).toHaveLength(2);
    } finally {
      vi.useRealTimers();
    }
  });
});
