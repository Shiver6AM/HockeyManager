/**
 * Team logos and uniforms: from a TeamDesign (data) to outlines to draw.
 *
 * The C# twin is match/core/Design (Artist.cs, Kit.cs, KitCheck.cs), which paints the same outlines on the
 * players. Change both; match/fixtures/design holds what the two must agree on (test/design.test.ts).
 */
import type { DesignFill, DesignLayer, DesignLine, DesignPattern, DesignStripe, TeamDesign, Uniform } from './contract';

export interface DesignParts {
  version: number;
  shapes: Record<string, { name: string; group: string; ratio: number; d: string }>;
  marks: Record<string, { name: string; parts: Array<{ d: string; o?: number; f?: string; l?: string; w?: number; cap?: number }> }>;
  fonts: Record<string, { name: string; of?: string; slant?: number; glyphs?: Record<string, string> }>;
  patterns: Record<string, { name: string; w: number; h: number; d: string }>;
  yokes: Record<string, { name: string; body: string; sleeve: string }>;
  pads: Record<string, { name: string; pad: PadLayer[]; blocker: PadLayer[]; trapper: PadLayer[] }>;
  schemes: Array<{ name: string; colors: string[] }>;
  kits: Record<string, { name: string; home: Uniform; away: Uniform; third: Uniform }>;
}
interface PadLayer {
  shape: string;
  x: number;
  y: number;
  w: number;
  h: number;
  r?: number;
  c: string;
}

// ---------------------------------------------------------------- outlines

/** x' = ax + cy + e, y' = bx + dy + f. */
type Affine = readonly [number, number, number, number, number, number];

const after = (m: Affine, n: Affine): Affine => [
  m[0] * n[0] + m[2] * n[1],
  m[1] * n[0] + m[3] * n[1],
  m[0] * n[2] + m[2] * n[3],
  m[1] * n[2] + m[3] * n[3],
  m[0] * n[4] + m[2] * n[5] + m[4],
  m[1] * n[4] + m[3] * n[5] + m[5],
];
const chain = (...ms: Affine[]) => ms.reduce(after);
const move = (x: number, y: number): Affine => [1, 0, 0, 1, x, y];
const scale = (x: number, y: number): Affine => [x, 0, 0, y, 0, 0];
const turn = (degrees: number): Affine => {
  const t = (degrees * Math.PI) / 180;
  return [Math.cos(t), Math.sin(t), -Math.sin(t), Math.cos(t), 0, 0];
};
const mirror = (axis: number): Affine => [-1, 0, 0, 1, 2 * axis, 0];
const sizeOf = (m: Affine) => Math.sqrt(Math.abs(m[0] * m[3] - m[1] * m[2]));

/** M, L, C and Z commands with their points. */
export interface Outline {
  c: string[];
  p: number[];
}

export function parseOutline(d: string): Outline {
  const c: string[] = [];
  const p: number[] = [];
  for (const t of d.match(/[A-Z]|-?\d+\.?\d*/g) ?? []) {
    if (t >= 'A' && t <= 'Z') c.push(t);
    else p.push(Number(t));
  }
  return { c, p };
}

function addTo(to: Outline, from: Outline, m: Affine) {
  for (const c of from.c) to.c.push(c);
  for (let i = 0; i < from.p.length; i += 2) {
    const x = from.p[i];
    const y = from.p[i + 1];
    to.p.push(m[0] * x + m[2] * y + m[4], m[1] * x + m[3] * y + m[5]);
  }
}
function mapped(o: Outline, m: Affine): Outline {
  const out: Outline = { c: [], p: [] };
  addTo(out, o, m);
  return out;
}
function bounds(o: Outline): [number, number, number, number] {
  let [x0, y0, x1, y1] = [Infinity, Infinity, -Infinity, -Infinity];
  for (let i = 0; i < o.p.length; i += 2) {
    x0 = Math.min(x0, o.p[i]);
    x1 = Math.max(x1, o.p[i]);
    y0 = Math.min(y0, o.p[i + 1]);
    y1 = Math.max(y1, o.p[i + 1]);
  }
  return [x0, y0, x1, y1];
}

/** A piece of a bent line goes no further round than this (degrees): close enough that a curve through it is a circle. */
const BEND_STEP = 15;

