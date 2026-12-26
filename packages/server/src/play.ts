/**
 * Games managers play themselves in the desktop app (build plan stage 13).
 *
 * A manager opens his team's game on the next game day: the server builds the
 * MatchSetup, keeps it, and the league waits for the result (nothing sims)
 * until a deadline. The result is checked against that stored setup and kept in
 * the league the way a simcast game is, so the day's sim books it like any
 * other. A game given up, or not finished in time, is simmed as usual.
 *
 * The app signs in with a one-time code shown on the website.
 */
import { createHash, randomInt } from 'node:crypto';
import {
  bookPlayedGame,
  buildMatchSetup,
  DIFFICULTIES,
  nextPlayable,
  playableRules,
  validateMatchResult,
  type Contract,
  type Difficulty,
  type League,
} from '@hockey-gm/sim-core';
import { z } from 'zod';
import { pack, unpack } from './codec';
import type { Db, Queryable } from './db';
import { readLeague } from './state';
import { teamInfo } from './views';

/** The oldest match core whose results count. Raise it when a version's games shouldn't. */
export const MIN_MATCH_VERSION = '0.14.0';

export function versionOk(v: string): boolean {
  const parse = (s: string) => /^(\d+)\.(\d+)\.(\d+)$/.exec(s)?.slice(1).map(Number);
  const [a, b] = [parse(v), parse(MIN_MATCH_VERSION)!];
  if (!a) return false;
  for (let i = 0; i < 3; i++) if (a[i] !== b[i]) return a[i] > b[i];
  return true;
}
export const UPDATE_MESSAGE = `Your copy of the game is too old for league games (they need version ${MIN_MATCH_VERSION} or later).`;

// ---------------------------------------------------------------- signing the app in

const CODE_MINUTES = 10;
/** No letters or digits that look alike. Eight of them: about 850 billion codes, each good for ten minutes and one use. */
const LETTERS = 'ABCDEFGHJKMNPQRSTUVWXYZ23456789';
const hashOf = (code: string) => createHash('sha256').update(code).digest('hex');
const tidy = (code: string) => code.toUpperCase().replace(/[^A-Z0-9]/g, '');

export async function createLinkCode(db: Queryable, userId: string): Promise<{ code: string; minutes: number }> {
  const code = Array.from({ length: 8 }, () => LETTERS[randomInt(LETTERS.length)]).join('');
  // (One at a time per person, and the old ones go.)
  await db.query('delete from link_codes where user_id = $1 or expires_at < now()', [userId]);
  await db.query(`insert into link_codes (code_hash, user_id, expires_at) values ($1, $2, now() + interval '${CODE_MINUTES} minutes')`, [hashOf(code), userId]);
  return { code: `${code.slice(0, 4)}-${code.slice(4)}`, minutes: CODE_MINUTES };
}

/** Whose code this is; it works once. */
export async function redeemLinkCode(db: Queryable, code: string): Promise<string | null> {
  const rows = await db.query<{ user_id: string; live: boolean }>('delete from link_codes where code_hash = $1 returning user_id, expires_at > now() as live', [
    hashOf(tidy(code)),
  ]);
  return rows[0]?.live ? rows[0].user_id : null;
}

// ---------------------------------------------------------------- games being played

export interface HeldGame {
  season: number;
  day: number;
  gameId: number;
  userId: string;
  by: string;
  teamId: string;
  side: 'home' | 'away';
  difficulty: Difficulty;
  deadline: Date;
  /** Times the app has asked for it: more than one means he started over. */
  starts: number;
}

interface PlayRow {
  season: number;
  day: number;
  game_id: number;
  user_id: string;
  display_name: string;
  team_id: string;
  side: 'home' | 'away';
  difficulty: Difficulty;
  status: 'open' | 'done' | 'released';
  deadline: Date;
  starts: number;
  late: boolean;
}

/** (Without the setup, which is the only big column.) */
const SELECT = `select p.season, p.day, p.game_id, p.user_id, u.display_name, p.team_id, p.side, p.difficulty, p.status, p.deadline, p.starts,
  p.deadline <= now() as late from played_games p join users u on u.id = p.user_id`;

