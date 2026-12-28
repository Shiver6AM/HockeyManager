import compress from '@fastify/compress';
import cookie from '@fastify/cookie';
import fastifyStatic from '@fastify/static';
import { existsSync } from 'node:fs';
import { join } from 'node:path';
import { constants as zlib, gzipSync } from 'node:zlib';
import { fastifyTRPCPlugin, type FastifyTRPCPluginOptions } from '@trpc/server/adapters/fastify';
import Fastify, { type FastifyReply } from 'fastify';
import { Scheduler } from './advance';
import { newId, userFromToken } from './auth';
import type { Db } from './db';
import { subscribe } from './events';
import { boxes, mirror } from './mirror';
import { readPicture } from './pictures';
import { leagueMeta, readLeague, readLeagueJson } from './state';
import { authRouter } from './routers/auth';
import { dataRouter } from './routers/data';
import { designRouter } from './routers/design';
import { ImportError, IMPORT_MAX_BYTES, importLeague } from './leagueimport';
import { inviteCode, leaguesRouter } from './routers/leagues';
import { lifeRouter } from './routers/life';
import { offseasonRouter } from './routers/offseason';
import { onlineRouter } from './routers/online';
import { playRouter } from './routers/play';
import { simRouter } from './routers/sim';
import { tradesRouter } from './routers/trades';
import { simcastRouter } from './routers/simcast';
import { router, type Context } from './trpc';

export const appRouter = router({
  auth: authRouter,
  leagues: leaguesRouter,
  sim: simRouter,
  data: dataRouter,
  offseason: offseasonRouter,
  trades: tradesRouter,
  simcast: simcastRouter,
  life: lifeRouter,
  design: designRouter,
  online: onlineRouter,
  play: playRouter,
});
export type AppRouter = typeof appRouter;

export const SESSION_COOKIE = 'hgm_session';

