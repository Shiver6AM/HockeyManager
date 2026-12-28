/**
 * Local username/password auth with server-side sessions.
 * Swappable for Supabase Auth later: everything else only depends on
 * `userFromToken` returning a user.
 */
import { createHash, randomBytes, randomInt, scrypt as scryptCb, timingSafeEqual } from 'node:crypto';
import { promisify } from 'node:util';
import type { Db, Queryable } from './db';

const scrypt = promisify(scryptCb) as (pw: string, salt: Buffer, len: number) => Promise<Buffer>;
const SESSION_DAYS = 30;

export interface User {
  id: string;
  username: string;
  displayName: string;
}

/**
 * Whether logging in takes a password. The site's owner can turn that off (REQUIRE_PASSWORDS=off, see DEPLOY.md): then
 * a username is enough, for anyone who has it. Anything but a plain "off" leaves passwords on.
 */
export const passwordsRequired = () => !/^(off|false|no|0)$/i.test(process.env.REQUIRE_PASSWORDS?.trim() ?? '');

/** In place of a hash, for an account made while passwords were off: no password matches it. */
export const NO_PASSWORD = 'none';

export const newId = (prefix: string) => `${prefix}_${randomBytes(9).toString('base64url')}`;

export async function hashPassword(password: string): Promise<string> {
  const salt = randomBytes(16);
  const key = await scrypt(password, salt, 64);
  return `scrypt$${salt.toString('base64')}$${key.toString('base64')}`;
}

export async function verifyPassword(password: string, stored: string): Promise<boolean> {
  if (stored === NO_PASSWORD) return false;
  const [, saltB64, keyB64] = stored.split('$');
  const expected = Buffer.from(keyB64, 'base64');
  const key = await scrypt(password, Buffer.from(saltB64, 'base64'), expected.length);
  return timingSafeEqual(key, expected);
}

/** No letters or digits that look alike. */
const LETTERS = 'ABCDEFGHJKMNPQRSTUVWXYZ23456789';

/** A one-time code to read out or type in, in groups of four. Only its hash is stored. */
export const newCode = (length: number) =>
  Array.from({ length }, (_, i) => (i && i % 4 === 0 ? '-' : '') + LETTERS[randomInt(LETTERS.length)]).join('');
/** (Typed in any case, with or without the dashes.) */
export const hashCode = (code: string) =>
  createHash('sha256')
    .update(code.toUpperCase().replace(/[^A-Z0-9]/g, ''))
    .digest('hex');

/** `noPassword`: got without one, so it lasts only while passwords are off. */
export async function createSession(db: Queryable, userId: string, noPassword = !passwordsRequired()): Promise<string> {
  const token = randomBytes(32).toString('base64url');
  await db.query(`insert into sessions (token, user_id, expires_at, no_password) values ($1, $2, now() + interval '${SESSION_DAYS} days', $3)`, [
    token,
    userId,
    noPassword,
  ]);
  return token;
}

export async function userFromToken(db: Queryable, token: string | undefined): Promise<User | null> {
  if (!token) return null;
  const rows = await db.query<{ id: string; username: string; display_name: string }>(
    `select u.id, u.username, u.display_name from sessions s join users u on u.id = s.user_id
     where s.token = $1 and s.expires_at > now() and not (s.no_password and $2)`,
    [token, passwordsRequired()],
  );
  const r = rows[0];
  return r ? { id: r.id, username: r.username, displayName: r.display_name } : null;
}

export async function deleteSession(db: Queryable, token: string) {
  await db.query('delete from sessions where token = $1', [token]);
}

/** A new password: signed out everywhere (but here, if `keep` is this session), and codes made for the old one don't work. */
async function setPassword(q: Queryable, userId: string, hash: string, keep: string | null) {
  await q.query('update users set password_hash = $1 where id = $2', [hash, userId]);
  await q.query('delete from sessions where user_id = $1 and token is distinct from $2', [userId, keep]);
  await q.query('delete from link_codes where user_id = $1', [userId]);
  await q.query('delete from reset_codes where user_id = $1', [userId]);
}

/** False: the current password isn't right. (An account that has none yet needs none to set one.) */
export async function changePassword(db: Db, userId: string, current: string, next: string, keep: string | null): Promise<boolean> {
  const [u] = await db.query<{ password_hash: string }>('select password_hash from users where id = $1', [userId]);
  if (!u || (u.password_hash !== NO_PASSWORD && !(await verifyPassword(current, u.password_hash)))) return false;
  const hash = await hashPassword(next);
  await db.tx((q) => setPassword(q, userId, hash, keep));
  return true;
}

const RESET_HOURS = 24;

/**
 * May this commissioner make a reset code for this person? Whoever holds one can get into the whole account, so not
 * when he also plays with other people in a league someone else runs.
 */
export async function mayReset(db: Queryable, commissionerId: string, userId: string): Promise<boolean> {
  const others = await db.query(
    `select 1 from league_members m join leagues l on l.id = m.league_id
     where m.user_id = $1 and l.commissioner_id <> $2
       and exists (select 1 from league_members o where o.league_id = m.league_id and o.user_id <> $1 and o.user_id <> $2)
     limit 1`,
    [userId, commissionerId],
  );
  return !others.length;
}

/** A code that sets a new password for this person, once. (One at a time each, and the old ones go.) */
export async function createResetCode(db: Db, userId: string): Promise<{ code: string; hours: number }> {
  const code = newCode(12);
  await db.tx(async (q) => {
    await q.query('delete from reset_codes where user_id = $1 or expires_at < now()', [userId]);
    await q.query(`insert into reset_codes (code_hash, user_id, expires_at) values ($1, $2, now() + interval '${RESET_HOURS} hours')`, [hashCode(code), userId]);
  });
  return { code, hours: RESET_HOURS };
}

/** Whose password was set, or null when the code isn't right or has run out. */
export async function resetPassword(db: Db, code: string, next: string): Promise<string | null> {
  const hash = await hashPassword(next);
  return db.tx(async (q) => {
    const [row] = await q.query<{ user_id: string; live: boolean }>(
      'delete from reset_codes where code_hash = $1 returning user_id, expires_at > now() as live',
      [hashCode(code)],
    );
    if (!row?.live) return null;
    await setPassword(q, row.user_id, hash, null);
    return row.user_id;
  });
}