const held = (r: PlayRow): HeldGame => ({
  season: r.season,
  day: r.day,
  gameId: r.game_id,
  userId: r.user_id,
  by: r.display_name,
  teamId: r.team_id,
  side: r.side,
  difficulty: r.difficulty,
  deadline: new Date(r.deadline),
  starts: r.starts,
});

/** The league's games being played right now: it waits for these. */
export async function heldGames(db: Queryable, leagueId: string): Promise<HeldGame[]> {
  const rows = await db.query<PlayRow>(`${SELECT} where p.league_id = $1 and p.status = 'open' and p.deadline > now() order by p.deadline`, [leagueId]);
  return rows.map(held);
}

/** The league can't sim yet: someone is playing one of the day's games. */
export class GameHeldError extends Error {
  constructor(
    games: HeldGame[],
    /** By when every game is in, or given up on. */
    public readonly until = new Date(Math.max(...games.map((g) => g.deadline.getTime()))),
  ) {
    const who = [...new Set(games.map((g) => g.by))].join(' and ');
    super(`${who} ${games.length > 1 ? 'are' : 'is'} playing a game from this day. The league can sim once it's in, or the commissioner can sim it instead.`);
  }
}

export async function throwIfHeld(db: Queryable, leagueId: string): Promise<void> {
  const games = await heldGames(db, leagueId);
  if (games.length) throw new GameHeldError(games);
}

const oneGame = async (db: Queryable, leagueId: string, season: number, gameId: number) =>
  (await db.query<PlayRow>(`${SELECT} where p.league_id = $1 and p.season = $2 and p.game_id = $3`, [leagueId, season, gameId]))[0];

/** The team's next game as its manager sees it: when it is, and what he can do about it. */
export async function myNextGame(db: Queryable, leagueId: string, L: League, teamId: string, userId: string) {
  const n = nextPlayable(L, teamId);
  if (!n) return null;
  const row = n.inDays === 0 ? await oneGame(db, leagueId, L.season, n.game.id) : undefined;
  const mine = row?.user_id === userId;
  const state = row?.status === 'done' ? 'played' : row?.status === 'released' ? 'given-up' : row && !row.late ? (mine ? 'playing' : 'taken') : n.why ? 'no' : row ? 'late' : 'ready';
  return {
    gameId: n.game.id,
    opponent: teamInfo(L.teams[n.side === 'home' ? n.game.away : n.game.home]),
    side: n.side,
    day: n.game.day,
    inDays: n.inDays,
    playoff: !!n.game.seriesId,
    gameNumber: n.game.gameNumber ?? null,
    state: state as 'played' | 'given-up' | 'playing' | 'taken' | 'late' | 'no' | 'ready',
    why:
      state === 'played'
        ? 'Played. It counts when the league sims this day.'
        : state === 'given-up'
          ? 'Given to the sim'
          : state === 'taken'
            ? `${row!.display_name} is playing this one`
            : state === 'late'
              ? 'Time ran out, so the sim plays this one unless you still have a result to send'
              : n.why,
    deadline: row?.status === 'open' ? new Date(row.deadline) : null,
    difficulty: row?.difficulty ?? null,
    starts: row?.starts ?? 0,
  };
}

export class PlayError extends Error {}

export interface OpenRequest {
  leagueId: string;
  gameId: number;
  teamId: string;
  userId: string;
  difficulty: Difficulty;
  minutes: number;
}

/**
 * Open a game to play: from here the league waits for it. Opening it again before
 * the deadline gives the same setup back, for an app that was closed part way.
 */
