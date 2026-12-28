/** Phase 58: pictures in team designs. The Windows game sends them to the league, and only what a design shows is kept. */
import { createHash } from 'node:crypto';
import { readFileSync } from 'node:fs';
import { deflateSync, gzipSync } from 'node:zlib';
import { afterAll, beforeAll, describe, expect, it } from 'vitest';
import type { Contract } from '@hockey-gm/sim-core';
import { Scheduler } from '../src/advance';
import { appRouter, buildApp } from '../src/app';
import { userFromToken } from '../src/auth';
import { createDb, type Db } from '../src/db';
import { importLeague } from '../src/leagueimport';
import { pictureId } from '../src/pictures';
import { readLeagueJson } from '../src/state';

/** A small PNG, each row kept in another of PNG's five ways, and its id worked out from the colours. */
function picture(w: number, h: number, seed: number) {
  const px = Buffer.from(Array.from({ length: w * h * 4 }, (_, i) => (i * 37 + (i >> 3) * 11 + seed * 53) & 255));
  const row = w * 4;
  const raw = Buffer.alloc((row + 1) * h);
  for (let y = 0; y < h; y++) {
    const how = y % 5;
    raw[y * (row + 1)] = how;
    for (let x = 0; x < row; x++) {
      const a = x >= 4 ? px[y * row + x - 4] : 0;
      const b = y ? px[(y - 1) * row + x] : 0;
      const c = y && x >= 4 ? px[(y - 1) * row + x - 4] : 0;
      const p = a + b - c;
      const paeth = Math.abs(p - a) <= Math.abs(p - b) && Math.abs(p - a) <= Math.abs(p - c) ? a : Math.abs(p - b) <= Math.abs(p - c) ? b : c;
      raw[y * (row + 1) + 1 + x] = px[y * row + x] - [0, a, b, (a + b) >> 1, paeth][how];
    }
  }
  const head = Buffer.alloc(13);
  head.writeUInt32BE(w, 0);
  head.writeUInt32BE(h, 4);
  head.set([8, 6, 0, 0, 0], 8);
  const chunk = (kind: string, data: Buffer) => {
    const n = Buffer.alloc(4);
    n.writeUInt32BE(data.length);
    return Buffer.concat([n, Buffer.from(kind), data, Buffer.alloc(4)]);
  };
  const png = Buffer.concat([Buffer.from('89504e470d0a1a0a', 'hex'), chunk('IHDR', head), chunk('IDAT', deflateSync(raw)), chunk('IEND', Buffer.alloc(0))]);
  const size = Buffer.alloc(4);
  size.writeInt32LE(w);
  return { png, id: createHash('sha256').update(size).update(px).digest('hex').slice(0, 16) };
}

let db: Db;
let scheduler: Scheduler;
async function caller(token: string | null) {
  return appRouter.createCaller({ db, scheduler, user: await userFromToken(db, token ?? undefined), sessionToken: token, setSession: () => {} });
}
const design = () => JSON.parse(readFileSync(new URL('../../../match/fixtures/design/everything.design.json', import.meta.url), 'utf8')) as Contract.TeamDesign;
const [one, two] = [picture(7, 11, 1), picture(12, 6, 2)];
const layer = (id: string) => ({ shape: `image.${id}`, text: 'badge.png', x: 50, y: 50, w: 60, h: 60, fill: { kind: 'solid' as const, a: '0' } });

