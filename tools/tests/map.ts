/**
 * `npm run test:map`: measures which lines every test really runs, for `npm run test:changed` to go by.
 * Name suites to redo only those: `npm run test:map -- sim match`. Commit first: lines are counted in the commit.
 */
import { existsSync, mkdirSync, mkdtempSync, readdirSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { gunzipSync, gzipSync } from 'node:zlib';
import { ranges } from './lines';
import { ALL, git, MAP, pool, ROOT, run, tests, UNITY, VITEST, type Suite, type TestMap } from './suites';

const all: Suite[] = ['sim', 'server', 'match', 'compat', 'season', 'unity'];
const asked = process.argv.slice(2) as Suite[];
const bad = asked.filter((s) => !all.includes(s));
if (bad.length) throw new Error(`No suite called ${bad.join(', ')}. There are ${all.join(', ')}.`);
const suites = asked.length ? asked : all;
if (git('status', '--porcelain', '--', 'packages', 'match/core', 'match/unity/Assets/Match', 'season').trim()) throw new Error('Commit first: the map is of a commit.');
const commit = git('rev-parse', 'HEAD').trim();
const old: TestMap | null = existsSync(MAP) ? JSON.parse(gunzipSync(readFileSync(MAP)).toString()) : null;
const map: TestMap = { commit, suites: {} };
// Suites that aren't being redone stay if nothing they run has changed since; line numbers would be off otherwise.
if (old) for (const s of all) if (!suites.includes(s) && old.suites[s]) {
  const theirs = [...new Set(Object.values(old.suites[s]!).flatMap((t) => Object.keys(t)))].filter((f) => f !== ALL);
  if (old.commit === commit || !git('diff', '--name-only', old.commit, commit, '--', ...theirs).trim()) map.suites[s] = old.suites[s];
  else console.log(`${s}: its code has changed, so it needs measuring again`);
}

const relative = (f: string) => { const g = f.replace(/\\/g, '/'); return g.toLowerCase().startsWith(ROOT.toLowerCase()) ? g.slice(ROOT.length) : g; };
const tmp = mkdtempSync(join(tmpdir(), 'testmap-'));
for (const suite of suites) {
  const began = Date.now(), found: Record<string, Record<string, string>> = {}, failed: string[] = [], slow: string[] = [];
  if (suite === 'sim' || suite === 'server') {
    rmSync(ROOT + '.testmap/raw', { recursive: true, force: true });
    const r = await run(process.execPath, [VITEST, 'run', `packages/${suite === 'sim' ? 'sim-core' : 'server'}/test`, '--reporter=dot'], ROOT, { TEST_MAP: '1' });
    for (const f of existsSync(ROOT + '.testmap/raw') ? readdirSync(ROOT + '.testmap/raw') : []) found[f.replace(/~/g, '/').replace(/\.json$/, '')] = JSON.parse(readFileSync(`${ROOT}.testmap/raw/${f}`, 'utf8'));
    if (r.code) failed.push(...(r.out.match(/FAIL .*/g) ?? ['vitest itself']));
  } else if (suite === 'unity') {
    const cs = (entry: string, ...args: unknown[]) => run('unity', ['command', 'script', 'run', '--file', ROOT + 'tools/tests/Coverage.cs', '--entry', `TestMap.${entry}`, '--args', JSON.stringify(args)], UNITY);
    const ready = async () => { await new Promise((r) => setTimeout(r, 3000)); await run('unity', ['status', '--until-ready'], UNITY); };
    for (const t of tests(suite)) {
      await cs('Fresh', true); await ready();
      await cs('Start');
      const r = await run('unity', ['command', 'test', 'run', '--mode', 'editor', '--filter', `HockeyGM.Game.Tests.${t}`, '--timeout', '200'], UNITY);
      if (r.code) failed.push(t);
      const to = join(tmp, t + '.txt').replace(/\\/g, '/');
      await cs('Read', to);
      if (existsSync(to)) found[t] = Object.fromEntries(readFileSync(to, 'utf8').trim().split(/\r?\n/).filter(Boolean).map((l) => { const [f, n] = l.split('|'); return [relative(f), ranges(n.split(',').map(Number))]; }));
    }
    await cs('Fresh', false); await ready();
  } else {
    const project = suite === 'match' ? 'match/core.tests' : suite === 'compat' ? 'match/core.compat.tests' : 'season/core.tests';
    const built = await run('dotnet', ['build', project, '-v', 'q', '--nologo']);
    if (built.code) throw new Error(built.out.slice(-1500));
    await pool(2, tests(suite), async (t) => {
      const dir = join(tmp, t); mkdirSync(dir);
      const r = await run('dotnet', ['test', project, '--no-build', '--nologo', '--filter', `FullyQualifiedName~.${t}.`, '--collect', 'Code Coverage;Format=cobertura', '--results-directory', dir], ROOT, {}, 150);
      if (r.late) { found[t] = { [ALL]: '' }; slow.push(t); return; }
      if (r.code) failed.push(t);
      const xml = readdirSync(dir, { recursive: true }).map(String).find((f) => f.endsWith('.xml'));
      const files: Record<string, Set<number>> = {};
      if (xml) for (const c of readFileSync(join(dir, xml), 'utf8').split('<class ').slice(1)) {
        const f = relative(/filename="([^"]*)"/.exec(c)![1]);
        if (/\.tests\//i.test(f) || !/^(match|season)\//.test(f)) continue;
        for (const l of c.matchAll(/<line number="(\d+)" hits="(\d+)"/g)) if (l[2] !== '0') (files[f] ??= new Set()).add(Number(l[1]));
      }
      found[t] = Object.fromEntries(Object.entries(files).map(([f, l]) => [f, ranges(l)]));
    });
  }
  // A test that failed here (measuring slows them down) may have stopped early, so what it ran says too little.
  for (const t of Object.keys(found)) if (failed.some((f) => f === t || f.includes(t))) found[t] = { [ALL]: '' };
  map.suites[suite] = Object.fromEntries(Object.entries(found).sort());
  console.log(`${suite}: ${Object.keys(found).length} of ${tests(suite).length} measured in ${Math.round((Date.now() - began) / 1000)} s${failed.length ? `, FAILED here, so run on any change: ${failed.join(', ')}` : ''}${slow.length ? `; too slow to measure, so run on any change: ${slow.join(', ')}` : ''}`);
  writeFileSync(MAP, gzipSync(JSON.stringify(map), { level: 9 }));
}
rmSync(tmp, { recursive: true, force: true });