export async function openGame(db: Db, o: OpenRequest, busy: () => boolean) {
  return db.tx(async (q) => {
    // The league's row lock keeps this and the start of a sim apart.
    await q.query('select 1 from leagues where id = $1 for update', [o.leagueId]);
    if (busy()) throw new PlayError('The league is simming right now. Try again when it finishes.');
    const L = await readLeague(q, o.leagueId);
    // (Setups of games that were never finished, from days gone by.)
    await q.query(`update played_games set status = 'released', setup = null where league_id = $1 and status = 'open' and (season <> $2 or day < $3)`, [
      o.leagueId,
      L.season,
      L.day,
    ]);
    const row = await oneGame(q, o.leagueId, L.season, o.gameId);
    if (row?.status === 'released') throw new PlayError('This game was given to the sim');
    if (row?.status === 'done') throw new PlayError('This game has already been played');
    if (row && row.user_id !== o.userId) throw new PlayError(`${row.display_name} has this game`);
    if (row?.late) throw new PlayError('Time ran out for this game. The sim plays it.');
    if (row) {
      const again = await q.query<{ setup: Uint8Array }>(
        'update played_games set starts = starts + 1 where league_id = $1 and season = $2 and game_id = $3 returning setup',
        [o.leagueId, L.season, o.gameId],
      );
      return { setup: JSON.parse(unpack(again[0].setup)) as Contract.MatchSetup, deadline: new Date(row.deadline) };
    }
    const n = nextPlayable(L, o.teamId);
    if (!n || n.game.id !== o.gameId) throw new PlayError("That isn't your team's next game");
    if (n.why) throw new PlayError(n.why);
    const rules = playableRules(L);
    if (DIFFICULTIES.indexOf(o.difficulty) < DIFFICULTIES.indexOf(rules.minDifficulty)) throw new PlayError('The commissioner asks for a harder level than that');
    if (o.minutes < rules.minMinutes) throw new PlayError(`The commissioner asks for periods of ${rules.minMinutes} minutes or more`);
    // (On a copy: getting the teams ready changes the league, and the day's sim will do that itself.)
    const setup = buildMatchSetup(structuredClone(L), o.gameId, { difficulty: o.difficulty, controlledSide: n.side, periodMinutes: o.minutes });
    // What managers aren't shown stays here: the match doesn't use it, and this goes to someone's computer.
    for (const p of [...setup.home.players, ...setup.away.players]) p.hidden = { consistency: 0.5, injuryProneness: 0.5 };
    const made = await q.query<{ deadline: Date }>(
      `insert into played_games (league_id, season, game_id, day, user_id, team_id, side, difficulty, status, deadline, setup)
       values ($1, $2, $3, $4, $5, $6, $7, $8, 'open', now() + make_interval(mins => $9), $10) returning deadline`,
      [o.leagueId, L.season, o.gameId, L.day, o.userId, o.teamId, n.side, o.difficulty, Math.round(rules.hours * 60), await pack(JSON.stringify(setup))],
    );
    return { setup, deadline: new Date(made[0].deadline) };
  });
}

/** Give a game to the sim. It can't be opened again, so a game going badly can't be started over this way. */
export async function releaseGame(db: Queryable, leagueId: string, gameId: number, by: { userId: string; commissioner: boolean }): Promise<boolean> {
  const rows = await db.query(
    `update played_games set status = 'released', setup = null, finished_at = now()
     where league_id = $1 and game_id = $2 and status = 'open' and (user_id = $3 or $4) returning game_id`,
    [leagueId, gameId, by.userId, by.commissioner],
  );
  return rows.length > 0;
}

/**
 * Record a result in the league (inside its save). A result that comes after the
 * deadline still counts if the league hasn't simmed the day: the deadline is
 * there so the league isn't kept waiting, and it wasn't.
 */
export async function recordResult(q: Queryable, L: League, leagueId: string, userId: string, by: string, r: Contract.MatchResult, gameId: number): Promise<'recorded' | 'already'> {
  const rows = await q.query<{ status: string; day: number; setup: Uint8Array | null }>(
    'select status, day, setup from played_games where league_id = $1 and season = $2 and game_id = $3 and user_id = $4 for update',
    [leagueId, L.season, gameId, userId],
  );
  const row = rows[0];
  if (!row) throw new PlayError('You never opened this game');
  if (row.status === 'done') return 'already'; // (the app didn't hear the first answer)
  if (row.status !== 'open' || !row.setup) throw new PlayError('This game was given to the sim');
  if (row.day !== L.day) throw new PlayError('The league has already simmed this day');
  if (r.producer.name !== 'match-core' || !versionOk(r.producer.version)) throw new PlayError(UPDATE_MESSAGE);
  const setup = JSON.parse(unpack(row.setup)) as Contract.MatchSetup;
  const problems = validateMatchResult(setup, r);
  if (r.box.injuries.length) problems.push('there are no injuries in played games yet');
  for (const id of [...r.box.rosters.home, ...r.box.rosters.away]) if (!L.players[id]) problems.push(`${id} is no longer in the league`);
  if (problems.length) throw new PlayError(`This result can't be used: ${problems.slice(0, 3).join('; ')}`);
  bookPlayedGame(L, gameId, r, by);
  await q.query(`update played_games set status = 'done', setup = null, finished_at = now() where league_id = $1 and season = $2 and game_id = $3`, [
    leagueId,
    L.season,
    gameId,
  ]);
  return 'recorded';
}

