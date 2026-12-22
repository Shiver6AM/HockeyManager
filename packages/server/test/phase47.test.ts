/**
 * Phase 47: team designs (build plan stage 9.6). A manager saves a logo and uniforms for his own team; everyone sees them,
 * the playable match gets them, and nothing broken or oversized gets into the league.
 */
import { execFileSync } from 'node:child_process';
import { readFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import { afterAll, beforeAll, describe, expect, it } from 'vitest';
import { buildMatchSetup, defaultDesign, designErrors, generateLeague, upcomingGames, type Contract } from '@hockey-gm/sim-core';
import { DESIGN_PARTS } from '@hockey-gm/sim-core/src/design-library';
import { contractValidators } from '../../../tools/check-match';
import { Scheduler } from '../src/advance';
import { appRouter } from '../src/app';
import { userFromToken } from '../src/auth';
import { createDb, type Db } from '../src/db';
import { parseExport } from '../src/leagueimport';
import { packState, readLeague } from '../src/state';

let db: Db;
let scheduler: Scheduler;
async function caller(token: string | null = null) {
  return appRouter.createCaller({ db, scheduler, user: await userFromToken(db, token ?? undefined), sessionToken: token, setSession: () => {} });
}
const everything = () => readFileSync(new URL('../../../match/fixtures/design/everything.design.json', import.meta.url), 'utf8');

describe('phase 47: team designs', () => {
  let me: string;
  let friend: string;
  let leagueId: string;
  beforeAll(async () => {
    db = await createDb('memory://');
    scheduler = new Scheduler(db);
    const c = await caller();
    me = (await c.auth.register({ username: 'design47', password: 'correct-horse', displayName: 'D' })).token;
    friend = (await c.auth.register({ username: 'friend47', password: 'correct-horse', displayName: 'F' })).token;
    ({ id: leagueId } = await (await caller(me)).leagues.create({ name: 'Designers', start: 'season' }));
    await (await caller(me)).leagues.claimTeam({ leagueId, teamId: 'HAL' });
    const { inviteCode } = await (await caller(me)).leagues.overview({ leagueId });
    await (await caller(friend)).leagues.join({ inviteCode });
  }, 180_000);
  afterAll(async () => {
    scheduler.stop();
    await db.close();
  });

  it('saves a design for your own team and shows it to everyone', async () => {
    const mine = await caller(me);
    const before = (await mine.leagues.overview({ leagueId })).teams.find((t) => t.abbr === 'HAL')!.colors;
    expect((await mine.leagues.overview({ leagueId })).designs).toBe(0);
    await mine.design.save({ leagueId, json: everything() });
    const theirs = await caller(friend);
    const ov = await theirs.leagues.overview({ leagueId });
    expect(ov.designs).toBe(1);
    expect(ov.teams.find((t) => t.abbr === 'HAL')!.colors).toEqual(['#0b4f3a', '#c69214']);
    // The overview is asked for all the time: designs aren't in it, only that there are some.
    expect(JSON.stringify(ov)).not.toContain('jersey');
    const logos = await theirs.design.logos({ leagueId, rev: ov.designs });
    expect(Object.keys(logos)).toEqual(['HAL']);
    expect(logos.HAL.logo).toHaveLength(6);
    expect((await theirs.design.team({ leagueId, teamId: 'HAL', rev: 1 })).design).toEqual(JSON.parse(everything()));
    expect((await theirs.design.team({ leagueId, teamId: 'MON', rev: 1 })).design).toBeNull();
    // Someone without a team has nothing to save to.
    await expect(theirs.design.save({ leagueId, json: everything() })).rejects.toThrow(/do not manage/);

    // The playable match gets it, by the contract.
    const L = structuredClone(await readLeague(db, leagueId));
    const g = upcomingGames(L).find((x) => x.home === 'HAL' || x.away === 'HAL') ?? L.schedule.find((x) => x.home === 'HAL')!;
    const setup = buildMatchSetup(L, g.id);
    const [us, them] = g.home === 'HAL' ? [setup.home, setup.away] : [setup.away, setup.home];
    expect(us.design).toEqual(JSON.parse(everything()));
    expect(them).not.toHaveProperty('design');
    const v = contractValidators();
    expect(v.setup(setup), JSON.stringify(v.setup.errors)).toBe(true);

    // It's kept with the archive, so the day-to-day save doesn't carry it.
    const { unpack } = await import('../src/codec');
    const packed = await packState(L);
    expect(unpack(packed.z)).not.toContain('"jersey"');
    expect(unpack(packed.archive)).toContain('"jersey"');

    await mine.design.save({ leagueId, json: null });
    const after = await mine.leagues.overview({ leagueId });
    expect(after.designs).toBe(2);
    expect(after.teams.find((t) => t.abbr === 'HAL')!.colors).toEqual(before);
    expect(await mine.design.logos({ leagueId, rev: 2 })).toEqual({});
  });

  it('keeps out what the game could not read', async () => {
    const c = await caller(me);
    const refused = async (change: (d: Record<string, any>) => void) => {
      const d = JSON.parse(everything());
      change(d);
      await expect(c.design.save({ leagueId, json: JSON.stringify(d) })).rejects.toThrow(/can't be used/);
    };
    await refused((d) => (d.logo[0].x = '50"/><script>'));
    await refused((d) => (d.logo[0].flipX = 'yes'));
    await refused((d) => (d.logo[0].group = 1.5));
    await refused((d) => delete d.logo[0].w);
    await refused((d) => (d.logo[0].extra = 1));
    await refused((d) => (d.home.jersey.base.a = 'url(#x)'));
    await refused((d) => (d.home.jersey = null));
    await refused((d) => (d.logo = Array.from({ length: 41 }, () => d.logo[0])));
    for (const json of ['', 'null', '[]', '{}', '"x"', '{"version":1}']) await expect(c.design.save({ leagueId, json })).rejects.toThrow();
    await expect(c.design.save({ leagueId, json: 'x'.repeat(40_000) })).rejects.toThrow();
    expect((await c.leagues.overview({ leagueId })).designs).toBe(2);
  });

  it('loads the way the live server does', () => {
    // (vitest finds modules its own way: a server that couldn't start with tsx once passed every test here.)
    const cwd = fileURLToPath(new URL('../', import.meta.url));
    const out = execFileSync(process.execPath, ['--import', 'tsx', '--input-type=module', '-e', "const { appRouter } = await import('./src/app.ts'); console.log(typeof appRouter.createCaller)"], { cwd, encoding: 'utf8' });
    expect(out.trim()).toBe('function');
  }, 60_000);

  it('leaves broken designs out of an imported league', () => {
    const L = generateLeague({ seed: 3 });
    const good = JSON.parse(everything());
    L.designs = { HAL: good, MON: { ...good, palette: ['red'] }, NOPE: good };
    expect(Object.keys(parseExport(Buffer.from(JSON.stringify(L))).designs!)).toEqual(['HAL']);
  });

  it('allows everything the schema has', () => {
    // The strict check knows the same fields as match.schema.json: a design with every one of them passes both.
    const d = JSON.parse(everything()) as Contract.TeamDesign;
    d.third.jersey.sleeves = { kind: 'solid', a: '1' };
    d.logo[0].flipY = true;
    d.logo[0].opacity = 0.5;
    expect(designErrors(d, DESIGN_PARTS)).toEqual([]);
    expect(designErrors(defaultDesign(DESIGN_PARTS, { abbr: 'XYZ', colors: ['#111111', '#eeeeee'] }), DESIGN_PARTS)).toEqual([]);
  });
});