/** An outline from a box 100 tall and 100 * ratio wide, bent that many degrees round a circle (Outline.Bent in C#). */
function bent(o: Outline, ratio: number, bend: number): Outline {
  const to: Outline = { c: [], p: [] };
  const width = 100 * ratio;
  const radius = width / ((Math.abs(bend) * Math.PI) / 180);
  const down = bend < 0; // bent the other way up, and turned over
  // A point, and the way a line leaving it goes.
  const put = (x: number, y: number, dx: number, dy: number) => {
    if (down) [y, dy] = [100 - y, -dy];
    const t = (x * ratio - width / 2) / radius;
    const far = radius + 100 - y;
    const by = (dx * ratio) / radius;
    const sin = Math.sin(t);
    const cos = Math.cos(t);
    const py = 100 + radius - far * cos + far * sin * by + cos * dy;
    to.p.push(width / 2 + far * sin + far * cos * by - sin * dy, down ? 100 - py : py);
  };
  type Four = [number, number, number, number];
  const at = ([a, b, c, d]: Four, t: number) => (1 - t) * (1 - t) * (1 - t) * a + 3 * (1 - t) * (1 - t) * t * b + 3 * (1 - t) * t * t * c + t * t * t * d;
  const going = ([a, b, c, d]: Four, t: number, third: number) => ((1 - t) * (1 - t) * (b - a) + 2 * (1 - t) * t * (c - b) + t * t * (d - c)) * third;
  const curve = (xs: Four, ys: Four) => {
    const across = Math.max(...xs) - Math.min(...xs);
    const n = Math.max(1, Math.ceil(((across / 100) * Math.abs(bend)) / BEND_STEP - 1e-9));
    for (let k = 0; k < n; k++) {
      const [a, b, third] = [k / n, (k + 1) / n, 1 / n];
      to.c.push('C');
      put(at(xs, a), at(ys, a), going(xs, a, third), going(ys, a, third));
      put(at(xs, b), at(ys, b), -going(xs, b, third), -going(ys, b, third));
      put(at(xs, b), at(ys, b), 0, 0);
    }
  };
  const line = (x0: number, y0: number, x1: number, y1: number) => {
    if (Math.abs(x1 - x0) < 1e-9) {
      to.c.push('L');
      put(x1, y1, 0, 0);
    } else curve([x0, x0 + (x1 - x0) / 3, x1 - (x1 - x0) / 3, x1], [y0, y0 + (y1 - y0) / 3, y1 - (y1 - y0) / 3, y1]);
  };
  let [x, y, sx, sy, i] = [0, 0, 0, 0, 0];
  for (const c of o.c) {
    if (c === 'Z') {
      if (Math.abs(x - sx) > 1e-9) line(x, y, sx, sy); // the side that closes it bends too
      to.c.push('Z');
      [x, y] = [sx, sy];
      continue;
    }
    const p = o.p.slice(i, i + (c === 'C' ? 6 : 2));
    if (c === 'M') {
      to.c.push('M');
      put(p[0], p[1], 0, 0);
      [sx, sy] = p;
    } else if (c === 'L') line(x, y, p[0], p[1]);
    else curve([x, p[0], p[2], p[4]], [y, p[1], p[3], p[5]]);
    i += p.length;
    [x, y] = p.slice(-2);
  }
  return to;
}

/** Outlines from the 100 x 100 box bent together, as text is, and fitted back into the room they took up. */
function bendAll(paths: Outline[], ratio: number, bend: number): Outline[] {
  if (Math.abs(bend) < 1 || paths.every((p) => !p.p.length)) return paths;
  const all = (os: Outline[]) => bounds({ c: [], p: os.flatMap((o) => o.p) });
  const [x0, y0, x1, y1] = all(paths);
  const to = paths.map((p) => bent(p, ratio, bend));
  const [a0, b0, a1, b1] = all(to);
  const kx = (x1 - x0) / Math.max(1, a1 - a0);
  const ky = (y1 - y0) / Math.max(1, b1 - b0);
  return to.map((p) => mapped(p, [kx, 0, 0, ky, x0 - a0 * kx, y0 - b0 * ky]));
}

/** To two decimals. */
const num = (v: number) => String(Math.floor(v * 100 + 0.5) / 100 || 0);

/** As SVG's `d` has it. */
export function pathData(o: Outline): string {
  let out = '';
  let at = 0;
  for (const c of o.c) {
    const n = c === 'C' ? 6 : c === 'Z' ? 0 : 2;
    out += c;
    for (let k = 0; k < n; k++) out += (k ? ' ' : '') + num(o.p[at++]);
  }
  return out;
}

export interface Paint {
  kind: 'solid' | 'linear' | 'radial';
  a: string;
  b: string;
  aOpacity: number;
  bOpacity: number;
  x0: number;
  y0: number;
  x1: number;
  y1: number;
  r: number;
}
const plain = (c: string): Paint => ({ kind: 'solid', a: c, b: c, aOpacity: 1, bOpacity: 1, x0: 0, y0: 0, x1: 0, y1: 0, r: 0 });

/** One outline to draw: its line first (behind, with round joins), then its fill, both seen through `opacity`. */
export interface DrawItem {
  path: Outline;
  fill: Paint | null;
  line: string | null;
  width: number;
  /** Open lines end square instead of round. */
  butt?: boolean;
  opacity: number;
  /** A picture instead of paint: which, and where its 100 x 100 box goes. `around`: only its outline, in this colour and this much bigger. */
  image?: { id: string; to: Affine; around?: { color: string; width: number } };
}
export interface Drawing {
  w: number;
  h: number;
  items: DrawItem[];
}

function mapItem(i: DrawItem, m: Affine): DrawItem {
  let fill = i.fill;
  if (fill && fill.kind !== 'solid') {
    const at = (x: number, y: number) => [m[0] * x + m[2] * y + m[4], m[1] * x + m[3] * y + m[5]];
    const [x0, y0] = at(fill.x0, fill.y0);
    const [x1, y1] = at(fill.x1, fill.y1);
    fill = { ...fill, x0, y0, x1, y1, r: fill.r * sizeOf(m) };
  }
  const image = i.image && { ...i.image, to: chain(m, i.image.to), ...(i.image.around && { around: { ...i.image.around, width: i.image.around.width * sizeOf(m) } }) };
  return { ...i, path: mapped(i.path, m), fill, width: i.width * sizeOf(m), ...(image && { image }) };
}