// ---------------------------------------------------------------- the result's shape

const n = z.number().int().min(0).max(100_000);
const secs = z.number().min(0).max(100_000);
const id = z.string().min(1).max(64);
const text = z.string().max(200);
const side = z.enum(['home', 'away']);
const strength = z.enum(['EV', 'PP', 'SH', 'EN']);
const period = z.number().int().min(1).max(100);
const teamLine = z
  .object({ goals: n, shots: n, attempts: n, hits: n, blocks: n, pim: n, ppGoals: n, ppOpps: n, fow: n, periodGoals: z.array(n).max(10) })
  .strict();
const skaterLine = z
  .object({ g: n, a: n, pm: z.number().int().min(-100).max(100), pim: n, sog: n, att: n, ppg: n, ppa: n, shg: n, hits: n, blk: n, fow: n, fol: n, toi: secs })
  .strict();
const goalieLine = z.object({ sa: n, ga: n, toi: secs, decision: z.enum(['W', 'L', 'OTL']).nullable() }).strict();
const roster = z.array(id).max(40);

/** The contract's MatchResult (match/contract/match.schema.json), with sizes no real game reaches. */
export const matchResultSchema = z
  .object({
    kind: z.literal('MatchResult'),
    schemaVersion: z.literal(1),
    matchId: z.string().min(1).max(200),
    seed: z.number().int().min(0).max(0xffffffff),
    producer: z.object({ name: z.enum(['match-core', 'stat-sim']), version: z.string().max(40), inputHash: z.string().max(200).optional() }).strict(),
    difficulty: z.enum(['rookie', 'pro', 'allstar', 'superstar']),
    controlledSide: side.nullable(),
    people: z.array(z.object({ side, name: text, position: z.enum(['LW', 'C', 'RW', 'LD', 'RD']).optional() }).strict()).max(10).optional(),
    homeScore: n,
    awayScore: n,
    overtime: z.boolean(),
    shootout: z.boolean(),
    box: z
      .object({
        home: teamLine,
        away: teamLine,
        overtime: z.boolean(),
        shootout: z.boolean(),
        goals: z.array(z.object({ period, time: secs, teamId: id, scorer: id, assists: z.array(id).max(2), strength }).strict()).max(200),
        penalties: z.array(z.object({ period, time: secs, teamId: id, playerId: id, minutes: n, infraction: text }).strict()).max(300),
        injuries: z
          .array(
            z
              .object({
                period,
                time: secs,
                teamId: id,
                playerId: id,
                type: text,
                severity: z.enum(['day-to-day', 'short-term', 'medium-term', 'long-term', 'season-ending']),
                days: n,
              })
              .strict(),
          )
          .max(40),
        rosters: z.object({ home: roster, away: roster }).strict(),
        skaters: z.record(id, skaterLine),
        goalies: z.record(id, goalieLine),
        gwg: id.nullable(),
        stars: z.array(id).max(3),
      })
      .strict(),
    events: z
      .array(
        z
          .object({
            t: secs,
            period,
            clock: secs,
            type: z.enum([
              'period-start', 'period-end', 'faceoff', 'shot', 'miss', 'block', 'goal', 'penalty', 'penalty-over', 'fight', 'hit',
              'injury', 'goalie-pulled', 'goalie-back', 'goalie-change', 'shootout', 'final',
            ]),
            side: side.nullable(),
            player: id.optional(),
            other: id.optional(),
            assists: z.array(id).max(2).optional(),
            strength: strength.optional(),
            rebound: z.boolean().optional(),
            x: z.number().min(-200).max(200).optional(),
            y: z.number().min(-200).max(200).optional(),
            text: text.optional(),
            homeScore: n,
            awayScore: n,
            homeShots: n,
            awayShots: n,
            box: z.object({ home: z.array(z.number()).max(10), away: z.array(z.number()).max(10) }).strict().optional(),
            pulled: side.optional(),
          })
          .strict(),
      )
      .max(2_000),
  })
  .strict();
