/**
 * Reference data for the C# season engine (season/core), written by this one:
 *
 *   npm run season:fixtures
 *
 *   reference.txt    sums, number formats, random draws and orderings with their answers (season/core/Reference.cs)
 *   everything.json  a made-up document with every field there is
 *   bare.json        and one with only the fields that must be there
 *   league.json.gz   a real league in its offseason, after a full season (its box scores left out, as the site stores it)
 *   start.json.gz    a league about to start, and
 *   season.txt       a hash of everything that happens when its games are played (tools/season-games.ts)
 *   years.txt        and of everything in a year of a league with managers, from the draft before it (tools/season-years.ts)
 *
 * All the documents are in canonical form: see season-types.ts.
 */
import { mkdirSync, writeFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import { gzipSync } from 'node:zlib';
import { advanceToEndOfSeason, deriveSeed, generateLeague, hashString, offseasonStep, Rng, type League } from '../packages/sim-core/src/index';
import { cos, exp, log, pow, sin } from '../packages/sim-core/src/detmath';
import { seasonHashes, startingLeague } from './season-games';
import { canonical, sample } from './season-types';
import { yearHashes } from './season-years';

/** The league in years.txt. */
export const YEAR = '2 1 draft managed';

const dir = fileURLToPath(new URL('../season/fixtures/', import.meta.url));

const view = new DataView(new ArrayBuffer(8));
const hex = (x: number) => {
  view.setFloat64(0, x);
  return view.getBigUint64(0).toString(16).padStart(16, '0');
};
const num = (bits: bigint) => {
  view.setBigUint64(0, bits);
  return view.getFloat64(0);
};

export function reference(): string {
  const out: string[] = ['# From tools/season-fixtures.ts: what the TypeScript engine answers. Numbers are the 64 bits of a double.'];
  const add = (...f: Array<string | number>) => out.push(f.join('\t'));
  const rng = new Rng(20260);
  const bits = () => (BigInt(Math.floor(rng.next() * 2 ** 32)) << 32n) | BigInt(Math.floor(rng.next() * 2 ** 32));
  const between = (a: number, b: number) => a + rng.next() * (b - a);
  const times = (n: number, f: () => void) => {
    for (let i = 0; i < n; i++) f();
  };

  for (const x of [0, 1, -1, 0.5, 1e-10, 0.34, 0.35, 1.03, 1.04, 709.7, 710, -745, -746, -720, Infinity, -Infinity, NaN]) add('exp', hex(x), hex(exp(x)));
  times(300, () => ((x) => add('exp', hex(x), hex(exp(x))))(between(-12, 12)));
  times(60, () => ((x) => add('exp', hex(x), hex(exp(x))))(between(-740, 709)));
  for (const x of [0, 1, 0.5, 2, 10, 1 + 1e-7, 5e-324, 1e-310, 1e300, Infinity, NaN, -1]) add('log', hex(x), hex(log(x)));
  times(300, () => ((x) => add('log', hex(x), hex(log(x))))(rng.next()));
  times(60, () => ((x) => add('log', hex(x), hex(log(x))))(exp(between(-600, 600))));
  for (const [name, f] of [['sin', sin], ['cos', cos]] as const) {
    for (const x of [0, 1e-9, Math.PI / 4, Math.PI / 2, Math.PI, 1.5 * Math.PI, 2 * Math.PI, 0.3, 0.79, -0.79, 100, -5000, NaN]) add(name, hex(x), hex(f(x)));
    times(250, () => ((x) => add(name, hex(x), hex(f(x))))(between(-7, 7)));
    times(60, () => ((x) => add(name, hex(x), hex(f(x))))(between(-100000, 100000)));
  }
  for (const [x, y] of [[0, 0], [0, 2], [0, -1.5], [1, 1e300], [2, 0.5], [3, 2], [0.88, 3], [1.1, -2], [2, 1023], [2, 1024], [2, -1074], [2, -1080], [0.5, 3e9], [1.0000001, 3e9], [Infinity, 2], [5e-324, 0.1], [2, NaN]]) add('pow', hex(x), hex(y), hex(pow(x, y)));
  times(400, () => ((x, y) => add('pow', hex(x), hex(y), hex(pow(x, y))))(between(0, 3), rng.chance(0.3) ? rng.int(-12, 12) : between(-6, 6)));
  times(60, () => ((x, y) => add('pow', hex(x), hex(y), hex(pow(x, y))))(exp(between(-30, 30)), between(-20, 20)));

  const edges = [0, -0, 1, -1, 0.1, 0.2, 0.1 + 0.2, 0.5, 1.5, 2.5, -2.5, 0.49999999999999994, 123456789, 2 ** 53, 2 ** 53 + 2, 2 ** 63, 1e20, 1e21, 1.5e21, 123e18, 1e-6, 1e-7, 1.234e-7, 1 / 3, 100 / 3, 5e-324, 1.5e-323, 2 ** -1022, 2 ** -1074, Number.MAX_VALUE, 9007199254740993, 0.000001234567, 4.35, 1.005, 2 ** -30, 2 ** 70, 9.5, 2 ** -24, 4294967295, 4294967296, -4294967297, 1e23, 8.41e21, 2.0919495182368195e19, 4.8726570057e288, 9.109e-31];
  const values = [...edges];
  times(250, () => values.push(Math.round(between(0, 100000)) / 10 ** rng.int(1, 6)));
  times(250, () => values.push(between(-1000, 1000)));
  times(300, () => ((x) => Number.isFinite(x) && values.push(x))(num(bits())));
  for (let e = -1070; e < 1024; e += 7) values.push(2 ** e); // (the gap below a power of two is half the one above)
  for (const x of values) {
    add('text', hex(x), String(x));
    add('parse', JSON.stringify(x), hex(x === 0 ? 0 : x));
    if (Math.abs(x) < 1e15) for (const d of [0, 1, 2, 3]) add('fixed', hex(x), d, x.toFixed(d));
    if (Math.abs(x) < 1e15) add('round', hex(x), hex(Math.round(x) + 0));
    if (Math.abs(x) < 1e15) add('uint32', hex(x), x >>> 0);
  }
  for (const s of ['9007199254740993', '9007199254740993.00000000000000000001', '0.1e1', '1E5', '-0', '2.2250738585072011e-308', '4.9e-324', '2.4e-324', '2.5e-324', '1.7976931348623159e308', '1.7976931348623157e308', '0.30000000000000004440892098500626', '123456789012345678901234567890', '1e-400', '1e400', '0.000000000000000000000000000000000001', '100000000000000000000000000000000000000000e-41'])
    add('parse', s, hex(Number(s)));
  times(150, () => ((s) => add('parse', s, hex(Number(s))))(`${rng.int(1, 9)}.${Array.from({ length: rng.int(15, 30) }, () => rng.int(0, 9)).join('')}e${rng.int(-320, 305)}`));

  const strings = ['', 'a', 'Jari Kärkkäinen', 'O\u2019Neil', '\ud83c\udfd2 puck', 'tab\tline\nquote"slash\\/', '\u0001\u001f\b\f\r', '\ud800', '\udc00x\ud83d', '\u2028\u007f'];
  for (const s of strings) {
    add('string', JSON.stringify(s), JSON.stringify(s));
    add('hash', JSON.stringify(s), hashString(s));
  }
  add('string', '"\\u0041\\/\\u00e9\\uD83C\\uDFD2"', JSON.stringify('A/é\ud83c\udfd2'));
  times(40, () => ((s) => add('hash', JSON.stringify(s), hashString(s)))(`${rng.int(0, 4294967295)}|game:${rng.int(0, 1400)}`));

  times(40, () => {
    const list = Array.from({ length: rng.int(1, 90) }, (_, i) => `${rng.int(0, 6)}${i.toString(36)}`);
    add('sort', list.join(' '), [...list].sort((a, b) => Number(a[0]) - Number(b[0])).join(' '));
  });
  const keys = ['a', 'b', 'p12', 'DET', '0', '1', '7', '10', '007', '2026', '4294967294', '4294967295', '1.5', '-3'];
  times(40, () => {
    const o: Record<string, number> = {};
    const steps = Array.from({ length: rng.int(5, 70) }, () => `${rng.chance(0.35) ? '-' : '+'}${rng.pick(keys)}`);
    for (const s of steps) {
      if (s[0] === '-') delete o[s.slice(1)];
      else o[s.slice(1)] = 1;
    }
    add('map', steps.join(' '), Object.keys(o).join(' '));
  });

  const seeds = [0, 1, 4242, 4294967295, 4294967296, -1, 1.9, 123456789012];
  times(40, () => seeds.push(rng.int(0, 4294967295)));
  for (const seed of seeds) {
    const r = new Rng(seed);
    const d = [r.next(), r.next(), r.next(), r.next(), r.int(1, 6), r.int(-10, 1000), r.chance(0.3) ? 1 : 0, r.pick([10, 20, 30, 40, 50, 60, 70]), r.normal(), r.normal(50, 12), r.weighted([1, 0, 3, -2, 5.5]), r.exponential(2.5)];
    d.push(...r.shuffle([0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11]), r.child('line').next(), deriveSeed(r.next() * 4294967296, 'game:7'));
    add('rng', hex(seed), d.map(hex).join(' '));
  }
  return `${out.join('\n')}\n`;
}

/** What the site stores: box scores go to a table of their own. */
export function withoutBoxes(L: League): League {
  const drop = (g: { result: { box: unknown } | null }) => {
    if (g.result) g.result.box = null;
  };
  L.schedule.forEach(drop);
  for (const round of L.playoffs?.rounds ?? []) for (const s of round) s.games.forEach(drop);
  return L;
}

if (process.argv[1]?.endsWith('season-fixtures.ts')) {
  mkdirSync(dir, { recursive: true });
  const L = generateLeague({ seed: 77, name: 'Fixture league', humans: { HAL: 'user-1' } });
  advanceToEndOfSeason(L);
  for (let i = 0; i < 4; i++) offseasonStep(L, { force: true, now: 1_780_000_000_000 });
  const files: Record<string, string | Buffer> = {
    'reference.txt': reference(),
    'everything.json': `${JSON.stringify(canonical(sample('full')))}\n`,
    'bare.json': `${JSON.stringify(canonical(sample('bare')))}\n`,
    'league.json.gz': gzipSync(JSON.stringify(canonical(withoutBoxes(L))), { level: 9 }),
    'start.json.gz': gzipSync(JSON.stringify(startingLeague(77)), { level: 9 }),
    'season.txt': seasonHashes(startingLeague(77)),
    'years.txt': yearHashes(YEAR),
  };
  for (const [name, data] of Object.entries(files)) {
    writeFileSync(dir + name, data);
    console.log(`${name}: ${(data.length / 1024).toFixed(0)} KB`);
  }
}
