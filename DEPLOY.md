# Deploying Hockey GM (Supabase + a Node host)

The game has two parts in production:

- **Database: Supabase.** All leagues, users and box scores live in Postgres.
- **Game server: any Node host** (Render is set up in `render.yaml`; Railway or
  Fly.io work the same way). One process runs the API, the league scheduler and
  serves the web app. It has to be a long-running server, not serverless
  functions, because scheduled leagues advance on a timer.

The server creates and upgrades its own tables on startup (`packages/server/src/schema.ts`),
so there is nothing to run in Supabase's SQL editor.

## 1. Get the Supabase connection string

1. Supabase dashboard → your project → **Connect** (top bar).
2. Under **Connection string**, choose **Session pooler**. (The "Direct connection"
   is IPv6-only on most plans and many hosts, Render included, can't reach it.)
3. Copy the URI. It looks like
   `postgresql://postgres.<project-ref>:[YOUR-PASSWORD]@aws-0-<region>.pooler.supabase.com:5432/postgres`
4. Replace `[YOUR-PASSWORD]` with your database password (Project Settings →
   Database → reset it if you don't have it). Keep this string secret: don't
   commit it or paste it anywhere public.

The server connects over TLS automatically. To also verify Supabase's certificate,
download it (Project Settings → Database → SSL configuration) and set its contents
as `DATABASE_CA_CERT`.

## 2. Deploy the server (Render)

1. Merge the work into `main` (or change `branch:` in `render.yaml`).
2. Render → **New → Blueprint** → connect `Shiver6AM/HockeyManager`. Render reads
   `render.yaml`.
3. When asked, paste the Supabase string as `DATABASE_URL`.
4. Deploy. The first start creates the tables; `/health` should return
   `{"ok":true,"db":"postgres"}`.
5. Open the `…onrender.com` URL, create an account and a league, and share the
   invite code with your friends.

Any other Node host uses the same settings:

| Setting | Value |
| --- | --- |
| Node | 22+ |
| Build command | `npm ci --include=dev && npm run build` |
| Start command | `npm start` |
| Health check | `/health` |
| Environment | `NODE_ENV=production`, `DATABASE_URL=<session pooler URI>` |
| Optional | `PG_POOL_MAX` (default 5), `DATABASE_CA_CERT`, `PORT` (hosts set it), `REQUIRE_PASSWORDS` (`off`: see below) |

## 3. Things to know

- **Always-on vs. free tiers.** Scheduled leagues need the server awake at tick time.
  Render's free plan sleeps after 15 idle minutes; if a tick is missed while asleep,
  the server catches up with one advance when it wakes. For scheduled leagues use an
  always-on plan (Render Starter). Commissioner-advanced leagues are fine on free.
- **Supabase free projects pause** after about a week without database activity. The
  game server checks in with the database every 6 hours (`KEEPALIVE_HOURS`, 0 turns it
  off), so as long as the server is running the project stays awake. If it does pause,
  resume it from the dashboard (Supabase allows this for up to a year); nothing is lost.
- **Starting over with a new database.** Everything needed to run the game is in this
  repo, and the server creates its tables on startup. Make a new Supabase project, put
  its Session pooler string in Render's `DATABASE_URL`, and Render redeploys. To bring a
  league back, its commissioner's file from *League settings → Download league data* can
  be loaded with *Import a league* on the Leagues page: the league comes back as it was,
  with the importer as commissioner and every team AI-run until managers join and claim
  them (accounts and past box scores aren't in the file). Download your leagues now and
  then to keep that option.
- **Security.** Every table has row-level security enabled with no policies, so
  Supabase's public REST API (the anon key) can't read anything. Only the game server,
  which connects as the database owner, can. Passwords are hashed with scrypt.
- **No passwords.** With `REQUIRE_PASSWORDS=off` in the service's environment (Render →
  the service → Environment), a username is enough to log in or make an account. The site
  is on the public internet, so anyone who knows or guesses a username can then do what
  that person can: a commissioner's can delete their leagues. Take it out to ask for
  passwords again: everyone who got in without one is logged out, old passwords work as
  before, and accounts made meanwhile set one under *Your leagues → Change password*
  beforehand, or with a reset code afterwards.
- **A forgotten password** is reset with a code from the league's commissioner (see README).
  When that can't be done (it's the commissioner's own, say), set a temporary one in the
  database: this prints a password, and the two lines to run in Supabase's SQL Editor.

  ```powershell
  node -e 'const c=require(`crypto`),u=`THEIR_USERNAME`,p=c.randomBytes(9).toString(`base64url`),s=c.randomBytes(16),h=[`scrypt`,s.toString(`base64`),c.scryptSync(p,s,64).toString(`base64`)].join(`$`);console.log(`Temporary password: `+p+`\n\nupdate users set password_hash = \x27`+h+`\x27 where lower(username) = lower(\x27`+u+`\x27) returning username;\ndelete from sessions where user_id = (select id from users where lower(username) = lower(\x27`+u+`\x27));`)'
  ```
- **The Supabase ↔ GitHub integration** only acts on a `supabase/` folder in the repo,
  which this project doesn't use (the server migrates itself). You can leave it
  connected; it has nothing to do.
- **Local development** is unchanged: without `DATABASE_URL`, `npm run dev` uses the
  embedded database in `./.data`. To develop against Supabase, put the URI in
  `DATABASE_URL` (never commit it).
- **Backups.** Supabase takes daily backups on paid plans. On the free plan, export with
  `pg_dump "<connection string>" > backup.sql` if you want your own.

### Keeping Render's outbound traffic down

Render bills two kinds of outbound traffic: HTTP responses to browsers, and
traffic the service starts itself (here, writes to the Supabase database). The
server keeps both small:

- **Database writes.** The league document is Brotli-compressed (about 15%
  smaller than gzip), and its archive (career lines, retired players: the part
  that grows every season) is stored apart and written only when it changes,
  mostly once a summer. A change that changes nothing writes nothing. Box scores
  are stored compressed (about 1 KB a game instead of 6.5 KB). A long sim saves
  every 30 seconds rather than every 6 (progress is shown from memory).
- **Responses.** API responses and the web app are compressed (Brotli or gzip).
  The app's scripts and styles are cached by browsers for good (their names change
  with each build); the page itself is always checked. Open pages refresh when the
  league changes, once (not again right after your own change), and a tab you
  aren't looking at waits until you come back to it. The background checks that
  back up live updates run every two minutes instead of every 30 seconds.
- **The playable match.** Its 23 MB build is downloaded from GitHub (the `ice-builds` branch), not from
  Render, and browsers keep it until there's a new one. See `match/README.md`, stage 15.

