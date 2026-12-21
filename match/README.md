# Playable match

The playable 3D hockey match: a C# core with no Unity code, drawn by Unity, talking
to HockeyManager through two JSON documents. The order of work is in
[docs/playable-3d-build-plan.md](../docs/playable-3d-build-plan.md).

## Layout

```
contract/match.schema.json   MatchSetup and MatchResult: the source of truth for both
fixtures/                    real setups and stat-sim results exported from a league
core/                        HockeyGM.Match (netstandard2.1, no UnityEngine)
  Contract/                  MatchSetup / MatchResult classes and JSON
  Maths/                     Vec2, Vec3, Rng (sim-core's Mulberry32 and deriveSeed), FNV-64
  Rink/                      NHL rink and nets in metres: boards, lines, dots, creases, benches
  Sim/                       Match (60 Hz tick loop), player, puck and team state, intents, results
  Recording/                 recordings (inputs + a state hash per tick), MatchRunner, replay
  Scripted/                  WanderBot and PlaceholderDirector: stand-in inputs until the AI exists
core.tests/                  xUnit tests
harness/                     match-harness: plays setups headless, records, verifies replays
unity/                       the Unity project (Unity 6000.3, URP), once it's pushed
```

The TypeScript side lives with the sim: `packages/sim-core/src/contract.ts` (types generated
from the schema) and `packages/sim-core/src/match.ts` (build a setup from a league game, turn
a stat-sim game into a result, check a result before it's recorded).

## The contract

- **MatchSetup** (server to game): both teams' players with ratings, archetype, traits,
  height, weight and handedness; every unit from the lines (even strength, PP, PK, 4-on-4,
  3-on-3, 4-on-3, extra attacker, shootout); tactics; the starting goalie; back-to-back
  fatigue; the rules (overtime format, shootout, commissioner sliders); difficulty; the side
  a person controls; the seed.
- **MatchResult** (game to server): the same box score a simmed game produces, the play
  events in the simcast's shape (shot locations included), and what produced it
  (`match-core` with its build, or `stat-sim`).

To change the contract: edit the schema, run `npm run contract:types`, mirror the change in
`core/Contract/`, and bump `schemaVersion` if old files can no longer be read. The tests fail
until all three agree.

## Commands

```bash
npm run contract:types                                   # regenerate the TypeScript types
npm run export-match -- --seed 2026 --games 3 --results  # setups (and stat-sim results) into match/fixtures
npm run export-match -- --league league.json.gz --games 1 --controlled home   # from a real league's export
npm run check-match -- match/fixtures                    # schema, consistency and NHL targets
npm run check-match -- <dir> --loose 0.2                 # wider bars for early match-core builds
cd match && dotnet test                                  # C# core tests
npm run match -- play match/fixtures/game-243.setup.json --out /tmp/m   # one game: result + recording
npm run match -- verify /tmp/m/game-243.hgmr             # replay it and compare every tick
npm run match -- batch match/fixtures --out /tmp/b       # every setup, then: npm run check-match -- /tmp/b
```

A full season of stat-sim baselines (`--games 0 --results`, about 150 MB) passes
`check-match` 15/15, so it's the reference the match core's results are held to.

## The core so far (stage 2)

- **Coordinates:** metres, origin at centre ice, x along the rink, y across (benches at +y), z up.
  Home attacks +x in periods 1, 3 and 5, as in the stat sim's shot locations. Unity draws core
  (x, y, z) at (x, z, y).
- **Ticks:** 60 a second, fixed. `Match.Step(TickInput)` advances one. Inputs are each skater's
  `SkaterIntent` (quantized stick axes and buttons, the same for a person and the AI) and, for
  now, `ScriptedEvent`s.
- **Determinism:** every random draw comes from the match seed; `Match.StateHash()` hashes a full
  snapshot. A recording stores the inputs and each tick's hash, so a replay on the same build
  checks itself tick by tick and points at the first tick that differs.
- **Real so far:** periods, overtime by the setup's rules (3-on-3 or sudden death), the shootout's
  place in the game, units from the lines and shift changes through the bench door, faceoffs
  from the faceoff rating, and the full box score, events, game-winner, decisions and stars.
- **Placeholders:** skating (stage 3), goalies holding the crease (stage 6), shift timers (stage 7),
  the shootout's attempts (stage 7), and shots and goals from `PlaceholderDirector` (stage 6).
