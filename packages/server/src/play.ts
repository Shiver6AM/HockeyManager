/**
 * Games managers play themselves in the desktop app (build plan stage 13).
 *
 * A manager opens his team's game on the next game day: the server builds the
 * MatchSetup, keeps it, and the league waits for the result (nothing sims)
 * until a deadline. The result is checked against that stored setup and kept in
 * the league the way a simcast game is, so the day's sim books it like any
 * other. A game given up, or not finished in time, is simmed as usual.
 *
 * It can be played online too (stage S15): with friends on his team, or against the other team's manager and his. Two managers have
 * both to agree to it: to playing it, by coming to the game, and to its result, which each one's copy of the game sends by itself. If
 * one of them has gone before the end, he's asked; if he says nothing, it counts at the deadline.
 *
 * The app signs in with a one-time code shown on the website.
 */
import { createHash, randomInt } from 'node:crypto';
import {
  bookPlayedGame,
  buildMatchSetup,
  DIFFICULTIES,
  INJURY_DAYS,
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

export const versionOk = (v: string): boolean => atLeast(v, MIN_MATCH_VERSION);

function atLeast(v: string, least: string): boolean {
  const parse = (s: string) => /^(\d+)\.(\d+)\.(\d+)$/.exec(s)?.slice(1).map(Number);
  const [a, b] = [parse(v), parse(least)!];
  if (!a) return false;
  for (let i = 0; i < 3; i++) if (a[i] !== b[i]) return a[i] > b[i];
  return true;
}
/** The first match core that knows what a chosen look is. An older one (the website's) won't open a game with anything in it that it doesn't know. */
const KNOWS_LOOKS = '0.27.0';

/** The game as this version of the match can read it. */
export function setupFor(setup: Contract.MatchSetup, version: string): Contract.MatchSetup {
  if (atLeast(version, KNOWS_LOOKS)) return setup;
  const plain = (t: Contract.MatchSetup['home']) => ({ ...t, players: t.players.map(({ look: _, ...p }) => p) });
  return { ...setup, home: plain(setup.home), away: plain(setup.away) };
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
  /** The other team's manager, when he plays it too. */
  rival: string | null;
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
  room: string | null;
  rival_id: string | null;
  rival_name: string | null;
  begun: boolean;
  result_by: string | null;
}

/** (Without the setup and the result, which are the only big columns.) */
const SELECT = `select p.season, p.day, p.game_id, p.user_id, u.display_name, p.team_id, p.side, p.difficulty, p.status, p.deadline, p.starts,
  p.deadline <= now() as late, p.room, p.rival_id, v.display_name as rival_name, p.begun, p.result_by
  from played_games p join users u on u.id = p.user_id left join users v on v.id = p.rival_id`;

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
  rival: r.rival_name,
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
  const both = !!row && (mine || row.rival_id === userId);
  const state =
    row?.status === 'done'
      ? 'played'
      : row?.status === 'released'
        ? 'given-up'
        : row && !row.late
          ? row.result_by && both
            ? row.result_by === userId
              ? 'waiting'
              : 'agree'
            : mine
              ? 'playing'
              : both
                ? 'invited'
                : 'taken'
          : n.why
            ? 'no'
            : row
              ? 'late'
              : 'ready';
  const controller = L.teams[n.side === 'home' ? n.game.away : n.game.home].controller;
  const rival = controller.kind === 'human' ? (await db.query<{ display_name: string }>('select display_name from users where id = $1', [controller.userId]))[0]?.display_name : undefined;
  const theirs = mine ? row?.rival_name : row?.display_name;
  const score = state === 'agree' ? await db.query<{ result: Uint8Array | null }>('select result from played_games where league_id = $1 and season = $2 and game_id = $3', [leagueId, L.season, n.game.id]) : [];
  // It could be played online, against that manager if there is one.
  const online = !row && nextPlayable(L, teamId, true)?.why === null;
  const ended = score[0]?.result ? (JSON.parse(unpack(score[0].result)) as Contract.MatchResult) : null;
  return {
    gameId: n.game.id,
    opponent: teamInfo(L.teams[n.side === 'home' ? n.game.away : n.game.home]),
    side: n.side,
    day: n.game.day,
    inDays: n.inDays,
    playoff: !!n.game.seriesId,
    gameNumber: n.game.gameNumber ?? null,
    /**
     * 'invited': the other manager wants to play it against you, online. 'agree': it has been played and he has sent the result, 'waiting': you
     * have.
     */
    state: state as 'played' | 'given-up' | 'playing' | 'taken' | 'invited' | 'agree' | 'waiting' | 'late' | 'no' | 'ready',
    /** The other team's manager, if it has one. */
    rival: rival ?? null,
    online,
    /** Where it's being played online. */
    room: both && row?.status === 'open' && !row.late ? row.room || null : null,
    why:
      state === 'played'
        ? 'Played. It counts when the league sims this day.'
        : state === 'given-up'
          ? 'Given to the sim'
          : state === 'taken'
            ? `${row!.display_name} is playing this one`
            : state === 'invited'
              ? `${theirs} wants to play this one against you, online`
            : state === 'waiting'
              ? `Played. ${theirs} has to agree to the result, or it counts at the deadline`
            : state === 'agree'
              ? `Played. ${theirs}'s result is ${n.side === 'home' ? `${ended?.homeScore}-${ended?.awayScore}` : `${ended?.awayScore}-${ended?.homeScore}`}${(n.side === 'home') === ((ended?.homeScore ?? 0) > (ended?.awayScore ?? 0)) ? ' for you' : ' for them'}`
            : state === 'late'
              ? 'Time ran out, so the sim plays this one unless you still have a result to send'
              : n.why && online
                ? `${rival} has the other team. Open the league in the game to play it against them, or the sim plays it`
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
  /** Online: how many play for his team and for the other, and the position each one keeps. He's the first of them. */
  people?: { side: 'home' | 'away'; position?: 'LW' | 'C' | 'RW' | 'LD' | 'RD' }[];
}

/** The game as it's played by these people. */
function withPeople(setup: Contract.MatchSetup, side: 'home' | 'away', by: string, people: OpenRequest['people']): Contract.MatchSetup {
  const { people: _, ...rest } = setup;
  if (!people) return { ...rest, controlledSide: side };
  const alone = people.every((p) => p.side === side);
  return { ...rest, controlledSide: alone ? side : null, people: people.map((p, i) => ({ side: p.side, name: i === 0 ? by : '', ...(p.position ? { position: p.position } : {}) })) };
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
    // (Online its room is opened next. Until then it has an empty name, which says it can still be called off.)
    const room = o.people ? '' : null;
    const against = !!o.people?.some((p) => p.side !== o.people![0].side);
    const n = nextPlayable(L, o.teamId, against);
    const other = n && L.teams[n.side === 'home' ? n.game.away : n.game.home].controller;
    const rival = against && other?.kind === 'human' ? other.userId : null;
    if (o.people && (o.people.length < 2 || o.people[0].side !== n?.side)) throw new PlayError('Those people cannot play this game');
    if (against && !rival) throw new PlayError('Nobody manages the other team, so there is nobody to play against');
    if (row?.status === 'released') throw new PlayError('This game was given to the sim');
    if (row?.status === 'done') throw new PlayError('This game has already been played');
    if (row?.result_by) throw new PlayError('This game has been played, and waits for the other manager to agree to the result');
    // (Not if they're already at it, or he'd have two games of the same one.)
    if (row && row.user_id !== o.userId) throw new PlayError(row.rival_id === o.userId ? `${row.display_name} has started this one already: join it instead` : `${row.display_name} has this game`);
    if (row?.late) throw new PlayError('Time ran out for this game. The sim plays it.');
    if (row) {
      if (row.rival_id && !rival && n?.why) throw new PlayError(n.why);
      const again = await q.query<{ setup: Uint8Array }>(
        `update played_games set starts = starts + (case when begun or room is null then 1 else 0 end), begun = false, room = $5, rival_id = $4
         where league_id = $1 and season = $2 and game_id = $3 returning setup`,
        [o.leagueId, L.season, o.gameId, rival, room],
      );
      const kept = JSON.parse(unpack(again[0].setup)) as Contract.MatchSetup;
      const setup = withPeople(kept, row.side, row.display_name, o.people);
      if (JSON.stringify(setup) !== JSON.stringify(kept)) {
        await q.query('update played_games set setup = $4 where league_id = $1 and season = $2 and game_id = $3', [o.leagueId, L.season, o.gameId, await pack(JSON.stringify(setup))]);
      }
      return { setup, deadline: new Date(row.deadline) };
    }
    if (!n || n.game.id !== o.gameId) throw new PlayError("That isn't your team's next game");
    if (n.why) throw new PlayError(n.why);
    const rules = playableRules(L);
    if (DIFFICULTIES.indexOf(o.difficulty) < DIFFICULTIES.indexOf(rules.minDifficulty)) throw new PlayError('The commissioner asks for a harder level than that');
    if (o.minutes < rules.minMinutes) throw new PlayError(`The commissioner asks for periods of ${rules.minMinutes} minutes or more`);
    // (On a copy: getting the teams ready changes the league, and the day's sim will do that itself.)
    const by = (await q.query<{ display_name: string }>('select display_name from users where id = $1', [o.userId]))[0].display_name;
    const setup = withPeople(buildMatchSetup(structuredClone(L), o.gameId, { difficulty: o.difficulty, controlledSide: n.side, periodMinutes: o.minutes }), n.side, by, o.people);
    // What managers aren't shown stays here: the match doesn't use it, and this goes to someone's computer.
    for (const p of [...setup.home.players, ...setup.away.players]) p.hidden = { consistency: 0.5, injuryProneness: 0.3 };
    const made = await q.query<{ deadline: Date }>(
      `insert into played_games (league_id, season, game_id, day, user_id, team_id, side, difficulty, status, deadline, setup, rival_id, room)
       values ($1, $2, $3, $4, $5, $6, $7, $8, 'open', now() + make_interval(mins => $9), $10, $11, $12) returning deadline`,
      [o.leagueId, L.season, o.gameId, L.day, o.userId, o.teamId, n.side, o.difficulty, Math.round(rules.hours * 60), await pack(JSON.stringify(setup)), rival, room],
    );
    return { setup, deadline: new Date(made[0].deadline) };
  });
}

