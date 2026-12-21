/**
 * Check MatchResult files: each against the contract's schema and (when its
 * setup is beside it) against the setup, then all of them together against
 * the NHL targets `npm run calibrate` uses that single games can show.
 *
 *   npm run check-match -- <dir or files...> [--loose 0.2] [--quiet]
 *
 *   --loose <f>   widen each tolerance to at least this fraction of the NHL figure
 *                 (0.3 and 0.2 are the build plan's stage 6 and fun-check bars)
 *
 * Results are the *.result.json files; a result's setup is the file with the
 * same name ending .setup.json. Exits 1 if any file is invalid or any stat is
 * outside tolerance.
 */
import { existsSync, readdirSync, readFileSync, statSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import { Ajv2020 } from 'ajv/dist/2020.js';
import { validateMatchResult, type Contract } from '../packages/sim-core/src/index';
import { addGame, emptyMetrics, report, TARGETS } from './calibrate';

const root = fileURLToPath(new URL('..', import.meta.url));
const schema = JSON.parse(readFileSync(`${root}match/contract/match.schema.json`, 'utf8'));

export function contractValidators() {
  const ajv = new Ajv2020({ allErrors: true, strict: false });
  ajv.addSchema(schema);
  const id = schema.$id as string;
  return {
    setup: ajv.getSchema(`${id}#/$defs/MatchSetup`)!,
    result: ajv.getSchema(`${id}#/$defs/MatchResult`)!,
  };
}

function resultFiles(paths: string[]): string[] {
  const out: string[] = [];
  for (const p of paths) {
    if (statSync(p).isDirectory()) {
      for (const f of readdirSync(p).sort()) if (f.endsWith('.result.json')) out.push(`${p}/${f}`);
    } else out.push(p);
  }
  return out;
}

export interface CheckOutcome {
  files: number;
  problems: Array<{ file: string; problems: string[] }>;
  ok: number;
  total: number;
}

export function checkMatches(paths: string[], opts: { loose?: number; quiet?: boolean } = {}): CheckOutcome {
  const v = contractValidators();
  const files = resultFiles(paths);
  const problems: CheckOutcome['problems'] = [];
  const m = emptyMetrics();
  for (const file of files) {
    const result = JSON.parse(readFileSync(file, 'utf8'));
    const list: string[] = [];
    if (!v.result(result)) list.push(...(v.result.errors ?? []).map((e) => `schema: ${e.instancePath || '/'} ${e.message}`));
    const setupFile = file.replace(/\.result\.json$/, '.setup.json');
    if (existsSync(setupFile)) {
      const setup = JSON.parse(readFileSync(setupFile, 'utf8'));
      if (!v.setup(setup)) list.push(...(v.setup.errors ?? []).map((e) => `setup schema: ${e.instancePath || '/'} ${e.message}`));
      else if (list.length === 0) list.push(...validateMatchResult(setup as Contract.MatchSetup, result as Contract.MatchResult));
    }
    if (list.length) problems.push({ file, problems: list });
    else addGame(m, result as Contract.MatchResult);
  }
  const log = opts.quiet ? () => {} : console.log;
  for (const p of problems) {
    log(`INVALID ${p.file}`);
    for (const x of p.problems.slice(0, 10)) log(`  ${x}`);
  }
  if (m.games === 0) {
    log(`No valid results among ${files.length} file(s).`);
    return { files: files.length, problems, ok: 0, total: 0 };
  }
  log(`${m.games} valid game${m.games === 1 ? '' : 's'} of ${files.length}${opts.loose ? `, tolerance at least ${Math.round(opts.loose * 100)}%` : ''}\n`);
  const r = opts.quiet ? quietReport(m, opts.loose ?? 0) : report(m, TARGETS.filter((t) => t.scope === 'game'), opts.loose ?? 0);
  return { files: files.length, problems, ok: r.ok, total: r.total };
}

function quietReport(m: ReturnType<typeof emptyMetrics>, loose: number) {
  const targets = TARGETS.filter((t) => t.scope === 'game');
  const ok = targets.filter((t) => Math.abs(t.get(m) - t.nhl) <= Math.max(t.tol, loose * Math.abs(t.nhl))).length;
  return { ok, total: targets.length };
}

const isMain = process.argv[1]?.endsWith('check-match.ts');
if (isMain) {
  const args = process.argv.slice(2);
  const looseAt = args.indexOf('--loose');
  const loose = looseAt >= 0 ? Number(args[looseAt + 1]) : 0;
  const paths = args.filter((a, i) => !a.startsWith('--') && (looseAt < 0 || i !== looseAt + 1));
  if (paths.length === 0) {
    console.error('Usage: npm run check-match -- <dir or files...> [--loose 0.2]');
    process.exit(2);
  }
  const r = checkMatches(paths, { loose, quiet: args.includes('--quiet') });
  if (r.problems.length || r.total === 0 || r.ok < r.total) process.exit(1);
}
