/**
 * Checks the C# season engine (season/core) against this one.
 *
 *   npm run season:check                      leagues played here, at every stage of a year
 *   npm run season:check -- my-league.json    a league of your own (League settings → Download league data)
 *   npm run season:check -- years 10          ten years of a few leagues (some minutes); or describe them yourself, as in
 *                                             tools/season-years.ts: years "12 3 fantasy managed" "13 1 season"
 *
 * Stage S1: a document has to survive being read and written back by the C# engine without a character changing.
 * Stage S2: both play the games of whole seasons (tools/season-games.ts), and every box score, play-by-play, lineup and
 * injury has to be the same.
 * Stage S3: both make leagues and play whole years of them, managers' doings and refusals included (tools/season-years.ts).
 * The documents are compared in canonical form (see season-types.ts), so fields may be in another order, but the keys
 * of maps may not.
 */
import { execFileSync, spawn } from 'node:child_process';
import { existsSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { basename, join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { gunzipSync } from 'node:zlib';
import { advanceDays, advanceToEndOfSeason, advanceToPlayoffs, generateLeague, offseasonStep, presimGame, type League } from '../packages/sim-core/src/index';
import { defaultDesign } from '../packages/sim-core/src/design';
import { DESIGN_PARTS } from '../packages/sim-core/src/design-library';
import { seasonSteps, startingLeague } from './season-games';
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

/** Leagues whose years are compared: between them, every way to start one and everything a manager or commissioner can set. */
const YEARS = ['21 1 season', '22 1 draft managed clock', '23 1 fantasy managed season', '24 1 managed review sliders'];

/** Play a league's years in both engines side by side. True if every step was the same. */
async function sameYears(spec: string, dir: string): Promise<boolean> {
  const file = join(dir, `years-${spec.replace(/\W+/g, '-')}`);
  const play = (cmd: string, args: string[]) =>
    new Promise<void>((done) => {
      const p = spawn(cmd, args, { cwd: root, stdio: ['ignore', 'inherit', 'inherit'] });
      p.on('close', () => done());
    });
  const both = async (ext: string, ...step: string[]) => {
    const names = [`${file}.ts.${ext}`, `${file}.cs.${ext}`];
    await Promise.all([
      play(process.execPath, ['--import', 'tsx', 'tools/season-years.ts', names[0], spec, ...step]),
      play('dotnet', ['season/.build/season-harness/bin/Release/net8.0/season-harness.dll', 'years', names[1], spec, ...step]),
    ]);
    return names.map((n) => (existsSync(n) ? readFileSync(n, 'utf8') : ''));
  };
  const clock = Date.now();
  const [ours, theirs] = (await both('txt')).map((x) => x.split('\n'));
  const i = ours.findIndex((x, n) => x !== theirs[n]);
  const finished = ours.some((x) => x.startsWith('end\t'));
  if (i < 0 && finished && ours.length === theirs.length) {
    console.log(`years "${spec}": ${ours.length - 1} steps, all the same (${((Date.now() - clock) / 1000).toFixed(0)} s)`);
    return true;
  }
  const step = (ours[i] || theirs[i] || '').split('\t')[0];
  if (!step) console.log(`years "${spec}": stopped after ${ours.length - 1} steps here and ${theirs.length - 1} there`);
  else {
    // The hashes only say which step: both play up to it again for what it says.
    const [a, b] = await both('json', step);
    console.log(`years "${spec}": the first difference is at ${step}, ${a && b ? firstDifference(JSON.parse(a), JSON.parse(b)) ?? 'the same, written differently' : 'which only one of them reached'}`);
  }
  return false;
}

async function main(): Promise<void> {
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
    const only = process.argv[2] === 'years' ? process.argv.slice(3) : null;
    const files = only ? [] : process.argv.slice(2);
    if (only) {
      execFileSync('dotnet', ['build', '-c', 'Release', '-v', 'q', '--nologo', join(root, 'season/harness')], { stdio: 'inherit' });
      const n = Number(only[0]);
      const specs = only.length > 1 || Number.isNaN(n) ? only : ['31 # managed', '32 # season', '33 # managed clock review draft'].map((s) => s.replace('#', String(n)));
      if (!(await Promise.all(specs.map((s) => sameYears(s, dir)))).every(Boolean)) process.exitCode = 1;
      return;
    }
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

    if (!files.length) {
      const seasons = [startingLeague(77), startingLeague(78, { injuryRate: 2.5, injuryLength: 0.75, scoring: 1.2, penalties: 1.6, fights: 3, homeIce: 0.4, randomness: 1.5, pace: 0.9, hitting: 0.5, blocking: 1.4, powerPlay: 0.7, faceoffs: 0, fatigue: 0.5, chemistry: 0 })].map((L, i) => ({ L, path: join(dir, `season-${i + 1}.json`) }));
      for (const { L, path } of seasons) writeFileSync(path, JSON.stringify(canonical(L)));
      harness('games', ...seasons.map((s) => s.path));
      for (const { L, path } of seasons) {
        const theirs = existsSync(`${path}.games`) ? readFileSync(`${path}.games`, 'utf8').split('\n') : [];
        const clock = Date.now();
        let steps = 0;
        let wrong: string | null = null;
        for (const [name, text] of seasonSteps(L)) {
          const line = theirs[steps++] ?? '';
          const got = line.slice(line.indexOf('\t') + 1);
          if (line !== `${name}\t${text}`) {
            wrong = got ? `${name}, ${firstDifference(JSON.parse(text), JSON.parse(got)) ?? 'the same, written differently'}` : `${name}: nothing came back`;
            break;
          }
        }
        console.log(`${basename(path)}: ${wrong ? `the first difference is at ${wrong}` : `${L.schedule.length} games, all the same (${((Date.now() - clock) / 1000).toFixed(1)} s here)`}`);
        failed ||= !!wrong;
      }
      if (!(await Promise.all(YEARS.map((s) => sameYears(s, dir)))).every(Boolean)) failed = true;
    }
    if (failed || same < wanted.size) process.exitCode = 1;
  } finally {
    rmSync(dir, { recursive: true, force: true });
  }
}

if (process.argv[1]?.endsWith('season-check.ts')) await main();