/** One line of text, the same as the C# DrawItem.ToString. */
export function describe(i: DrawItem): string {
  const f = i.fill;
  const paint = !f
    ? 'none'
    : f.kind === 'linear'
      ? `linear ${num(f.x0)} ${num(f.y0)} ${num(f.x1)} ${num(f.y1)} ${f.a} ${num(f.aOpacity)} ${f.b} ${num(f.bOpacity)}`
      : f.kind === 'radial'
        ? `radial ${num(f.x0)} ${num(f.y0)} ${num(f.r)} ${f.a} ${num(f.aOpacity)} ${f.b} ${num(f.bOpacity)}`
        : `solid ${f.a} ${num(f.aOpacity)}`;
  return `${pathData(i.path)}|${paint}|${i.line ? `${i.line} ${num(i.width)}${i.butt ? ' butt' : ''}` : 'none'}|${num(i.opacity)}`;
}

// ---------------------------------------------------------------- layers

const parsed = new Map<string, Outline>();
function outline(d: string): Outline {
  let o = parsed.get(d);
  if (!o) parsed.set(d, (o = parseOutline(d)));
  return o;
}

/** Turns layers into things to draw, with one team's palette. */
export class Artist {
  constructor(
    readonly parts: DesignParts,
    readonly palette: readonly string[],
  ) {}

  colour(c: string): string {
    return c.length !== 1 ? c.toLowerCase() : (this.palette[Number(c)]?.toLowerCase() ?? '#808080');
  }

  /** A fill over a box w by h, centred on (x, y) and turned r degrees. */
  fill(f: DesignFill, x: number, y: number, w: number, h: number, r: number): Paint | null {
    if (f.kind === 'none') return null;
    const p: Paint = { ...plain(this.colour(f.a)), kind: f.kind, b: this.colour(f.b ?? f.a), aOpacity: f.aOpacity ?? 1, bOpacity: f.bOpacity ?? 1 };
    if (f.kind === 'linear') {
      const a = ((f.angle ?? 0) * Math.PI) / 180;
      const half = (Math.abs(Math.cos(a)) * w) / 2 + (Math.abs(Math.sin(a)) * h) / 2;
      const t = a + (r * Math.PI) / 180;
      return { ...p, x0: x - Math.cos(t) * half, y0: y - Math.sin(t) * half, x1: x + Math.cos(t) * half, y1: y + Math.sin(t) * half };
    }
    return f.kind === 'radial' ? { ...p, x0: x, y0: y, x1: x, y1: y, r: Math.max(w, h) / 2 } : p;
  }

  private glyph(font: string, ch: string): { w: number; path: Outline; slant: number } {
    const f = this.parts.fonts[font] ?? this.parts.fonts.oswald;
    const glyphs = (f.of ? this.parts.fonts[f.of] : f).glyphs!;
    const g = glyphs[ch] ?? glyphs[ch.normalize('NFD')[0]];
    if (g === undefined) return { w: 30, path: { c: [], p: [] }, slant: 0 };
    const bar = g.indexOf('|');
    return { w: Number(g.slice(0, bar)), path: outline(g.slice(bar + 1)), slant: f.slant ?? 0 };
  }

  /** A line of text with capitals 100 tall, standing on y = 100; bent, it runs that many degrees round a circle. */
  write(text: string, font: string, spacing: number, bend: number): { path: Outline; width: number } {
    const glyphs = text.split('').map((ch) => this.glyph(font, ch));
    const width = glyphs.reduce((s, g) => s + g.w, 0) + spacing * Math.max(0, glyphs.length - 1);
    const path: Outline = { c: [], p: [] };
    const radius = Math.abs(bend) < 1 ? 0 : width / ((bend * Math.PI) / 180);
    let x = 0;
    for (const { w, path: d, slant } of glyphs) {
      const lean: Affine = [1, 0, -slant, 1, slant * 100, 0];
      if (!radius) addTo(path, d, after(move(x, 0), lean));
      else {
        const t = (x + w / 2 - width / 2) / radius;
        addTo(path, d, chain(move(width / 2 + radius * Math.sin(t), 100 + radius - radius * Math.cos(t)), turn((t * 180) / Math.PI), move(-w / 2, -100), lean));
      }
      x += w + spacing;
    }
    return { path, width };
  }

  /** Text stretched to fill the 100 x 100 box, and how wide it wants to be for its height. */
  words(text: string, font: string, bend: number): { path: Outline; ratio: number } {
    const { path } = this.write(text, font, 0, bend);
    if (!path.p.length) return { path, ratio: 1 };
    const [x0, y0, x1, y1] = bounds(path);
    const w = Math.max(1, x1 - x0);
    const h = Math.max(1, y1 - y0);
    return { path: mapped(path, [100 / w, 0, 0, 100 / h, (-x0 * 100) / w, (-y0 * 100) / h]), ratio: w / h };
  }