describe('phase 58: pictures in team designs', () => {
  let me: string;
  let friend: string;
  let stranger: string;
  let leagueId: string;
  beforeAll(async () => {
    db = await createDb('memory://');
    scheduler = new Scheduler(db);
    const c = await caller(null);
    const join = async (name: string) => (await c.auth.register({ username: name, password: 'correct-horse', displayName: name })).token;
    [me, friend, stranger] = [await join('pictures58'), await join('friend58'), await join('stranger58')];
    ({ id: leagueId } = await (await caller(me)).leagues.create({ name: 'Painters', start: 'season' }));
    await (await caller(me)).leagues.claimTeam({ leagueId, teamId: 'HAL' });
    const { inviteCode } = await (await caller(me)).leagues.overview({ leagueId });
    await (await caller(friend)).leagues.join({ inviteCode });
  }, 180_000);
  afterAll(async () => {
    scheduler.stop();
    await db.close();
  });

  it('knows a picture by what is in it, and nothing else', () => {
    expect(pictureId(one.png)).toBe(one.id);
    expect(pictureId(two.png)).toBe(two.id);
    expect(pictureId(Buffer.concat([one.png, Buffer.from('more')]))).toBeNull();
    expect(pictureId(one.png.subarray(0, one.png.length - 20))).toBeNull();
    const huge = Buffer.from(one.png);
    huge.writeUInt32BE(5000, 16);
    expect(pictureId(huge)).toBeNull();
    expect(pictureId(Buffer.from('<svg onload="alert(1)"></svg>'.padEnd(80)))).toBeNull();
  });

  it('keeps the pictures a design shows, for the league and nobody else', async () => {
    const mine = await caller(me);
    const d = design();
    d.logo.push(layer(one.id));
    d.home.jersey.art = [layer(two.id)];
    const ids = [one.id, two.id];
    expect(await mine.design.missing({ leagueId, ids })).toEqual({ ids });
    await expect(mine.design.save({ leagueId, json: JSON.stringify(d) })).rejects.toThrow(/hasn't got/);
    for (const p of [one, two]) expect(await mine.design.addPicture({ leagueId, png: p.png.toString('base64') })).toEqual({ id: p.id });
    expect(await mine.design.missing({ leagueId, ids })).toEqual({ ids: [] });
    await mine.design.save({ leagueId, json: JSON.stringify(d) });

    const theirs = await caller(friend);
    expect((await theirs.design.logos({ leagueId, rev: 1 })).HAL.logo.at(-1)!.shape).toBe(`image.${one.id}`);
    expect(await theirs.design.picture({ leagueId, id: one.id })).toEqual({ png: one.png.toString('base64') });
    // Whoever has no team sends none.
    await expect(theirs.design.addPicture({ leagueId, png: one.png.toString('base64') })).rejects.toThrow(/do not manage/);
    await expect(mine.design.addPicture({ leagueId, png: Buffer.from('nothing').toString('base64') })).rejects.toThrow(/can't be used/);

    const { app } = await buildApp({ db, scheduler });
    const get = (id: string, token?: string) => app.inject({ url: `/api/pictures/${id}.png`, ...(token && { cookies: { hgm_session: token } }) });
    const shown = await get(two.id, friend);
    expect([shown.statusCode, shown.headers['content-type'], shown.headers['cache-control']]).toEqual([200, 'image/png', 'private, max-age=31536000, immutable']);
    expect(shown.rawPayload.equals(two.png)).toBe(true);
    expect((await get(two.id, stranger)).statusCode).toBe(404);
    expect((await get(two.id)).statusCode).toBe(401);
    expect((await get('nothing', friend)).statusCode).toBe(404);
    await app.close();
  });

  it('goes with a copy of the league, and out with the last design that shows it', async () => {
    const copy = await importLeague(db, (await userFromToken(db, me))!.id, gzipSync(await readLeagueJson(db, leagueId)), { newId: () => 'lg_copy58', inviteCode: () => 'COPY58' });
    const mine = await caller(me);
    expect(await mine.design.missing({ leagueId: copy.id, ids: [one.id, two.id] })).toEqual({ ids: [] });

    const later = () => db.query("update design_pictures set created_at = now() - interval '2 hours'");
    await later();
    const d = design();
    d.logo.push(layer(one.id));
    await mine.design.save({ leagueId, json: JSON.stringify(d) });
    expect(await mine.design.missing({ leagueId, ids: [one.id, two.id] })).toEqual({ ids: [two.id] });
    await later();
    await mine.design.save({ leagueId, json: null });
    expect(await mine.design.missing({ leagueId, ids: [one.id] })).toEqual({ ids: [one.id] });
    expect(await mine.design.missing({ leagueId: copy.id, ids: [one.id, two.id] })).toEqual({ ids: [] });
  });
});
