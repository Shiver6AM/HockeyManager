/** Phase 52: finding each other for a match online (stage S13). The site only introduces people; the game goes directly between them. */
import { afterAll, beforeAll, describe, expect, it } from 'vitest';
import { Scheduler } from '../src/advance';
import { appRouter } from '../src/app';
import { userFromToken } from '../src/auth';
import { createDb, type Db } from '../src/db';
import { Rooms } from '../src/rooms';

let db: Db;
let scheduler: Scheduler;
async function caller(token: string | null = null) {
  return appRouter.createCaller({ db, scheduler, user: await userFromToken(db, token ?? undefined), sessionToken: token, setSession: () => {} });
}

describe('phase 52: rooms for online games', () => {
  const people: Awaited<ReturnType<typeof caller>>[] = [];
  beforeAll(async () => {
    db = await createDb('memory://');
    scheduler = new Scheduler(db);
    for (const n of ['host52', 'one52', 'two52']) people.push(await caller((await (await caller()).auth.register({ username: n, password: 'correct-horse', displayName: n })).token));
  }, 120_000);
  afterAll(async () => {
    scheduler.stop();
    await db.close();
  });

  it('introduces two people, and tells nobody more than he needs', async () => {
    const [host, one, two] = people;
    const at = (n: number) => [`203.0.113.${n}:40000`, `192.168.1.${n}:40000`];
    const opened = await host.online.open({ version: '1', addresses: at(1), seats: [{ side: 'home' }, { side: 'away' }, { side: 'home', position: 'C' }] });
    expect(opened.room).toMatch(/^[A-Z2-9]{6}$/);
    const joined = await one.online.join({ version: '1', room: ` ${opened.room.toLowerCase()} `, addresses: at(2), side: 'away' });
    expect(joined.seat).toBe(1);
    expect(joined.seats[0]).toMatchObject({ name: 'host52', addresses: at(1), code: null, here: true });
    expect(joined.seats[1].code).toMatch(/^[0-9a-f]{16}$/);
    await two.online.join({ version: '1', room: opened.room, addresses: at(3) });
    const seen = await one.online.look({ room: opened.room });
    expect(seen.seats[2]).toMatchObject({ name: 'two52', addresses: [], code: null, position: 'C' });
    const all = await host.online.look({ room: opened.room });
    expect(all.seats[1]).toMatchObject({ addresses: at(2), code: joined.seats[1].code });
    expect(new Set(all.seats.map((s) => s.code)).size).toBe(3);

    // The code of the host's place on Unity Relay is for everybody in the room, for when they can't reach each other directly.
    expect(all.relay).toBeNull();
    const relayed = await host.online.open({ version: '1', addresses: at(1), seats: [{ side: 'home' }, { side: 'away' }], relay: 'BCDFGH' });
    expect((await one.online.join({ version: '1', room: relayed.room, addresses: at(2) })).relay).toBe('BCDFGH');
    await expect(host.online.open({ version: '1', addresses: [], seats: [{ side: 'home' }, { side: 'away' }], relay: 'http://x' })).rejects.toThrow();
  });

  it('gives a seat back to whoever comes again, and up when he leaves', async () => {
    const [host, one, two] = people;
    const at = (n: number) => [`203.0.113.${n}:40000`];
    const opened = await host.online.open({ version: '1', addresses: at(1), seats: [{ side: 'home' }, { side: 'away' }, { side: 'home' }] });
    const joined = await one.online.join({ version: '1', room: opened.room, addresses: at(2), side: 'away' });
    await two.online.join({ version: '1', room: opened.room, addresses: at(3) });
    // Joining again is the same seat; leaving gives it up, and its code with it.
    expect((await one.online.join({ version: '1', room: opened.room, addresses: at(4) })).seats[1].code).toBe(joined.seats[1].code);
    await one.online.leave({ room: opened.room });
    await expect(one.online.look({ room: opened.room })).rejects.toThrow('any more');
    expect((await host.online.look({ room: opened.room })).seats[1].code).not.toBe(joined.seats[1].code);
    await host.online.leave({ room: opened.room });
    await expect(two.online.look({ room: opened.room })).rejects.toThrow('any more');
  });

  it('refuses strangers, other versions, full games and nonsense', async () => {
    const [host, one, two] = people;
    const { room } = await host.online.open({ version: '1', addresses: [], seats: [{ side: 'home' }, { side: 'home' }] });
    await expect((await caller()).online.join({ version: '1', room, addresses: [] })).rejects.toThrow();
    await expect(one.online.join({ version: '2', room, addresses: [] })).rejects.toThrow('same one');
    await expect(one.online.join({ version: '1', room, addresses: [], side: 'away' })).rejects.toThrow('side is full');
    await one.online.join({ version: '1', room, addresses: [] });
    await expect(two.online.join({ version: '1', room, addresses: [] })).rejects.toThrow('full');
    await expect(two.online.look({ room })).rejects.toThrow('any more');
    for (const bad of ['example.com:4000', '1.2.3.4', '1.2.3.4:80', '1.2.3.4:4000:1', '1.2.3.4:99999']) await expect(two.online.join({ version: '1', room, addresses: [bad] })).rejects.toThrow('Not an address');
  });

  it('forgets old rooms and stops guessing', () => {
    let now = 1e12;
    const rooms = new Rooms(() => now);
    const { room } = rooms.open('a', 'A', '1', [{ side: 'home' }, { side: 'away' }], []);
    expect(rooms.open('a', 'A', '1', [{ side: 'home' }, { side: 'away' }], []).room).not.toBe(room);
    for (let i = 0; i < 30; i++) expect(() => rooms.join('b', 'B', '1', 'NOPE', [])).toThrow('no game');
    expect(() => rooms.join('b', 'B', '1', 'NOPE', [])).toThrow('ten minutes');
    now += 4 * 3600_000;
    expect(() => rooms.join('b', 'B', '1', 'NOPE', [])).toThrow('no game');
    expect(() => rooms.look('a', room)).toThrow();
  });
});