  /** @param axis the middle, for a layer that's mirrored */
  layer(l: DesignLayer, axis: number): DrawItem[] {
    let items: DrawItem[] = [];
    const r = l.r ?? 0;
    const m = chain(move(l.x, l.y), turn(r), scale(((l.flipX ? -1 : 1) * l.w) / 100, ((l.flipY ? -1 : 1) * l.h) / 100), move(-50, -50));
    if (l.shape.startsWith('mark.')) {
      const p = (c: string) => (c === 'p' ? this.colour(l.fill.a) : c === 's' ? this.colour(l.fill.b ?? '1') : c);
      const parts = this.parts.marks[l.shape.slice(5)]?.parts ?? [];
      const paths = bendAll(parts.map((part) => outline(part.d)), 1, l.bend ?? 0);
      items = parts.map((part, i) => ({
        path: mapped(paths[i], m),
        fill: part.f ? plain(p(part.f)) : null,
        line: part.l ? p(part.l) : null,
        width: (part.w ?? 0) * sizeOf(m),
        butt: part.cap === 1,
        opacity: part.o ?? 1,
      }));
      if (l.line) items.unshift(...this.around(items, l.line));
    } else if (PICTURE.test(l.shape)) {
      items.push({ path: mapped(outline('M0 0L100 0L100 100L0 100Z'), m), fill: null, line: null, width: 0, opacity: 1, image: { id: PICTURE.exec(l.shape)![1], to: m } });
    } else {
      const shape = this.parts.shapes[l.shape];
      const path = l.shape === 'text' ? this.words(l.text ?? '', l.font ?? 'oswald', l.bend ?? 0).path : shape ? bendAll([outline(shape.d)], shape.ratio, l.bend ?? 0)[0] : null;
      const line = l.line && l.line.width > 0 ? l.line : null;
      if (path?.p.length) items.push({ path: mapped(path, m), fill: this.fill(l.fill, l.x, l.y, l.w, l.h, r), line: line && this.colour(line.color), width: line ? line.width * 2 : 0, opacity: 1 });
    }
    if (l.opacity !== undefined) for (const i of items) i.opacity *= l.opacity;
    if (l.mirror) items.push(...items.map((i) => mapItem(i, mirror(axis))));
    return items;
  }

  /** The same outlines in one colour and a little bigger, to go behind them. */
  around(items: DrawItem[], line: DesignLine): DrawItem[] {
    const c = this.colour(line.color);
    return items
      .filter((i) => i.opacity >= 1 && line.width > 0)
      .map((i) => ({ path: i.path, fill: i.fill && plain(c), line: c, width: i.width + 2 * line.width, butt: i.butt, opacity: 1, ...(i.image && { image: { ...i.image, around: { color: c, width: line.width } } }) }));
  }

  /** A whole logo, on its 100 x 100 sheet. */
  logo(layers: DesignLayer[]): Drawing {
    return { w: 100, h: 100, items: layers.flatMap((l) => this.layer(l, 50)) };
  }
}

// ---------------------------------------------------------------- uniforms

/** The sheets, in centimetres (see Kit.cs). */
export const SHEET = { body: [138, 80], sleeve: [60, 62], sock: [48, 48], pants: [80, 35], pad: [78, 72], blocker: [49, 38], trapper: [40, 40], mask: [78, 40], back: 34.5, front: 103.5 } as const;

/** A sleeve is sewn in this far down its sheet; what's above that is only there to paint past the seam. */
const ARMHOLE = 11.5;

const solid = (a: string): DesignFill => ({ kind: 'solid', a });

/** A uniform's pieces laid flat. */
export class Kit {
  private readonly artist: Artist;
  private readonly logos = new Map<string, DrawItem[]>();

  constructor(
    parts: DesignParts,
    private readonly design: TeamDesign,
    private readonly u: Uniform,
    private readonly team: string,
  ) {
    this.artist = new Artist(parts, design.palette);
  }

  colour(c: string) {
    return this.artist.colour(c);
  }

  body(): Drawing {
    const d = sheet(SHEET.body);
    const j = this.u.jersey;
    this.cover(d, j.base);
    this.tiles(d, j.pattern, 'body');
    this.yoke(d, 'body');
    this.bands(d, j.stripes, 'body');
    this.rect(d, solid(j.collar), d.w / 2, 0.6, d.w + 4, 5.2);
    this.art(d, 'back', SHEET.back);
    this.art(d, 'front', SHEET.front);
    const c = j.crest;
    if (c.art === 'name') this.line(d, this.team.toUpperCase(), j.number.font, j.number.fill, j.number.line, undefined, SHEET.front, c.y, c.size * 0.4, 46, 6);
    else this.place(d, c.art, SHEET.front, c.y, c.size, c.line);
    return d;
  }

  sleeve(): Drawing {
    const d = sheet(SHEET.sleeve);
    const j = this.u.jersey;
    this.cover(d, j.sleeves ?? j.base);
    this.tiles(d, j.pattern, 'sleeves');
    this.yoke(d, 'sleeve');
    this.bands(d, j.stripes, 'sleeves');
    this.art(d, 'sleeves', d.w / 2);
    this.place(d, j.shoulders.art, d.w / 2, ARMHOLE + j.shoulders.size / 2, j.shoulders.size);
    return d;
  }

  /** On his upper arm, under the shoulder patch if there is one. */
  private sleeveNumberY(): number {
    const s = this.u.jersey.shoulders;
    return s.art === 'none' ? 23 : Math.max(23, ARMHOLE + s.size + 6.5);
  }

  /** The name and number, to go over the body. */
  letters(name: string, number: string): Drawing {
    const d = sheet(SHEET.body);
    const n = this.u.jersey.name;
    this.line(d, name.toUpperCase(), n.font, solid(n.fill), n.line, undefined, SHEET.back, 20, n.size, 36, 8);
    const k = this.u.jersey.number;
    this.line(d, number, k.font, k.fill, k.line, k.line2, SHEET.back, 41, k.size, 40, 6);
    return d;
  }

  sleeveNumber(number: string): Drawing {
    const d = sheet(SHEET.sleeve);
    const k = this.u.jersey.number;
    if (k.sleeves) this.line(d, number, k.font, k.fill, k.line && { color: k.line.color, width: k.line.width / 2 }, undefined, d.w / 2, this.sleeveNumberY(), 10, 16, 6);
    return d;
  }

  socks(): Drawing {
    const d = sheet(SHEET.sock);
    this.cover(d, this.u.socks.base);
    this.tiles(d, this.u.socks.pattern, '');
    this.bands(d, this.u.socks.stripes, 'body');
    return d;
  }

