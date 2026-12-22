/**
 * Design codes: a whole team design as text to send to a friend, or to carry between this page and the playable
 * game. HGM1- and the JSON, deflated, in base64 (the twin of DesignCode in match/core/Design/DesignHistory.cs).
 */
import type { TeamDesign } from '@hockey-gm/sim-core/src/contract';
import { DESIGN_LIMITS, designErrors } from '@hockey-gm/sim-core/src/design';
import { PARTS } from './drawing';

const MARK = 'HGM1-';

export async function writeCode(d: TeamDesign): Promise<string> {
  const squeezed = new Blob([JSON.stringify(d)]).stream().pipeThrough(new CompressionStream('deflate-raw'));
  const bytes = new Uint8Array(await new Response(squeezed).arrayBuffer());
  let s = '';
  for (const b of bytes) s += String.fromCharCode(b);
  return MARK + btoa(s);
}

/** The design in a code (or in plain JSON). Throws an Error that says what's wrong with it. */
export async function readCode(text: string): Promise<TeamDesign> {
  let json = text.trim();
  if (json.startsWith(MARK)) json = await inflate(json.slice(MARK.length));
  else if (!json.startsWith('{')) throw new Error("That isn't a design code. Codes start with HGM1-.");
  let d: TeamDesign;
  try {
    d = JSON.parse(json) as TeamDesign;
  } catch {
    throw new Error('The code is damaged. Copy all of it and try again.');
  }
  const errors = designErrors(d, PARTS);
  if (errors.length) throw new Error(`This design can't be used. ${errors[0]}`);
  return d;
}

async function inflate(base64: string): Promise<string> {
  try {
    const bytes = Uint8Array.from(atob(base64), (c) => c.charCodeAt(0));
    const from = new Blob([bytes]).stream().pipeThrough(new DecompressionStream('deflate-raw')).getReader();
    const out: Uint8Array[] = [];
    let size = 0;
    // (Read bit by bit, so a small code that unpacks into something huge stops early.)
    for (;;) {
      const { done, value } = await from.read();
      if (done) break;
      size += value.length;
      if (size > DESIGN_LIMITS.bytes) {
        void from.cancel();
        throw new Error('big');
      }
      out.push(value);
    }
    return await new Blob(out as BlobPart[]).text();
  } catch (e) {
    throw new Error(e instanceof Error && e.message === 'big' ? 'That design is too big.' : 'The code is damaged. Copy all of it and try again.');
  }
}

/** Take a colour off the palette. What used it keeps the colour itself; later colours move up a place. */
export function dropColour(d: TeamDesign, at: number): TeamDesign {
  if (d.palette.length <= 2) return d;
  const hex = d.palette[at];
  const walk = (v: unknown, key: string): unknown => {
    if (Array.isArray(v)) return v.map((x) => walk(x, key));
    if (v && typeof v === 'object') return Object.fromEntries(Object.entries(v).map(([k, x]) => [k, walk(x, k)]));
    // (A layer's letters or a uniform's name can be a lone digit too.)
    if (typeof v !== 'string' || !/^[0-7]$/.test(v) || key === 'text' || key === 'name') return v;
    const i = Number(v);
    return i === at ? hex : i > at ? String(i - 1) : v;
  };
  return { ...(walk(d, '') as TeamDesign), palette: d.palette.filter((_, i) => i !== at) };
}
