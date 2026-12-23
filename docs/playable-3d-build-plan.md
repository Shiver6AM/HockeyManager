# Playable games in 3D: build sequence

Written Dec 21, 2026. This plan builds on [playable-games-plan.md](playable-games-plan.md)
and settles its camera question: **the game is fully 3D with a low broadcast camera**,
not a top-down view. It keeps that plan's architecture (a C# match core with no Unity
code, Unity drawing the game, a JSON MatchSetup / MatchResult contract) and its AI design.
It replaces the week-based schedule with an ordered list of stages, each with a clear exit
check, because the timeline doesn't matter here and the order does.

## What changes when the game is 3D

The core still decides everything and Unity only draws it. 3D affects the core in five
places, and they have to be designed in from the first stage, not added later.

| Area | Top-down plan | 3D plan |
| --- | --- | --- |
| Puck | Slides on a 2D plane | Full 3D: height, gravity, spin-free flight, bounces off ice, boards, glass, posts, crossbar and netting. Saucer passes, lifted shots, flip-outs over the glass, deflections and tips all fall out of this. |
| Shots and saves | A shot is aimed at the net | A shot aims at a 3D spot in the net (glove high, blocker low, five-hole). The goalie's save type and success depend on where that spot is and what he can reach. |
| Bodies | Players are dots | Players are capsules with height and weight (from `body.ts`). Checks, board battles, net-front screens and tips use these bodies. A screen is a sightline check from goalie to puck through the bodies. |
| Sticks | Implied | Each skater has a blade position: reach from his height, side from `shoots`. Puck control, poke checks, stick lifts, deflections and receiving passes all use it. |
| Timing | Instant actions | Actions take time: a slap shot has a windup, a pass has a release, a check has a commit. The core models these phases with durations, so the animations in Unity line up with what the core decides and the AI can read and react to a windup. |

The core stays "2.5D": skaters move on the ice plane (x, y), while the puck and the stick
blade have height (z). Gameplay never reads animation data. That keeps headless AI-vs-AI
games, replays and calibration exactly as the original plan describes.

The biggest new cost is **art and animation**. The plan below keeps gray-box placeholders
(capsules with sticks) until the fun check passes, then runs the art track alongside the
later gameplay work.

## Decisions to settle before stage 1

These change what gets built. Each has a recommendation.

1. **Camera:** a low broadcast camera from the side, following the puck and zooming with
   play. An optional camera behind the player can come later. *Recommended: broadcast first;
   the controls are relative to the screen, so the camera has to be fixed before controls are tuned.*
2. **Control:** one skater at a time, switching to the skater nearest the puck on defence
   (EA-style), with an option to lock to one player. *Recommended.*
3. **Input:** gamepad first (Unity Input System), keyboard and mouse second.
4. **Determinism:** doubles in the core with a fixed step, exact replays on the same build.
   If online head-to-head ever happens, use a host-authoritative model, not lockstep, so
   fixed-point maths isn't needed. *Recommended: this keeps 3D puck physics simple.* Keep all
   maths behind the core's own vector types so this can change later.
5. **Platforms:** the browser, inside the website (decided 2026-12-22; first planned for Windows and macOS desktop).
6. **Played-game rules** (which games can be played, minimum difficulty, how much played
   games on easy count toward development) can wait until stage 13.

## Where the work runs

- The C# core, its tests and the headless harness build and run anywhere `dotnet` runs,
  including Claude Code cloud sessions and CI.
- The Unity project needs the Unity Editor on your computer. Claude can write the Unity
  scripts, but opening the editor, setting up scenes, importing assets and playtesting
  happen on your computer.
- So in every stage the core comes first, tested headless, and then the Unity side shows it.

## Repository layout

```
match/
  contract/            MatchSetup / MatchResult JSON Schema (source of truth)
  core/                HockeyGM.Match: C# class library, netstandard2.1, no UnityEngine
  core.tests/          xUnit: physics, rules, AI scenario tests, failure checks
  harness/             dotnet console app: plays N headless games, writes box scores and recordings
  unity/               Unity project (URP); uses core/ as a local package, source shared
tools/
  export-match.ts      builds MatchSetup files from a real league game
  check-match.ts       compares harness box scores with the calibrate targets
```