  pants(): Drawing {
    const d = sheet(SHEET.pants);
    this.cover(d, this.u.pants.base);
    if (this.u.pants.side) this.rect(d, this.u.pants.side, d.w / 2, d.h / 2, 6, d.h + 4);
    return d;
  }

  gear(piece: 'pad' | 'blocker' | 'trapper'): Drawing {
    const d = sheet(SHEET[piece]);
    const g = this.u.goalie;
    this.cover(d, solid(g.base));
    for (const l of this.artist.parts.pads[g.style]?.[piece] ?? [])
      d.items.push(...this.artist.layer({ shape: l.shape, x: l.x, y: l.y, w: l.w, h: l.h, r: l.r ?? 0, fill: solid(l.c === 'a' ? g.one : g.two) }, d.w / 2));
    return d;
  }

  mask(): Drawing {
    const d = sheet(SHEET.mask);
    const k = this.u.goalie.mask;
    this.cover(d, k.base);
    this.tiles(d, k.pattern, '');
    d.items.push(...this.artist.layer({ shape: 'circle', x: d.w / 2, y: d.h, w: 26, h: 22, fill: solid(k.chin) }, d.w / 2));
    for (const side of [-1, 1]) this.place(d, k.art, d.w / 2 + side * 23.5, 19, 12);
    for (const l of k.layers ?? []) this.add(d, this.artist.layer(l, 0), move(d.w / 2, 0));
    return d;
  }

  private add(d: Drawing, items: DrawItem[], m: Affine) {
    for (const i of items) d.items.push(mapItem(i, m));
  }

  private rect(d: Drawing, fill: DesignFill, x: number, y: number, w: number, h: number) {
    d.items.push(...this.artist.layer({ shape: 'square', x, y, w, h, fill }, 0));
  }

  private cover(d: Drawing, f: DesignFill) {
    this.rect(d, f, d.w / 2, d.h / 2, d.w + 4, d.h + 4);
  }

  private bands(d: Drawing, stripes: DesignStripe[] | undefined, on: string) {
    for (const s of stripes ?? []) if (s.on === on) this.rect(d, s.fill, d.w / 2, d.h * (1 - s.at / 100), d.w + 4, s.size);
  }

  private yoke(d: Drawing, piece: 'body' | 'sleeve') {
    const y = this.u.jersey.yoke;
    const style = y && this.artist.parts.yokes[y.style]?.[piece];
    if (!y || !style) return;
    const path = outline(style);
    const [x0, y0, x1, y1] = bounds(path);
    d.items.push({ path, fill: this.artist.fill(y.fill, (x0 + x1) / 2, (y0 + y1) / 2, x1 - x0, y1 - y0, 0), line: null, width: 0, opacity: 1 });
  }

  /** A pattern over the whole piece, as one outline, so a gradient runs across all of it. */
  private tiles(d: Drawing, p: DesignPattern | undefined, on: string) {
    const tile = p && this.artist.parts.patterns[p.id];
    if (!p || !tile || (on !== '' && p.on !== 'all' && p.on !== on)) return;
    const size = Math.max(0.5, Math.min(5, p.size));
    const m = chain(move(d.w / 2, d.h / 2), turn(p.angle), scale(size, size));
    const reach = Math.sqrt(d.w * d.w + d.h * d.h) / 2 / size;
    const nx = Math.ceil(reach / tile.w);
    const ny = Math.ceil(reach / tile.h);
    const one = outline(tile.d);
    const path: Outline = { c: [], p: [] };
    const slack = Math.sqrt(tile.w * tile.w + tile.h * tile.h) * size;
    for (let j = -ny; j < ny; j++)
      for (let i = -nx; i < nx; i++) {
        const [tx, ty] = [(i + 0.5) * tile.w, (j + 0.5) * tile.h];
        const cx = m[0] * tx + m[2] * ty + m[4];
        const cy = m[1] * tx + m[3] * ty + m[5];
        if (cx < -slack || cy < -slack || cx > d.w + slack || cy > d.h + slack) continue;
        addTo(path, one, after(m, move(i * tile.w, j * tile.h)));
      }
    d.items.push({ path, fill: this.artist.fill(p.fill, d.w / 2, d.h / 2, d.w, d.h, 0), line: null, width: 0, opacity: p.opacity ?? 1 });
  }

  private art(d: Drawing, on: string, middle: number) {
    for (const l of this.u.jersey.art ?? []) if ((l.on ?? 'front') === on) this.add(d, this.artist.layer(l, 0), move(middle, 0));
  }

  private place(d: Drawing, art: string, x: number, y: number, size: number, line?: DesignLine) {
    if (art !== 'logo' && art !== 'alt') return;
    let items = this.logos.get(art);
    if (!items) this.logos.set(art, (items = this.artist.logo(art === 'alt' && this.design.alt ? this.design.alt : this.design.logo).items));
    const m = after(move(x - size / 2, y - size / 2), scale(size / 100, size / 100));
    const here = items.map((i) => mapItem(i, m));
    if (line) d.items.push(...this.artist.around(here, line));
    d.items.push(...here);
  }