export async function buildApp(opts: { db: Db; scheduler?: Scheduler; logger?: boolean; webDist?: string }) {
  const app = Fastify({
    logger: opts.logger ?? false,
    bodyLimit: 5 * 1024 * 1024,
    trustProxy: true,
    // The browser batches a page's queries into one request whose path lists them all
    // ("/trpc/sim.status,life.notifications,trades.assets,…"). The default limit of 100
    // characters turned busy pages' first request away (414), to be retried piecemeal.
    routerOptions: { maxParamLength: 5000 },
  });
  const scheduler = opts.scheduler ?? new Scheduler(opts.db, (m) => app.log.info(m));
  // Responses are compressed (Brotli where the browser takes it): they're outbound traffic, and
  // JSON shrinks five- to tenfold. (The live-updates stream writes to the socket itself and isn't.)
  await app.register(compress, {
    global: true,
    threshold: 1024,
    encodings: ['br', 'gzip'],
    brotliOptions: { params: { [zlib.BROTLI_PARAM_QUALITY]: 5, [zlib.BROTLI_PARAM_MODE]: zlib.BROTLI_MODE_TEXT } },
  });
  await app.register(cookie);
  await app.register(fastifyTRPCPlugin, {
    prefix: '/trpc',
    trpcOptions: {
      router: appRouter,
      async createContext({ req, res }): Promise<Context> {
        const bearer = req.headers.authorization?.replace(/^Bearer\s+/i, '');
        const token = bearer || req.cookies[SESSION_COOKIE] || null;
        return {
          db: opts.db,
          scheduler,
          user: await userFromToken(opts.db, token ?? undefined),
          sessionToken: token,
          setSession(t) {
            if (t) res.setCookie(SESSION_COOKIE, t, { path: '/', httpOnly: true, sameSite: 'lax', secure: process.env.NODE_ENV === 'production', maxAge: 30 * 24 * 3600 });
            else res.clearCookie(SESSION_COOKIE, { path: '/' });
          },
        };
      },
    } satisfies FastifyTRPCPluginOptions<AppRouter>['trpcOptions'],
  });
  app.get('/health', async () => ({ ok: true, db: opts.db.kind }));
  // Live updates: one open connection per browser tab, told when the league changes (see events.ts).
  app.get<{ Params: { id: string } }>('/api/leagues/:id/events', async (req, reply) => {
    const bearer = req.headers.authorization?.replace(/^Bearer\s+/i, '');
    const user = await userFromToken(opts.db, bearer || req.cookies[SESSION_COOKIE] || undefined);
    if (!user) return reply.code(401).send({ error: 'Sign in first' });
    const member = await opts.db.query('select 1 from league_members where league_id = $1 and user_id = $2', [req.params.id, user.id]);
    if (!member[0]) return reply.code(403).send({ error: 'You are not in this league' });
    reply.hijack();
    const res = reply.raw;
    res.writeHead(200, {
      'Content-Type': 'text/event-stream; charset=utf-8',
      'Cache-Control': 'no-cache, no-transform',
      Connection: 'keep-alive',
      'X-Accel-Buffering': 'no', // (proxies: don't hold messages back)
    });
    res.write('retry: 3000\n\n');
    const send = (data: unknown) => res.write(`data: ${JSON.stringify(data)}\n\n`);
    send({ type: 'hello' });
    let open = true;
    const close = () => {
      if (!open) return;
      open = false;
      clearInterval(ping);
      unsubscribe();
    };
    const unsubscribe = subscribe(req.params.id, (e) => {
      if (!open) return;
      send(e);
      if (e.type === 'deleted') {
        // Nothing more will ever be said about this league: stop listening, then hang up.
        close();
        res.end();
      }
    });
    // A comment line now and then keeps idle connections from being closed along the way.
    const ping = setInterval(() => res.write(': ping\n\n'), 25_000);
    req.raw.on('close', close);
  });
  // A picture in a team design, for the page to show. It's named after what's in it, so a browser keeps it for good.
  app.get<{ Params: { file: string } }>('/api/pictures/:file', async (req, reply) => {
    const bearer = req.headers.authorization?.replace(/^Bearer\s+/i, '');
    const user = await userFromToken(opts.db, bearer || req.cookies[SESSION_COOKIE] || undefined);
    if (!user) return reply.code(401).send({ error: 'Sign in first' });
    const id = /^([0-9a-f]{16})\.png$/.exec(req.params.file)?.[1];
    const png = id && (await readPicture(opts.db, user.id, id));
    if (!png) return reply.code(404).send({ error: 'No such picture' });
    return reply.header('Content-Type', 'image/png').header('X-Content-Type-Options', 'nosniff').header('Cache-Control', 'private, max-age=31536000, immutable').send(png);
  });
  // The desktop app's copy of a league: the pieces of it that have changed since it last asked (see mirror.ts), and box scores.
  const forApp = async (req: { headers: { authorization?: string }; params: { id: string } }, reply: FastifyReply) => {
    const user = await userFromToken(opts.db, req.headers.authorization?.replace(/^Bearer\s+/i, ''));
    if (!user) return void reply.code(401).send({ error: 'Sign in first' });
    const member = await opts.db.query('select 1 from league_members where league_id = $1 and user_id = $2', [req.params.id, user.id]);
    if (!member[0]) return void reply.code(403).send({ error: 'You are not in this league' });
    void reply.header('Cache-Control', 'no-store');
    return user;
  };
  app.post<{ Params: { id: string }; Body: { have?: unknown; version?: unknown } }>('/api/leagues/:id/mirror', async (req, reply) => {
    const user = await forApp(req, reply);
    if (!user) return reply;
    const have = Array.isArray(req.body?.have) ? req.body.have.filter((x): x is string => typeof x === 'string') : [];
    return mirror(opts.db, req.params.id, user, new Set(have), typeof req.body?.version === 'number' ? req.body.version : undefined);
  });
  app.post<{ Params: { id: string }; Body: { season?: unknown; games?: unknown } }>('/api/leagues/:id/boxes', async (req, reply) => {
    if (!(await forApp(req, reply))) return reply;
    const games = Array.isArray(req.body?.games) ? [...new Set(req.body.games)].filter((x): x is number => Number.isInteger(x)) : [];
    if (!Number.isInteger(req.body?.season) || !games.length || games.length > 120) return reply.code(400).send({ error: 'Which games?' });
    return boxes(opts.db, req.params.id, req.body.season as number, games);
  });
  // Commissioner: download the whole league as a JSON file (it's stored compressed, so this is the way to look inside).
  app.get<{ Params: { id: string } }>('/api/leagues/:id/export', async (req, reply) => {
    const bearer = req.headers.authorization?.replace(/^Bearer\s+/i, '');
    const user = await userFromToken(opts.db, bearer || req.cookies[SESSION_COOKIE] || undefined);
    if (!user) return reply.code(401).send({ error: 'Sign in first' });
    const meta = await leagueMeta(opts.db, req.params.id);
    if (!meta) return reply.code(404).send({ error: 'No such league' });
    if (meta.commissioner_id !== user.id) return reply.code(403).send({ error: 'Only the commissioner can download the league data' });
    const json = await readLeagueJson(opts.db, meta.id);
    const L = await readLeague(opts.db, meta.id);
    const file = `${meta.name.replace(/[^a-z0-9]+/gi, '-').replace(/^-|-$/g, '').toLowerCase() || 'league'}-${L.season}-day-${L.day}.json`;
    return reply
      .header('Content-Type', 'application/json; charset=utf-8')
      .header('Content-Encoding', 'gzip')
      .header('Content-Disposition', `attachment; filename="${file}"`)
      .header('Cache-Control', 'no-store')
      .send(gzipSync(json));
  });
  // Anyone signed in: rebuild a league from its export file (the raw file is the request body, gzipped or not).
  app.register(async (scope) => {
    scope.addContentTypeParser(['application/octet-stream', 'application/gzip', 'application/json'], { parseAs: 'buffer', bodyLimit: IMPORT_MAX_BYTES }, (_req, body, done) =>
      done(null, body),
    );
    scope.post<{ Querystring: { name?: string } }>('/api/leagues/import', { bodyLimit: IMPORT_MAX_BYTES }, async (req, reply) => {
      const bearer = req.headers.authorization?.replace(/^Bearer\s+/i, '');
      const user = await userFromToken(opts.db, bearer || req.cookies[SESSION_COOKIE] || undefined);
      if (!user) return reply.code(401).send({ error: 'Sign in first' });
      if (!Buffer.isBuffer(req.body) || !req.body.length) return reply.code(400).send({ error: 'Choose a league file to import' });
      try {
        const res = await importLeague(opts.db, user.id, req.body, { name: req.query.name, newId: () => newId('lg'), inviteCode });
        await scheduler.sync(res.id);
        return res;
      } catch (e) {
        if (e instanceof ImportError) return reply.code(400).send({ error: e.message });
        throw e;
      }
    });
  });
  if (opts.webDist && existsSync(join(opts.webDist, 'index.html'))) {
    // Production: one service serves both the API and the built web app.
    await app.register(fastifyStatic, {
      root: opts.webDist,
      wildcard: false,
      // The build's scripts and styles have a content hash in their names, so a browser can keep
      // them for good; the page itself is always checked, so a new build is picked up at once.
      cacheControl: false,
      setHeaders(res, path) {
        if (/[\\/]assets[\\/]/.test(path)) res.setHeader('Cache-Control', 'public, max-age=31536000, immutable');
        // (The match's page and the list of its files change together, so they're checked too.)
        else if (path.endsWith('.html') || /[\\/]ice[\\/][^\\/]+$/.test(path)) res.setHeader('Cache-Control', 'no-cache');
        else res.setHeader('Cache-Control', 'public, max-age=3600');
      },
    });
    app.setNotFoundHandler((req, reply) => {
      if (req.method === 'GET' && !req.url.startsWith('/trpc')) return reply.sendFile('index.html'); // client-side routes
      return reply.code(404).send({ error: 'Not found' });
    });
  }
  return { app, scheduler };
}
