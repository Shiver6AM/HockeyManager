/**
 * Vitest setup, used only by `npm run test:map`: notes which source lines each test file really runs.
 * Loading a module doesn't count, only running something in it, so a test that imports the whole
 * sim through its index isn't tied to all of it.
 */
import { mkdirSync, writeFileSync } from 'node:fs';
import { Session } from 'node:inspector';
import { fileURLToPath } from 'node:url';
import { originalPositionFor, TraceMap } from '@jridgewell/trace-mapping';
import { afterAll, expect } from 'vitest';
import { ranges } from './lines';

const root = fileURLToPath(new URL('../../', import.meta.url)).replace(/\\/g, '/');
const session = new Session();
session.connect();
const ask = (what: string, how = {}): any => {
  let out: any;
  (session as any).post(what, how, (error: Error | null, result: unknown) => {
    if (error) throw error;
    out = result;
  });
  return out;
};
ask('Debugger.enable');
ask('Profiler.enable');
ask('Profiler.startPreciseCoverage', { callCount: true, detailed: false });

// What merely loading the code runs is not something the test tested: load it all, then start counting.
const sim = import.meta.glob('../../packages/sim-core/src/index.ts');
const server = import.meta.glob(['../../packages/server/src/**/*.ts', '!../../packages/server/src/index.ts', '!../../packages/server/src/main.ts']);
const test = expect.getState().testPath!.replace(/\\/g, '/').slice(root.length);
for (const load of Object.values(test.startsWith('packages/server') ? { ...sim, ...server } : sim)) await load().catch(() => {});
ask('Profiler.takePreciseCoverage'); // (and starts again from nought)

type Fn = { ranges: Array<{ startOffset: number; endOffset: number; count: number }> };
afterAll(() => {
  const ran: Record<string, string> = {};
  for (const s of ask('Profiler.takePreciseCoverage').result as Array<{ scriptId: string; url: string; functions: Fn[] }>) {
    const file = decodeURI(s.url.replace('file:///', '')).replace(/\\/g, '/');
    if (!file.toLowerCase().startsWith(root.toLowerCase()) || !/\/(src|tools)\/.*\.tsx?$/.test(file)) continue;
    const code = ask('Debugger.getScriptSource', { scriptId: s.scriptId }).scriptSource as string;
    const map = /sourceMappingURL=data:application\/json[^,]*,([\w+/=]+)/.exec(code);
    if (!map) continue;
    const trace = new TraceMap(Buffer.from(map[1], 'base64').toString());
    const starts = [0];
    for (let i = code.indexOf('\n'); i >= 0; i = code.indexOf('\n', i + 1)) starts.push(i + 1);
    const line = (at: number) => {
      let lo = 0, hi = starts.length - 1;
      while (lo < hi) { const m = (lo + hi + 1) >> 1; if (starts[m] <= at) lo = m; else hi = m - 1; }
      return originalPositionFor(trace, { line: lo + 1, column: at - starts[lo], bias: 1 }).line ?? originalPositionFor(trace, { line: lo + 1, column: at - starts[lo], bias: -1 }).line;
    };
    // Outermost first, so an inner function that never ran takes its lines back out of the one around it. (The module itself, and what it exports by name, are left out.)
    const fns = s.functions.map((f) => f.ranges[0]).filter((f) => f.endOffset - f.startOffset < map.index * 0.9 && !/^get\s*\(\)/.test(code.slice(f.startOffset, f.startOffset + 8))).sort((a, b) => a.startOffset - b.startOffset || b.endOffset - a.endOffset);
    const lines = new Set<number>();
    for (const f of fns) {
      const a = line(f.startOffset), b = line(f.endOffset - 1);
      if (a == null || b == null) continue;
      for (let i = a; i <= b; i++) if (f.count > 0) lines.add(i); else if (i > a && i < b) lines.delete(i);
    }
    if (lines.size) ran[file.slice(root.length)] = ranges(lines);
  }
  mkdirSync(root + '.testmap/raw', { recursive: true });
  writeFileSync(`${root}.testmap/raw/${test.replace(/\//g, '~')}.json`, JSON.stringify(ran));
});