  /** One line of letters centred on (x, y), `size` tall and squeezed to fit `max`. */
  private line(d: Drawing, text: string, font: string, fill: DesignFill, line: DesignLine | undefined, line2: DesignLine | undefined, x: number, y: number, size: number, max: number, spacing: number) {
    const { path: raw, width } = this.artist.write(text, font, spacing, 0);
    if (!raw.p.length) return;
    const k = size / 100;
    const squeeze = Math.min(1, max / (width * k));
    const path = mapped(raw, [k * squeeze, 0, 0, k, x - (width * k * squeeze) / 2, y - size / 2]);
    const w1 = line?.width ?? 0;
    if (line2 && line2.width > 0) d.items.push({ path, fill: null, line: this.colour(line2.color), width: 2 * (w1 + line2.width), opacity: 1 });
    d.items.push({ path, fill: this.artist.fill(fill, x, y, width * k * squeeze, size, 0), line: w1 > 0 ? this.colour(line!.color) : null, width: 2 * w1, opacity: 1 });
  }
}

function sheet([w, h]: readonly [number, number]): Drawing {
  return { w, h, items: [] };
}

// ---------------------------------------------------------------- a team's first design

export function luminance(hex: string): number {
  const v = parseInt(hex.slice(1), 16);
  const lin = (c: number) => (c <= 0.04045 ? c / 12.92 : ((c + 0.055) / 1.055) ** 2.4);
  return 0.2126 * lin((v >> 16) / 255) + 0.7152 * lin(((v >> 8) & 255) / 255) + 0.0722 * lin((v & 255) / 255);
}

const copy = <T>(v: T): T => JSON.parse(JSON.stringify(v)) as T;

/** The team's own mark, or its letters on a disc. */
export function badge(parts: DesignParts, abbr: string): DesignLayer[] {
  if (parts.marks[abbr]) return [{ shape: `mark.${abbr}`, x: 50, y: 50, w: 100, h: 100, fill: { kind: 'solid', a: '0', b: '1' } }];
  return [
    { shape: 'circle', x: 50, y: 50, w: 92, h: 92, fill: solid('0'), line: { color: '3', width: 2 } },
    { shape: 'ring', x: 50, y: 50, w: 86, h: 86, fill: solid('1') },
    { shape: 'text', text: abbr, font: 'varsity', x: 50, y: 50, w: 56, h: 28, fill: solid('2'), line: { color: '3', width: 2 } },
  ];
}

/** What a team wears until someone designs it something: its colours, its logo and one of the library's kits. */
export function defaultDesign(parts: DesignParts, team: { abbr: string; colors: readonly string[] }): TeamDesign {
  let hash = 0;
  for (let i = 0; i < team.abbr.length; i++) hash = (Math.imul(hash, 31) + team.abbr.charCodeAt(i)) >>> 0;
  const ids = Object.keys(parts.kits).sort();
  const { home, away, third } = copy(parts.kits[ids[hash % ids.length]]);
  const first = (team.colors[0] ?? '#1d4ed8').toLowerCase();
  const second = (team.colors[1] ?? '#c4c9cf').toLowerCase();
  let last = third;
  if (luminance(second) > 0.6) {
    // A white second colour makes a poor pair of pants, or a third jersey next to a white road one.
    home.pants.base = solid('0');
    home.gloves.base = home.gloves.rolls = '0';
    if (last.jersey.base.a === '1') {
      last = { ...last, helmet: '3', jersey: { ...last.jersey, base: solid('3') }, socks: { ...last.socks, base: solid('3') }, gloves: { ...last.gloves, cuff: '3' } };
      last.goalie.mask.base = solid('3');
    }
    if (away.pants.base.a === '1') {
      away.pants.base = solid('0');
      away.gloves.base = away.gloves.rolls = '0';
    }
  }
  return { version: 1, palette: [first, second, '#ffffff', '#101820'], logo: badge(parts, team.abbr), home, away, third: last };
}

// ---------------------------------------------------------------- limits

/** A layer that shows a picture somebody brought in, by its id (the twin of Picture.Names). The league keeps the pictures: server/src/pictures.ts. */
export const PICTURE = /^image\.([0-9a-f]{16})$/;

export const DESIGN_LIMITS = { logo: 40, art: 24, mask: 16, stripes: 16, letters: 16, bytes: 32 * 1024 } as const;

/**
 * What a design is made of, as in match.schema.json: s a string, n a number, i a whole one, b yes or no, [] a list,
 * ? may be left out. The game reads designs strictly, so nothing else may get into a league.
 */
const MADE_OF: Record<string, Record<string, string>> = {
  design: { version: 'i', palette: 's[]', logo: 'layer[]', alt: 'layer[]?', home: 'uniform', away: 'uniform', third: 'uniform' },
  fill: { kind: 's', a: 's', b: 's?', angle: 'n?', aOpacity: 'n?', bOpacity: 'n?' },
  line: { color: 's', width: 'n' },
  layer: {
    shape: 's', text: 's?', font: 's?', bend: 'n?', x: 'n', y: 'n', w: 'n', h: 'n', r: 'n?', flipX: 'b?', flipY: 'b?', mirror: 'b?', fill: 'fill', line: 'line?', opacity: 'n?', group: 'i?', on: 's?',
  },
  stripe: { on: 's', at: 'n', size: 'n', fill: 'fill' },
  pattern: { id: 's', on: 's', size: 'n', angle: 'n', fill: 'fill', opacity: 'n?' },
  uniform: { name: 's', jersey: 'jersey', socks: 'socks', pants: 'pants', gloves: 'gloves', helmet: 's', skates: 's', holders: 's', stick: 'stick', goalie: 'goalie' },
  jersey: {
    base: 'fill', sleeves: 'fill?', collar: 's', yoke: 'yoke?', stripes: 'stripe[]', pattern: 'pattern?', crest: 'crest', shoulders: 'patch', number: 'number', name: 'name', art: 'layer[]?',
  },
  yoke: { style: 's', fill: 'fill' },
  crest: { art: 's', size: 'n', y: 'n', line: 'line?' },
  patch: { art: 's', size: 'n' },
  number: { font: 's', fill: 'fill', line: 'line?', line2: 'line?', size: 'n', sleeves: 'b' },
  name: { font: 's', fill: 's', line: 'line?', size: 'n' },
  socks: { base: 'fill', stripes: 'stripe[]?', pattern: 'pattern?' },
  pants: { base: 'fill', side: 'fill?' },
  gloves: { base: 's', cuff: 's', rolls: 's' },
  stick: { shaft: 's', tape: 's' },
  goalie: { style: 's', base: 's', one: 's', two: 's', cage: 's', mask: 'mask' },
  mask: { base: 'fill', chin: 's', art: 's', pattern: 'pattern?', layers: 'layer[]?' },
};

