# Playable match

The playable 3D hockey match: a C# core with no Unity code, drawn by Unity, talking
to HockeyManager through two JSON documents. The order of work is in
[docs/playable-3d-build-plan.md](../docs/playable-3d-build-plan.md).

## Layout

```
contract/match.schema.json   MatchSetup and MatchResult: the source of truth for both
fixtures/                    real setups and stat-sim results exported from a league
core/                        HockeyGM.Match (netstandard2.1, no UnityEngine): Contract/ so far
core.tests/                  xUnit tests: every fixture reads and writes back unchanged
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
cd match && dotnet test                                  # C# contract round trip
```

A full season of stat-sim baselines (`--games 0 --results`, about 150 MB) passes
`check-match` 15/15, so it's the reference the match core's results are held to.
