/**
 * Keeps a free Supabase project from pausing. Supabase pauses a free project
 * after about a week without database activity; a league nobody plays (and
 * that isn't on a schedule) makes none. So the server, which is always on,
 * asks the database something small every few hours.
 *
 *   KEEPALIVE_HOURS  how often (default 6; 0 turns it off)
 */
import type { Db } from './db';

export function startKeepalive(db: Db, log: (msg: string) => void, hours = Number(process.env.KEEPALIVE_HOURS ?? 6)) {
  // (Only a real Postgres can be paused; the embedded database can't.)
  if (db.kind !== 'postgres' || !(hours > 0)) return () => {};
  const ping = async () => {
    try {
      const rows = await db.query<{ n: number }>('select count(*)::int as n from leagues');
      log(`[keepalive] database answered (${rows[0]?.n ?? 0} leagues)`);
    } catch (e) {
      log(`[keepalive] database didn't answer: ${(e as Error).message}`);
    }
  };
  const timer = setInterval(() => void ping(), hours * 3_600_000);
  timer.unref?.();
  return () => clearInterval(timer);
}