/** Where a value from outside isn't what it should be, or null. */
function misshapen(v: unknown, kind: string, at: string): string | null {
  if (kind.endsWith('?')) return v === undefined ? null : misshapen(v, kind.slice(0, -1), at);
  if (kind.endsWith('[]')) {
    if (!Array.isArray(v) || v.length > 100) return at;
    for (const o of v) if (misshapen(o, kind.slice(0, -2), at)) return at;
    return null;
  }
  if (kind === 's') return typeof v === 'string' ? null : at;
  if (kind === 'n') return typeof v === 'number' && Number.isFinite(v) ? null : at;
  if (kind === 'i') return Number.isInteger(v) ? null : at;
  if (kind === 'b') return typeof v === 'boolean' ? null : at;
  if (typeof v !== 'object' || v === null || Array.isArray(v)) return at;
  const of = MADE_OF[kind];
  for (const k of Object.keys(v)) if (!Object.prototype.hasOwnProperty.call(of, k)) return `${at}.${k.slice(0, 20)}`;
  for (const [k, t] of Object.entries(of)) {
    const bad = misshapen((v as Record<string, unknown>)[k], t, `${at}.${k}`);
    if (bad) return bad;
  }
  return null;
}

/** What's wrong with a design from outside, or nothing. The twin of KitCheck.Errors; the server saves only what passes. */
export function designErrors(d: TeamDesign, parts: DesignParts): string[] {
  const shape = misshapen(d, 'design', 'design');
  if (shape) return [`${shape} isn't what it should be`];
  const bad = new Set<string>();
  let where = 'design';
  const check = (ok: boolean, what: string) => void (ok || bad.add(`${where}: ${what}`));
  const hex = (c: unknown) => typeof c === 'string' && /^#[0-9a-fA-F]{6}$/.test(c);
  const col = (c: unknown) => hex(c) || (typeof c === 'string' && /^[0-7]$/.test(c));
  const within = (v: number | undefined, lo: number, hi: number) => v === undefined || (typeof v === 'number' && v >= lo && v <= hi);
  const has = (o: object, k: string) => Object.prototype.hasOwnProperty.call(o, k);
  const fill = (f?: DesignFill) =>
    check(!f || (['solid', 'linear', 'radial', 'none'].includes(f.kind) && col(f.a) && (f.b === undefined || col(f.b)) && within(f.aOpacity, 0, 1) && within(f.bOpacity, 0, 1) && within(f.angle, -360, 360)), 'a colour');
  const line = (l?: DesignLine) => check(!l || (col(l.color) && within(l.width, 0, 20)), 'an outline');
  const layers = (list: DesignLayer[] | undefined, max: number) => {
    if (!list) return;
    check(list.length <= max, `${list.length} layers, at most ${max}`);
    for (const l of list.slice(0, max)) {
      check(l.shape === 'text' ? (l.text ?? '').length <= DESIGN_LIMITS.letters && has(parts.fonts, l.font ?? 'oswald') : PICTURE.test(l.shape) ? (l.text ?? '').length <= DESIGN_LIMITS.letters : l.shape.startsWith('mark.') ? has(parts.marks, l.shape.slice(5)) : has(parts.shapes, l.shape), `the shape ${l.shape}`);
      const ok = within(l.x, -200, 300) && within(l.y, -200, 300) && within(l.w, 0.5, 400) && within(l.h, 0.5, 400) && within(l.r, -360, 360) && within(l.bend, -300, 300) && within(l.opacity, 0, 1) && within(l.group, 1, 40);
      check(ok, 'a layer out of range');
      check(l.on === undefined || ['front', 'back', 'sleeves'].includes(l.on), 'where a layer is');
      fill(l.fill);
      line(l.line);
    }
  };
  const bands = (list?: DesignStripe[]) => {
    if (!list) return;
    check(list.length <= DESIGN_LIMITS.stripes, `${list.length} stripes, at most ${DESIGN_LIMITS.stripes}`);
    for (const s of list) {
      check(['body', 'sleeves'].includes(s.on) && within(s.at, 0, 100) && within(s.size, 0.3, 60), 'a stripe out of range');
      fill(s.fill);
    }
  };
  const pattern = (p?: DesignPattern) => {
    if (!p) return;
    check(has(parts.patterns, p.id) && ['body', 'sleeves', 'all'].includes(p.on) && within(p.size, 0.5, 5) && within(p.angle, -180, 180) && within(p.opacity, 0, 1), 'a pattern');
    fill(p.fill);
  };
  check(d.version === 1, 'version');
  check(d.palette.length >= 2 && d.palette.length <= 8 && d.palette.every(hex), 'palette');
  where = 'logo';
  layers(d.logo, DESIGN_LIMITS.logo);
  where = 'second logo';
  layers(d.alt, DESIGN_LIMITS.logo);
  for (const n of ['home', 'away', 'third'] as const) {
    where = n;
    const u = d[n];
    const j = u.jersey;
    const g = u.goalie;
    check(u.name.length <= 24, 'name');
    fill(j.base);
    fill(j.sleeves);
    if (j.yoke) {
      check(has(parts.yokes, j.yoke.style), 'yoke');
      fill(j.yoke.fill);
    }
    bands(j.stripes);
    pattern(j.pattern);
    check(['logo', 'alt', 'none', 'name'].includes(j.crest.art) && within(j.crest.size, 8, 48) && within(j.crest.y, 10, 70), 'crest');
    line(j.crest.line);
    check(['logo', 'alt', 'none'].includes(j.shoulders.art) && within(j.shoulders.size, 4, 16), 'shoulder patches');
    check(has(parts.fonts, j.number.font) && within(j.number.size, 18, 36), 'number');
    fill(j.number.fill);
    line(j.number.line);
    line(j.number.line2);
    check(has(parts.fonts, j.name.font) && within(j.name.size, 4, 9) && col(j.name.fill), 'name bar');
    line(j.name.line);
    layers(j.art, DESIGN_LIMITS.art);
    fill(u.socks.base);
    bands(u.socks.stripes);
    pattern(u.socks.pattern);
    fill(u.pants.base);
    fill(u.pants.side);
    check([j.collar, u.gloves.base, u.gloves.cuff, u.gloves.rolls, u.helmet, u.skates, u.holders, u.stick.shaft, u.stick.tape, g.base, g.one, g.two, g.cage, g.mask.chin].every(col), 'gear colours');
    check(has(parts.pads, g.style), 'pads');
    check(['logo', 'alt', 'none'].includes(g.mask.art), 'mask');
    fill(g.mask.base);
    pattern(g.mask.pattern);
    layers(g.mask.layers, DESIGN_LIMITS.mask);
  }
  where = 'design';
  if (!bad.size) check(new TextEncoder().encode(JSON.stringify(d)).length <= DESIGN_LIMITS.bytes, `over ${DESIGN_LIMITS.bytes / 1024} KB`);
  return [...bad];
}

