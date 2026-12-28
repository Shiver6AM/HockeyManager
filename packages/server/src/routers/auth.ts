import { TRPCError } from '@trpc/server';
import { z } from 'zod';
import { changePassword, createSession, deleteSession, hashPassword, newId, NO_PASSWORD, passwordsRequired, resetPassword, verifyPassword } from '../auth';
import { authedProcedure, badRequest, publicProcedure, router } from '../trpc';

const username = z
  .string()
  .trim()
  .min(3)
  .max(24)
  .regex(/^[a-zA-Z0-9_.-]+$/, 'Letters, numbers, dots, dashes and underscores only');

const newPassword = z.string().min(8, 'A password has at least 8 characters').max(200);

export const authRouter = router({
  me: publicProcedure.query(({ ctx }) => ctx.user),

  /** Whether this site asks for passwords, and whether I have one. */
  passwords: publicProcedure.query(async ({ ctx }) => {
    const [u] = ctx.user ? await ctx.db.query<{ password_hash: string }>('select password_hash from users where id = $1', [ctx.user.id]) : [];
    return { required: passwordsRequired(), mine: !!u && u.password_hash !== NO_PASSWORD };
  }),

  register: publicProcedure
    .input(z.object({ username, password: newPassword.optional(), displayName: z.string().trim().min(1).max(40) }))
    .mutation(async ({ ctx, input }) => {
      if (!input.password && passwordsRequired()) throw badRequest('Choose a password');
      const exists = await ctx.db.query('select 1 from users where lower(username) = lower($1)', [input.username]);
      if (exists.length) throw new TRPCError({ code: 'CONFLICT', message: 'That username is taken' });
      const id = newId('usr');
      await ctx.db.query('insert into users (id, username, display_name, password_hash) values ($1, $2, $3, $4)', [
        id,
        input.username,
        input.displayName,
        input.password ? await hashPassword(input.password) : NO_PASSWORD,
      ]);
      const token = await createSession(ctx.db, id);
      ctx.setSession(token);
      return { id, username: input.username, displayName: input.displayName, token };
    }),

  login: publicProcedure
    .input(z.object({ username: z.string().trim(), password: z.string().optional() }))
    .mutation(async ({ ctx, input }) => {
      const rows = await ctx.db.query<{ id: string; username: string; display_name: string; password_hash: string }>(
        'select id, username, display_name, password_hash from users where lower(username) = lower($1)',
        [input.username],
      );
      const u = rows[0];
      if (!passwordsRequired()) {
        if (!u) throw new TRPCError({ code: 'UNAUTHORIZED', message: 'Nobody here has that username' });
      } else if (!u || !(await verifyPassword(input.password ?? '', u.password_hash))) {
        throw new TRPCError({ code: 'UNAUTHORIZED', message: 'Wrong username or password' });
      }
      const token = await createSession(ctx.db, u.id);
      ctx.setSession(token);
      return { id: u.id, username: u.username, displayName: u.display_name, token };
    }),

  /** Signs out everywhere else. */
  changePassword: authedProcedure.input(z.object({ current: z.string().max(200), password: newPassword })).mutation(async ({ ctx, input }) => {
    if (!(await changePassword(ctx.db, ctx.user.id, input.current, input.password, ctx.sessionToken))) throw badRequest("Your current password isn't right");
    return { ok: true };
  }),

  /** A new password with a code from the commissioner (see leagues.resetCode), and signed in with it. */
  reset: publicProcedure.input(z.object({ code: z.string().max(40), password: newPassword })).mutation(async ({ ctx, input }) => {
    const id = await resetPassword(ctx.db, input.code, input.password);
    if (!id) throw badRequest("That code isn't right, or it has run out. Ask your commissioner for a new one.");
    const [u] = await ctx.db.query<{ username: string; display_name: string }>('select username, display_name from users where id = $1', [id]);
    const token = await createSession(ctx.db, id, false);
    ctx.setSession(token);
    return { id, username: u.username, displayName: u.display_name, token };
  }),

  logout: authedProcedure.mutation(async ({ ctx }) => {
    if (ctx.sessionToken) await deleteSession(ctx.db, ctx.sessionToken);
    ctx.setSession(null);
    return { ok: true };
  }),
});
