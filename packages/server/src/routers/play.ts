/** Games managers play themselves in the desktop app: signing it in, handing out games, taking results. */
import { DIFFICULTIES, PERIOD_MINUTES, playableRules, type Contract, type Difficulty } from '@hockey-gm/sim-core';
import { TRPCError } from '@trpc/server';
import { z } from 'zod';
import { isSimming, mutateLeague, type Scheduler } from '../advance';
import { createSession } from '../auth';
import type { Db } from '../db';
import { publish } from '../events';
import {
  answerResult,
  beginGame,
  createLinkCode,
  heldGames,
  matchResultSchema,
  myNextGame,
  openGame,
  PlayError,
  recordResult,
  redeemLinkCode,
  releaseGame,
  UPDATE_MESSAGE,
  setupFor,
  versionOk,
} from '../play';
import { readLeague } from '../state';
import { authedProcedure, badRequest, commissionerProcedure, memberProcedure, publicProcedure, router } from '../trpc';
import { teamInfo } from '../views';
import { advanceIfAllReady } from './sim';

const difficulty = z.enum(DIFFICULTIES as [Difficulty, ...Difficulty[]]);
const minutes = z.number().refine((m) => PERIOD_MINUTES.includes(m), `Periods are ${PERIOD_MINUTES.join(', ')} minutes`);

/** What can't be done, said to the person: anything else is a fault of ours. */
async function orRefuse<T>(work: Promise<T>): Promise<T> {
  try {
    return await work;
  } catch (e) {
    throw e instanceof PlayError ? badRequest(e.message) : e;
  }
}

