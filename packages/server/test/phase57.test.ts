/** Phase 57: changing a password, a commissioner's one-time code for someone who has forgotten his, and a site that asks for none. */
import { afterAll, afterEach, beforeAll, describe, expect, it, vi } from 'vitest';
import { Scheduler } from '../src/advance';
import { appRouter } from '../src/app';
import { userFromToken } from '../src/auth';
import { createDb, type Db } from '../src/db';

let db: Db;
let scheduler: Scheduler;
async function caller(token: string | null = null) {
  return appRouter.createCaller({ db, scheduler, user: await userFromToken(db, token ?? undefined), sessionToken: token, setSession: () => {} });
}
const login = async (username: string, password: string) => (await caller()).auth.login({ username, password });
async function person(username: string) {
  const { id, token } = await (await caller()).auth.register({ username, password: 'first-password', displayName: username });
  return { id, token, api: await caller(token) };
}
type Person = Awaited<ReturnType<typeof person>>;
/** (Only who is in it matters here: no need to make 32 teams.) */
async function league(id: string, commissioner: Person, ...others: Person[]) {
  await db.query(
    `insert into leagues (id, name, commissioner_id, invite_code, seed, advance, state) values ($1, $1, $2, $1, 1, '{"mode":"commissioner"}', '{}')`,
    [id, commissioner.id],
  );
  for (const p of [commissioner, ...others]) await db.query('insert into league_members (league_id, user_id) values ($1, $2)', [id, p.id]);
}

