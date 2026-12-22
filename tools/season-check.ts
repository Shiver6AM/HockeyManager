/**
 * Checks the C# season engine (season/core) against this one.
 *
 *   npm run season:check                      leagues played here, at every stage of a year
 *   npm run season:check -- my-league.json    a league of your own (League settings → Download league data)
 *
 * Stage S1: a document has to survive being read and written back by the C# engine without a character changing.
 * The documents are compared in canonical form (see season-types.ts), so fields may be in another order, but the keys
 * of maps may not.
 */
import { execFileSync } from 'node:child_process';
import { mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { basename, join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { gunzipSync } from 'node:zlib';
import { advanceDays, advanceToEndOfSeason, advanceToPlayoffs, generateLeague, offseasonStep, presimGame, type League } from '../packages/sim-core/src/index';
import { defaultDesign } from '../packages/sim-core/src/design';
import { DESIGN_PARTS } from '../packages/sim-core/src/design-library';
import { canonical } from './season-types';

const root = fileURLToPath(new URL('..', import.meta.url));

/** Where two documents first differ, as "teams.HAL.roster[3]: 1 -> 2". */
export function firstDifference(a: unknown, b: unknown, path = ''): string | null {
  if (Object.is(a, b)) return null;
  const brief = (x: unknown) => (x === undefined ? 'nothing' : JSON.stringify(x).slice(0, 80));
  if (typeof a !== 'object' || typeof b !== 'object' || !a || !b || Array.isArray(a) !== Array.isArray(b)) return `${path || 'the document'}: ${brief(a)} -> ${brief(b)}`;
  const [ka, kb] = [Object.keys(a), Object.keys(b)];
  for (const k of new Set([...ka, ...kb])) {
    const d = firstDifference((a as Record<string, unknown>)[k], (b as Record<string, unknown>)[k], Array.isArray(a) ? `${path}[${k}]` : path ? `${path}.${k}` : k);
    if (d) return d;
  }
  const i = ka.findIndex((k, n) => k !== kb[n]);
  return i < 0 ? null : `${path}: key ${i} was "${ka[i]}" and is "${kb[i]}"`;
}

function* leagues(): Generator<[string, League]> {
  const L = generateLeague({ seed: 1234, name: 'Check “league” é\n🏒', humans: { HAL: 'user-1', QUE: 'user-2' } });
  yield ['new', L];
  L.designs = Object.fromEntries(Object.values(L.teams).map((t) => [t.id, defaultDesign(DESIGN_PARTS, t)]));
  advanceDays(L, 60);
  presimGame(L, L.schedule.find((g) => g.day === L.day && !g.result)!.id);
  yield ['midseason', L];
  advanceToPlayoffs(L);
  advanceDays(L, 5);
  yield ['playoffs', L];
  advanceToEndOfSeason(L);
  for (let step = 0; L.phase === 'offseason'; step++) {
    if (step % 4 === 0) yield [`offseason-${step}-${L.offseason?.stage}`, L];
    offseasonStep(L, { force: true, now: 1_780_000_000_000 + step });
  }
  advanceDays(L, 30);
  yield ['second-season', L];
}

function main(): void {
  const dir = mkdtempSync(join(tmpdir(), 'season-check-'));
  try {
    const wanted = new Map<string, string>();
    const unknown = new Set<string>();
    const add = (name: string, L: unknown) => {
      const path = join(dir, `${name}.json`);
      const text = JSON.stringify(canonical(L, undefined, unknown));
      writeFileSync(path, text);
      wanted.set(path, text);
    };
    const files = process.argv.slice(2);
    for (const [i, f] of files.entries()) {
      const b = readFileSync(f);
      add(`${i + 1}-${basename(f).replace(/\W+/g, '-')}`, JSON.parse((b[0] === 0x1f && b[1] === 0x8b ? gunzipSync(b) : b).toString('utf8')));
    }
    if (!files.length) for (const [name, L] of leagues()) add(name, L);
    for (const u of unknown) console.log(`not in types.ts: ${u}`);

    let failed = unknown.size > 0;
    const harness = (...args: string[]) => {
      try {
        execFileSync('dotnet', ['run', '-c', 'Release', '--project', join(root, 'season/harness'), '--', ...args], { stdio: 'inherit' });
      } catch {
        failed = true;
      }
    };
    harness('reference', join(root, 'season/fixtures/reference.txt'));
    harness('roundtrip', ...wanted.keys());
    let same = 0;
    for (const [path, text] of wanted) {
      let got: string;
      try {
        got = readFileSync(`${path}.out`, 'utf8');
      } catch {
        console.log(`${basename(path)}: nothing came back`);
        continue;
      }
      if (got === text) same++;
      else console.log(`${basename(path)}: ${firstDifference(JSON.parse(text), JSON.parse(got)) ?? 'the same data, written differently'}`);
    }
    console.log(`${same} of ${wanted.size} documents came back unchanged`);
    if (failed || same < wanted.size) process.exitCode = 1;
  } finally {
    rmSync(dir, { recursive: true, force: true });
  }
}

if (process.argv[1]?.endsWith('season-check.ts')) main();