// ---------------------------------------------------------------- SVG

/**
 * A drawing as the inside of an <svg viewBox="0 0 w h">. Nothing a person typed gets in: letters are outlines by
 * now, a colour that isn't #rrggbb comes out gray, and a picture is only ever one the site keeps. `id` keeps gradients apart on a page.
 */
export function drawingSvg(d: Drawing, id: string): string {
  const safe = (c: string) => (/^#[0-9a-f]{6}$/.test(c) ? c : '#808080');
  const defs: string[] = [];
  const body = d.items.map((i, k) => {
    if (i.image) {
      const { id: picture, to, around } = i.image;
      if (!PICTURE.test(`image.${picture}`)) return '';
      const shown = `<image href="/api/pictures/${picture}.png" width="100" height="100" preserveAspectRatio="none" transform="matrix(${to.map((v) => Number(v.toFixed(5))).join(' ')})"${i.opacity < 1 ? ` opacity="${num(i.opacity)}"` : ''}/>`;
      if (!around) return shown;
      // Its own outline, grown and filled with one colour.
      defs.push(
        `<filter id="${id}-${k}" x="-50%" y="-50%" width="200%" height="200%"><feMorphology in="SourceAlpha" operator="dilate" radius="${num(around.width)}" result="big"/><feFlood flood-color="${safe(around.color)}"/><feComposite in2="big" operator="in"/></filter>`,
      );
      return `<g filter="url(#${id}-${k})">${shown}</g>`;
    }
    let fill = 'none';
    let extra = '';
    if (i.fill?.kind === 'solid') {
      fill = safe(i.fill.a);
      if (i.fill.aOpacity < 1) extra += ` fill-opacity="${num(i.fill.aOpacity)}"`;
    } else if (i.fill) {
      const f = i.fill;
      const stops = `<stop offset="0" stop-color="${safe(f.a)}" stop-opacity="${num(f.aOpacity)}"/><stop offset="1" stop-color="${safe(f.b)}" stop-opacity="${num(f.bOpacity)}"/>`;
      defs.push(
        f.kind === 'linear'
          ? `<linearGradient id="${id}-${k}" gradientUnits="userSpaceOnUse" x1="${num(f.x0)}" y1="${num(f.y0)}" x2="${num(f.x1)}" y2="${num(f.y1)}">${stops}</linearGradient>`
          : `<radialGradient id="${id}-${k}" gradientUnits="userSpaceOnUse" cx="${num(f.x0)}" cy="${num(f.y0)}" r="${num(f.r)}">${stops}</radialGradient>`,
      );
      fill = `url(#${id}-${k})`;
    }
    if (i.line && i.width > 0) extra += ` stroke="${safe(i.line)}" stroke-width="${num(i.width)}" stroke-linejoin="round" stroke-linecap="${i.butt ? 'butt' : 'round'}" paint-order="stroke"`;
    if (i.opacity < 1) extra += ` opacity="${num(i.opacity)}"`;
    return `<path d="${pathData(i.path)}" fill="${fill}"${extra}/>`;
  });
  return (defs.length ? `<defs>${defs.join('')}</defs>` : '') + body.join('');
}
