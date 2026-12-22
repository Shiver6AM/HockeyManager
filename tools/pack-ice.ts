/**
 * Pack the match's web build for the website.
 *
 *   npm run ice              pack match/unity/Builds/Web into packages/web/public/ice/build (git-ignored) to try here
 *   npm run ice -- publish   the same, and push the files to the ice-builds branch, where the website gets them
 *
 * Either way packages/web/public/ice/build.json says which files make up the build, their checksums and (published)
 * the commit they're in, so what players run is what was tested. Commit it with the change it belongs to.
 */
import { execFileSync } from 'node:child_process';
import { createHash } from 'node:crypto';
import { existsSync, mkdirSync, readdirSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { gzipSync } from 'node:zlib';

const root = join(dirname(fileURLToPath(import.meta.url)), '..');
const built = join(root, 'match/unity/Builds/Web/Build');
const out = join(root, 'packages/web/public/ice/build');
const BRANCH = 'ice-builds';
const KINDS = { loader: '.loader.js', framework: '.framework.js', data: '.data', code: '.wasm' };

const git = (args: string[], input?: string) => execFileSync('git', args, { cwd: root, input, encoding: 'utf8', maxBuffer: 1 << 26 }).trim();

if (!existsSync(built)) throw new Error('Make the web build first: HockeyGM > Build for the website, in Unity');
const version = /Version = "([\d.]+)"/.exec(readFileSync(join(root, 'match/core/CoreInfo.cs'), 'utf8'))![1];
rmSync(out, { recursive: true, force: true });
mkdirSync(out, { recursive: true });
const files = Object.fromEntries(
  Object.entries(KINDS).map(([kind, ending]) => {
    const name = readdirSync(built).find((f) => f.endsWith(ending));
    if (!name) throw new Error(`The build has no ${ending} file`);
    const packed = gzipSync(readFileSync(join(built, name)), { level: 9 });
    const sha256 = createHash('sha256').update(packed).digest('hex');
    // (Named .bin: some servers unpack a .gz on the way.)
    const file = { name: `${kind}-${sha256.slice(0, 12)}.bin`, size: packed.length, sha256 };
    writeFileSync(join(out, file.name), packed);
    console.log(`${file.name}  ${(packed.length / 1e6).toFixed(1)} MB`);
    return [kind, file];
  }),
);

let from: string | null = null;
if (process.argv.includes('publish')) {
  const repo = /github\.com[:/](.+?)(?:\.git)?$/.exec(git(['remote', 'get-url', 'origin']))![1];
  const tree = git(['mktree'], Object.values(files).map((f) => `100644 blob ${git(['hash-object', '-w', join(out, f.name)])}\t${f.name}`).join('\n') + '\n');
  // Each build is a commit of its own on a branch that has nothing else, so cloning main stays small to look at.
  const last = git(['ls-remote', 'origin', `refs/heads/${BRANCH}`]).split('\t')[0];
  if (last) git(['fetch', '--quiet', 'origin', BRANCH]);
  const commit = git(['commit-tree', tree, ...(last ? ['-p', last] : []), '-m', `Web build of match core ${version}\n\nCo-Authored-By: Claude Code <noreply@anthropic.com>`]);
  git(['push', '--quiet', 'origin', `${commit}:refs/heads/${BRANCH}`]);
  from = `https://raw.githubusercontent.com/${repo}/${commit}/`;
  console.log(`Published: ${from}`);
}
writeFileSync(join(root, 'packages/web/public/ice/build.json'), JSON.stringify({ version, from, files }, null, 2) + '\n');