/**
 * Give a game to the sim. It can't be opened again, so a game going badly can't be started over this way. An online game whose puck was
 * never dropped is only called off, by either manager: it's there to be played as it was before.
 */
export async function releaseGame(db: Queryable, leagueId: string, gameId: number, by: { userId: string; commissioner: boolean; unstarted?: boolean }): Promise<boolean> {
  const off = await db.query(
    `delete from played_games where league_id = $1 and game_id = $2 and status = 'open' and room is not null and not begun and starts = 1 and result is null
     and (user_id = $3 or rival_id = $3) returning game_id`,
    [leagueId, gameId, by.userId],
  );
  if (off.length > 0 || by.unstarted) return true;
  const rows = await db.query(
    `update played_games set status = 'released', setup = null, result = null, finished_at = now()
     where league_id = $1 and game_id = $2 and status = 'open' and (user_id = $3 or rival_id = $3 or $4) returning game_id`,
    [leagueId, gameId, by.userId, by.commissioner],
  );
  return rows.length > 0;
}

/** The game he has open is about to be played online: who has a place in it, and whose the first one on the other side is. */
export async function onlineGame(db: Queryable, leagueId: string, gameId: number, userId: string) {
  const [row] = await db.query<PlayRow>(`${SELECT} where p.league_id = $1 and p.game_id = $2 and p.user_id = $3 and p.status = 'open' and p.deadline > now()`, [leagueId, gameId, userId]);
  if (!row) throw new PlayError("You aren't playing that game");
  const [league] = await db.query<{ name: string }>('select name from leagues where id = $1', [leagueId]);
  return { league: league.name, side: row.side, rival: row.rival_id && row.rival_name ? { id: row.rival_id, name: row.rival_name } : null };
}