The core targets netstandard2.1 so the same source compiles in Unity and in plain `dotnet`.
TypeScript types for the contract are generated from the schema, so the server and the
core can't drift apart.

## Build stages

Each stage ends with an exit check. A stage isn't done until its check passes, and every
failure check from the original plan is added in the stage that builds the behaviour it covers.

### Stage 1: Contract and export (done)

Built as described below; see [match/README.md](../match/README.md). Jersey numbers are
`null` until HockeyManager has them.


- Write the MatchSetup schema. Per player: id, name, position, `shoots`, ratings, archetype,
  traits, height, weight, fatigue, injury. Per team: lines from `Lines` (forwards, defence,
  goalies, PP, PK, 4-on-4, 3-on-3, 4-on-3 PP, 3-man PK, extra attacker, shootout order),
  `Tactics`, colours, abbreviation. Plus rules (regular season or playoff OT, shootout),
  difficulty, which side the person controls, seed.
- Write the MatchResult schema: the existing `BoxScore` exactly, plus an event log in the
  existing `PlayEvent` shape (shot locations included), the seed, the core's build version,
  difficulty, and an input-recording hash for replays.
- `tools/export-match.ts`: export real MatchSetups from a league, and commit a few as fixtures.
- `tools/check-match.ts`: read harness box scores and score them against the same targets
  `npm run calibrate` uses.
- **Exit:** a fixture MatchSetup round-trips through C# and TypeScript; a hand-made MatchResult
  passes `check-match.ts`.

### Stage 2: Core skeleton (done)

Built; see [match/README.md](../match/README.md). Until stages 3, 6 and 7 replace them, skating,
goalies, shift changes, shootout attempts and shots come from simple placeholders.


- Fixed 60 Hz step, a seeded random number generator per match, game clock, periods.
- Rink geometry at NHL dimensions: 200 × 85 ft, 28 ft corner radius, goal lines, blue lines,
  faceoff dots, creases, benches and penalty boxes, nets as solid shapes (posts, crossbar,
  frame, mesh).
- State model: skaters, goalies, a 3D puck, possession, an event log, and a state snapshot
  that can be serialized each tick.
- Input model: a person's input and an AI's input go through the same `SkaterIntent`
  (move vector, stick action, button presses), so the AI never has abilities a person
  doesn't (the original plan's difficulty rule).
- Harness: run an empty match, write a recording (snapshots plus inputs) and a MatchResult.
- **Exit:** two runs with the same seed produce identical recordings, byte for byte.

### Stage 3: Physics (done)

Built; see [match/README.md](../match/README.md). The exit checks are in
`match/core.tests/PhysicsTests.cs`. Stoppages after the puck leaves play stay a placeholder until stage 7.


- **Skating:** top speed, acceleration, turn rate, stopping distance and backward skating
  from `skating`; a bigger turn radius at speed; fatigue from `endurance` lowers all of them.
- **Puck:** 3D flight with gravity, ice friction, bounces off the ice, boards and glass
  (different restitution), posts and crossbar ringing out or in, the net mesh catching it,
  over the glass = out of play.
- **Bodies:** capsule collisions between skaters, mass from weight; checks move momentum,
  with `checking` adding power and balance.
- **Sticks:** the blade position follows the player's movement and handedness. Puck control
  is a state: carried on the blade with wobble that grows with speed and pressure and shrinks
  with `handling`. Loose pucks are picked up within reach.
- **Actions with phases:** wrist shot, snap shot, slap shot, one-timer, backhand, forehand
  and backhand pass, saucer pass, dump, chip, poke check, stick lift, body check, shot block.
  Each has windup, release and recovery times; speed and accuracy come from the ratings in
  the original table.
- **Exit:** physics tests pass: a million random shots never leave the rink without going over
  the glass; posts and crossbars bounce plausibly; shot speeds by rating fall in NHL ranges
  (wrist about 70–85 mph, slap about 85–105 mph).

### Stage 4: Unity gray box and replay viewer (done)

Built; see [match/README.md](../match/README.md). The exit check runs headless in
`match/core.tests/ViewerTests.cs` and through the app's live mode in the Unity EditMode tests
(`match/unity/Assets/Match/Tests`); the hands-on gamepad check is yours in the editor.


