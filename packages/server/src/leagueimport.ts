/**
 * Bring a league back from its export file (League settings → Download league
 * data): for a league whose database was lost, or to copy one. It becomes a new
 * league owned by whoever imports it. Accounts aren't in the file, so teams that
 * had managers go back to their AI front offices until people join and claim
 * them, and the season's box scores (stored outside the league) don't come along.
 */
import { randomInt } from 'node:crypto';
import { gunzipSync } from 'node:zlib';
import { designErrors, type League } from '@hockey-gm/sim-core';
import { DESIGN_PARTS } from '@hockey-gm/sim-core/src/design-library';
import type { Db } from './db';
import { picturesIn } from './pictures';
import { packState } from './state';

export const IMPORT_MAX_BYTES = 64 * 1024 * 1024;

export class ImportError extends Error {}

/** The export's JSON (gzipped or not) as a league, checked enough to be sure it is one. */
export function parseExport(body: Buffer): League {
  let text: string;
  try {
    text = (body[0] === 0x1f && body[1] === 0x8b ? gunzipSync(body, { maxOutputLength: 512 * 1024 * 1024 }) : body).toString('utf8');
  } catch {
    throw new ImportError("That file couldn't be unpacked. Use the file from Download league data, as it was saved.");
  }
  let L: League;
  try {
    L = JSON.parse(text) as League;
  } catch {
    throw new ImportError("That file isn't a league export (it isn't JSON).");
  }
  const ok =
    L &&
    typeof L === 'object' &&
    typeof L.season === 'number' &&
    typeof L.phase === 'string' &&
    Array.isArray(L.schedule) &&
    L.teams &&
    typeof L.teams === 'object' &&
    Object.keys(L.teams).length >= 2 &&
    L.players &&
    typeof L.players === 'object' &&
    Object.values(L.teams).every((t) => t && typeof t === 'object' && Array.isArray(t.roster) && t.controller);
  if (!ok) throw new ImportError("That file isn't a league export (it's missing the teams, players or schedule).");
  // Team designs are drawn in everyone's browser: only sound ones come in.
  if (L.designs) L.designs = Object.fromEntries(Object.entries(L.designs).filter(([id, d]) => L.teams[id] && !designErrors(d, DESIGN_PARTS).length));
  return L;
}

export async function importLeague(
  db: Db,
  userId: string,
  body: Buffer,
  opts: { name?: string; newId: () => string; inviteCode: () => string },
): Promise<{ id: string; name: string; teams: number; hadManagers: number }> {
  const L = parseExport(body);
  const id = opts.newId();
  const name = (opts.name?.trim() || L.name || 'Imported league').slice(0, 60);
  L.id = id;
  L.name = name;
  // Nobody from the old database is here: managed teams go back to their front offices.
  let hadManagers = 0;
  for (const t of Object.values(L.teams)) {
    if (t.controller.kind === 'human') {
      hadManagers++;
      t.controller = { kind: 'ai', strategy: 'balanced' };
      delete t.autoLines;
    }
  }
  // The box scores lived outside the league (and aren't in the file).
  for (const g of L.schedule) if (g.result) (g.result as { box: unknown }).box = null;
  for (const round of L.playoffs?.rounds ?? []) for (const s of round) for (const g of s.games ?? []) if (g.result) (g.result as { box: unknown }).box = null;
  const seed = typeof L.seed === 'number' ? L.seed : randomInt(1, 2 ** 31 - 1);
  // Advanced by the commissioner to start with (a schedule can be set again in League settings).
  const advance = { mode: 'commissioner' as const };
  if (L.settings) L.settings.advance = advance;
  const { summary, z, archive } = await packState(L);
  await db.tx(async (q) => {
    await q.query(
      'insert into leagues (id, name, commissioner_id, invite_code, seed, advance, state, state_z, archive_z) values ($1, $2, $3, $4, $5, $6, $7, $8, $9)',
      [id, name, userId, opts.inviteCode(), seed, JSON.stringify(advance), summary, z, archive],
    );
    await q.query('insert into league_members (league_id, user_id) values ($1, $2)', [id, userId]);
    // Its designs' pictures aren't in the file, but may be in a league of theirs it's a copy of.
    const pictures = Object.values(L.designs ?? {}).flatMap(picturesIn);
    if (pictures.length)
      await q.query(
        `insert into design_pictures (league_id, id, png)
         select distinct on (p.id) $1::text, p.id, p.png from design_pictures p join league_members m on m.league_id = p.league_id where m.user_id = $2 and p.id = any($3)`,
        [id, userId, pictures],
      );
  });
  return { id, name, teams: Object.keys(L.teams).length, hadManagers };
}
