/**
 * Phase 48: games played in the desktop app (build plan stage 13). A manager signs the app in with a code, opens his
 * team's game, and sends the result back; the league waits for it, checks it, and books it like a simmed game.
 */
import { readFileSync } from 'node:fs';
import { afterAll, beforeAll, describe, expect, it } from 'vitest';
import { buildMatchSetup, nextPlayable, standings, statSimResult, type Contract, type League } from '@hockey-gm/sim-core';
import { contractValidators } from '../../../tools/check-match';
import { advanceLeague, Scheduler, startAdvance } from '../src/advance';
import { appRouter, buildApp } from '../src/app';
import { userFromToken } from '../src/auth';
import { createDb, type Db } from '../src/db';
import { MIN_MATCH_VERSION, matchResultSchema, versionOk } from '../src/play';
import { readLeague } from '../src/state';

let db: Db;
let scheduler: Scheduler;
async function caller(token: string | null = null) {
  return appRouter.createCaller({ db, scheduler, user: await userFromToken(db, token ?? undefined), sessionToken: token, setSession: () => {} });
}
const version = MIN_MATCH_VERSION;

/** A believable result for a setup: the stat sim's, signed by the match core. */
function resultFor(L: League, setup: Contract.MatchSetup): Contract.MatchResult {
  const copy = structuredClone(L);
  buildMatchSetup(copy, setup.game.id);
  const r = structuredClone(statSimResult(copy, setup));
  r.producer = { name: 'match-core', version };
  r.box.injuries = [];
  return r;
}