export async function setRoom(db: Queryable, leagueId: string, gameId: number, userId: string, room: string): Promise<void> {
  await db.query(`update played_games set room = $4 where league_id = $1 and game_id = $2 and user_id = $3 and status = 'open'`, [leagueId, gameId, userId, room]);
}

/** The puck has been dropped: from here it can't be called off, only given to the sim. */
export async function beginGame(db: Queryable, leagueId: string, gameId: number, userId: string): Promise<void> {
  await db.query(`update played_games set begun = true where league_id = $1 and game_id = $2 and user_id = $3 and status = 'open'`, [leagueId, gameId, userId]);
}

/** More than this many hurt on one side isn't a game of hockey. */
const MOST_HURT = 6;

/** Is everybody who was hurt out for as long as an injury like that takes? (Who they play for is checked with the rest of the box score.) */
function injuryProblems(setup: Contract.MatchSetup, r: Contract.MatchResult): string[] {
  const length = setup.rules.sliders.injuryLength;
  const days = (d: number) => Math.max(1, Math.round(d * length));
  const all = r.box.injuries;
  const fits = all.every((i) => i.days >= days(INJURY_DAYS[i.severity][0]) && i.days <= days(INJURY_DAYS[i.severity][1]));
  const once = new Set(all.map((i) => i.playerId)).size === all.length;
  const few = [setup.home.id, setup.away.id].every((t) => all.filter((i) => i.teamId === t).length <= MOST_HURT);
  return fits && once && few ? [] : ["the injuries can't be right"];
}

/** What two computers have to agree on. */
const told = (r: Contract.MatchResult) => JSON.stringify([r.matchId, r.seed, r.homeScore, r.awayScore, r.overtime, r.shootout, r.box]);

/**
 * Record a result in the league (inside its save). A result that comes after the
 * deadline still counts if the league hasn't simmed the day: the deadline is
 * there so the league isn't kept waiting, and it wasn't.
 */
