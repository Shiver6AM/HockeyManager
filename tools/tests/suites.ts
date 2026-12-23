import { execFile, execFileSync } from 'node:child_process';
import { readdirSync, readFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';

export const ROOT = fileURLToPath(new URL('../../', import.meta.url)).replace(/\\/g, '/');
export const MAP = ROOT + 'tools/tests/map.json.gz';
export const UNITY = ROOT + 'match/unity';
export const VITEST = ROOT + 'node_modules/vitest/vitest.mjs';

export type Suite = 'sim' | 'server' | 'match' | 'compat' | 'season' | 'unity';
/** The lines each test ran, by file, at the commit it was measured on. */
export type TestMap = { commit: string; suites: Partial<Record<Suite, Record<string, Record<string, string>>>> };

export const git = (...args: string[]) => execFileSync('git', ['-c', 'core.quotepath=off', ...args], { cwd: ROOT, encoding: 'utf8', maxBuffer: 1 << 28, stdio: ['ignore', 'pipe', 'ignore'] });

export const HOME: Record<Suite, { tests: string; isTest: RegExp; everything: RegExp }> = {
  sim: { tests: 'packages/sim-core/test/', isTest: /\.test\.ts$/, everything: /^(package-lock\.json|vitest\.config\.ts|tsconfig.*\.json|packages\/sim-core\/(package|tsconfig)\.json|packages\/sim-core\/test\/(?!.*\.test\.ts$).*)$/ },
  server: { tests: 'packages/server/test/', isTest: /\.test\.ts$/, everything: /^(package-lock\.json|vitest\.config\.ts|tsconfig.*\.json|packages\/(server|sim-core)\/(package|tsconfig)\.json|packages\/server\/test\/(?!.*\.test\.ts$).*)$/ },
  match: { tests: 'match/core.tests/', isTest: /Tests\.cs$/, everything: /^match\/(core|core\.tests)\/(.*\.csproj|csc\.rsp)$|^match\/core\.tests\/(?!.*Tests\.cs$).*\.cs$|^match\/(.*\.sln|Directory\..*|global\.json)$/ },
  compat: { tests: 'match/core.compat.tests/', isTest: /Tests\.cs$/, everything: /^match\/(core\.compat\.tests|contract|core\/Contract|fixtures)\// },
  season: { tests: 'season/core.tests/', isTest: /Tests\.cs$/, everything: /^season\/(fixtures\/|.*\.csproj$|.*\.sln$|Directory\.)|^season\/core\.tests\/(?!.*Tests\.cs$).*\.cs$/ },
  unity: { tests: 'match/unity/Assets/Match/Tests/EditMode/', isTest: /Tests\.cs$/, everything: /^match\/unity\/(Packages|ProjectSettings)\/|\.asmdef$/ },
};

/** Every test there is now: a file to vitest, a class to the others. */
export function tests(suite: Suite): string[] {
  const { tests: dir, isTest } = HOME[suite];
  const files = readdirSync(ROOT + dir).filter((f) => isTest.test(f)).sort();
  return suite === 'sim' || suite === 'server' ? files.map((f) => dir + f) : files.map((f) => /class (\w+Tests)\b/.exec(readFileSync(ROOT + dir + f, 'utf8'))?.[1] ?? f.replace('.cs', ''));
}
export const testOf = (suite: Suite, file: string) => (suite === 'sim' || suite === 'server' ? file : file.split('/').pop()!.replace('.cs', ''));

/** A test too slow to measure (it plays whole games): it runs whenever any of the suite's code changes. */
export const ALL = '*';

export function run(cmd: string, args: string[], cwd = ROOT, env = {}, limit = 0): Promise<{ code: number; out: string; late: boolean }> {
  return new Promise((done) => {
    let late = false;
    const p = execFile(cmd, args, { cwd, env: { ...process.env, NO_COLOR: '1', ...env }, maxBuffer: 1 << 28 }, (e, out, err) => { clearTimeout(timer); done({ code: e ? Number(e.code) || 1 : 0, out: out + err, late }); });
    // The runner starts programs of its own, so all of it is stopped, by its number.
    const timer = limit ? setTimeout(() => { late = true; if (process.platform === 'win32') execFile('taskkill', ['/pid', String(p.pid), '/t', '/f'], () => {}); else p.kill('SIGKILL'); }, limit * 1000) : undefined;
    p.stdin?.end();
  });
}
/** At most `n` at a time. */
export async function pool<T>(n: number, all: T[], work: (x: T) => Promise<void>) {
  const left = [...all];
  await Promise.all(Array.from({ length: n }, async () => { while (left.length) await work(left.shift()!); }));
}
