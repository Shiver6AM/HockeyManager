/**
 * Phase 46: the match core skeleton (build plan stage 2). The C# core plays the fixture
 * setups headless; every result must pass the contract schema and the same checks the server
 * will run before recording a played game. Skipped where the .NET SDK isn't installed.
 */
import { execFileSync, spawnSync } from 'node:child_process';
import { mkdtempSync, readdirSync, readFileSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { fileURLToPath } from 'node:url';
import { afterAll, beforeAll, describe, expect, it } from 'vitest';
import { validateMatchResult, type Contract } from '@hockey-gm/sim-core';
import { contractValidators } from '../../../tools/check-match';

const root = fileURLToPath(new URL('../../../', import.meta.url));
const hasDotnet = spawnSync('dotnet', ['--version']).status === 0;
const v = contractValidators();

describe.skipIf(!hasDotnet)('phase 46: match core skeleton', () => {
  let out: string;
  beforeAll(() => {
    out = mkdtempSync(`${tmpdir()}/match-`);
    execFileSync('dotnet', ['run', '--project', `${root}match/harness`, '--', 'batch', `${root}match/fixtures`, '--out', out], {
      stdio: 'pipe',
      timeout: 240_000,
    });
  }, 300_000);
  afterAll(() => rmSync(out, { recursive: true, force: true }));

  it('plays every fixture into a result the server would accept', () => {
    const results = readdirSync(out).filter((f) => f.endsWith('.result.json'));
    expect(results.length).toBe(readdirSync(`${root}match/fixtures`).filter((f) => f.endsWith('.setup.json')).length);
    for (const f of results) {
      const result = JSON.parse(readFileSync(`${out}/${f}`, 'utf8')) as Contract.MatchResult;
      const setup = JSON.parse(readFileSync(`${out}/${f.replace('.result.', '.setup.')}`, 'utf8')) as Contract.MatchSetup;
      expect(v.result(result), JSON.stringify(v.result.errors)).toBe(true);
      expect(validateMatchResult(setup, result)).toEqual([]);
      expect(result.producer.name).toBe('match-core');
      expect(result.events[0].type).toBe('period-start');
      expect(result.events.at(-1)!.type).toBe('final');
    }
  });

  it('plays the same game twice from the same setup', () => {
    const again = mkdtempSync(`${tmpdir()}/match-`);
    try {
      execFileSync('dotnet', ['run', '--project', `${root}match/harness`, '--', 'batch', `${root}match/fixtures`, '--out', again], { stdio: 'pipe', timeout: 240_000 });
      for (const f of readdirSync(out).filter((x) => x.endsWith('.result.json')))
        expect(readFileSync(`${again}/${f}`, 'utf8')).toBe(readFileSync(`${out}/${f}`, 'utf8'));
    } finally {
      rmSync(again, { recursive: true, force: true });
    }
  }, 300_000);
});
