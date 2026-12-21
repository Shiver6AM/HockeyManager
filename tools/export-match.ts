/**
 * Export MatchSetup files (what the playable game is sent) from a league, and
 * optionally the stat sim's result for each game as a MatchResult baseline.
 *
 *   npm run export-match -- [options]
 *
 *   --league <file>      a league export (League settings > Download league data; .json or gzipped)
 *   --seed <n>           or generate a new league with this seed (default 2026)
 *   --days <n>           sim this many days first, so the league has a history (default 0)
 *   --to-playoffs        sim to the start of the playoffs first
 *   --games <n>          how many of the next games to export (default 3); 0 = the rest of the regular season
 *   --results            also write the stat sim's MatchResult for each game
 *   --difficulty <d>     rookie | pro | allstar | superstar (default pro)
 *   --controlled <side>  home | away (default: none, AI against AI)
 *   --out <dir>          where to write (default match/fixtures)
 *
 * Files are named game-<id>.setup.json and game-<id>.result.json.
 * Exporting many games advances the league day by day, so each game is set up
 * with the injuries and lineups it would really have.
 */
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { gunzipSync } from 'node:zlib';
import {
  advanceDays,
  advanceToPlayoffs,
  buildMatchSetup,
  generateLeague,
  statSimResult,
  upcomingGames,
  type Difficulty,
  type League,
  type MatchSide,
} from '../packages/sim-core/src/index';

function arg(name: string): string | undefined {
  const i = process.argv.indexOf(`--${name}`);
  return i >= 0 ? process.argv[i + 1] : undefined;
}
const flag = (name: string) => process.argv.includes(`--${name}`);

export function loadLeague(path: string): League {
  const buf = readFileSync(path);
  const text = (buf[0] === 0x1f && buf[1] === 0x8b ? gunzipSync(buf) : buf).toString('utf8');
  return JSON.parse(text) as League;
}

export interface ExportOptions {
  games: number;
  results: boolean;
  difficulty?: Difficulty;
  controlledSide?: MatchSide | null;
  out: string;
}

/** Export the next `games` games (0 = the rest of the regular season). Advances the league. */
export function exportMatches(L: League, o: ExportOptions): number {
  mkdirSync(o.out, { recursive: true });
  let n = 0;
  const limit = o.games || Infinity;
  while (n < limit && (L.phase === 'regular-season' || L.phase === 'playoffs')) {
    const today = upcomingGames(L);
    for (const g of today) {
      if (n >= limit) break;
      const setup = buildMatchSetup(L, g.id, { difficulty: o.difficulty, controlledSide: o.controlledSide });
      writeFileSync(`${o.out}/game-${g.id}.setup.json`, JSON.stringify(setup, null, 2) + '\n');
      if (o.results) writeFileSync(`${o.out}/game-${g.id}.result.json`, JSON.stringify(statSimResult(L, setup), null, 2) + '\n');
      n++;
    }
    if (n >= limit) break;
    if (!o.games && L.phase !== 'regular-season') break;
    advanceDays(L, 1);
    if (!o.games && L.phase !== 'regular-season') break;
  }
  return n;
}

const isMain = process.argv[1]?.endsWith('export-match.ts');
if (isMain) {
  const file = arg('league');
  const L = file ? loadLeague(file) : generateLeague({ seed: Number(arg('seed') ?? 2026) });
  const days = Number(arg('days') ?? 0);
  if (days > 0) advanceDays(L, days);
  if (flag('to-playoffs')) advanceToPlayoffs(L);
  const out = arg('out') ?? 'match/fixtures';
  const controlled = arg('controlled');
  const n = exportMatches(L, {
    games: Number(arg('games') ?? 3),
    results: flag('results'),
    difficulty: (arg('difficulty') as Difficulty | undefined) ?? 'pro',
    controlledSide: controlled === 'home' || controlled === 'away' ? controlled : null,
    out,
  });
  console.log(`Exported ${n} game${n === 1 ? '' : 's'} from ${L.name} (season ${L.season}) to ${out}`);
}