describe('phase 48: playing league games', () => {
  let me: string;
  let friend: string;
  let leagueId: string;
  const league = () => readLeague(db, leagueId);
  const day = async (token = me) => (await caller(token)).sim.advance({ leagueId, target: { days: 1 } });
  /** Sim to a day when this team plays an AI team. */
  const toMyGame = async (teamId = 'HAL') => {
    for (let i = 0; i < 20; i++) {
      const n = nextPlayable(await league(), teamId);
      if (n && !n.why) return n.game;
      await day();
    }
    throw new Error('no game to play');
  };

  beforeAll(async () => {
    db = await createDb('memory://');
    scheduler = new Scheduler(db);
    const c = await caller();
    me = (await c.auth.register({ username: 'player48', password: 'correct-horse', displayName: 'Pat' })).token;
    friend = (await c.auth.register({ username: 'friend48', password: 'correct-horse', displayName: 'Sam' })).token;
    ({ id: leagueId } = await (await caller(me)).leagues.create({ name: 'Players', start: 'season' }));
    await (await caller(me)).leagues.claimTeam({ leagueId, teamId: 'HAL' });
    const { inviteCode } = await (await caller(me)).leagues.overview({ leagueId });
    await (await caller(friend)).leagues.join({ inviteCode });
    await (await caller(friend)).leagues.claimTeam({ leagueId, teamId: 'MON' });
  }, 180_000);
  afterAll(async () => {
    scheduler.stop();
    await db.close();
  });

  it('signs the app in with a code that works once', async () => {
    const { code } = await (await caller(me)).play.code();
    expect(code).toMatch(/^[A-Z2-9]{4}-[A-Z2-9]{4}$/);
    const stored = await db.query('select * from link_codes');
    expect(JSON.stringify(stored)).not.toContain(code.replace('-', '')); // only its hash is kept
    const app = await (await caller()).play.link({ code: ` ${code.toLowerCase().replace('-', ' ')} ` });
    expect(app.displayName).toBe('Pat');
    expect((await userFromToken(db, app.token))?.displayName).toBe('Pat');
    await expect((await caller()).play.link({ code })).rejects.toThrow(/isn't right/);
    await expect((await caller()).play.link({ code: 'AAAA-AAAA' })).rejects.toThrow(/isn't right/);

    // A new code puts the last one out of use, and one that has run out doesn't work.
    const old = await (await caller(me)).play.code();
    const late = await (await caller(me)).play.code();
    await expect((await caller()).play.link({ code: old.code })).rejects.toThrow();
    await db.query(`update link_codes set expires_at = now() - interval '1 second'`);
    await expect((await caller()).play.link({ code: late.code })).rejects.toThrow();
  });

  it('plays a game the league waits for and books like any other', async () => {
    const g = await toMyGame();
    const c = await caller(me);
    const { leagues } = await c.play.mine();
    expect(leagues).toHaveLength(1);
    expect(leagues[0].next).toMatchObject({ gameId: g.id, state: 'ready', inDays: 0, side: g.home === 'HAL' ? 'home' : 'away' });

    const before = (await league()).designsRev;
    const { setup, deadline } = await c.play.open({ leagueId, gameId: g.id, difficulty: 'allstar', minutes: 20, version });
    const v = contractValidators();
    expect(v.setup(setup), JSON.stringify(v.setup.errors)).toBe(true);
    expect(setup).toMatchObject({ difficulty: 'allstar', controlledSide: g.home === 'HAL' ? 'home' : 'away' });
    expect(deadline.getTime() - Date.now()).toBeGreaterThan(2.9 * 3600_000);
    expect((await league()).designsRev).toBe(before);

    // Everyone can see why the league isn't moving, and it doesn't move.
    const seen = await (await caller(friend)).leagues.overview({ leagueId });
    expect(seen.playing).toMatchObject([{ gameId: g.id, by: 'Pat', mine: false }]);
    await expect(day()).rejects.toThrow(/Pat is playing/);
    await expect(c.simcast.start({ leagueId, gameId: g.id })).rejects.toThrow(/Pat is playing/);

    // Closed part way and opened again: the same game, on the level it was opened on.
    const again = await c.play.open({ leagueId, gameId: g.id, difficulty: 'rookie', minutes: 5, version });
    expect(again.setup).toEqual(setup);
    expect(again.deadline).toEqual(deadline);
    expect((await c.play.status({ leagueId })).playing[0].starts).toBe(2);
    await expect((await caller(friend)).play.open({ leagueId, gameId: g.id, difficulty: 'pro', minutes: 20, version })).rejects.toThrow();

    // Results that can't be right are refused, and the game can still be sent.
    const good = resultFor(await league(), setup);
    const hurt = setup[setup.controlledSide!].players.find((p) => p.pos !== 'G')!.id;
    good.box.injuries.push({ period: 2, time: 300, teamId: 'HAL', playerId: hurt, type: 'Torn ACL', severity: 'season-ending', days: 150 });
    const refused = async (change: (r: Contract.MatchResult) => void, why: RegExp) => {
      const r = structuredClone(good);
      change(r);
      await expect(c.play.submit({ leagueId, gameId: g.id, result: r })).rejects.toThrow(why);
    };
    await refused((r) => (r.homeScore += 10), /score does not match/);
    await refused((r) => (r.difficulty = 'superstar'), /difficulty/);
    await refused((r) => (r.controlledSide = null), /controlled side/);
    await refused((r) => (r.seed = 1), /seed/);
    await refused((r) => (r.producer.version = '0.12.1'), /too old/);
    await refused((r) => (r.producer.name = 'stat-sim'), /too old/);
    await refused((r) => {
      const [id] = Object.keys(r.box.skaters);
      r.box.skaters[id].a += 3;
    }, /assists/);
    await refused((r) => {
      const [id] = Object.keys(r.box.skaters);
      r.box.injuries.push({ period: 1, time: 1, teamId: setup.home.id, playerId: id, type: 'x', severity: 'season-ending', days: 2 });
    }, /injuries/);
    await refused((r) => ((r as unknown as Record<string, unknown>).extra = 1), /extra/);
    await refused((r) => (r.events = Array.from({ length: 2001 }, () => r.events[0])), /2000/);
    await expect((await caller(friend)).play.submit({ leagueId, gameId: g.id, result: good })).rejects.toThrow(/never opened/);

    expect(await c.play.submit({ leagueId, gameId: g.id, result: good })).toEqual({ ok: true, again: false });
    // (The app didn't hear, and sends it again.)
    expect(await c.play.submit({ leagueId, gameId: g.id, result: good })).toEqual({ ok: true, again: true });
    expect((await c.play.mine()).leagues[0].next).toMatchObject({ state: 'played' });
    await expect(c.play.open({ leagueId, gameId: g.id, difficulty: 'pro', minutes: 20, version })).rejects.toThrow(/already been played/);

    // The day sims with that result: the score, the standings, the scorers and the box score.
    const L0 = await league();
    const pts = (L: League) => standings(L).find((s) => s.teamId === 'HAL')!.pts;
    const was = pts(L0);
    const scorer = good.box.goals[0]?.scorer;
    const goals = scorer ? (L0.skaterStats[scorer]?.g ?? 0) : 0;
    await day();
    const L1 = await league();
    const booked = L1.schedule.find((x) => x.id === g.id)!;
    expect(booked.result).toMatchObject({ homeScore: good.homeScore, awayScore: good.awayScore, played: { by: 'Pat', difficulty: 'allstar', side: setup.controlledSide } });
    const won = (good.homeScore > good.awayScore) === (g.home === 'HAL');
    expect(L1.players[hurt].injury?.type).toBe('Torn ACL');
    expect(pts(L1) - was).toBe(won ? 2 : good.overtime ? 1 : 0);
    if (scorer) expect(L1.skaterStats[scorer].g).toBe(goals + good.box.goals.filter((x) => x.scorer === scorer).length);
    const box = await c.data.boxScore({ leagueId, gameId: g.id });
    expect(JSON.stringify(box)).toContain('Pat');
    expect(L1.presimmed ?? []).toEqual([]);
  }, 180_000);

  it('gives a game up for good, and lets the commissioner do it for someone', async () => {
    const g = await toMyGame('MON');
    const f = await caller(friend);
    await f.play.open({ leagueId, gameId: g.id, difficulty: 'pro', minutes: 10, version });
    await expect(day()).rejects.toThrow(/Sam is playing/);
    await (await caller(me)).play.release({ leagueId, gameId: g.id });
    await expect(f.play.open({ leagueId, gameId: g.id, difficulty: 'pro', minutes: 10, version })).rejects.toThrow(/given to the sim/);
    await expect((await caller(me)).play.release({ leagueId, gameId: g.id })).rejects.toThrow();
    await day();
    const played = (await league()).schedule.find((x) => x.id === g.id)!.result!;
    expect(played.played).toBeUndefined();
  }, 120_000);

  it('stops waiting at the deadline, but takes a late result if the day is still to come', async () => {
    const c = await caller(me);
    const late = () => db.query(`update played_games set deadline = now() - interval '1 minute' where status = 'open'`);
    let g = await toMyGame();
    let { setup } = await c.play.open({ leagueId, gameId: g.id, difficulty: 'pro', minutes: 20, version });
    await late();
    expect((await c.play.status({ leagueId })).next).toMatchObject({ state: 'late' });
    await expect(c.play.open({ leagueId, gameId: g.id, difficulty: 'pro', minutes: 20, version })).rejects.toThrow(/ran out/);
    expect(await c.play.submit({ leagueId, gameId: g.id, result: resultFor(await league(), setup) })).toMatchObject({ ok: true });
    await day();
    expect((await league()).schedule.find((x) => x.id === g.id)!.result!.played?.by).toBe('Pat');

    g = await toMyGame();
    ({ setup } = await c.play.open({ leagueId, gameId: g.id, difficulty: 'pro', minutes: 20, version }));
    const result = resultFor(await league(), setup);
    await late();
    await day();
    await expect(c.play.submit({ leagueId, gameId: g.id, result })).rejects.toThrow(/already simmed/);
  }, 180_000);

  it('keeps to the commissioner’s rules', async () => {
    const c = await caller(me);
    const base = { on: true, minDifficulty: 'pro' as const, minMinutes: 10, hours: 1, versusManagers: false };
    await expect((await caller(friend)).play.updateRules({ leagueId, rules: base })).rejects.toThrow(/Commissioner/);
    await c.play.updateRules({ leagueId, rules: base });
    const g = await toMyGame();
    await expect(c.play.open({ leagueId, gameId: g.id, difficulty: 'rookie', minutes: 10, version })).rejects.toThrow(/harder/);
    await expect(c.play.open({ leagueId, gameId: g.id, difficulty: 'pro', minutes: 5, version })).rejects.toThrow(/10 minutes/);
    await expect(c.play.open({ leagueId, gameId: g.id, difficulty: 'pro', minutes: 10, version: '0.12.1' })).rejects.toThrow(/too old/);
    await expect(c.play.open({ leagueId, gameId: g.id + 1, difficulty: 'pro', minutes: 10, version })).rejects.toThrow(/next game/);
    await c.play.updateRules({ leagueId, rules: { ...base, on: false } });
    await expect(c.play.open({ leagueId, gameId: g.id, difficulty: 'pro', minutes: 10, version })).rejects.toThrow(/turned/);
    await c.play.updateRules({ leagueId, rules: base });
    const { setup } = await c.play.open({ leagueId, gameId: g.id, difficulty: 'pro', minutes: 10, version });
    expect(setup.rules.periodSeconds).toBe(600);
    expect(new Set(setup.home.players.map((p) => p.hidden.consistency)).size).toBe(1); // (what managers aren't shown isn't sent)
    await c.play.release({ leagueId, gameId: g.id });
    expect((await c.play.mine()).leagues[0].next).toMatchObject({ state: 'given-up' });
    await day();

    // Two managers against each other: only where the commissioner allows it.
    const other = await toMyGame();
    const L = structuredClone(await league());
    L.teams[other.home === 'HAL' ? other.away : other.home].controller = { kind: 'human', userId: 'x' } as never;
    expect(nextPlayable(L, 'HAL')!.why).toMatch(/has a manager too/);
    L.settings.playable = { ...base, versusManagers: true };
    expect(nextPlayable(L, 'HAL')!.why).toBeNull();
  }, 120_000);

  it('runs a scheduled advance once the game it waited for is in', async () => {
    const c = await caller(me);
    const g = await toMyGame();
    await c.leagues.updateAdvance({ leagueId, advance: { mode: 'scheduled', cron: '0 5 1 1 *', timezone: 'UTC', daysPerTick: 1, advanceEarlyWhenAllReady: false } });
    const { setup, deadline } = await c.play.open({ leagueId, gameId: g.id, difficulty: 'pro', minutes: 20, version });
    // The tick comes due (as after a restart): the league waits, and says until when.
    await db.query(`update leagues set next_advance_at = now() - interval '1 minute' where id = $1`, [leagueId]);
    await scheduler.start();
    const next = async () => new Date((await db.query<{ next_advance_at: Date }>('select next_advance_at from leagues where id = $1', [leagueId]))[0].next_advance_at).getTime();
    expect(Math.abs((await next()) - deadline.getTime())).toBeLessThan(1000);
    const d = (await league()).day;
    // The server restarts while it waits: it still knows.
    scheduler.stop();
    scheduler = new Scheduler(db);
    await scheduler.start();
    expect((await league()).day).toBe(d);
    await (await caller(me)).play.submit({ leagueId, gameId: g.id, result: resultFor(await league(), setup) });
    for (let i = 0; i < 100 && (await league()).day === d; i++) await new Promise((r) => setTimeout(r, 100));
    expect((await league()).day).toBe(d + 1);
    expect((await league()).schedule.find((x) => x.id === g.id)!.result!.played?.by).toBe('Pat');
    await c.leagues.updateAdvance({ leagueId, advance: { mode: 'commissioner' } });
  }, 120_000);

  it('never lets a game open while the league is starting to sim', async () => {
    const g = await toMyGame();
    const c = await caller(me);
    const [sim, open] = await Promise.allSettled([
      startAdvance(db, leagueId, { days: 1 }, 'commissioner:x').then((s) => s.finished),
      c.play.open({ leagueId, gameId: g.id, difficulty: 'pro', minutes: 10, version }),
    ]);
    expect([sim.status, open.status].filter((s) => s === 'fulfilled')).toHaveLength(1);
    if (open.status === 'fulfilled') await c.play.release({ leagueId, gameId: g.id });
  }, 60_000);

  it('plays a playoff game', async () => {
    await advanceLeague(db, leagueId, { to: 'playoffs' }, 'commissioner:x');
    const L = await league();
    // Whoever's in: take over one of the teams that opens the playoffs.
    await day();
    const po = (await league()).playoffs!.rounds[0][0];
    await (await caller(friend)).leagues.releaseTeam({ leagueId });
    const team = [po.high, po.low].find((t) => t !== 'HAL')!;
    await (await caller(friend)).leagues.claimTeam({ leagueId, teamId: team });
    const c = await caller(friend);
    await (await caller(me)).play.updateRules({ leagueId, rules: { on: true, minDifficulty: 'rookie', minMinutes: 5, hours: 3, versusManagers: true } });
    for (let i = 0; i < 4 && nextPlayable(await league(), team)?.why !== null; i++) await day();
    const n = nextPlayable(await league(), team)!;
    const { setup } = await c.play.open({ leagueId, gameId: n.game.id, difficulty: 'pro', minutes: 20, version });
    expect(setup.game).toMatchObject({ playoff: true, gameNumber: 1 });
    const r = resultFor(await league(), setup);
    await c.play.submit({ leagueId, gameId: n.game.id, result: r });
    await day();
    const s = (await league()).playoffs!.rounds[0].find((x) => x.id === n.game.seriesId)!;
    expect(s.games[0].result).toMatchObject({ homeScore: r.homeScore, awayScore: r.awayScore, played: { by: 'Sam' } });
    expect(s.highWins + s.lowWins).toBe(1);
    expect(L.phase).toBe('playoffs');
  }, 300_000);

  it('reads the same results as the contract', () => {
    const v = contractValidators();
    for (const id of ['243', '244', '101001']) {
      const r = JSON.parse(readFileSync(new URL(`../../../match/fixtures/game-${id}.result.json`, import.meta.url), 'utf8'));
      expect(matchResultSchema.safeParse(r).success).toBe(true);
      for (const key of Object.keys(r)) {
        const { [key]: _, ...rest } = r;
        expect(matchResultSchema.safeParse(rest).success, key).toBe(v.result(rest));
      }
    }
  });

  it('knows which versions count', () => {
    expect(['0.14.0', '0.14.1', '0.20.0', '1.0.0'].map(versionOk)).toEqual([true, true, true, true]);
    expect(['0.13.9', '0.9.99', '', 'x', '0.14', '0.14.0-dev'].map(versionOk)).toEqual([false, false, false, false, false, false]);
  });

  it('answers the app over plain HTTP', async () => {
    const { app } = await buildApp({ db, scheduler });
    const { code } = await (await caller(me)).play.code();
    const link = await app.inject({ method: 'POST', url: '/trpc/play.link', payload: { code } });
    const { token } = link.json().result.data;
    const mine = await app.inject({ method: 'GET', url: '/trpc/play.mine', headers: { authorization: `Bearer ${token}` } });
    expect(mine.json().result.data.leagues[0].leagueId).toBe(leagueId);
    const no = await app.inject({ method: 'POST', url: '/trpc/play.link', payload: { code: 'nope' } });
    expect([no.statusCode, no.json().error.message]).toEqual([401, expect.stringMatching(/isn't right/)]);
    await app.close();
  });
});