describe('phase 57: passwords', () => {
  beforeAll(async () => {
    db = await createDb('memory://');
    scheduler = new Scheduler(db);
  }, 120_000);
  afterAll(async () => {
    scheduler.stop();
    await db.close();
  });

  afterEach(() => vi.unstubAllEnvs());

  it('changes a password, and signs out everywhere else', async () => {
    const p = await person('change57');
    const elsewhere = await login('change57', 'first-password');
    const { code } = await p.api.play.code();
    await expect(p.api.auth.changePassword({ current: 'wrong-password', password: 'second-password' })).rejects.toThrow("isn't right");
    await expect(p.api.auth.changePassword({ current: 'first-password', password: 'short' })).rejects.toThrow('8 characters');
    expect(await userFromToken(db, elsewhere.token)).not.toBeNull();

    await p.api.auth.changePassword({ current: 'first-password', password: 'second-password' });
    expect(await userFromToken(db, p.token)).toMatchObject({ id: p.id });
    expect(await userFromToken(db, elsewhere.token)).toBeNull();
    await expect((await caller()).play.link({ code })).rejects.toThrow("isn't right");
    await expect(login('change57', 'first-password')).rejects.toThrow('Wrong');
    expect((await login('change57', 'second-password')).id).toBe(p.id);
    await expect((await caller()).auth.changePassword({ current: 'second-password', password: 'third-password' })).rejects.toThrow('log in');
  });

  it('sets a new password with a code from the commissioner, once', async () => {
    const [boss, friend, bystander] = [await person('boss57'), await person('friend57'), await person('bystander57')];
    await league('lg57', boss, friend, bystander);
    const first = await boss.api.leagues.resetCode({ leagueId: 'lg57', userId: friend.id });
    const made = await boss.api.leagues.resetCode({ leagueId: 'lg57', userId: friend.id });
    expect(made).toMatchObject({ username: 'friend57', hours: 24 });
    expect(made.code).toMatch(/^[A-Z2-9]{4}-[A-Z2-9]{4}-[A-Z2-9]{4}$/);
    // Nothing has changed yet, he's been told, and the code itself isn't kept.
    expect((await login('friend57', 'first-password')).id).toBe(friend.id);
    expect(await db.query('select 1 from notifications where user_id = $1', [friend.id])).toHaveLength(2);
    expect(JSON.stringify(await db.query('select * from reset_codes'))).not.toContain(made.code.slice(0, 4));

    const nobody = await caller();
    await expect(nobody.auth.reset({ code: first.code, password: 'second-password' })).rejects.toThrow("isn't right"); // (the later one replaced it)
    await expect(nobody.auth.reset({ code: made.code, password: 'short' })).rejects.toThrow('8 characters');
    const back = await nobody.auth.reset({ code: ` ${made.code.toLowerCase().replaceAll('-', '')} `, password: 'second-password' });
    expect(back).toMatchObject({ id: friend.id, username: 'friend57' });
    expect(await userFromToken(db, back.token)).toMatchObject({ id: friend.id });
    expect(await userFromToken(db, friend.token)).toBeNull();
    await expect(login('friend57', 'first-password')).rejects.toThrow('Wrong');
    await expect(nobody.auth.reset({ code: made.code, password: 'third-password' })).rejects.toThrow("isn't right");
    expect((await login('bystander57', 'first-password')).id).toBe(bystander.id);
  });

  it('refuses a code that has run out', async () => {
    const [boss, friend] = [await person('late57'), await person('later57')];
    await league('late57', boss, friend);
    const { code } = await boss.api.leagues.resetCode({ leagueId: 'late57', userId: friend.id });
    await db.query("update reset_codes set expires_at = now() - interval '1 minute' where user_id = $1", [friend.id]);
    await expect((await caller()).auth.reset({ code, password: 'second-password' })).rejects.toThrow('run out');
    expect((await login('later57', 'first-password')).id).toBe(friend.id);
  });

  it('makes codes only for the commissioner, and only for people he could not use them against', async () => {
    const [boss, friend, other, stranger] = [await person('chief57'), await person('pal57'), await person('rival57'), await person('stranger57')];
    await league('mine57', boss, friend);
    const ask = (p: Person, userId: string, leagueId = 'mine57') => p.api.leagues.resetCode({ leagueId, userId });
    await expect(ask(friend, boss.id)).rejects.toThrow('Commissioner only');
    await db.query("update league_members set co_commissioner = true where league_id = 'mine57' and user_id = $1", [friend.id]);
    await expect(ask(friend, boss.id)).rejects.toThrow('Commissioner only');
    await expect(ask(stranger, friend.id)).rejects.toThrow('not in this league');
    await expect(ask(boss, stranger.id)).rejects.toThrow('not in this league');
    await expect(ask(boss, boss.id)).rejects.toThrow('your own password');

    // A league he plays alone is no reason to refuse; one with other people in it, run by somebody else, is.
    await league('alone57', friend);
    await expect(ask(boss, friend.id)).resolves.toBeTruthy();
    await league('theirs57', other, friend);
    await expect(ask(boss, friend.id)).rejects.toThrow('someone else runs');
  });

  it('asks for passwords unless the owner has plainly turned them off', async () => {
    await person('strict57');
    for (const v of ['', 'on', 'true', 'offf']) {
      vi.stubEnv('REQUIRE_PASSWORDS', v);
      const nobody = await caller();
      expect(await nobody.auth.passwords()).toEqual({ required: true, mine: false });
      await expect(nobody.auth.login({ username: 'strict57' })).rejects.toThrow('Wrong');
      await expect(nobody.auth.register({ username: 'none57', displayName: 'None' })).rejects.toThrow('Choose a password');
    }
  });

  it('lets people in by username while passwords are off, and out again when they are back', async () => {
    const old = await person('old57');
    vi.stubEnv('REQUIRE_PASSWORDS', 'off');
    const nobody = await caller();
    const oldIn = await nobody.auth.login({ username: 'OLD57' });
    expect(oldIn.id).toBe(old.id);
    await expect(nobody.auth.login({ username: 'ghost57' })).rejects.toThrow('Nobody');
    const [quiet, careful] = [await nobody.auth.register({ username: 'quiet57', displayName: 'Quiet' }), await nobody.auth.register({ username: 'careful57', displayName: 'Careful' })];
    const oldApi = await caller(oldIn.token);
    const app = await nobody.play.link({ code: (await oldApi.play.code()).code });
    expect(await oldApi.auth.passwords()).toEqual({ required: false, mine: true });
    // Someone who has a password still has to know it to change it; someone with none just sets one.
    await expect(oldApi.auth.changePassword({ current: '', password: 'taken-password' })).rejects.toThrow("isn't right");
    const carefulApi = await caller(careful.token);
    expect(await carefulApi.auth.passwords()).toEqual({ required: false, mine: false });
    await carefulApi.auth.changePassword({ current: '', password: 'careful-password' });

    vi.stubEnv('REQUIRE_PASSWORDS', undefined);
    for (const t of [oldIn.token, app.token, quiet.token, careful.token]) expect(await userFromToken(db, t)).toBeNull();
    expect(await userFromToken(db, old.token)).toMatchObject({ id: old.id }); // (he logged in with his password)
    expect((await login('old57', 'first-password')).id).toBe(old.id);
    expect((await login('careful57', 'careful-password')).id).toBe(careful.id);
    for (const p of ['', 'none']) await expect(login('quiet57', p)).rejects.toThrow('Wrong');
  });
});
