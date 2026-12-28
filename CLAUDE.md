# Hockey GM: notes for Claude Code

A multiplayer hockey management web game (32-team league, friends manage teams, AI runs
the rest). See README.md for features and DEPLOY.md for hosting.

## Layout

```
packages/sim-core/   pure TypeScript sim, no I/O. Deterministic: seeds come from league seed + season + game id
packages/server/     Fastify + tRPC 11, PGlite locally, Postgres (Supabase) in production
packages/web/        React + Vite + TanStack Query + Tailwind v4
match/               playable 3D match: contract schema, fixtures, C# core (see match/README.md)
season/              the season engine in C#, with solo leagues and their saves in core/Leagues, for the standalone version (see season/README.md)
tools/               calibrate.ts, dynasty.ts, demo.ts, export-match.ts, check-match.ts, contract-types.ts
docs/                screenshots, playable-games-plan.md (in-game AI plan), playable-3d-build-plan.md (3D build order)
```

Key places:

- Ratings and core types: `sim-core/src/types.ts` (SkaterRatings, GoalieRatings, HiddenTraits)
- Game engine: `sim-core/src/game.ts`; lines and the Hungarian assignment: `lines.ts`, `roster.ts`
- Season assessment: `performance.ts` (`ROLE_WEIGHTS` per archetype); scouting: `scouting.ts`; coachability: `skills.ts`
- League storage: `server/src/state.ts` (`readLeague`, `saveLeague`, hot/cold split, skips unchanged writes),
  `server/src/advance.ts` (`mutateLeague`, versioned optimistic writes), `codec.ts` (Brotli pack/unpack)
- Migrations: `MIGRATIONS` in `server/src/schema.ts`, run on startup. Add a new numbered entry; never edit old ones
- tRPC routers: `server/src/routers/`; pages: `web/src/pages/`; live refresh: `web/src/live.ts`

## Storage model

The live league is one JSON document, cached in memory and written with a version check.
Box scores live in the `box_scores` table (`box_z`, compressed); the archive (career stats,
retired players, team designs) is in `archive_z` and written only when it changes. Render bandwidth
matters: don't add per-request work that writes the league or sends large payloads.

## Commands

```bash
npm install
npm run dev                          # API on 3001, web on 5173
npm run typecheck
npm run test:changed                 # only the tests your changes can affect, in every suite, one line each: use this
npm run test:map                     # measure again which lines each test runs (all suites, editor open; commit first)
npx vitest run packages/sim-core     # a whole suite, only when test:changed asks for it; the two halves separately
npx vitest run packages/server
npm run calibrate                    # 10 seasons vs NHL figures; `npm run calibrate -- 25` for 25
npx tsx tools/dynasty.ts 10 7        # long-run stability
npm run contract:types               # after editing match/contract/match.schema.json
npm run career:web                   # after editing the skill web in docs/pro-career-web.html
cd match && dotnet test              # C# match core (needs the .NET 8 SDK)
cd season && dotnet test HockeyGM.Season.sln   # C# season engine
npm run season:types && npm run season:fixtures   # after changing a type a league document uses
npm run season:check                 # both season engines on the same leagues: documents, games, and whole years with managers
npm run season:fixtures              # after any change to the sim, once its C# twin in season/core/Engine has it too
# Unity tests (editor closed): Unity.exe -batchmode -projectPath match/unity -runTests -testPlatform EditMode -testResults <xml>
npm run match -- batch match/fixtures --out <dir>   # play setups headless with the C# core
```

In the sim, use `detmath.ts` for exp, log, pow, sin and cos, never `Math`'s: the C# engine has the same routines, and
results have to match to the last digit.

Before finishing a change to the sim, run calibrate and keep every stat inside tolerance.
Tests that depend on random rosters must pick players deliberately (e.g. the skater with the
most games, healthy defencemen) rather than assume a fixed one; several flaky tests were
fixed that way.

## Workflow

