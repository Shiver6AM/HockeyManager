/**
 * `npm run test:changed`: runs only the tests that what you changed can affect, and says so in a line a suite.
 *
 * What counts as changed is everything since these tests last passed here, or since the branch left main if they never have
 * (`--since <commit>` to choose). A test runs if it ran one of the changed lines when it was last measured (`npm run test:map`),
 * uses a constant that changed, or changed itself. Changed comments run nothing.
 *
 *   npm run test:changed                 run them
 *   npm run test:changed -- --list       only say which, and why
 *   npm run test:changed -- --all        everything, still in a line a suite
 *   npm run test:changed -- sim unity    only these suites
 */
import { copyFileSync, existsSync, mkdirSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { resolve } from 'node:path';
import { gunzipSync } from 'node:zlib';
import { within } from './lines';
import { ALL, git, HOME, MAP, ROOT, run, testOf, tests, UNITY, VITEST, type Suite, type TestMap } from './suites';

const args = process.argv.slice(2);
const has = (f: string) => args.includes(f);
const since = has('--since') ? args[args.indexOf('--since') + 1] : null;
const every: Suite[] = ['sim', 'server', 'match', 'compat', 'season', 'unity'];
const only = args.filter((a): a is Suite => every.includes(a as Suite));
const suites = only.length ? only : every;

// ---- what changed

/** Everything as it is now, untracked files too, as a tree git can compare with. */
function now(): string {
  const index = ROOT + '.testmap/index';
  mkdirSync(ROOT + '.testmap', { recursive: true });
  const env = { ...process.env, GIT_INDEX_FILE: index };
  try {
    copyFileSync(resolve(ROOT, git('rev-parse', '--git-path', 'index').trim()), index); process.env.GIT_INDEX_FILE = index; // (what it knows of the files saves reading them all)
    git('add', '-A', '--', 'packages', 'match/core', 'match/core.tests', 'match/core.compat.tests', 'match/contract', 'match/fixtures', 'match/unity/Assets/Match', 'match/unity/Packages', 'match/unity/ProjectSettings', 'season', 'tools', 'package.json', 'package-lock.json', 'vitest.config.ts');
    return git('write-tree').trim();
  } finally {
    delete process.env.GIT_INDEX_FILE;
    if (env.GIT_INDEX_FILE !== index) process.env.GIT_INDEX_FILE = env.GIT_INDEX_FILE;
    rmSync(index, { force: true });
  }
}
type Hunk = { from: number; was: number; to: number; is: number; text: string[] };
const diffs = new Map<string, Map<string, Hunk[]>>();
/** Every change from one to the other, read once. */
function hunks(a: string, b: string, file: string): Hunk[] {
  let all = diffs.get(a + b);
  if (!all) {
    diffs.set(a + b, (all = new Map()));
    let out: Hunk[] = [], old = '';
    for (const l of git('diff', '-U0', '--ignore-all-space', '--no-renames', a, b, '--', '*.ts', '*.cs').split('\n')) {
      const h = /^@@ -(\d+)(?:,(\d+))? \+(\d+)(?:,(\d+))? @@/.exec(l);
      if (l.startsWith('diff --git ')) out = [];
      else if (!out.length && l.startsWith('--- ')) old = l.slice(6).trim();
      else if (!out.length && l.startsWith('+++ ')) all.set(l.startsWith('+++ /dev') ? old : l.slice(6).trim(), out);
      else if (h) out.push({ from: +h[1], was: +(h[2] ?? 1), to: +h[3], is: +(h[4] ?? 1), text: [] });
      else if (out.length && /^[+-]/.test(l)) out.at(-1)!.text.push(l.slice(1).trim());
    }
  }
  return all.get(file) ?? [];
}
const remark = (l: string) => l === '' || /^(\/\/|\/\*|\*)/.test(l);
const show = (tree: string, file: string) => { try { return git('show', `${tree}:${file}`).split(/\r?\n/); } catch { return null; } };

// ---- which tests

const map: TestMap | null = existsSync(MAP) ? JSON.parse(gunzipSync(readFileSync(MAP)).toString()) : null;
const tree = now();
const passedAt = ROOT + '.testmap/passed.json';
const passed: Partial<Record<Suite, string>> = existsSync(passedAt) ? JSON.parse(readFileSync(passedAt, 'utf8')) : {};
const real = (t?: string | null) => { try { return t ? git('rev-parse', '--verify', '--quiet', `${t}^{tree}`).trim() : ''; } catch { return ''; } };
const main = () => { for (const m of ['origin/main', 'main']) try { return git('merge-base', 'HEAD', m).trim(); } catch { /* not here */ } return git('rev-parse', 'HEAD').trim(); };

/** Files whose tests aren't told by the lines they run: what's loaded as data. */
const DATA: Array<[RegExp, Partial<Record<Suite, RegExp>>]> = [
  [/^match\/unity\/Assets\/Match\/Resources\/UI\//, { unity: /^(Interface|LeagueScreen|ShotStudio|Show)Tests$/ }],
  [/^match\/unity\/Assets\/Match\/Resources\/Players\/Shots\.txt$/, { unity: /^(Arm|Shot|ShotStudio|ToeDrag)Tests$/ }],
  [/^match\/unity\/Assets\/Match\/Resources\/Shaders\//, { unity: /^(Art|GrayBox|People|Show)Tests$/ }],
  [/^match\/unity\/Assets\/Match\/(Resources|Art|StreamingAssets)\//, { unity: /./ }],
  [/^(match\/contract|match\/fixtures)\//, { server: /./, match: /./, unity: /./ }],
  [/^packages\/sim-core\/src\/.*\.json$/, { sim: /design/i, server: /phase(47|49)/, match: /Design|Look/, unity: /Art|Interface/ }],
];
/** Nothing here is run by a test. */
const IDLE = /\.(md|png|jpe?g|webp|svg|gif|mp4|meta|gitignore|py|blend\d?|css|html)$|^(docs|match\/art|match\/reference|match\/unity\/(Builds|\.claude|Assets\/_Recovery)|packages\/web|\.testmap|\.claude)\/|^tools\/(?!tests\/)(?!check-match|season-|contract)/;

const uses = new Map<string, Array<[string, number]>>();
let words: Map<string, Array<[string, number, string]>> | null = null;
/** Where each word is written, at the commit that was measured. */
function written(name: string): Array<[string, number, string]> {
  if (!words) {
    words = new Map();
    for (const l of git('grep', '-nI', '-e', '[A-Za-z_]', map!.commit, '--', 'packages/*/src/*.ts', 'match/core/*.cs', 'season/core/*.cs', 'match/unity/Assets/Match/Runtime/*.cs').split('\n')) {
      const m = /^[^:]+:([^:]+):(\d+):(.*)/.exec(l);
      if (m) for (const w of new Set(m[3].match(/\b[A-Za-z_]\w{2,}/g))) { const at = words.get(w); if (at) at.push([m[1], +m[2], m[3]]); else words.set(w, [[m[1], +m[2], m[3]]]); }
    }
  }
  return words.get(name) ?? [];
}
type Named = { name: string; file: string; owner: string | null; alone: boolean };
/** Every line that uses it, at the commit that was measured. */
function mentions({ name, file, owner, alone }: Named): Array<[string, number]> {
  const key = `${file} ${owner} ${name}`;
  if (!uses.has(key)) {
    // Elsewhere in C# it goes by its class's name too, so another class's of the same name isn't taken for it.
    const cs = file.endsWith('.cs'), full = owner ? new RegExp(`\\b${owner}\\s*\\.\\s*${name}\\b`) : null;
    uses.set(key, written(name).filter(([f, , l]) => f === file || (!alone && f.endsWith('.cs') === cs && (!full || full.test(l)))).map(([f, n]) => [f, n]));
  }
  return uses.get(key)!;
}
/** What a line nothing ran belongs to: a constant or a field, by name; a type; or `null` for code no test reaches. */
function named(file: string, lines: string[], at: number): Named | 'type' | 'local' | null {
  const cs = file.endsWith('.cs');
  const here = lines[at - 1] ?? '';
  if (cs && /^\s{12,}(const|static readonly)\s/.test(here)) return 'local';
  if (!cs && /^\s+(const|let)\s/.test(here)) return 'local';
  for (let i = Math.min(at, lines.length) - 1, left = 80; i >= 0 && left > 0; i--, left--) {
    const l = lines[i];
    if (!cs) {
      if (/^(export )?(declare )?(type|interface|enum)\b/.test(l)) return 'type';
      const m = /^(export )?(?:const|let) (\w+)/.exec(l);
      if (m) return { name: m[2], file, owner: null, alone: !m[1] };
      if (/^\S/.test(l) && !/^[})\]]/.test(l)) return null;
    } else {
      const m = /^\s{4,8}((?:(?:public|internal|private|protected|static|readonly|const|new)\s+)+)[\w<>\[\],.?() ]+?\s(\w+)\s*(?:=(?!>)|;|,|$)/.exec(l);
      if (m) return { name: m[2], file, owner: lines.slice(0, i).reverse().map((x) => /\b(?:class|struct|record) (\w+)/.exec(x)?.[1]).find(Boolean) ?? null, alone: /private/.test(m[1]) || !/public|internal|protected/.test(m[1]) };
      if (/^\s{4,8}\S.*\)\s*(=>.*|\{|where.*)?$/.test(l) || /^\s{4,8}(public|internal|private)?\s*(interface|enum|class|struct|record)\b/.test(l)) return /\b(interface|enum)\b/.test(l) ? 'type' : null;
    }
  }
  return null;
}
/** The nearest line above that a test ran: a constant inside a function is that function's business. */
function above(ran: Record<string, Record<string, string>>, covers: string[], file: string, at: number): string[] {
  for (let i = at; i > Math.max(0, at - 30); i--) { const t = covers.filter((c) => within(ran[c][file], i, i)); if (t.length) return t; }
  return [];
}

type Why = Map<string, string>;
const untested = new Set<string>(), tested = new Set<string>();
const reminders = new Set<string>();
function pick(suite: Suite): Why {
  const here = tests(suite), why: Why = new Map();
  const add = (t: string, reason: string) => { if (here.includes(t) && !why.has(t)) why.set(t, reason); };
  const whole = (reason: string) => here.forEach((t) => add(t, reason));
  if (has('--all')) { whole('asked for'); return why; }
  const base = real(since) || (since ? '' : real(passed[suite])) || real(main());
  if (since && !real(since)) throw new Error(`There's no commit ${since}.`);
  const ran = map?.suites[suite];
  for (const file of git('diff', '--name-only', '--no-renames', base, tree).split('\n').filter(Boolean)) {
    if (HOME[suite].everything.test(file)) { whole(file); continue; }
    if (file.startsWith(HOME[suite].tests)) { if (HOME[suite].isTest.test(file)) add(testOf(suite, file), 'it changed'); continue; }
    if (IDLE.test(file) || every.some((s) => HOME[s].everything.test(file))) continue;
    const rule = DATA.find(([r]) => r.test(file));
    if (rule) { here.filter((t) => rule[1][suite]?.test(t)).forEach((t) => add(t, file)); continue; }
    if (!/\.(ts|cs)$/.test(file) || file.startsWith('tools/tests/')) continue;
    if (!ran) { whole('never measured'); break; }
    const covers = here.filter((t) => ran[t]?.[file]);
    const anything = here.filter((t) => ran[t]?.[ALL] !== undefined);
    // A test that's newer than the map: nobody knows what it runs.
    here.filter((t) => !ran[t]).forEach((t) => add(t, 'new, not measured yet'));
    const drift = hunks(map!.commit, base, file), old = show(map!.commit, file);
    if (!old) continue; // newer than the map: whatever calls it changed as well
    const back = (line: number) => { let by = 0; for (const h of drift) { if (line >= h.to + h.is) by = h.from + h.was - (h.to + h.is); else if (line >= h.to) return h.from; } return line + by; };
    for (const h of hunks(base, tree, file)) {
      if (h.text.every(remark)) continue;
      if (covers.length) anything.forEach((t) => add(t, `${file}:${h.to}, and it plays whole games`));
      const a = Math.max(1, back(h.from)), b = back(h.was ? h.from + h.was - 1 : h.from + 1);
      const hit = covers.filter((t) => within(ran[t][file], Math.min(a, b), Math.max(a, b)));
      hit.forEach((t) => add(t, `${file}:${h.to}`));
      if (hit.length) { tested.add(`${file}:${h.to}`); continue; }
      const what = named(file, old, b);
      if (what === 'type') continue; // the type checker's business
      if (what === 'local') above(ran, covers, file, b).forEach((t) => add(t, `${file}:${h.to}`));
      else if (what) for (const [f, n] of mentions(what)) here.filter((t) => ran[t]?.[f] && within(ran[t][f], n, n)).forEach((t) => add(t, `${what.name} in ${file}`));
      else if (!/\/(test|tests|core\.tests|core\.compat\.tests)\//i.test(file) && !h.text.every((l) => remark(l) || /^(import|using|namespace|\[|[{}()\];,]*$)/.test(l))) untested.add(`${file}:${h.to}`);
    }
  }
  return why;
}

// ---- running them

const picked = suites.map((s) => [s, pick(s)] as const);
const files = git('diff', '--name-only', real(since) || real(main()), tree).split('\n');
if (files.some((f) => /^packages\/sim-core\/src\/(?!design)/.test(f))) reminders.add('calibrate and season:check before the pull request (the sim changed on this branch)');
if (files.some((f) => /^packages\/.*\.tsx?$/.test(f))) reminders.add('npm run typecheck');

const lines: string[] = [];
let bad = false;
async function go(suite: Suite, why: Why) {
  const total = tests(suite).length, list = [...why.keys()], began = Date.now();
  if (!list.length) { lines.push(`${suite}: nothing to run (0 of ${total})`); keep(suite); return; }
  if (has('--list')) { lines.push(`${suite}: ${list.length} of ${total}`, ...[...why].map(([t, r]) => `  ${t.split('/').pop()}  because of ${r}`)); return; }
  let failed = '';
  if (suite === 'sim' || suite === 'server') {
    const r = await run(process.execPath, [VITEST, 'run', ...list, '--reporter=dot']);
    if (r.code) failed = (r.out.match(/^\s*(FAIL|AssertionError|Error|TypeError|❯ packages).*$/gm) ?? [r.out.slice(-800)]).slice(0, 30).join('\n');
  } else if (suite === 'unity') {
    const { code } = await run('unity', ['command', 'editor', 'status'], UNITY);
    if (code) { lines.push(`unity: NOT RUN, the editor isn't open (needs ${list.join(', ')})`); bad = true; return; }
    for (const t of list) {
      const r = await run('unity', ['command', 'test', 'run', '--mode', 'editor', '--filter', `HockeyGM.Game.Tests.${t}`, '--timeout', '570'], UNITY); // (the slowest takes over four minutes)
      if (r.code || !/\d/.test(r.out)) failed += (r.out.split('\n').filter((l) => /Failed|Expected|But was|rror/.test(l)).slice(0, 12).join('\n') || `${t}: ${r.out.slice(-300)}`) + '\n';
    }
  } else {
    const project = suite === 'match' ? 'match/core.tests' : suite === 'compat' ? 'match/core.compat.tests' : 'season/core.tests';
    const r = await run('dotnet', ['test', project, '--nologo', '-v', 'q', ...(list.length < total ? ['--filter', list.map((t) => `FullyQualifiedName~.${t}.`).join('|')] : [])]);
    if (r.code) failed = (r.out.match(/^.*(\[FAIL\]|error CS|Assert\.|Expected:|Actual:).*$/gm) ?? [r.out.slice(-800)]).slice(0, 30).join('\n');
  }
  const s = Math.round((Date.now() - began) / 1000);
  if (failed) { bad = true; lines.push(`${suite}: FAILED (${list.length} of ${total} run, ${s} s)`, failed.trim()); }
  else { lines.push(`${suite}: passed (${list.length} of ${total} run, ${s} s)`); keep(suite); }
}
/** From here on, only what changes after this needs testing. */
function keep(suite: Suite) {
  if (has('--list') || since) return;
  passed[suite] = tree;
  writeFileSync(passedAt, JSON.stringify(passed));
}
// The match, compat and season suites build the same project, so one after another.
await Promise.all([
  ...picked.filter(([s]) => s === 'sim' || s === 'server' || s === 'unity').map(([s, w]) => go(s, w)),
  (async () => { for (const [s, w] of picked) if (s === 'match' || s === 'compat' || s === 'season') await go(s, w); })(),
]);
console.log(lines.join('\n'));
for (const t of tested) untested.delete(t);
if (untested.size && !only.length) console.log(`No test runs: ${[...untested].slice(0, 8).join(', ')}${untested.size > 8 ? ` and ${untested.size - 8} more` : ''}`);
for (const r of reminders) console.log(`Also: ${r}`);
if (!map) console.log('No map of the tests yet, so everything ran: npm run test:map');
process.exit(bad ? 1 : 0);
