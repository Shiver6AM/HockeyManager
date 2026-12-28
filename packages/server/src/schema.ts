/**
 * SQL migrations, applied in order at startup. Plain Postgres, so the same
 * files work on PGlite locally and on Supabase later.
 *
 * Storage model: the live league (players, teams, schedule, stats) is one
 * JSONB document versioned by `leagues.version`. Box scores, which make up ~85%
 * of the data by the end of a season, live in their own table and are loaded
 * only when someone opens a game. Membership, readiness and the advance audit
 * log are ordinary relational tables so they can be queried and locked cheaply.
 */
export const MIGRATIONS: Array<[string, string]> = [
  [
    '001_init',
    `
create table users (
  id text primary key,
  username text not null unique,
  display_name text not null,
  password_hash text not null,
  created_at timestamptz not null default now()
);

create table sessions (
  token text primary key,
  user_id text not null references users(id) on delete cascade,
  created_at timestamptz not null default now(),
  expires_at timestamptz not null
);

create table leagues (
  id text primary key,
  name text not null,
  commissioner_id text not null references users(id),
  invite_code text not null unique,
  seed bigint not null,
  advance jsonb not null,
  state jsonb not null,
  version integer not null default 0,
  next_advance_at timestamptz,
  created_at timestamptz not null default now(),
  updated_at timestamptz not null default now()
);

create table league_members (
  league_id text not null references leagues(id) on delete cascade,
  user_id text not null references users(id) on delete cascade,
  team_id text,
  ready boolean not null default false,
  joined_at timestamptz not null default now(),
  primary key (league_id, user_id)
);

create unique index league_members_team on league_members (league_id, team_id) where team_id is not null;

create table box_scores (
  league_id text not null references leagues(id) on delete cascade,
  season integer not null,
  game_id integer not null,
  box jsonb not null,
  primary key (league_id, season, game_id)
);

create table advance_log (
  id bigserial primary key,
  league_id text not null references leagues(id) on delete cascade,
  triggered_by text not null,
  from_day integer not null,
  to_day integer not null,
  games integer not null,
  phase_changes jsonb not null,
  created_at timestamptz not null default now()
);

create index advance_log_league on advance_log (league_id, id desc);
`,
  ],
  [
    '002_notifications',
    `
create table notifications (
  id bigserial primary key,
  user_id text not null references users(id) on delete cascade,
  league_id text not null references leagues(id) on delete cascade,
  kind text not null,
  text text not null,
  link text,
  created_at timestamptz not null default now(),
  read_at timestamptz
);

create index notifications_user on notifications (user_id, id desc);
`,
  ],
  [
    // Supabase exposes tables in the public schema through its REST API to
    // anyone with the project's (public) anon key. Row-level security with no
    // policies shuts that door; the game server connects as the table owner,
    // which RLS doesn't apply to.
    '003_row_level_security',
    `
alter table users enable row level security;
alter table sessions enable row level security;
alter table leagues enable row level security;
alter table league_members enable row level security;
alter table box_scores enable row level security;
alter table advance_log enable row level security;
alter table notifications enable row level security;
alter table _migrations enable row level security;
`,
  ],
  [
    '004_co_commissioners',
    `
alter table league_members add column co_commissioner boolean not null default false;
`,
  ],
  [
    // The league document, gzipped (about a fifth of the size of the JSON). Once a
    // league is saved this way, \`state\` holds only a small summary. Rows written
    // before this (state_z null) are still read from \`state\`.
    '005_compressed_state',
    `
alter table leagues add column state_z bytea;
`,
  ],
  [
    // Players named in a notification ([{ id, name }]), so each name can link to his page.
    '006_notification_players',
    `
alter table notifications add column refs jsonb;
`,
  ],
  [
    // Smaller writes (they're outbound traffic from the game server): box scores
    // compressed in box_z (older rows keep their JSON in box), and the league's
    // archive (career lines, retired players) stored apart in archive_z, written
    // only when it changes. Both are Brotli; gzip rows still read.
    '007_compressed_box_scores_and_archive',
    `
alter table box_scores add column box_z bytea;
alter table box_scores alter column box drop not null;
alter table leagues add column archive_z bytea;
`,
  ],
  [
    // Games managers play in the desktop app: the codes that sign the app in (hashed), and
    // each game someone has opened, with the setup it was given (Brotli) until it's over.
    '008_played_games',
    `
create table link_codes (
  code_hash text primary key,
  user_id text not null references users(id) on delete cascade,
  expires_at timestamptz not null
);

create table played_games (
  league_id text not null references leagues(id) on delete cascade,
  season integer not null,
  game_id integer not null,
  day integer not null,
  user_id text not null references users(id) on delete cascade,
  team_id text not null,
  side text not null,
  difficulty text not null,
  status text not null,
  deadline timestamptz not null,
  starts integer not null default 1,
  setup bytea,
  created_at timestamptz not null default now(),
  finished_at timestamptz,
  primary key (league_id, season, game_id)
);

create index played_games_open on played_games (league_id) where status = 'open';

alter table link_codes enable row level security;
alter table played_games enable row level security;
`,
  ],
  [
    // League games played online (stage S15 of docs/unity-standalone-plan.md): the room it's played in, the other team's manager if he
    // plays too, whether the puck has been dropped, and a result that waits for the other one to agree to it.
    '009_online_league_games',
    `
alter table played_games add column room text;
alter table played_games add column rival_id text references users(id) on delete set null;
alter table played_games add column begun boolean not null default false;
alter table played_games add column result bytea;
alter table played_games add column result_by text;
`,
  ],
  [
    // A commissioner's one-time code for a manager who has forgotten his password (hashed).
    '010_reset_codes',
    `
create table reset_codes (
  code_hash text primary key,
  user_id text not null references users(id) on delete cascade,
  expires_at timestamptz not null
);

alter table reset_codes enable row level security;
`,
  ],
  [
    // Sessions got while the site asked for no passwords (REQUIRE_PASSWORDS=off): they end when it asks again.
    '011_sessions_without_passwords',
    `
alter table sessions add column no_password boolean not null default false;
`,
  ],
  [
    // Pictures brought in to a league's team designs (pictures.ts), named after what's in them.
    '012_design_pictures',
    `
create table design_pictures (
  league_id text not null references leagues(id) on delete cascade,
  id text not null,
  png bytea not null,
  created_at timestamptz not null default now(),
  primary key (league_id, id)
);

create index design_pictures_by_id on design_pictures (id);
alter table design_pictures enable row level security;
`,
  ],
];