export async function recordResult(q: Queryable, L: League, leagueId: string, userId: string, r: Contract.MatchResult, gameId: number): Promise<'recorded' | 'already' | 'waiting'> {
  const row = await rowToEnd(q, L, leagueId, userId, gameId);
  if (!row) throw new PlayError('You never opened this game');
  if (row.status === 'done') return 'already'; // (the app didn't hear the first answer)
  if (row.status !== 'open' || !row.setup) throw new PlayError('This game was given to the sim');
  if (row.day !== L.day) throw new PlayError('The league has already simmed this day');
  if (r.producer.name !== 'match-core' || !versionOk(r.producer.version)) throw new PlayError(UPDATE_MESSAGE);
  const setup = JSON.parse(unpack(row.setup)) as Contract.MatchSetup;
  const problems = validateMatchResult(setup, r);
  problems.push(...injuryProblems(setup, r));
  for (const id of [...r.box.rosters.home, ...r.box.rosters.away]) if (!L.players[id]) problems.push(`${id} is no longer in the league`);
  if (problems.length) throw new PlayError(`This result can't be used: ${problems.slice(0, 3).join('; ')}`);
  if (row.rival_id) {
    if (!row.result) {
      await q.query('update played_games set result = $4, result_by = $5 where league_id = $1 and season = $2 and game_id = $3', [leagueId, L.season, gameId, await pack(JSON.stringify(r)), userId]);
      return 'waiting';
    }
    if (row.result_by === userId) return 'waiting';
    if (told(JSON.parse(unpack(row.result)) as Contract.MatchResult) !== told(r)) throw new PlayError("It isn't the result the other manager sent. Agree to theirs, or give the game to the sim");
  }
  await book(q, L, leagueId, gameId, r, row);
  return 'recorded';
}

interface EndRow {
  status: string;
  day: number;
  setup: Uint8Array | null;
  rival_id: string | null;
  result: Uint8Array | null;
  result_by: string | null;
  display_name: string;
  rival_name: string | null;
}

const rowToEnd = async (q: Queryable, L: League, leagueId: string, userId: string | null, gameId: number) =>
  (
    await q.query<EndRow>(
      `select p.status, p.day, p.setup, p.rival_id, p.result, p.result_by, u.display_name, (select v.display_name from users v where v.id = p.rival_id) as rival_name
       from played_games p join users u on u.id = p.user_id
       where p.league_id = $1 and p.season = $2 and p.game_id = $3 and ($4::text is null or p.user_id = $4 or p.rival_id = $4) for update of p`,
      [leagueId, L.season, gameId, userId],
    )
  )[0];

async function book(q: Queryable, L: League, leagueId: string, gameId: number, r: Contract.MatchResult, row: EndRow) {
  bookPlayedGame(L, gameId, r, row.rival_name ? `${row.display_name} and ${row.rival_name}` : row.display_name);
  await q.query(`update played_games set status = 'done', setup = null, result = null, finished_at = now() where league_id = $1 and season = $2 and game_id = $3`, [
    leagueId,
    L.season,
    gameId,
  ]);
}

/** The other manager's answer to a result that was sent (inside the league's save): it counts, or the sim plays the game. */
export async function answerResult(q: Queryable, L: League, leagueId: string, userId: string, gameId: number, agreed: boolean): Promise<void> {
  const row = await rowToEnd(q, L, leagueId, userId, gameId);
  if (row?.status === 'done') return;
  if (!row || row.status !== 'open' || !row.result || row.result_by === userId) throw new PlayError('There is no result for you to agree to');
  if (row.day !== L.day) throw new PlayError('The league has already simmed this day');
  if (agreed) await book(q, L, leagueId, gameId, JSON.parse(unpack(row.result)) as Contract.MatchResult, row);
  else await q.query(`update played_games set status = 'released', setup = null, result = null, finished_at = now() where league_id = $1 and season = $2 and game_id = $3`, [leagueId, L.season, gameId]);
}

/** Results nobody has answered by their deadline: silence is agreement, or whoever lost would only have to say nothing. */
export async function unansweredGames(db: Queryable, leagueId: string): Promise<number[]> {
  return (await db.query<{ game_id: number }>(`select game_id from played_games where league_id = $1 and status = 'open' and result is not null and deadline <= now()`, [leagueId])).map((r) => r.game_id);
}

export async function bookUnanswered(q: Queryable, L: League, leagueId: string, games: number[]): Promise<void> {
  for (const g of games) {
    const row = await rowToEnd(q, L, leagueId, null, g);
    if (row?.status === 'open' && row.result && row.day === L.day) await book(q, L, leagueId, g, JSON.parse(unpack(row.result)) as Contract.MatchResult, row);
  }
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
