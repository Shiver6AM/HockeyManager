/**
 * Pictures people bring in to their team designs in the Windows game (a layer shows one as "image.ID"). They aren't part of the
 * design, so it stays small: the league keeps them beside it, once each, for everyone in it to fetch once.
 */
import { createHash } from 'node:crypto';
import { inflateSync } from 'node:zlib';
import { PICTURE, type Contract } from '@hockey-gm/sim-core';
import type { Queryable } from './db';

export const PICTURE_LIMITS = { side: 1024, bytes: 3 * 1024 * 1024, design: 12, league: 200 } as const;

/** The pictures a design shows, once each. */
export function picturesIn(d: Contract.TeamDesign): string[] {
  const layers = [d.logo, d.alt, ...[d.home, d.away, d.third].flatMap((u) => [u.jersey.art, u.goalie.mask.layers])];
  const ids = layers.flatMap((l) => l ?? []).flatMap((l) => PICTURE.exec(l.shape)?.[1] ?? []);
  return [...new Set(ids)];
}

/**
 * The id a picture has by what's in it (Pictures.Id in the game), or null for a file that isn't a PNG as the game writes them.
 * Checking it means nobody can put another picture in one's place, or keep anything here that isn't a picture.
 */
export function pictureId(png: Buffer): string | null {
  if (png.length < 57 || png.length > PICTURE_LIMITS.bytes || png.readBigUInt64BE(0) !== 0x89504e470d0a1a0an || png.toString('latin1', 12, 16) !== 'IHDR') return null;
  const [w, h] = [png.readUInt32BE(16), png.readUInt32BE(20)];
  // (8 bits each of red, green, blue and how solid it is, not interlaced.)
  if (w < 1 || h < 1 || w > PICTURE_LIMITS.side || h > PICTURE_LIMITS.side || png.readUInt32BE(24) !== 0x08060000) return null;
  const data: Buffer[] = [];
  for (let at = 8; at + 12 <= png.length; ) {
    const n = png.readUInt32BE(at);
    const kind = png.toString('latin1', at + 4, at + 8);
    if (at + 12 + n > png.length) return null;
    if (kind === 'IDAT') data.push(png.subarray(at + 8, at + 8 + n));
    at += 12 + n;
    if (kind === 'IEND' && at !== png.length) return null; // (something hidden behind it)
  }
  const row = w * 4;
  let raw: Buffer;
  try {
    raw = inflateSync(Buffer.concat(data), { maxOutputLength: (row + 1) * h });
  } catch {
    return null;
  }
  if (raw.length !== (row + 1) * h) return null;
  // Each row is kept as its difference from what's beside and above it.
  const px = Buffer.alloc(row * h);
  for (let y = 0; y < h; y++) {
    const how = raw[y * (row + 1)];
    if (how > 4) return null;
    for (let x = 0; x < row; x++) {
      const at = y * row + x;
      const left = x >= 4 ? px[at - 4] : 0;
      const up = y ? px[at - row] : 0;
      const corner = y && x >= 4 ? px[at - row - 4] : 0;
      let guess = 0;
      if (how === 1) guess = left;
      else if (how === 2) guess = up;
      else if (how === 3) guess = (left + up) >> 1;
      else if (how === 4) {
        const [a, b, c] = [Math.abs(up - corner), Math.abs(left - corner), Math.abs(left + up - 2 * corner)];
        guess = a <= b && a <= c ? left : b <= c ? up : corner;
      }
      px[at] = raw[y * (row + 1) + 1 + x] + guess;
    }
  }
  const size = Buffer.alloc(4);
  size.writeInt32LE(w);
  return createHash('sha256').update(size).update(px).digest('hex').slice(0, 16);
}

/** Which of these the league hasn't got. */
export async function missingPictures(q: Queryable, leagueId: string, ids: string[]): Promise<string[]> {
  if (!ids.length) return [];
  const got = await q.query<{ id: string }>('select id from design_pictures where league_id = $1 and id = any($2)', [leagueId, ids]);
  return ids.filter((id) => !got.some((g) => g.id === id));
}

/** Let go of what no design in the league shows any more. (What came within the hour may be for a design that's still to be saved.) */
export async function dropPictures(q: Queryable, leagueId: string, designs: Contract.TeamDesign[]): Promise<void> {
  await q.query("delete from design_pictures where league_id = $1 and not (id = any($2)) and created_at < now() - interval '1 hour'", [leagueId, designs.flatMap(picturesIn)]);
}

/** One of the pictures of a league this person is in. */
export async function readPicture(q: Queryable, userId: string, id: string): Promise<Buffer | null> {
  const [r] = await q.query<{ png: Uint8Array }>('select p.png from design_pictures p join league_members m on m.league_id = p.league_id where p.id = $1 and m.user_id = $2 limit 1', [id, userId]);
  return r ? Buffer.from(r.png) : null;
}