export const playRouter = router({
  /** A one-time code to type into the desktop app. */
  code: authedProcedure.mutation(({ ctx }) => createLinkCode(ctx.db, ctx.user.id)),

  /** The desktop app signs in with a code. (It keeps the token; no cookie is set.) */
  link: publicProcedure.input(z.object({ code: z.string().max(40) })).mutation(async ({ ctx, input }) => {
    const userId = await redeemLinkCode(ctx.db, input.code);
    if (!userId) throw new TRPCError({ code: 'UNAUTHORIZED', message: "That code isn't right, or it has run out. Get a new one on the website." });
    const [u] = await ctx.db.query<{ display_name: string }>('select display_name from users where id = $1', [userId]);
    return { token: await createSession(ctx.db, userId), displayName: u.display_name };
  }),

  /** Every league where I have a team, and that team's next game. */
  mine: authedProcedure.query(async ({ ctx }) => {
    const rows = await ctx.db.query<{ league_id: string; team_id: string }>(
      'select league_id, team_id from league_members where user_id = $1 and team_id is not null order by joined_at',
      [ctx.user.id],
    );
    const leagues = [];
    for (const m of rows) {
      const L = await readLeague(ctx.db, m.league_id);
      const next = await myNextGame(ctx.db, m.league_id, L, m.team_id, ctx.user.id);
      const rules = playableRules(L);
      leagues.push({
        leagueId: m.league_id,
        name: L.name,
        season: L.season,
        team: teamInfo(L.teams[m.team_id]),
        rules: { minDifficulty: rules.minDifficulty, minMinutes: rules.minMinutes, hours: rules.hours },
        next,
      });
    }
    return { leagues };
  }),

  /** My team's next game here, who else is playing, and the rules. */
  status: memberProcedure.query(async ({ ctx, input }) => {
    const L = await readLeague(ctx.db, input.leagueId);
    const team = ctx.membership.teamId;
    const next = team ? await myNextGame(ctx.db, input.leagueId, L, team, ctx.user.id) : null;
    return {
      next,
      rules: playableRules(L),
      canEdit: ctx.membership.isCommissioner,
      canRelease: ctx.membership.canAdvance,
      playing: (await heldGames(ctx.db, input.leagueId)).map((g) => ({
        gameId: g.gameId,
        by: g.by,
        mine: g.userId === ctx.user.id,
        team: teamInfo(L.teams[g.teamId]),
        difficulty: g.difficulty,
        until: g.deadline,
        starts: g.starts,
        rival: g.rival,
      })),
    };
  }),

  /** Open my team's game: the setup to play it from. The league waits for the result until the deadline. */
  open: memberProcedure
    .input(
      z.object({
        gameId: z.number().int(),
        difficulty,
        minutes,
        version: z.string().max(40),
        /** To play it online: everybody's place, his own first. */
        people: z.array(z.object({ side: z.enum(['home', 'away']), position: z.enum(['LW', 'C', 'RW', 'LD', 'RD']).optional() })).min(2).max(10).optional(),
      }),
    )
    .mutation(async ({ ctx, input }) => {
      if (!versionOk(input.version)) throw badRequest(UPDATE_MESSAGE); // (before he plays it, not after)
      const teamId = ctx.membership.teamId;
      if (!teamId) throw badRequest("You don't manage a team in this league");
      const game = await orRefuse(openGame(ctx.db, { ...input, teamId, userId: ctx.user.id }, () => isSimming(input.leagueId)));
      return { ...game, setup: setupFor(game.setup, input.version) };
    }),

  submit: memberProcedure.input(z.object({ gameId: z.number().int(), result: matchResultSchema })).mutation(async ({ ctx, input }) => {
    const res = await orRefuse(
      mutateLeague(ctx.db, input.leagueId, (L, q) =>
        recordResult(q, L, input.leagueId, ctx.user.id, input.result as Contract.MatchResult, input.gameId),
      ),
    );
    // The league may have been waiting only for this. (Not part of the answer: the app needn't wait for a sim.)
    void settle(ctx, input.leagueId);
    return { ok: true, again: res === 'already', ...(res === 'waiting' ? { waiting: true } : {}) };
  }),

  /** The puck has been dropped in my online game. */
  begin: memberProcedure.input(z.object({ gameId: z.number().int() })).mutation(async ({ ctx, input }) => {
    await beginGame(ctx.db, input.leagueId, input.gameId, ctx.user.id);
    return { ok: true };
  }),

  /** The other manager has sent the result of the game we played: it's right, or the sim should play it. */
  answer: memberProcedure.input(z.object({ gameId: z.number().int(), agreed: z.boolean() })).mutation(async ({ ctx, input }) => {
    await orRefuse(mutateLeague(ctx.db, input.leagueId, (L, q) => answerResult(q, L, input.leagueId, ctx.user.id, input.gameId, input.agreed)));
    void settle(ctx, input.leagueId);
    return { ok: true };
  }),

  /** Give a game to the sim: my own, or anyone's for those who can advance the league. (`unstarted`: only call it off, if it's online and hasn't begun.) */
  release: memberProcedure.input(z.object({ gameId: z.number().int(), unstarted: z.boolean().optional() })).mutation(async ({ ctx, input }) => {
    if (!(await releaseGame(ctx.db, input.leagueId, input.gameId, { userId: ctx.user.id, commissioner: ctx.membership.canAdvance, unstarted: input.unstarted })))
      throw badRequest("That game isn't being played");
    void settle(ctx, input.leagueId);
    return { ok: true };
  }),

  updateRules: commissionerProcedure
    .input(
      z.object({
        rules: z.object({ on: z.boolean(), minDifficulty: difficulty, minMinutes: minutes, hours: z.number().min(1).max(24), versusManagers: z.boolean() }).strict(),
      }),
    )
    .mutation(async ({ ctx, input }) => {
      await mutateLeague(ctx.db, input.leagueId, (L) => {
        L.settings.playable = input.rules;
      });
      return { ok: true };
    }),
});

/** A game has come in or been given up: advance the league if it was waiting for that. */
async function settle(ctx: { db: Db; scheduler: Scheduler }, leagueId: string) {
  try {
    await ctx.scheduler.settled(leagueId);
    await advanceIfAllReady(ctx, leagueId);
  } catch {
    // The league couldn't advance just now: its schedule, or its commissioner, will.
  }
  publish(leagueId, { type: 'changed' });
}