- Work on a feature branch, never directly on `main`. `main` auto-deploys to Render.
- Open a pull request when the work is done, with a short summary and how it was tested.
- Merge only when the owner says "merge". Exception, by the owner's standing instruction: the playable-match
  stages in `docs/playable-3d-build-plan.md` run on their own, one PR per stage, and Claude merges each
  stage's PR itself once every test passes. The same goes for the stages of the standalone port in
  `docs/unity-standalone-plan.md` (S1, S2...), up to S5, where the owner approves the first screens. (Merging `main` redeploys the live game on Render.)
- Test with `npm run test:changed` and don't run whole suites for a change that can't reach them (the owner's rule). It goes by
  the lines each test really ran (`tools/tests/map.json.gz`) and widens by itself for shared settings, fixtures and test helpers.
  It prints only failures. Measure again with `test:map` after big moves of code, or when it says a lot is "not measured yet".
- Keep tests passing and add a test file per feature (`packages/server/test/phaseNN.test.ts`).

## Never commit

- `.env`, `DATABASE_URL`, or any connection string or password (the repo is public).
- `.data/` (local PGlite database).

## Playable games (planned)

`docs/playable-games-plan.md` is the plan, and `docs/playable-3d-build-plan.md` the stage-by-stage build order for the 3D version: a C# match core with no Unity dependencies,
rendered by Unity, talking to this server through a JSON MatchSetup / MatchResult contract.
The statistical sim keeps playing every unplayed game. Stages 1 (the contract), 2 (the core
skeleton: tick loop, rink, state, recordings), 3 (physics: skating, puck, bodies, sticks,
actions), 4 (Unity gray box, live mode, replay viewer; Unity project in `match/unity`), 5 (team AI:
situations, roles, positioning, steering), 6 (puck decisions, defensive plays, shots and the
basic goalie), 7 (rules and game flow: offside, icing, penalties, line changes, the goalie
pull, the shootout), 8 (controls with a mouse skill stick, camera, heads-up display; the
owner's first playtest led to 0.12.1), 9 (player models from
`match/art/build_models.py` and computed motion in `SkaterMotion`), 9.5 (menus, HUD and arena: `match/unity/Assets/Match/Runtime/Ui`), 9.6 (team designs: `match/core/Design` and its twin
`sim-core/src/design.ts`, the web editor in `web/src/design`), 10 (tactics, special teams, archetypes, the
full goalie), 11 (calibration: `match/core.tests/CalibrationTests.cs`; read `match-harness soak`'s whistles beside `check-match`), 12 (difficulty, teammate support, a Windows build for playtests), 13 (league games:
`server/src/play.ts`, `web/src/pages/Play.tsx`, `match/unity/Assets/Match/Runtime/League`), 14 (sound made in `match/core/Sound`, goal replays, the arena) and 15 (the match
inside the website as a Unity Web build: `packages/web/public/ice`, `Runtime/Web`, `npm run ice`) and 15.5 (net shape in `NetGeometry`, solid nets, the goalie mask, a plainer puck) and 15.6 (every piece of equipment remodelled in `match/art/build_models.py`, in a close-up and a lighter build) and 15.7 (one hand on the stick: `match/core/Physics/Grip.cs`, held poke and sweeps) and 15.8 (the second playtest: loose pucks, the blue line, point shots, tips, aim assist, an upright stance; `match-harness habits`) and 15.9 (the goalie's gear, stances and edges in `GoalieGear` and `Match.Saves.cs`, a heavier puck, surfaces by material; `match-harness goalies`) and 15.10 (hits worked out from the collision in `BodyContact`, drawn by `Ragdoll.cs`; `match-harness hits`) and 15.11 (timed faceoffs in `Match.Faceoff.cs`, pucks gloved down in `Match.Glove.cs`; `match-harness draws`) and 15.12 (built for a gamepad: layouts in `match/core/View/PadLayout.cs`, `Device.cs` and `Rumble` in Unity, menus from the pad) and 15.13 (goalies who recover and lose their net in `Match.Goalie.cs`, `AI/Breakaway.cs`, an all-out stride, hands on the stick by `Physics/Grip.cs`, handling and shots matched to video) and 15.14 (the art pass: shaders in `Resources/Shaders`, `Lens.cs`, `IceMirror.cs`, `ArenaView.cs`) and 15.15 (shots as whole-body motions in `ShotMotion.cs`, from slow-motion video) and 15.16 (the skill stick as hockey games have it: `match/core/View/SkillStick.cs`) and 15.17 (the toe drag: `SkillStick.Drag`, `SkaterMotion`) and 15.18 (bumps, boards and nets: `Match.Bumps.cs`) and 15.19 (deeper edges in `SkaterMotion`) and 15.20 (looks: `match/core/Design/Look.cs`, `LookEditor.cs`, hair grown in `build_people.py`; the team editor by gamepad in `StudioPad.cs`) and 15.21 (faces, crowd, benches, the scoreboard strip, and the numbers: `Sway.cs`, `Fans.cs`, `BenchTrim.cs`, `HudView.cs`, `TeamBrain.Shape`) and 15.22 (heads from scans of real people, hair that swings and the face customizer: `match/art/scan`, `Skull.cs`, `People.cs`, `Sway.cs`, `LookEditor.cs`) and 15.23 (arms with a body's limits: `Arm.cs`, `ArmTests`, shots and stickhandling set again from video; shot poses are data in `Resources/Players/Shots.txt`, with what's changed in the animation studio, `Ui/MoveStudio.cs`, on top: `Moves.txt`) and 15.24 (joint limits in `Joints.cs`, sewn jerseys in `match/core/Design/Needle.cs`, gear remodelled from photographs) and 15.25 (sticks, arms and legs that collide, with a slider: `Limbs.cs`, `Match.Limbs.cs`, `Post.cs`) and 15.26 (shots aimed at a spot on the net: `match/core/View/ShotPicker.cs`, `AimMark.cs`) and 15.27 (penalties with a cause, flip dumps, pinning: `Match.Rules.cs`, `Match.Pins.cs`; `match-harness fouls`) and 15.28 (fights: `Match.Fight.cs`, `AI/Brawler.cs`, `SkaterFists.cs`, `season/core/Careers/Scraps.cs`; `match-harness brawls`) and 15.29 (the evening before a game: `PreGame.cs`, `LightShow.cs`, `Ui/PreGameHud.cs`; each team's record and everybody's season come in the match setup) are built.
Pro career, a mode of its own (`docs/pro-career-plan.md`), is built through stage 7: the farm, junior, Europe and playing for his country (`season/core/Careers/Elsewhere*.cs`), the twelve ways to begin (`Openings.cs`), and how it ends and what comes after (`Ending.cs`, `Becoming.cs`, `OtherLife.cs`, `Succession.cs`) (scenes in `SceneBook*.cs` and, to look at, `Moments.cs`, `CareerStills.cs`, `ClipFilm.cs` and `StageFilm.cs`; see `season/README.md`): `season/core/Careers`, `match/core/Career`, `Sim/Match.Skills.cs`, `Match.Minds.cs`, `Match.Calls.cs`, `Match.Moves.cs` and `Match.Callings.cs` (`match-harness skills` measures them), `View/CallMenu.cs`, `Runtime/Career`.
The standalone version's league screens (S5) are in `match/unity/Assets/Match/Runtime/Gm`, over `season/core/Leagues`; see `season/README.md`. The Unity editor can stay open: drive it with the `unity` command (recompile, tests, play, pictures, builds).
The game updates itself from GitHub releases (`match/core/Upkeep`, `Runtime/Updater.cs`, `match-harness release`): see "Making a release" in `match/README.md`; publish one only when the owner says to.
The web build is parked at core 0.16.0 by the owner (2026-12-22): work on the Unity version only, and don't publish a web build until asked. Next is a plan for porting the whole game to Unity; see `match/README.md`. Stage 1:
`match/contract/match.schema.json` is the source of truth; `sim-core/src/contract.ts` is
generated from it and `match/core/Contract/` mirrors it in C#.
