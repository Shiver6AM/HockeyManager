/**
 * Phase 49: the match inside the website (build plan stage 15). The Play page opens it as a page of its own, it uses the
 * sign-in the browser already has, and what it downloads is the build this site was published with.
 */
import { mkdirSync, mkdtempSync, readFileSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { afterAll, beforeAll, describe, expect, it } from 'vitest';
import { buildMatchSetup, nextPlayable, statSimResult, type Contract } from '@hockey-gm/sim-core';
import { Scheduler } from '../src/advance';
import { appRouter, buildApp, SESSION_COOKIE } from '../src/app';
import { userFromToken } from '../src/auth';
import { createDb, type Db } from '../src/db';
import { MIN_MATCH_VERSION, versionOk } from '../src/play';
import { readLeague } from '../src/state';

const ICE = join(__dirname, '../../web/public/ice');
const build = JSON.parse(readFileSync(join(ICE, 'build.json'), 'utf8')) as {
  version: string;
  from: string | null;
  files: Record<string, { name: string; size: number; sha256: string }>;
};

describe('phase 49: the build the website runs', () => {
  it('is new enough for this server, and pinned by checksum to one published commit', () => {
    expect(versionOk(build.version)).toBe(true); // (or nobody could open a game)
    expect(Object.keys(build.files).sort()).toEqual(['code', 'data', 'framework', 'loader']);
    for (const f of Object.values(build.files)) {
      expect(f.sha256).toMatch(/^[0-9a-f]{64}$/);
      expect(f.name).toContain(f.sha256.slice(0, 12));
      expect(f.size).toBeGreaterThan(1000);
    }
    expect(build.from).toMatch(/^https:\/\/raw\.githubusercontent\.com\/[\w-]+\/[\w-]+\/[0-9a-f]{40}\/$/);
  });

  // The web build is parked while the Unity version is worked on (the owner, 2026-12-22): it may be behind, never ahead.
  it('is no newer than the match core in this repository', () => {
    const core = readFileSync(join(__dirname, '../../../match/core/CoreInfo.cs'), 'utf8');
    const parts = (v: string) => v.split('.').map(Number);
    const [mine, theirs] = [parts(/Version = "([\d.]+)"/.exec(core)![1]!), parts(build.version)];
    const first = mine.findIndex((n, i) => n !== theirs[i]);
    expect(first < 0 || mine[first]! > theirs[first]!).toBe(true);
  });
});

describe('phase 49: playing in the browser', () => {
  let db: Db;
  let scheduler: Scheduler;
  let app: Awaited<ReturnType<typeof buildApp>>['app'];
  let cookie: string;
  let leagueId: string;

  beforeAll(async () => {
    db = await createDb('memory://');
    scheduler = new Scheduler(db);
    const dist = mkdtempSync(join(tmpdir(), 'hgm-dist-'));
    writeFileSync(join(dist, 'index.html'), '<title>The website</title>');
    mkdirSync(join(dist, 'ice'));
    for (const f of ['index.html', 'ice.js', 'ice.css', 'build.json']) writeFileSync(join(dist, 'ice', f), readFileSync(join(ICE, f)));
    ({ app } = await buildApp({ db, scheduler, webDist: dist }));
    const reg = await app.inject({ method: 'POST', url: '/trpc/auth.register', payload: { username: 'player49', password: 'correct-horse', displayName: 'Pat' } });
    cookie = reg.cookies.find((c) => c.name === SESSION_COOKIE)!.value;
    const me = appRouter.createCaller({ db, scheduler, user: await userFromToken(db, cookie), sessionToken: cookie, setSession: () => {} });
    ({ id: leagueId } = await me.leagues.create({ name: 'Browsers', start: 'season' }));
    await me.leagues.claimTeam({ leagueId, teamId: 'HAL' });
    for (let i = 0; i < 20 && nextPlayable(await readLeague(db, leagueId), 'HAL')?.why !== null; i++) await me.sim.advance({ leagueId, target: { days: 1 } });
  }, 180_000);
  afterAll(async () => {
    await app.close();
    scheduler.stop();
    await db.close();
  });

  const ask = (what: string, payload?: object, cookies: Record<string, string> = { [SESSION_COOKIE]: cookie }) =>
    app.inject({ method: payload ? 'POST' : 'GET', url: `/trpc/${what}`, payload, cookies });

  it('serves the match page itself, and always checks for a newer one', async () => {
    const page = await app.inject(`/ice/index.html?league=${leagueId}`);
    expect(page.statusCode).toBe(200);
    expect(page.body).toContain('ice.js');
    for (const f of ['index.html', 'ice.js', 'build.json']) expect((await app.inject(`/ice/${f}`)).headers['cache-control']).toBe('no-cache');
  });

  it("plays a league's game with nothing but the browser's cookie", async () => {
    expect((await ask('play.mine', undefined, {})).statusCode).toBe(401);
    const { leagues } = (await ask('play.mine')).json().result.data;
    expect(leagues).toHaveLength(1);
    const gameId = leagues[0].next.gameId as number;
    expect(leagues[0].next.state).toBe('ready');

    const opened = await ask('play.open', { leagueId, gameId, difficulty: 'pro', minutes: 20, version: build.version });
    expect(opened.statusCode).toBe(200);
    const setup = opened.json().result.data.setup as Contract.MatchSetup;
    const L = structuredClone(await readLeague(db, leagueId));
    buildMatchSetup(L, gameId);
    const result = structuredClone(statSimResult(L, setup));
    result.producer = { name: 'match-core', version: MIN_MATCH_VERSION };
    result.box.injuries = [];
    expect((await ask('play.submit', { leagueId, gameId, result }, {})).statusCode).toBe(401);
    const sent = await ask('play.submit', { leagueId, gameId, result });
    expect(sent.json()).toEqual({ result: { data: { ok: true, again: false } } });
    // The page may not have heard: sending it again does no harm.
    expect((await ask('play.submit', { leagueId, gameId, result })).json().result.data.again).toBe(true);
  });
});
