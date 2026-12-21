/**
 * Generate the TypeScript types for the match contract from its JSON Schema.
 *
 *   npm run contract:types            write packages/sim-core/src/contract.ts
 *   npm run contract:types -- --check fail if the file is out of date
 */
import { readFileSync, writeFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import { compile } from 'json-schema-to-typescript';

const root = fileURLToPath(new URL('..', import.meta.url));
const schemaPath = `${root}match/contract/match.schema.json`;
const outPath = `${root}packages/sim-core/src/contract.ts`;

export async function generateContractTypes(): Promise<string> {
  const schema = JSON.parse(readFileSync(schemaPath, 'utf8'));
  const ts = await compile(schema, 'MatchContract', {
    bannerComment:
      '/* Generated from match/contract/match.schema.json by `npm run contract:types`. Do not edit by hand. */',
    additionalProperties: false,
    unreachableDefinitions: true,
    format: true,
    style: { singleQuote: true, printWidth: 120 },
  });
  return ts;
}

const isMain = process.argv[1]?.endsWith('contract-types.ts');
if (isMain) {
  const ts = await generateContractTypes();
  if (process.argv.includes('--check')) {
    const current = readFileSync(outPath, 'utf8');
    if (current !== ts) {
      console.error('packages/sim-core/src/contract.ts is out of date: run npm run contract:types');
      process.exit(1);
    }
    console.log('contract.ts is up to date');
  } else {
    writeFileSync(outPath, ts);
    console.log(`Wrote ${outPath}`);
  }
}
