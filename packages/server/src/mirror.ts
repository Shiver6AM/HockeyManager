/**
 * A friends' league as the desktop app keeps it. The app has the same engine as the server (season/core), so instead of a page's worth
 * of data at a time it's given the league itself, builds every page from that, and asks for everything it does through the usual routes.
 *
 * The league goes over in pieces: the app says which ones it has, and gets only those that have changed. Joined in order they're the
 * league's JSON, so the app needn't know what's in them. What other managers keep to themselves isn't sent (see seenBy).
 */
import { createHash } from 'node:crypto';
import type { BoxScore, League, OffseasonState, Team } from '@hockey-gm/sim-core';
import { jobView, noteDraftClock, simJob } from './advance';
import type { Db, Queryable } from './db';
import { heldGames, myNextGame } from './play';
import { simcastSummary } from './simcast';
import { boxOf, leagueMeta, readLeague } from './state';

/** What the desktop app calls the person it belongs to, as in his solo leagues. */
const ME = 'me';

const only = <T>(o: Record<string, T> | undefined, keep: (id: string, x: T) => boolean) => o && Object.fromEntries(Object.entries(o).filter(([id, x]) => keep(id, x)));

/**
 * The league without what only other managers may know: their offers, lists, lines for the coach, scouting and private talks. A sealed offer
 * is still there without its terms, since everybody sees how many a player has.
 *
 * Players go over whole, with what scouts are there to find out. The app never shows that, but somebody who takes the app apart could read it.
 */
/** `boss`: he's the commissioner, who has to see the trades that wait for his word. */
export function seenBy(L: League, mine: string | null, boss = false): League {
  const theirs = new Set(Object.values(L.teams).filter((t) => t.controller.kind === 'human' && t.id !== mine).map((t) => t.id));
  const teams: League['teams'] = {};
  for (const [id, t] of Object.entries(L.teams)) {
    if (id === mine) teams[id] = { ...t, controller: { kind: 'human', userId: ME } };
    else if (!theirs.has(id)) teams[id] = t;
    else {
      const { watchlist, linePins, ...rest } = t;
      teams[id] = { ...rest, controller: { kind: 'human', userId: 'another' }, scouts: t.scouts?.map(({ targets, plan, ...s }) => ({ ...s, assignment: 'auto' as const })) } as Team;
    }
  }
  const seen: League = {
    ...L,
    teams,
    scouting: only(L.scouting, (id) => !theirs.has(id)),
    negotiations: only(L.negotiations, (_, n) => n.teamId === mine),
    waivers: L.waivers?.map((w) => ({ ...w, claims: w.claims.filter((c) => c === mine) })),
    trades: L.trades?.filter((t) => t.status === 'completed' || t.fromTeam === mine || t.toTeam === mine || (boss && t.status === 'awaiting-approval')),
    // (Games played out for a simcast or on the ice, before their day: only that mine is in, and its score.)
    presimmed: L.presimmed
      ?.filter((g) => {
        const game = L.schedule.find((x) => x.id === g.gameId);
        return !!g.result.played && (!game || game.home === mine || game.away === mine);
      })
      .map(({ events, ...g }) => ({ ...g, result: { ...g.result, box: null } }) as unknown as NonNullable<League['presimmed']>[number]),
  };
  if (L.fantasy) seen.fantasy = { ...L.fantasy, lists: only(L.fantasy.lists, (id) => id === mine) };
  const os = L.offseason;
  if (os) {
    const { lotteryPlan, ...draft } = os.draft;
    const sealed = (id: string, of: Record<string, { salary: number; years: number }>) =>
      id === mine ? of : Object.fromEntries(Object.keys(of).map((p) => [p, { salary: 0, years: 1 }]));
    seen.offseason = {
      ...os,
      draft,
      draftLists: only(os.draftLists, (id) => id === mine),
      bids: os.bids && Object.fromEntries(Object.entries(os.bids).map(([id, of]) => [id, sealed(id, of)])),
      sheets: only(os.sheets, (id) => id === mine),
      pendingOffers: only(os.pendingOffers, (_, o) => o.teamId === mine),
      responses: only(os.responses, (_, o) => o.teamId === mine),
    } as OffseasonState;
  }
  return seen;
}

export interface Piece {
  id: string;
  text: string;
}
const piece = (text: string): Piece => ({ id: createHash('sha1').update(text).digest('base64url').slice(0, 12), text });

/** How many of a list's or a map's entries go in a piece. The first entries stay where they are as it grows, so only its end changes. */
const PER: Record<string, number> = { teams: 1, players: 12, schedule: 80 };