Unity comes in as early as this, as a viewer for the core, because the AI is much easier to
debug when you can watch it in 3D.

- Unity project (URP), core as a local package. A gray-box rink with lines, nets and boards.
- Skaters as capsules in team colours with a stick and a number above them; the puck as a
  small cylinder.
- Broadcast camera following the puck; a free camera for debugging.
- **Replay viewer:** load a harness recording and scrub it forward and back.
- **Live mode:** run the core in Unity at 60 Hz, draw between ticks, and drive one skater
  with a gamepad.
- Debug overlay: each skater's role, target spot and current decision; the puck's predicted
  path; possession.
- **Exit:** you can skate a capsule around, carry the puck, pass to a still teammate and score
  on an empty net with a gamepad, and replay a headless game in 3D.

### Stage 5: Team AI, roles and positioning (done)

Built; see [match/README.md](../match/README.md#the-team-ai-stage-5). The exit scenarios are in
`match/core.tests/AiTests.cs`, along with a full game on each fixture held to the failure checks.


The original plan's layers 1, 2, 3 and 5.

- Team brain at 5 Hz: possession, zone, strength, score, time, fatigue picks the situation.
- Role assignment with the Hungarian method already used in `lines.ts` (ported to C#), with
  hysteresis and minimum hold times.
- Anchor spots per role and situation, the 2 m influence map, steering (arrive, pursue,
  intercept, separation, boards avoidance) within skating limits.
- The person's skater is a fixed role input, so teammates fill the other roles around him.
- **Failure checks added here:** swarming, double-chasing, jitter.
- **Exit:** scenario tests for breakout, neutral-zone regroup, forecheck and defensive-zone
  coverage pass the swarming, double-chase and jitter checks.

### Stage 6: Puck decisions, contact, and the basic goalie (done)

Built; see [match/README.md](../match/README.md#puck-decisions-contact-and-the-goalie-stage-6).
Tests are in `match/core.tests/AiTests.cs` (`PuckPlayTests`, and the full games now held to the
new checks). 40 AI-vs-AI games are within 30% of the targets for goals, shots, attempts, save %
and blocks. Not done here: defenders taking passing lanes, and line change as a carrier option
(it comes with shifts in stage 7).


- Puck carrier options scored at 4–10 Hz by rating: shoot (with a target spot in the net),
  each pass (including saucer and stretch), carry, protect, dump, chip, change.
- Defenders' stick and body play: poke checks, stick lifts, body checks, shot blocks,
  taking passing lanes.
- **Goalie, basic:** stays on the angle arc, sets depth by shooter distance, follows passes
  after a reaction delay from `reflexes`, chooses a save type by target spot (glove, blocker,
  pad, butterfly, stick), and the outcome depends on reach, reaction and shot speed; rebound
  direction comes from `rebounds`. Screens: the reaction delay grows when bodies block the
  sightline. Glove side comes from `shoots`.
- **Failure checks added here:** robotic perfection, ping-pong passing, stuck on the boards.
- **Exit:** full AI-vs-AI games with no rules run headless, and shots, goals and save
  percentage are within about 30% of the calibrate targets.

### Stage 7: Rules and game flow (done)

Built; see [match/README.md](../match/README.md#rules-and-game-flow-stage-7). Tests are in
`match/core.tests/RulesTests.cs`; `match-harness soak` plays 1,000 games with no stuck states or
too many men, about 6 offsides and 5.7 icings a game, 2.8 power plays a team, 2.9 goals and 28
shots a team, and shifts of 46 s (forwards) and 49 s (defence). Calibration is close rather than
exact (power-play scoring and assists per goal are low), with the tuning constants named as
hooks for the difficulty sliders to come.

- Faceoffs (the faceoff rating, as in the sim today), offside with tag-up and delayed offside,
  hybrid icing, puck out of play, goalie freezes, stoppages.
- Penalties: contact events and `discipline` decide tripping, hooking, slashing, interference,
  holding and roughing. Penalty box, PP and PK strength, delayed penalty with the goalie pulled.
- The bench: line changes from fatigue and the line deployment settings in `Tactics`, only
  near the bench, never the last defender while the other team is attacking; PP, PK, 4-on-4
  and 3-on-3 units from `Lines`.
- Overtime by the rules in MatchSetup, shootout using `Lines.shootout`, pulling the goalie
  late using `Lines.extraAttacker`.
- **Failure checks added here:** rules blindness, bad line changes.
- **Exit:** 1,000 headless games complete without stuck states; offside, icing, penalties
  per game and shift lengths are within the calibrate tolerances.

### Stage 8: Playable gray-box game, and the fun check (built; fun check pending)

Built; see [match/README.md](../match/README.md#controls-camera-and-heads-up-display-stage-8).
Mouse and keyboard as well as a gamepad, with a skill stick on the middle mouse button (or the
right stick): the blade follows the mouse around the skater, so sweeps deke, a pull back winds
up and a flick forward shoots. Protect, call for the puck, pass into space, charge shots and a
heads-up display with the strength and pass target. Tests are in
`match/core.tests/ControlTests.cs`; headless rates are where stage 7 left them.

**Order from here (agreed with the owner):** stages 10 and 12 come next, since they change little
of what the fun check judges; the owner's fun check happens before stage 9 (art and animation,
whose blend trees are keyed to the core's speeds and action timings) and before the final stage
11 calibration pass.

- Controls: skating, a pass to the best-scored teammate or in a direction, shooting with
  charge (wrist or slap by hold time), one-timer, deke and protect, poke check, body check,
  switching player, and a "call for the puck" button that asks the AI carrier to pass.
- Camera tuning for the broadcast view; input relative to the camera.
- Minimal heads-up display: score, clock, strength, who is controlled.
- **Fun check:** a full 5-on-5 game with one controlled skater is fun for 10 minutes; the
  swarming and double-chase checks pass; headless games are within about 20% of NHL rates.
  If it isn't fun, tune controls, camera and physics before going on; the stages after this
  are the expensive ones.

### Stage 9: Art and animation (players done)

The players (9a to 9d) are built; see
[match/README.md](../match/README.md#players-models-and-motion-stage-9).

Built in Blender (scripts in `match/art`, so every model can be rebuilt), one PR per part. The motions
and their sources are in [hockey-motion-notes.md](hockey-motion-notes.md).

- **9a, the models:** one rigged skater and one goalie with equipment (helmet, visor or cage, gloves,
  pants, socks, skates, stick; pads, blocker, trapper, mask), scaled by height and weight. Separate
  material slots for every piece the customization stage colours, and UVs laid out for patterns, crests,
  names and numbers.
- **9b, movement and blending:** a skating blend space (glide, stride, crossover, tight turn, backward
  C-cuts, stops, pivots) driven by the core's velocity and acceleration. One stride clock shared by all
  the skating motions, so blends never slide or pop a foot; edges and lean come from the real force.
- **9c, the upper body:** shots, passes, pokes, checks and dekes layered over the legs, each timed to its
  windup, release and recovery in `ActionSpec`; hands and stick by IK to the core's blade, always.
- **9d, the goalie and contact:** stance, shuffle, T-push, butterfly, slide, recovery and saves; checks,
  falls and getting up.
- **Exit:** a replay with full animation has no visible stick-puck mismatch and no sliding feet at
  normal speed.

### Stage 9.5: Menus and heads-up display (done)

Built, with the arena's look; see [match/README.md](../match/README.md#interface-and-arena-stage-95).

A proper interface in place of the debug text: a score bug, the clock and penalties, who you control and
who a pass goes to, shot power, line changes, stoppage and goal banners; main menu, team select,
settings (camera, controls, difficulty, period length), pause, and the box score between periods.

- **Exit:** a whole game from launch to the final box score without seeing debug text.

### Stage 9.6: Team customization (done)

Built, in the game and in the web app; see
[match/README.md](../match/README.md#team-designs-stage-96).

From the owner: unique logos and uniforms, taking after the NHL games' uniform editor and Call of Duty's
emblem editor.

- **Logo editor:** layers of shapes, letters and symbols that move, scale, rotate, flip, reorder, group
  and mirror, each with a solid or gradient fill, outline and transparency.
- **Uniform editor:** home, away and third. Jersey (base, yoke, sleeves, hem, collar, stripe and pattern
  sets, crest and shoulder patches, number and name font), socks, pants, gloves, helmet, skates, tape
  and stick; goalie pads, blocker, trapper and mask. Patterns take their own colours, gradients and
  transparency, and team colour schemes apply to everything at once.
- **Saved as data, not pictures:** a small JSON design (layers and choices) drawn the same way by the web
  app and by Unity, so it fits the league document and Render's bandwidth. It extends the contract's
  team `colors`.
- **Failure checks:** the two teams can always be told apart on the ice; numbers stay readable; a design
  has a size and layer limit.
- **Exit:** a design made in the editor looks the same on the web and on the ice.

### Stage 10: Tactics, special teams, archetypes and the full goalie (done)

Built; see [match/README.md](../match/README.md#tactics-special-teams-archetypes-and-the-full-goalie-stage-10).
Tests are in `match/core.tests/TacticsTests.cs`.

- Turn the existing `Tactics` into playbooks: forecheck (aggressive, balanced, trap), offence
  style (cycle, crash, perimeter, rush), PP formation and PK strategy. The PP and PK `Slot`
  definitions in `systems.ts` (point, half wall, bumper, flank, net front) become the role
  anchors for those situations directly.
- Archetype and trait weights in puck decisions and positioning (a Sniper drifts to shooting
  spots, a Shutdown D rarely pinches, a Net-front trait stands in front).
- Full goalie: anticipation on cross-crease passes, `mental` getting worse after goals
  against and late in games, playing the puck behind the net.
- **Failure checks added here:** exploits, with the exploit bots.
- **Exit:** a PP against a PK box scenario scores at NHL-like rates for each formation; each
  team's tactics are visible in play.

### Stage 11: Calibration and failure checks at scale (done)

Built; see [match/README.md](../match/README.md#calibration-stage-11-core-0130). 1,200 unseen games: 13 of 15 stats inside the
calibrate tolerances, with assists a goal (1.56 against 1.70) and games to overtime (16% against 23%) a little
low; the owner's note is that near is fine, since difficulty sliders come later. The failure checks and the whistles are
held as a set in `match/core.tests/CalibrationTests.cs`. Still open: the repo has no hosted CI to run them in.

- Run 1,000 or more headless games with exported real rosters, check them with
  `check-match.ts`, and tune until every stat is inside the current calibrate tolerances.
- Tighten every check in the failure table as a set; add them to CI so tuning changes can't
  quietly break one.
- **Exit:** the original plan's "done" calibration check passes.

### Stage 12: Difficulty and teammate support (done)

Built; see [match/README.md](../match/README.md#difficulty-and-teammate-support-stage-12). Tests are in
`match/core.tests/DifficultyTests.cs`. All-star and superstar are about level for the scripted player.

- Difficulty changes reaction delay, rethink rate, decision noise, doubling speed and
  goalie anticipation, never abilities.
- Teammates get open when the person has the puck; the scripted "human" test.
- **Failure checks added here:** stat inflation (box scores per difficulty compared with
  the sim's), teammates ignoring you.
- **Exit:** at each difficulty, a scripted player gets results in the expected range.

### Stage 13: HockeyManager integration (done)

See "Changes to HockeyManager" below for the server and web side.

- Unity: sign in to a league, list the games you can play, download the MatchSetup, play,
  upload the MatchResult. If the upload fails, keep the result and retry.
- **Exit:** a manager picks a scheduled game in the web app, plays it in the desktop app, and
  it shows up in standings, stats and box scores like a simmed game.
- Left out: injuries in played games, how much played games count toward development, and a web link that
  opens the app (it needs an installer: stage 15).

### Stage 14: Presentation (done)

Built; see [match/README.md](../match/README.md#sound-replays-and-the-building-stage-14). Tests are in
`match/core.tests/SoundTests.cs` and `match/unity/Assets/Match/Tests/EditMode/ShowTests.cs`.

- Arena: ice with markings and scuffs, boards with team logos and ads, glass, benches,
  scoreboard, a crowd (simple animated cards or low-detail models), lighting.
- Team logos: export the web app's generated logos as textures for centre ice and the boards.
- Audio: skates, puck, posts, boards, crowd reacting to chances, goal horn and song. The
  existing Hockey GM Sound Board artifact is a starting point.
- Broadcast package: scorebug, goal and penalty banners, instant replay of goals (from the
  recording), intros, three stars.
- Menus and settings in Unity: controls, camera, difficulty, audio.

### Stage 15: The match in the website (done)

Changed on 2026-12-22: the owner wants one program, not a website and a desktop app. So the match becomes a Unity Web
build that opens from the league's Play page, in place of installers.

- A Web build of the same project: no threads and no local files, and the graphics turned down to suit a browser.
- The Play page opens it already signed in, with no code to type, and the result goes straight back to the league.
- The files (23 MB) are cached by the browser and kept off Render's bandwidth, on the repository's `ice-builds` branch; the build version is stamped into every
  MatchResult, and the server refuses results from versions that are too old (done in stage 13).
- The Windows build stays for development and checking.
- Playtesting with your league's managers: rate each game for fun, fairness and whether the
  AI felt smart.

### Stage 15.5: Cleanups from the owner (done)

Asked for by the owner on 2026-12-22, to come straight after stage 15 and before anything else.

- **Goalie masks** in the shape of modern ones (a close shell with a defined chin and brow, and the sides swept back),
  with cat-eye cages. The mask's painted sheet and its artwork have to keep fitting (`Kit.Mask`, `sim-core/src/design.ts`).
- **Nets** shaped like real ones, not boxes: rounded posts and crossbar, the frame's curved base and its shallower top
  shelf, and the mesh hanging from it. The puck's idea of the net in the core has to agree with what's drawn.
- **The puck** as in EA's NHL games: black, close to its real size, with a small soft shadow that shows where it is. The
  orange disc, halo and trail go; after the first playtest it was too hard to see, and this went too far the other way.
- Found on the way: skaters could skate through the goal frames. They're solid now, and the AI goes round them (core 0.15.0).

### Stage 15.6: The equipment, in detail (done)

Asked for by the owner on 2026-12-22. Every piece a skater or goalie wears, remodelled from photographs of the real thing the way the mask was, in as
many passes as it takes: helmet and visor, gloves, skates, stick, pants, shin pads and socks, jersey; the goalie's pads, blocker, trapper, skates and
stick. The team designer's sheets have to keep fitting. Built that way, with a lighter model of each man for playing distance (match/README.md).

### Stage 15.7: One hand on the stick (done)

Asked for by the owner on 2026-12-22. Skaters hold the stick in both hands all the time and shouldn't. Work out from real play when a man
takes a hand off (chasing, backchecking, reaching to poke, fending off) and when he keeps both on (in the play, ready for a pass or shot), animate it,
and give the player a one-handed poke and one-handed defending of their own. Built as `core/Physics/Grip.cs` and a held poke button (match/README.md).

### Stage 15.8: The second playtest (done)

The owner's notes of 2026-12-22: players leave easy pucks and give up the blue line, stand on the puck and pass it round on the power play, never shoot from
the point, and defend from a distance; shots are too easy to miss; everybody is hunched over. Built as `core/AI` changes, screens and tips in
`Match.Shots.cs`, aim assist, and an upright stance (match/README.md). Also a bigger mask preview, and PNG and SVG pictures on the mask. From here on the web build is parked: only the Unity version gets changes.

### Stage 15.9: The goalie's body, a heavier puck (done)

Also the owner's: pads bent at the knee in the butterfly, no RVH or edge work, and every save died and was frozen; boards like rubber; dump-ins on a clear
break. The goalie now has physical gear, stances and edges, and the puck bounces by what it hits (match/README.md).

### Stage 15.10: Hits worked out from the collision (done)

A hit is the collision itself: both men's weight, speed and angle, the hitter's checking, strength and balance, and whether he saw it coming. It ends in a bump, a
stumble, a fall, or for the hardest a ragdoll.

### Stage 15.11: Timed faceoffs, no more chip and chase, a bigger design library (done)

From the third playtest. A draw is timed against the drop and picked like rock, paper, scissors (pull, tie up, sweep). The computer keeps the puck off a draw instead of chipping it out,
and players knock slow pucks out of the air. In the editor shapes bend like text and letters have a size slider; 26 fonts and 214 shapes.

### Stage 15.12: Built for a controller (done)

The owner expects matches to be played on a gamepad, with mouse and keyboard for the manager's side of the game. A layout like other hockey games', prompts for the device in use,
menus that work from the pad, and vibration. Mouse and keyboard stay as a second way to play.

### Stage 15.13: Goalies who can be beaten, and players who look like players (done)

From the fourth playtest. Goalies stay on the post facing out with the puck behind them, have to recover from a save, and can lose their net. Skaters have an easy stride and an all-out one,
hold the stick as players do, and handle the puck and shoot (standing, in stride, first time) as in the clips in `hockey-motion-notes.md`. A hand comes off the stick only for skating all out or for a lane in his own end.

### Stage 15.14: Light, ice, cloth and the building (done)

The art pass the owner asked for: ice that reflects, lamps and a television picture, jerseys with a weave, folds and sewn numbers, faces, a full two-deck building and men on the benches.

### Stage 15.15: Shots that look like shots (done)

From the fifth playtest. Every shot rebuilt as a whole-body motion from slow-motion video: side on, a stride at the net, hips then shoulders then hands, and a held finish. A drawn-back puck still gets a real swing.

### Stage 15.16: The skill stick, as hockey games have it (done)

From the sixth playtest. The right stick is relative to the player, not the screen: left and right handle the puck to his own left and right (the screen's, for the away team), up shoots, down then up is a slap shot, down and let go is a fake.

### Stage 15.17: The toe drag (done)

Asked for by the owner. The right stick rolled around the bottom from his forehand, or clicked in and pulled down, hooks the puck with the toe of the blade and pulls it in to his feet; up from there is a quick shot, never a slap shot.

### After stage 15: the whole game in Unity

Asked for by the owner on 2026-12-22, separately and once the stages above are done: Hockey GM as a standalone Unity
game, management screens and all. It needs a plan of its own first. The questions that shape it: whether the season
engine (`sim-core`, TypeScript) is ported to C# or runs beside the game, whether leagues with friends stay on the
server, and the order the 28 web pages are rebuilt in. The website and its browser match carry on meanwhile.

## Changes to HockeyManager

These are server and web changes, built in stage 13 except where noted. Each gets its
own `phaseNN` test file, as usual.

- **Jersey numbers** (needed by stage 9): a `number` on `Player`, assigned on signing with
  no duplicates within a team, with a migration that fills them in for existing saves.
- **Playable games:** a flag on `ScheduledGame` set when a manager chooses to play it, with
  a deadline. When the league reaches that day, the sim waits for the result until the
  deadline, then sims the game as usual. The rest of the day's games are simmed normally.
- **Endpoints:** list my playable games; get a game's MatchSetup (built by the same code as
  `export-match.ts`); submit a MatchResult.
- **Result checks:** reject impossible results (score and goal events disagree, players who
  weren't dressed, time on ice over the game length, too many shots), the wrong build
  version, or a result after the deadline.
- **Desktop sign-in:** the app signs in through the web app (a one-time code shown on the
  web page, entered in the app) and gets a session token through the existing `sessions` table.
- **Web app:** a "Play this game" button on upcoming games for your team, and a link that
  opens the desktop app at that game.
- **Played-game rules:** commissioner settings for minimum difficulty, and how much played
  games count toward development.

## Order at a glance

```
1 Contract ─ 2 Core skeleton ─ 3 Physics ─ 4 Unity gray box ─ 5 Team AI ─ 6 Decisions + goalie
  ─ 7 Rules ─ 8 Playable gray box + FUN CHECK
                  │
                  ├─ 9 Art and animation ───────────────────────────────┐
                  └─ 10 Tactics + full goalie ─ 11 Calibration ─ 12 Difficulty ─ 13 Integration ─ 14 Presentation ─ 15 In the website
```

## First steps

1. Settle the six decisions above.
2. Install the .NET 8 SDK and Unity 6 (LTS) on your computer.
3. Stage 1 in a Claude Code session: the contract schema, `export-match.ts`, fixtures and
   `check-match.ts`. This needs no Unity and can be done in the cloud.
