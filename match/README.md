# Playable match

The playable 3D hockey match: a C# core with no Unity code, drawn by Unity, talking
to HockeyManager through two JSON documents. The order of work is in
[docs/playable-3d-build-plan.md](../docs/playable-3d-build-plan.md).

## Layout

```
contract/match.schema.json   MatchSetup and MatchResult: the source of truth for both
fixtures/                    real setups and stat-sim results exported from a league
core/                        HockeyGM.Match (netstandard2.1, no UnityEngine); also the Unity package com.hockeygm.match
  Contract/                  MatchSetup / MatchResult classes and JSON
  Maths/                     Vec2, Vec3, Rng (sim-core's Mulberry32 and deriveSeed), FNV-64
  Physics/                   skating limits, bodies, the stick blade, puck flight and bounces, actions with phases
  Rink/                      NHL rink and nets in metres: boards, lines, dots, creases, benches
  Sim/                       Match (60 Hz tick loop), player, puck and team state, intents, results
  Recording/                 recordings (inputs + a state hash per tick), MatchRunner, replay
  Scripted/                  WanderBot and PlaceholderDirector: stand-in inputs until the AI exists
  View/                      MatchFrame (what a viewer draws), puck prediction, the debug hook, PadControl
core.tests/                  xUnit tests
core.compat.tests/           the core compiled as Unity compiles it (Newtonsoft JSON), checked against the fixtures
harness/                     match-harness: plays setups headless, records, verifies replays
unity/                       the Unity project (Unity 6000.3.28f1, URP): the gray box and replay viewer in Assets/Match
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
cd match && dotnet test                                  # C# core tests and the Unity-compat JSON tests
npm run match -- play match/fixtures/game-243.setup.json --out /tmp/m   # one game: result + recording
npm run match -- verify /tmp/m/game-243.hgmr             # replay it and compare every tick
npm run match -- batch match/fixtures --out /tmp/b       # every setup, then: npm run check-match -- /tmp/b
```

A full season of stat-sim baselines (`--games 0 --results`, about 150 MB) passes
`check-match` 15/15, so it's the reference the match core's results are held to.

## Unity (stage 4)

`match/core` is a local package (`package.json`, `HockeyGM.Match.asmdef`) that the Unity project
loads from `Packages/manifest.json` as `file:../../core`, so Unity compiles the same source as
dotnet. dotnet's build output goes to `match/.build/` (`Directory.Build.props`) so Unity never sees
`bin/` or `obj/`. Unity has no System.Text.Json, so inside Unity `ContractJson` uses Newtonsoft
with the same rules; `core.compat.tests` keeps the two identical.

Open `Assets/Match/Scenes/GrayBox.unity` and press Play. `MatchApp` builds everything at runtime:

- **Gray box:** the rink from the core's geometry (lines, circles, dots, creases, boards, glass,
  nets with posts, crossbar and netting, benches), skaters as capsules in team colours with a stick
  and a number (or last name until HockeyManager assigns numbers), the puck.
- **Cameras:** the broadcast camera follows the puck and widens with play; F2 toggles a free camera.
- **Live practice:** you on the home side, everyone else standing still, empty nets, your team wins
  every draw. Control follows a pass to the receiver; RB / Tab switches to the skater nearest the
  puck. **Live game:** the same with the others wandering. The core runs at 60 Hz and Unity draws
  between ticks.
- **Replay viewer:** open a recording from `npm run match -- play <setup> --out <dir>` and scrub it
  forward and back (`ReplayCursor`: keyframes every 10 seconds, every tick checked against the
  recording's hash).
- **Debug overlay (F1):** intended skating direction, action and phase, who has the puck, the loose
  puck's predicted path, and each skater's role, target and decision once the AI fills them in
  (`IDebugSource`, stage 5).

Batch mode (close the editor first):

```bash
Unity.exe -batchmode -quit -projectPath match/unity -executeMethod HockeyGM.Game.Editor.SceneBuilder.Build   # rebuild the scene
Unity.exe -batchmode -projectPath match/unity -runTests -testPlatform EditMode -testResults <file.xml>      # Unity tests
```

## The core so far (stages 2 to 4)

- **Coordinates:** metres, origin at centre ice, x along the rink, y across (benches at +y), z up.
  Home attacks +x in periods 1, 3 and 5, as in the stat sim's shot locations. Unity draws core
  (x, y, z) at (x, z, y).
- **Ticks:** 60 a second, fixed. `Match.Step(TickInput)` advances one. Inputs are each skater's
  `SkaterIntent` (quantized move and aim axes, loft, an action request and buttons, the same for
  a person and the AI) and, for now, `ScriptedEvent`s. An action starts when the request changes
  to it, like a button press.
- **Determinism:** every random draw comes from the match seed; `Match.StateHash()` hashes a full
  snapshot. A recording stores the inputs and each tick's hash, so a replay on the same build
  checks itself tick by tick and points at the first tick that differs.
- **Real so far:** periods, overtime by the setup's rules (3-on-3 or sudden death), the shootout's
  place in the game, units from the lines and shift changes through the bench door, faceoffs
  from the faceoff rating, and the full box score, events, game-winner, decisions and stars.
- **Physics (stage 3):**
  - *Skating:* top speed, acceleration, braking, lean (turn radius = v² / lean, so turns widen with
    speed) and pivot rate from `skating`; backward skating (`Backskate`) at 65% speed; energy, drained
    faster with low `endurance`, scales them all down to 80%.
  - *Puck:* 3D flight with gravity and drag, ice friction, bounces off the ice, boards (livelier) and
    glass, posts and crossbar (ringing in or out), the outside of the net; the mesh holds a puck that
    came in through the mouth; over the glass is out of play. Substeps near the nets are 3 cm.
  - *Bodies:* skaters are circles on the ice with mass from weight; collisions trade momentum; a
    body check adds power from `checking` and knocks a man down if it beats his balance.
  - *Sticks:* the blade sits ahead and to the shooting side, reach from height, and lags the body a
    little. The carried puck wobbles on it, more with speed and pressure, less with `handling`, and a
    big wobble can lose it. A loose puck goes to the nearest blade in reach that can take its speed.
  - *Actions:* wrist, snap, slap, one-timer and backhand shots; forehand, backhand and saucer passes;
    dump, chip, poke check, stick lift, body check and shot block, each with windup, release and
    recovery ticks (`ActionSpec`). Shot speeds by rating sit in NHL ranges (wrist 70-85 mph, slap
    85-105); aim error shrinks with `shooting` / `passing`.
- **Stoppages (stage 4):** a puck in a net or over the glass stops play for 1.5 seconds
  (`MatchPhase.Stoppage`), then a faceoff at centre ice. `MatchOptions` (not recorded) give practice
  games empty nets, no line changes and home faceoff wins.
- **Placeholders:** goalies holding the crease (stage 6), shift timers (stage 7), the shootout's
  attempts (stage 7), shots and goals that count from `PlaceholderDirector` (stage 6), and where
  faceoffs happen after a stoppage (always centre ice until stage 7).