function cut(key: string, value: unknown): Piece[] {
  const name = `${key === 'id' ? '' : ','}${JSON.stringify(key)}:`; // (the id comes first)
  const text = JSON.stringify(value);
  if (text.length < 6000 || typeof value !== 'object' || value === null) return [piece(name + text)];
  const list = Array.isArray(value);
  const items = list ? value.map((x) => JSON.stringify(x) ?? 'null') : Object.entries(value).filter(([, v]) => v !== undefined).map(([k, v]) => `${JSON.stringify(k)}:${JSON.stringify(v)}`);
  const per = PER[key] ?? 40;
  const out = [piece(name + (list ? '[' : '{'))];
  for (let i = 0; i < items.length; i += per) out.push(piece((i ? ',' : '') + items.slice(i, i + per).join(',')));
  out.push(piece(list ? ']' : '}'));
  return out;
}

/** What isn't different for anybody, cut up once for each version of a league. (Reads share the league, so it's the key.) */
const shared = new WeakMap<object, Piece[]>();

/** A league as pieces of JSON: joined, they're all of it. */
export function pieces(seen: League): Piece[] {
  const { id, ...rest } = seen;
  const out = [piece('{'), ...cut('id', id)];
  for (const [key, value] of Object.entries(rest)) {
    if (value === undefined) continue;
    if (typeof value !== 'object' || value === null) {
      out.push(...cut(key, value));
      continue;
    }
    let known = shared.get(value);
    if (!known) shared.set(value, (known = cut(key, value)));
    out.push(...known);
  }
  out.push(piece('}'));
  return out;
}

/** The league as this member sees it: every piece's name in order, the text of those he hasn't got, and what the league's document doesn't say. */
export async function mirror(db: Db, leagueId: string, user: { id: string }, have: ReadonlySet<string>, version?: number) {
  const L = await readLeague(db, leagueId);
  const meta = (await leagueMeta(db, leagueId))!;
  const members = await db.query<{ user_id: string; display_name: string; team_id: string | null; ready: boolean; co_commissioner: boolean }>(
    `select m.user_id, u.display_name, m.team_id, m.ready, m.co_commissioner from league_members m join users u on u.id = m.user_id
     where m.league_id = $1 order by m.joined_at`,
    [leagueId],
  );
  const me = members.find((m) => m.user_id === user.id);
  const unread = await db.query<{ n: string }>('select count(*) as n from notifications where user_id = $1 and league_id = $2 and read_at is null', [user.id, leagueId]);
  const teamId = me?.team_id ?? null;
  noteDraftClock(db, leagueId, L); // (picks a draft's clock back up after a restart)
  // Nothing has changed but, perhaps, who's in it: then that's all there is to say.
  const same = version === meta.version;
  const all = same ? [] : pieces(seenBy(L, teamId, meta.commissioner_id === user.id));
  const next = teamId ? await myNextGame(db, leagueId, L, teamId, user.id) : null;
  const job = simJob(leagueId);
  const text: Record<string, string> = {};
  for (const p of all) if (!have.has(p.id)) text[p.id] = p.text;
  return {
    pieces: same ? null : all.map((p) => p.id),
    text,
    about: {
      version: meta.version,
      now: Date.now(),
      name: meta.name,
      inviteCode: meta.invite_code,
      commissioner: meta.commissioner_id === user.id,
      canAdvance: meta.commissioner_id === user.id || !!me?.co_commissioner,
      ready: !!me?.ready,
      /** Whether being ready does anything: the league goes on by itself once everybody is. */
      early: meta.advance?.mode === 'scheduled' && !!meta.advance.advanceEarlyWhenAllReady,
      nextAdvanceAt: meta.next_advance_at ? new Date(meta.next_advance_at).getTime() : null,
      unread: Number(unread[0].n),
      members: members.map((m) => ({
        id: m.user_id,
        name: m.display_name,
        teamId: m.team_id,
        ready: m.ready,
        me: m.user_id === user.id,
        boss: m.user_id === meta.commissioner_id,
        helps: m.co_commissioner,
      })),
      /** How it moves on: by hand (null), or at set times. */
      clock: meta.advance?.mode === 'scheduled' ? meta.advance : null,
      /** A game being simcast, which everybody can watch. */
      simcast: simcastSummary(leagueId),
      /** Who's playing one of the day's games in the app now. The league waits for them. */
      playing: (await heldGames(db, leagueId)).map((g) => ({ by: g.by, mine: g.userId === user.id, gameId: g.gameId })),
      next: next && { gameId: next.gameId, state: next.state, why: next.why, rival: next.rival, online: next.online, room: next.room },
      job: job && (job.status === 'running' || Date.now() - (job.finishedAt ?? 0) < 60_000) ? jobView(job) : null,
    },
  };
}

/** Several games' box scores at once, as text: they never change, so the app keeps them. */
export async function boxes(db: Queryable, leagueId: string, season: number, games: number[]): Promise<Record<string, unknown>> {
  const rows = await db.query<{ game_id: number; box: BoxScore | string | null; box_z: Uint8Array | null }>(
    `select game_id, box, box_z from box_scores where league_id = $1 and season = $2 and game_id in (${games.map((_, i) => `$${i + 3}`).join(', ')})`,
    [leagueId, season, ...games],
  );
  return Object.fromEntries(rows.map((r) => [r.game_id, boxOf(r)]));
}
