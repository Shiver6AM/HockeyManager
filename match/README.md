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
  AI/                        the team AI: team brain, roles, anchors, influence map, steering, failure checks
  Scripted/                  WanderBot (test input) and PlaceholderDirector (scripted goals, for tests)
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

## The evening before a game (stage 15.29)

About a minute, played by the game's own men before the puck drops; A (or space) goes on to the next part, B (or Enter) straight to the
faceoff. *Pre-game show* in the settings: Full, Short (the lights, the walkout, the goalies) or Off (only the matchup card, as it was).
Online games and practices have none.

- **`Runtime/PreGame.cs`** is all of it, in parts: the building filling up, both teams' warm-up, the people in the seats, the lights going down, your team
  in the tunnel (`StageFilm`'s `walk`), the home team skating out one by one, both lineups on the blue lines, the two goalies, and the lights coming up. It fills its own
  `MatchFrame`s and never steps the match.
- **`Runtime/LightShow.cs`** has the moving lamps and their beams, the crest thrown on the ice, the phones and the smoke (`Beam.shader`, `Phones.shader`). `ArenaView.House` is
  how much of the building's own light is on, with `Lens.Lit`; both are put back however the show ends.
- **`Runtime/Ui/PreGameHud.cs`** writes the names and numbers. A goalie's record, average, saves and shutouts come from `season` in his setup and a team's from
  `record`, which leagues and careers fill in (`PlayedGames.cs`); without them he's shown by his ratings.
- The music is `Sfx.Entrance`, made in `SoundBank.March` like everything else that's heard. `PreGameTests`.

## Fights (stage 15.28, core 0.45.0)

The plan is [docs/fighting-plan.md](../docs/fighting-plan.md). About one in five games has one.

- **Why** (`Sim/Fights.cs`, `Match.Fight.cs`): a hard hit, one from behind, on a star or on the goalie can be held against a man. At the next
  whistle somebody who's the sort comes over and asks. So can a person: hold *call for the puck* at a whistle or before a draw. Anybody can say no, and
  nobody is asked twice. Going after a man who said no is 2 for instigating and a misconduct. The league's Fighting slider scales it, and 0 means never.
  `badBlood` in a setup is something to settle from another night.
- **The fight**: each man has his balance and his wind. Hold on to his sweater (LT), overhand (stick up, or A), uppercut (stick down, or B), chin down
  (RT), and the left stick pulls and pushes. An overhand is stopped by a tucked chin and an uppercut isn't; leaning away makes one miss a man nobody has hold of.
  No balance and he's down. `AI/Brawler.cs` plays the rest.
- **What it costs**: five each, tired men, a sore hand now and then, and a small lift for the benches.
- **The look**: `SkaterFists.cs` (guard, holds, punches that get there as the match says they land), `Dropped.cs` (gloves and sticks on the ice), `Linesman.cs`
  (both of them stand by and step in), bare hands from `art/build_fists.py`, `Ui/FightHud.cs`, and a closer camera.
- **Results**: how it came out is in the text of the `fight` event, since a website from before this turns down events it doesn't know.
- `match-harness brawls` counts them; `core.tests/FightTests.cs` and `Tests/EditMode/FightViewTests.cs`.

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
  puck. **Live game:** the team AI plays everyone else, your teammates filling the roles around you. The core runs at 60 Hz and Unity draws
  between ticks.
- **Replay viewer:** open a recording from `npm run match -- play <setup> --out <dir>` and scrub it
  forward and back (`ReplayCursor`: keyframes every 10 seconds, every tick checked against the
  recording's hash).
- **Debug overlay (F1):** intended skating direction, action and phase, who has the puck, the loose
  puck's predicted path, and in a live game each skater's role, target spot and his team's
  situation from the team AI (`IDebugSource`).

Batch mode (close the editor first):

```bash
Unity.exe -batchmode -quit -projectPath match/unity -executeMethod HockeyGM.Game.Editor.SceneBuilder.Build   # rebuild the scene
Unity.exe -batchmode -projectPath match/unity -runTests -testPlatform EditMode -testResults <file.xml>      # Unity tests
```

## The team AI (stage 5)

`AI/TeamAI` is an input source like a controller: it only produces `SkaterIntent`s, so it can't do
anything a person can't. The harness plays both teams with it, and since stage 6 every shot and
goal comes from play.

- **Team brain** (`TeamBrain`, 5 Hz, and at once when possession changes): possession (a loose
  puck goes to the team that can get there first, sticky by 0.25 s) and zone (sticky within 1.5 m
  of a blue line) pick the situation: breakout, regroup, offensive zone, forecheck, neutral-zone
  defence or defensive zone.
- **Roles** (`Roles`): each situation has one role per skater (3 to 6). With the puck: carrier (or
  retriever), support, far side, point, cover. Without it: pressure (F1), strong-side D, weak-side
  D, high, contain. Only the carrier, retriever or pressure role goes to the puck, so there's one
  per team. Roles are given out by the Hungarian method (`Hungarian`, ported from `lines.ts`) on
  time to the spot, plus a cost for a forward on the point or a D up front; a current role is 15%
  cheaper, held at least 0.75 s, and the strong side changes only once the puck is 2.5 m across.
- **Anchors** (`Anchors`): each role's spot from the puck, the zone and the team's tactics
  (forecheck aggressive / balanced / trap; offence cycle / crash / perimeter / rush). Defending
  spots read 0.8 s ahead of the carrier. Every spot but the puck role's stays 4.6 m off the puck,
  and nobody but the puck player crosses the attacking blue line before the puck (offside).
- **Influence map** (`InfluenceMap`): a 2 m grid of open ice per team. Attacking roles slide up to
  4 m from their anchor toward open ice with a clear passing lane.
- **Steering** (`Steering`): arrive, pursue (goal-side, a stick's length off; 3 m off in a trap),
  intercept along the predicted puck path, separation, and boards avoidance. Defencemen retreating
  while facing play skate backward. Each skater rethinks at 20 Hz, staggered, and only sends a new
  intent when it changes, which keeps a recording around 4 MB a game.
- **The person** (`SetHuman`; `AddHuman` for more of them): the AI never drives his skater. He keeps the role nearest him and
  his teammates take the rest.
- **Failure checks** (`AiChecks`): swarming (three of a team within 4 m of the puck), double-chasing
  (two of a team going for the puck), spacing, role changes and flips, direction reversals and
  dithering. A full game on each fixture runs in the tests: about 1-2% swarming, no double-chasing,
  7+ m between teammates, under 0.5 role flips a minute.
- Special-teams formations came with stage 10, reaction delays by difficulty with stage 12.

Where the positioning comes from: the roles and spots are standard hockey systems written from
general coaching knowledge (strong-side winger on the half wall in a breakout, the 1-2-2
forecheck, zone coverage in the defensive end, net front, high slot and points on offence, one
puck player per team, stay onside), with ideas from the plan's sources (EA NHL's team AI talks,
influence maps, steering behaviours). The distances and timings are estimates tuned until the
failure checks pass. They are not fitted to NHL tracking data. Stage 11 fits
the league-wide results, not positions.

## Puck decisions, contact and the goalie (stage 6)

- **Carrier decisions** (`AI/Decisions`): every 6 to 15 ticks (faster with `offensiveIQ`) the
  carrier scores carry, protect, shoot (wrist, snap under pressure, slap for a D with time), each
  pass (forehand, saucer over a stick in the lane, stretch), dump and chip, all on one scale: the
  value of where the puck ends up times the odds of getting it there, less the cost of a
  turnover. A shot is worth its scoring chance times its odds of hitting the net (less for
  bodies in the lane), less the possession it usually gives up. Holding the puck gets less
  attractive the longer he has it; passing straight back to the man who passed it to you is
  discounted. He picks among the best three with a little randomness, less with `offensiveIQ`.
  Passes aim at where the receiver's blade will be; the receiver goes to meet it and waits.
- **Defensive plays** (`TeamAI.Defend`): shot blocks into the lane of a shooter winding up, poke
  checks and stick lifts on a carrier within reach, and body checks when closing fast (more often
  with `checking`), with a cooldown so nobody spams them.
- **Shots** (`Sim/Match.Shots`): when a shot leaves the stick the core predicts its path to the
  goal line. A shot on net rolls its fate there from `ShotQuality.Chance` (distance, angle,
  speed, screens, the goalie out of position, rebounds, `shooting` against `reflexes` and
  `positioning`), so the goalie's skill decides saves, not a physics coin flip. A save picks the
  save type from the target spot (glove side from `shoots`), freezes the puck or gives a rebound
  whose direction comes from `rebounds`. Shots blocked by skaters, misses, saves and goals all
  reach the box score, with assists from the last two teammates to play it (stage 11 has the rule).
- **The goalie, basic** (`GoalieTick`): stays on the arc between the puck and the middle of the
  net, deeper when the shooter is far, hugs a post when the puck is behind the line, and follows
  the puck after a reaction delay from `reflexes` that grows with screens. Holding the puck
  half a second stops play (`StoppageReason.Frozen`).
- **Failure checks:** pass completion 50-92% (robotic perfection), shooting 3-20%, 3-30 s a
  possession (ping-pong), under 25% of play in the corners (stuck on the boards). Full games on
  the fixtures run about 60-65% pass completion, 5 s a possession, 10% in the corners.
- **Calibration** (40 games, `check-match --loose 0.3`): 3.00 goals a team (NHL 3.05), 32.6 shots
  on goal (28.8), 61.9 attempts (57), save % .908 (.901), 11.1 blocks (14). Assists (0.9 a goal
  against 1.7) and hits (12 against 22) are still low; power plays, penalties and empty nets wait
  for stage 7.
- The full goalie came with stage 10. Line changes came
  with stage 7 as a bench rule rather than a carrier option.

## Rules and game flow (stage 7)

- **Offside** (`Sim/Match.Rules`): the puck is in the zone once it's fully over the blue line
  and out once it's fully back over it. Carried in with a teammate already over the line: the
  whistle goes at once. Passed or shot in: a delayed offside. The attackers keep their sticks
  off the puck and skate out (the AI tags up just outside the line); it clears when the last one
  is out, and an attacker who plays it first is offside. The faceoff goes to the neutral-zone
  dot outside the line. The AI doesn't pass into the zone to a man who's already in it, and a
  carrier holds up at the line until his teammates are back on side.
- **Hybrid icing:** a puck shot, passed or dumped from behind centre by a team that isn't short,
  that crosses the goal line untouched, is a race to the end-zone dots. A defender first (or a
  tie) and it's icing, with a faceoff in the icing team's end and no change for them; an
  attacker first and it's waved off. The AI counts that cost when passing up ice from its own half.
- **Penalties:** contact and `discipline` (with the commissioner's penalty slider) decide
  tripping (a poke that hits the man and trips him), hooking and holding (a defender riding a
  carrier from behind), slashing and high-sticking (pokes and lifts), interference, boarding,
  charging, roughing and cross-checking (body checks by how and when they land), delay of game
  (straight over the glass from your own zone), and fighting majors after big hits (with the
  fights slider). The whistle goes when the offending team touches the puck; until then it's a
  delayed penalty and the other team pulls its goalie for an extra attacker. Minors run in the
  box (only two at a time make a team short), a power-play goal ends the first minor (or the
  first half of a double), and a goal against a delayed penalty wipes out its minor.
- **Strength and units:** 5-on-5, power play and penalty kill units (5-on-4, 5-on-3 and 4-on-3
  from `Lines`), 4-on-4 when both are short, 3-on-3 overtime (a penalty there adds a skater to the
  other side). Goals carry EV, PP, SH or EN, and the box score has PIM, PP goals and
  opportunities, and PP and SH points.
- **The bench** (`Sim/Match.Bench`): each line has a shift length (forwards about 44 s, defence 50 s,
  from the stat sim's figures) and ice time shares from `Tactics` usage (`pickEsLine`'s deficit
  rule). Changes on the fly happen through the bench door: the man coming on steps out only as
  the man going off steps in, forwards and defence change separately, somebody always stays back,
  and nobody changes with the puck in his own zone, with the other team carrying it in his half,
  during his own team's attack in the offensive zone, or with his own pass in flight in his
  half. A tired line also changes at a stoppage. Special-teams units rotate about every minute.
- **The goalie pull:** down one with 85 s left in the third, or down two with 120 s (later than the
  stat sim's, which gave twice the NHL's empty-net goals here), once his team has the puck in its attacking half. He skates to the bench and
  the extra attacker from `Lines.extraAttacker` comes on.
- **Faceoffs:** at the dot the stoppage calls for: centre after a goal, the end-zone dot on the
  puck's side after a freeze, icing or penalty (in the offending team's end), the neutral-zone dot
  after an offside, the nearest dot after a scrum. Centres take them (the best faceoff man if
  not); wingers line up on the hash marks, defencemen behind.
- **Whistles for a dead puck:** a puck pinned in a scrum along the boards, or one nobody goes for.
  A goalie who picks up a loose puck with nobody near plays it to a teammate rather than freeze it.
- **Shootout** (`Sim/Match.Shootout`): played out with physics, the shooters in `Lines.shootout`
  order against the goalie, three rounds then sudden death. One on one, a shooter scores about
  30% of the time, as in the NHL. The winner gets one goal; attempts are in the event log.
- **Failure checks:** too many men (never more than the strength allows on the ice for half a
  second, not counting a man on his way off), changes started when it isn't safe, shift lengths,
  and offside and icing rates. `match-harness soak` plays 1,000 reseeded games in parallel and
  reports stuck games, too many men, the longest run of play without a whistle, offsides and
  icings by cause, penalties, power plays and shift lengths.
- **Soak** at stage 7 (1,000 games, about 2.5 minutes on 24 cores; stage 11 has today's figures): no stuck games, no too-many-men;
  6.2 offsides and 5.7 icings a game, 2.8 power plays and 7.9 PIM a team, 2.9 goals and 28
  shots a team (no team over 71), shifts of 46 s (forwards) and 49 s (defence). The longest run
  of play without a whistle (12 minutes in one game, about 4.5 in a typical game's longest) is
  longer than the NHL's.
- **Tactics:** the `crash` offence used to send the carrier to the crease every time, and those
  teams took 90 to 100 shots; now the carrier attacks the slot and the far man takes the net.
- **Tuning knobs:** these rates are tuned, not fitted. `ShotQuality.Scale` sets how often shots
  go in without changing how keen the AI is to shoot (`Decisions.JudgedScale`); `FoulScale`, the
  penalty and fight sliders, `IcingCost` and `ShootNowCost` are the others. They're the natural
  hooks for difficulty sliders later.

## Controls, camera and heads-up display (stage 8)

The person's controls (`View/PadControl`) turn a `PadState` into the same `SkaterIntent` the AI
sends, so a person can do nothing the core doesn't allow anyone. Unity reads the devices
(`Runtime/Controls.cs`, `PadReader`); everything that decides what a press means is in the core
and tested headless (`core.tests/ControlTests`).

**Mouse and keyboard**

| Input | With the puck | Without it |
|---|---|---|
| WASD | skate (up the screen is away from the camera) | skate |
| Cursor on the ice | aims passes, shots and checks | aims checks |
| Left button | pass to the teammate nearest the cursor, or into space if nobody is near it; hold for a saucer | poke check; **held, the stick stays out in one hand** (stage 15.7) |
| Right button | hold to draw it back, release to shoot at the part of the net nearest the cursor; held 1/3 s it's a slap shot that leaves at once | one-timer |
| **Middle button held** | **skill stick** (below) | skill stick: a flick pokes |
| Space / Z / X | body check / protect the puck / skate backward | |
| Left Shift (left stick click) | skate all out at once; it tires you (stage 15.13). Holding the stick right over one way does it after two thirds of a second | the same |
| Q / E or Tab | call for the puck / switch player | |
| C / B / R / F | stick lift / block / saucer pass / poke | |

**The skill stick.** Holding the middle button locks the cursor and turns the mouse into a
stick, 150 pixels (of a 1080-line screen) for a full push. It stays where you leave it, so you can hold
the puck out wide; letting go of the button returns the blade to the ready spot. On a gamepad it's the
right stick. What each push does is in the table of stage 15.16, which replaced the first version.

- *Where the blade can go* (`Stick.StickSpot`): anywhere within his reach in front and to the
  forehand, only 75% of it across to the backhand, a little behind the skates, and never through
  his body. The carried puck follows the blade, so the blade *is* the puck.
- *Dekes:* sweeping it side to side moves the puck around a defender's stick. A puck on the move
  is harder to poke (up to 45% less at a full stroke) and the goalie's tracking lags it, but quick
  hands and a puck at the edge of his reach make it wobble more, and a big wobble loses it; good
  `handling` pays less for both.
- *Shooting:* pulled back, the shot's windup is under way (`PlayerState.Drawback`), so the shot off it has only the
  swing left. The stick goes up behind him while the puck waits where he'll hit it (`Stick.Winding`).
- *Protecting* (Z): 70% of his speed, a 30% tighter puck and a poke 40% less likely to work.
  For everyone, a poke can't reach a puck through the carrier's body: the stick catches the man.
- *Calling for the puck* (Q): the AI carrier rethinks at once and values a pass to you a little
  more (`Decisions.CallBonus`). Over 12 test games a call gets the pass far more often than none.

Why the mouse works this way: a thumbstick springs back to the middle, a mouse doesn't, so the
stick holds its place and the button is the "let go". The cursor locks while the button is down,
so the aim spot stays put and a deke never drags the camera's view of the aim.

**Camera angle.** Settings has a slider for how far down the camera looks. Overhead (30 to 80 degrees, 42 to begin with, the owner's pick) and Broadcast (18 to 50, 27) each keep their own; straight down has none.

**Camera and heads-up display.** (The default is now overhead: see the playtest section.) The camera follows a point 30% of the way from the
puck toward the skater you control, so he stays in the picture. The heads-up display shows the
score, period and clock, the strength from your side (`View/Hud`: "Power play 5 on 4", "empty
net", "delayed penalty"), who you are, the pass target (also ringed in cyan on the ice), the shot
charge and the skill stick's position. H hides the control help.

**Checks:** core 90 tests, Unity 8; a 1,000-game soak is as clean as stage 7's (no stuck games, no
too-many-men, 6.1 goals and 29 shots a team a game), and 40 exported games are 10/15 inside the 30%
bars with the same outliers (PP% and assists low, SH and EN goals high, overtime a little low).
The fun check (a full game with one controlled skater) is the owner's, before stage 9.

## Tactics, special teams, archetypes and the full goalie (stage 10)

- **Playbooks** (`AI/Playbook`): the `Tactics` from the web game as spots on the ice. Power plays
  (umbrella, 1-3-1, overload) use the stat sim's slots, with slot k going to the k-th man of the
  `Lines.pp` unit; kills are a box, a diamond or an aggressive box with one man on the puck. The
  forechecks are a 2-1-2 (aggressive), a 1-2-2 (balanced) and a 1-3-1 (trap).
- **Archetypes and traits:** a Sniper drifts to the circles, a Power Forward or Net-front man to the
  crease, an Offensive D up from the point, a Shutdown D stays home and never pinches, a Speedster
  stretches the ice. `Playbook.Fit` hands special-teams roles to the men built for them.
- **Passing:** passes and shots are aimed from where the blade will be when the puck leaves
  (`Decisions.ReleasePoint`), for the AI and for a person. Lanes are read by time (can he get a stick
  there before the puck?), the receiver goes to meet the puck, and defenders need up to 0.3 s to react.
  An undefended pass connects at least 90% of the time in the tests; in games about 78% do. A
  teammate also reads a person's pass and goes to meet it.
- **The goalie** (`Sim/Match.Goalie`): he starts across on a cross-crease pass (`Anticipation`, from
  `positioning`), goals against and close finishes rattle a weak `mental` (`Nerves`), and he plays
  dump-ins behind the net, inside the trapezoid, when no forechecker is near.
- **Harness:** `pp <dir> [--games N] [--picks]` plays two-minute power plays for each formation
  against each kill. `tactics <dir> [--games N]` plays each tactic against the default on identical
  rosters.
- **Exploit bots** (`NoOneTrickBeatsTheAi`): seven one-trick rushes, 300 each. The best, a wide drive
  cut to the net, scores on 18%; the rest on 10% or less (the test allows 22%). The back-door pass and
  the wraparound bots almost never get a shot away, so they say little about how the AI defends those.

**Power plays against a box** (400 each): umbrella 23.5%, 1-3-1 19.8%, overload 28.7% (NHL about
21%). The aggressive kill holds all three to 10-12%.

**Tactics on equal rosters** (120 games each, so give or take 4-5 points): crash wins 62%, cycle 53%,
rush 48%, perimeter 41%; the aggressive forecheck 45%, the trap 35%. Before balancing, crash won 79%
and perimeter 17%. Crash is still a little strong and the trap weak.

**Checks:** core 104 tests, compat 8, Unity 8. 40 exported games are all valid and 10/15 inside the 30% bars: power-play
goals (14.6%), assists and overtime are low, hits and empty-net goals high. A 1,000-game soak has no
stuck games, no too-many-men, 5.3 goals a game and 29 shots a team (7 games had a team over 60).
The longest run without a whistle is 7.5 minutes, still longer than the NHL's.
Stage 11 settled those.

## Difficulty and teammate support (stage 12)

- **Difficulty** (`Sim/Difficulty`): rookie, pro, allstar and superstar, from the setup's `difficulty`.
  It changes how the team against a person thinks and never what its players can do: how soon sticks
  react to a pass and defenders to a shot, how often the team and the carrier rethink, how noisy the
  carrier's choices are, how quick they are with the puck and how well they see the net (`Snap`, `Zip`, `Nose`, core 0.53.0), how soon a second man goes to a carrier who holds the puck, and how far
  ahead of a pass the goalie plays. A person's teammates always play at pro, and so do both teams in a
  game with no `controlledSide`, so the calibration doesn't depend on the level.
- **Teammates:** with a person on the puck they rethink twice as often and go further from their spots
  for a clear lane (`TeamBrain.SupportRadius`). When the bench calls his man off, control moves to the
  next man (`View/PlayerSwitch`) and the AI skates the first one to the door.
- **The scripted person** (`Scripted/ScriptedPerson`): one skater at a time through the same `PadControl`,
  looking up about three times a second. `person <dir> [--games N] [--level L]` plays him at each level.

| Level (120 games, after the first playtest) | Goals | Shots | Wins |
| --- | --- | --- | --- |
| rookie | 5.2-2.0 | 62-17 | 84% |
| pro | 4.5-2.5 | 56-26 | 78% |
| allstar | 3.3-3.3 | 38-33 | 52% |
| superstar | 3.0-2.6 | 33-33 | 57% |

- All-star and superstar were about the same for him then. On core 0.37.0, over 90 games each, he wins 44% on all-star (3.7-4.3) and
  31% on superstar (3.2-4.6). Whether a real person feels the difference is for a playtest. He has a teammate open on 92% of his looks (AI carriers 94%).
- **Short periods:** nerves and the goalie pull scale with the period length, so 5-minute periods play
  like a short game rather than the last minutes of a long one.

**The Windows build.** With the editor closed:

```bash
Unity.exe -batchmode -quit -projectPath match/unity -executeMethod HockeyGM.Game.Editor.PlayerBuilder.Windows
match/unity/Builds/Windows/HockeyGM.exe -smoke <dir>   # the build checks itself: pictures, a replay, result.txt
```

The menu has the level and the period length. Live games are recorded (inputs only) in
`%USERPROFILE%\AppData\LocalLow\DefaultCompany\Hockey Manager\games`, and the last one opens in the
replay viewer. Unity rewrites a few files in `ProjectSettings/` and `Assets/Settings/` when it builds;
don't commit those.

**Checks:** core 110 tests, compat 8, Unity 9. AI-only games stay where stage 10 left them: 40 exported games are
all valid and 11/15 inside the 30% bars (power-play goals 11.8%, low), and a 1,000-game soak has no stuck
games and no too-many-men, with 5.3 goals a game and 29 shots a team.

**Newer versions and crash reports (S10).** Only the Windows build does either.

- `UpdateCheck.cs` asks GitHub for the repo's latest release when the game starts, and on the main menu again if it's been half an hour. If its tag is
  newer than the build, the menu has a button for it. So a release's tag has to be the build's `CoreInfo.Version` with a `v` before it (`v0.46.0`), and that
  number has to go up for every release, even one that only changes the interface. Drafts and pre-releases don't count. It's turned off in the settings.
- `CrashLog.cs` writes an error to `crashes` in the game's folder under `AppData\LocalLow` (the settings open it): the versions, Windows, the graphics
  card, the screen, the stack and the last 50 lines of the log. Nothing is sent. Each error once, ten a run, the newest 20 files kept, and tokens,
  sign-in codes, email addresses and the Windows user's name are taken out. If the whole program dies at once (a driver crash), only Unity's own `Player.log` has it.

**The game updates itself (core 0.46.0).** One press, nothing else to install, and a typical update downloads about 20 MB instead of the whole 190.

- `core/Upkeep`: a build is cut into pieces of about 64 KB where its contents say so (`Pieces`), so a change in the middle of a big file only changes the pieces
  round it. A release has a list of its files and pieces (`HockeyGM.files`, `Manifest`) and all the pieces packed one after another (`HockeyGM.pack`). The game's own
  folder has its version's list too.
- `Patch` checks the pieces that are here, asks for the rest by byte range, and puts the whole new version together in `HockeyGM_Update` inside the game's folder,
  with every piece and every file checked by its SHA-256. The running version isn't touched.
- `Swap`: a program can't replace itself, so the new version is started from there, waits for the old one to close, and moves the changed files into its place. If one
  won't move, they all go back. If the computer goes off in the middle, it's finished at the next start. Files that are on neither version's list (somebody's own) are left alone.
- `Runtime/Updater.cs` does the downloading and starts things; `Screens.UpdatePage` shows how it's going.

**Making a release:** raise `CoreInfo.Version`, build for Windows as usual, then

```bash
npm run match -- release <build folder> --out <dir>      # HockeyGM.zip, HockeyGM.files and HockeyGM.pack; takes the builder's Windows name out of the build
gh release create v0.46.0 <dir>/HockeyGM.zip <dir>/HockeyGM.files <dir>/HockeyGM.pack --prerelease --target <commit> --title "..." --notes "..."
HockeyGM.exe -update-to v0.46.0                          # from the version before: updates itself at once, though it isn't out for everybody yet
gh release edit v0.46.0 --prerelease=false --latest      # out for everybody
```

What the page says is what the game shows while it updates. `npm run match -- between <list> <list>` says how much an update downloads.

## After the first playtest (0.12.1)

The owner played the Windows build. What he said, and what changed:

- **"Player doesn't turn the way I'd expect."** In his recording he was going more than 30 degrees off
  the key held 31% of the time. A person's skater now steers directly (`IntentButtons.Direct`, set by
  `PadControl`; the `Direct...` constants in `Physics/Skating`): his body faces the way you push at once,
  he digs in harder and cuts his speed to make a turn. A right-angle turn takes 0.37 s (was 1.3), a
  reversal 0.93 s (1.4). The AI keeps the old steering up to pro; at all-star the man on the puck gets
  yours, at superstar everyone defending does (`Difficulty.Sharp`).
- **"The puck is so small."** It was drawn a little over its real size when far off; since 15.26 it's its real size and its
  shadow does that job (stage 15.5 has the figure; the first answer, a glowing disc with a trail, was too much).
- **"Overhead with my team on the bottom."** `GameCamera` has overhead (the default), straight down and
  broadcast; V changes it, the wheel zooms, and it's remembered. From above your team always attacks up.
- **"Hard to visualize with the pills."** `SkaterFigure` has shoulders, legs, skates and a stick. He
  leans into turns, his skates go across to stop, and hard edges throw snow and leave a track. Stand-ins
  until stage 9's models.
- **"Skating into the slot, pausing, and passing it off."** A carrier in the slot with a lane shoots
  (`Decisions.InSlot`), about 0.4 s after getting there. To keep that from being a shooting gallery the
  carrier works the wall and circles and drives the middle only when it's open (`TeamBrain.WayIn`), the
  defence picks up men in front (`PickUpMen`) and doesn't leave them for a loose puck that isn't safely
  its own, and a man close to the shooter makes him miss more (`Match.Hurried`, for people too).
- **"If I pass and shoot while he's receiving it, it should be a one-timer."** `View/PersonControl`: you
  have the receiver from the moment your pass leaves, the AI skates him onto it, and shoot pressed or
  held on the way is a one-timer, timed for you and aimed where you aim. Without it he takes the pass.
  AI teams one-time more passes too.

**Recordings** now replay anywhere: the core has its own sine, logarithm and so on (`Maths/DetMath`),
because Unity's and .NET's differ in the last digit and drifted apart within seconds. Older recordings
don't replay in this version.

**Checks:** core 117 tests, compat 8, Unity 18. 40 AI games, all valid: 3.4 goals a team (NHL 3.05), 37.6 shots
(28.8), 61 attempts (57), save % .918 (.901), 13.3 blocks (14). Shots and hits are high, power-play goals (11%)
and assists low: stage 11 settled those.

## Calibration (stage 11, core 0.13.0)

The AI against itself on league rosters, 1,200 exported games (seed 90210, none of them used for tuning):

| A team a game | Match core | NHL | |
|---|---|---|---|
| Goals | 3.16 | 3.05 | in |
| Shots on goal / attempts | 29.4 / 59.5 | 28.8 / 57 | in |
| Save % | .897 | .901 | in |
| Power plays / success | 3.26 / 19.2% | 3.00 / 21% | in |
| Short-handed / empty-net goals (a game) | 0.10 / 0.30 | 0.07 / 0.24 | in |
| Hits / blocks / PIM | 21.8 / 12.2 / 7.5 | 22 / 14 / 7.5 | in |
| Shootouts / home wins | 8.6% / 52.3% | 7.5% / 54% | in |
| **Assists a goal** | **1.56** | 1.70 | low (the bar is 1.62) |
| **Games to overtime** | **16.0%** | 23% | low (the bar is 20%) |

13 of 15 inside `check-match`'s own tolerances (it was 1 of 15 before this stage). A 400-game soak: no stuck games,
no too-many-men, 9.6 icings, 8.0 offsides and 65 stoppages a game, 46 s and 48 s shifts. The longest run without a
whistle was 9.6 minutes, still long. A man with the puck in the slot shoots about 11 times for each pass, after half a second.

Overtime: about 17% is what two even teams scoring independently give. The NHL's extra comes from how teams play the
score late; the forecheck and the shot choices were each tried on the score, moved it by a point or so, and were left out.

```bash
npm run export-match -- --seed 90210 --games 1200 --out <setups>
npm run match -- batch <setups> --out <results>      # in parallel: about 5 minutes on 24 cores
npm run check-match -- <results>
npm run match -- habits <setups>                     # what a person watching notices: loose pucks, the line, standing still, tips
npm run match -- soak <setups> --games 400           # the whistles: always read these beside the box score
npm run match -- slot <setups>                       # what men in the slot do with the puck
```

**Read the whistles too.** The first set of values that hit the NHL's figures had 120 icings a game: the clear off the
glass ran the length of the ice, and the faceoffs were holding the shots down. `check-match` can't see that.
`core.tests/CalibrationTests.cs` plays 48 games and holds the box score, the whistles and the slot rule as one set, with
loose bars, so a change that breaks one can't pass the suite. There's no hosted CI for the repo yet; the suite is run
before each merge.

What was wrong rather than untuned:

- **Assists** were wiped out by any touch from the other side. Each side now keeps its own history of who played the
  puck, and the other side's *control* ends it: holding it a second, completing a pass, or shooting.
- **Power plays** weren't counted when one began because the other team's penalty ended first, so a team could have
  more power-play goals than power plays.
- **"Protect the puck"** ignored the risk of losing it, so power-play carriers stood still under pressure.
- **Passes to the point** slipped over the blue line and came back in offside (8 of 16 offsides a game).
- **3-on-3** kept a man at the point; all three attack now, and nearly half of overtimes end in a goal rather than a third.
- **Home ice** (the commissioner's slider) reached the core and did nothing. It adds 4% to the home side's shot chances and
  takes 4% off the visitors'.

The knobs: `ShotQuality.Scale` and `Lateral`, `ShotError`, `HomeIce`, `QuickReach` (cutting off passes), `FoulScale`,
`PullDownOneSeconds`, `WayInGap`, and in `Decisions` `SlotTraffic`, `PointShot`, `ShootNowCost`, `ClearPower` and `ClearLoft`.
They are the hooks for difficulty sliders.

Recordings made with 0.12.1 or earlier don't replay in this version.

## League games (stage 13, core 0.14.0)

A manager plays his team's next scheduled game, and it counts. Since stage 15 that happens in the browser (next section). The
Windows build can still do it, for checking: **Website league**, the website's address, and a one-time code from `play.code`.

- **Opening a game holds the league.** Nobody can sim until the result is in or the time is up (3 hours unless the
  commissioner changes it); then the game is simmed as usual. Scheduled and all-ready advances wait and run afterwards,
  through a server restart too. Opening it again gives the same setup, so quitting doesn't buy a new game, only the same one again.
- **The result** is checked against the setup that was handed out (rosters, seed, difficulty, period length, version, goals
  against scorers, one goalie decision a side) and booked when the day is simmed, by the same path as a simcast. It shows in the
  standings, stats and box score, which says who played it. `server/src/play.ts`, `routers/play.ts`, `test/phase48.test.ts`.
- **In the app** (`Runtime/League/LeagueAccount.cs`), a result is written to disk before it's sent, sent again at the next start if the
  website is down, and set aside, not deleted, if the league refuses it. It uses `UnityWebRequest`: .NET's `HttpClient` can't
  check certificates inside Unity, so every https address failed.
- **The commissioner** sets who may play, the easiest level and shortest periods, and how long the league waits.

Check the whole loop with a real server: `HockeyGM.exe -smoke <folder> -league <address> -code <code>` signs in, plays the
first game offered and sends it.

**A man who won't give up the puck** (`Match.Overheld`). Playing a league game by script showed that a person who only skated about
with the puck kept it for 1,050 of 1,200 seconds. From 6 seconds, and fully by 14, the other side reads him: the first man closes
right up, the nearest other man comes too wherever the puck is, a penalty kill stops sitting back, and sticks reach farther
and win it more often. He now has it about two thirds of the time against pro (77% against superstar, still a lot), and a minute at the very longest. The AI rarely holds it that long:
the 1,200 calibration games moved within noise (goals 3.08, shots 29.4), though the power play is now a hair under its bar (18.9%).

What it doesn't do: injuries in played games, two people on opposite sides (the other team is always the AI), a web link that opens
the app, or any weighting of played games in player development. Short periods mean fewer goals and shots in the stats, and
players under 8 minutes a game fall outside the season assessment.

Recordings made with 0.13.0 or earlier don't replay in this version.

## The match in the website (stage 15)

One program: **Play** at the top of a league opens the match in the browser, signed in, at your team's game. There's
nothing to install and no code. It needs a computer with a mouse and keyboard or a gamepad.

- **The page** is `packages/web/public/ice` (`/ice/index.html?league=<id>`; `&menu=1` opens at the menu, to practise). It's outside
  the React app because the match wants the whole window and its own memory. It downloads the build (23 MB), checks each file against
  the checksums in `build.json`, keeps them in the browser's cache, and starts it. It asks before closing a league game under way.
- **Signing in** is the website's own cookie: `LeagueAccount` is given the site's address and sends no token.
- **What a browser lacks** (`Runtime/Web`): threads, so `Work.Run` queues jobs and does one a frame there; and lasting files, so
  results and settings go to the browser's storage (`Site.Save`), and recordings last only while the page is open. Awaits come back to the
  main thread (`LeagueAccount.Here`), since there's no thread pool to run them. Backskating is on X, because Ctrl+W closes the page.
- **A result that doesn't get there** is kept in the browser and sent again every 20 seconds, and the next time the match is opened.

**Publishing a new build.** With the editor closed:

```bash
Unity.exe -batchmode -quit -projectPath match/unity -buildTarget WebGL -executeMethod HockeyGM.Game.Editor.PlayerBuilder.Web
npm run ice              # pack it to try on localhost
npm run ice -- publish   # push the files to the ice-builds branch and pin them in build.json; commit that file
```

Players get a build when `build.json` reaches `main`, not before. The files are served from GitHub's `ice-builds` branch, so they
cost Render nothing. The web build is parked at 0.16.0 while the Unity version is worked on (the owner, 2026-12-22), so it may be behind the core;
`test/phase49.test.ts` only checks that it isn't ahead. The server
refuses results from versions below `MIN_MATCH_VERSION`.

## Picking your spot (stage 15.26, core 0.30.0)

The owner: "very difficult to hit the net from the point and one timers are hard to get on net", and "sometimes my shot is right in their chest even if I think I'm aiming
elsewhere". Two things were behind it besides the spread. Leaning the left stick to aim also turned him, which swung his blade off the line the shot had been aimed along: a wrist shot
from a standstill in the slot, aimed to one side, missed every time. And a one-timer off your own pass is swung by the AI, so it never got a person's help.

**Aiming** (`core/View/ShotPicker.cs`). From the moment you start a shot in the attacking zone (shoot held, the right stick pulled back, the shot itself, or your own pass on its way
to a man who'll hit it first time) until the puck leaves the stick, the left stick is a spot on the net:

| Left stick | Goes |
|---|---|
| Up and to a side, all the way | the top corner, just inside the post and under the bar |
| Down and to a side | the bottom corner, along the ice |
| Straight down | five-hole |
| Straight up | under the bar, in the middle |
| At rest | the side with more net showing past the goalie, 40 cm up |

- Right is the right side of the net as the shooter sees it, which from overhead is the screen's.
- **Skating doesn't aim.** What you were pushing when the shot started doesn't count: the stick aims once it moves from there. **Aiming doesn't steer:** he keeps going the way he was (for a
  second, then he glides) until the shot is away or you let it go.
- It aims right up to the release, so even a quick snap shot can be put in a corner while he swings, and each tick corrects for how he has moved.
- `Toward` works out the direction and lift for the spot from where the puck will leave, his shot's speed and its drop on the way.
- With the mouse it's the spot on the net under the cursor, height as well; from further off, the side he points at.
- **The mark:** a yellow ring on the net where the shot is aimed (`AimMark.cs`), only while you're aiming one. It's drawn over the goalie.

**Hitting it** (`Match.Help`). A person's shot from the zone keeps 30% of the usual spread (it was 45%), no wider on the net from the blue line than it is from 9 m, and a one-timer keeps 60% of
that. His rating still sets it and a man on him still widens it up to 2.5 times. There's still no roll for a goal. The AI's shots are as they were.

On net for a 75 shooter with nobody on him (`core.tests/ShotAimTests`), standing still:

| | Stick at rest | To one side | Top corner |
|---|---|---|---|
| Wrist shot, slot | 100% to 100% | 0% to 96% | 19% to 96% |
| Slap shot, point | 93% to 100% | 7% to 86% | 37% to 78% |
| One-timer, slot | 77% to 100% | 60% to 90% | 67% to 90% |
| One-timer, point | 36% to 100% | 30% to 91% | 32% to 83% |

(Before, a stick up and to the side only leaned the shot to that side: there was no height to pick.)

**What it does to the levels:** a shot that goes where it's aimed is worth a lot. The scripted person on Pro goes from 42 shots on net a game to 63, and from 4.5 goals to 7.1 (77% of games won to 93%).
Most of that is the aim itself: with the old spread put back he still scores 6.5. `DifficultyTests.APersonBeatsRookiesAndHasAGameFromProUp` stops at 6.5 on Pro and fails until the owner says how hard Pro should be now.

## Sticks, arms and legs that meet (stage 15.25)

- `core/Physics/Limbs.cs` has the shapes: a stick is a line from the hands to the blade, a leg a post up to the knee, an arm an elbow held out past the body.
  `core/Sim/Match.Limbs.cs` has what happens, once a tick, after the sticks have moved.
- **Sticks** don't go through each other: they move together, and firmer hands (size, checking, two hands on it) push the other aside. A hard one jars the hands for a third of a second
  (`PlayerState.Jarred`: a wilder shot, a shorter reach for a puck) and may knock a puck off. A carrier only loses it to a stick coming at it, never by moving it into one that's still.
- **A stick stops at a leg or a body**, on the side it came from, however quick the hands. Skating onto one can cost a man his balance, now and then his feet, and the man with the stick two minutes.
- **Skates** side by side can catch. **Arms** lean on a man beside him and slow him going by; the stronger man moves the other more.
- **The slider** is *Settings, Stick, arm and leg contact*: 0 to 200%, `rules.sliders.contact` in the match setup, so a recording plays back the same. At 0 a game is the same to the last digit as before any of this.
  It's for games you set up. A game from a league on the website goes by the normal amount for everybody.
- The viewer keeps drawn elbows, hands, skates and sticks out of the men next to them (`Post.cs`, `MatchView.Beside`).
- Tuned with `match-harness hits` and `soak`, which take `--contact`: at 200% shots and whistles stay where they were, goals are down about 5% and penalties up about 8%. It costs about 3% of the time it takes to draw the players.

## Sewn jerseys and real gear (stage 15.24)

- **Jerseys** are sewn, not printed. `match/core/Design/Needle.cs` turns a drawing into needlework: numbers, names and crests are layers of tackle twill held down by zigzag stitches,
  small parts are embroidered, stripes and yokes are panels with twin-needle seams. What each spot is made of and how high it sits is painted in a plane of its own (`Raster.Cloth`), which
  `TeamKit` puts in the picture's alpha and `Gear.shader` reads. The back, a sleeve and the crest have close-up pictures (`Kit.BackX` and so on); the shader's `_Close` must name the same windows.
- **Gear** is in `match/art/build_models.py`, from product photographs of current pro gear: flat-panelled gloves, skates with eyelets and a felt tongue, a helmet with vents, webbing and buckles,
  and for goalies a catcher with a break and a laced T, a blocker bent back at the top, pads with an outer roll. The mark on it, HGM, is made up; no real brand is used.
- Pads, blocker, catcher and pants go through `Needle.Sew` too, so their colours meet at stitched seams.

## Arms that are arms (stage 15.23)

The owner: "the shooting animations and stick handling look crazy". Measured in a live match, the old arms broke the rules of a body most of the time, because hands were worked back from
the stick with nothing to say what an arm can do. All of it is drawing but the backhand: the core (see 0.28.1 below) and its recordings are as they were.

- **`Runtime/Arm.cs`** holds the stick with one arm. It picks how far round the shaft the hand sits, how the shaft lies in the palm and where the elbow hangs, by what's easiest for a forearm, a wrist, an elbow and a
  trunk in the way. It starts from where the arm just was, so it moves there and doesn't jump. The shoulder comes forward with a long reach.
- **`ShotMotion.cs`**: wrist, snap, slap and backhand are set again from video, with the hands always a real stick's length from the blade. A one-timer goes back the way a slap shot does.
- **Waiting for a pass** he bends lower and has the stick in nearer than the core's blade; it goes out to the core's place as the puck comes within a few metres.
- **The grip is fixed** (the owner: "There should be no taking the hand off the stick to grab it from the other side"). The top hand has the stick fast and turns it: it's never more than 15 degrees from its place on the
  shaft. The low hand is a loose ring that steers it: handling the puck, the stick turns 44 degrees inside it while that forearm turns 5. `Arm.Wish.Round` is each hand's side and `Give` how far it may be from there.
  Before this a hand went up to 167 degrees round the shaft in a slap shot.
- **The shots follow the owner's own footage** of each with a real stick: a level wind-up at the waist, the top hand pushed out and up at contact, a high finish, and a backhand that ends up past the other shoulder.
- **Core 0.28.1**: a backhand is let go at least 0.67 m out from him (it was 0.32), which is as near as arms can make one.
- **Arms stay out of the body.** The solver keeps the whole arm, not only the elbow, outside an oval trunk, and the poses hold the hands further ahead. `ArmCheck.cs` measures it on the drawn model: a low forearm used
  to sink about 15 cm into him in a slap shot's wind-up. The test allows 8 cm at the forearm and 14 by the armpit, where a sleeve and a jersey always meet.
- **The animation studio** changes a shot by hand, and everything else too: see "The animation studio" (core 0.36.0). The grip isn't there to change: it's worked out.
- **The poses are data now**: `Resources/Players/Shots.txt`, 28 numbers a moment, named at its top and read by `ShotSheet.cs`. What the first shot studio changed is kept in `shots.txt` in the game's own data folder
  (`%USERPROFILE%/AppData/LocalLow/DefaultCompany/Hockey Manager`) and used in matches on that computer. To make it everybody's, copy it over `Shots.txt`. Tests always use the built-in one.
- **`ArmTests`** holds all of it to those limits, the grip included. `MoveTests` covers the studio. The findings are in `docs/hockey-motion-notes.md`, "Hands and arms".

## Closer to a real broadcast (stage 15.21, core 0.28.0)

- **Faces.** Ten more ways to differ (mouth corners, folds, eye spacing and tilt, eyebrow arch, tilt and thickness...), eyebrows of his
  hair's colour, a hairline that thins out instead of starting at a line, and skin that lets light through (`Skin.shader`). His eyes follow the
  puck, he blinks, and he smiles when he scores (`SkaterFigure.Alive`). Long hair and big beards swing (`Sway.cs`).
- **The heads are unpacked on another thread** from the moment the game starts (`People.Warm`): the first figure used to stop it for half a second.
- **The crowd** (`match/art/build_crowd.py`, `Fans.cs`): sixteen figures in the teams' colours and crests, holding cups, phones, signs and foam fingers.
- **Benches and boxes** (`BenchTrim.cs`): doors, bottles, towels, tape, stick racks, padded seats, the officials' puck pail.
- **The scoreboard** (`HudView.cs`): one thin strip, with every other panel to match.
- **Numbers.** What costs a goalie now is bodies in his eyes and having to move; he stops more of what he sees clean. A power play carries it
  over the line, goes and gets loose pucks, and keeps in some of a hurried kill's clears. A team that's ahead late, or level and playing for the
  point, clogs the middle (`TeamBrain.Shape`). The other side's touch only ends the assists once they really have it.
  To look at overtime by itself, play setups whose periods are 40 seconds long.

## Looks, and the team editor by gamepad (stage 15.20, core 0.27.0)

A player's face, hair, beard, skin and eyes follow from his id and age (`core/Design/Look.cs`) until somebody chooses them. A choice
is one short line of text, `PlayerSetup.look` in the contract and `Player.look` in a league's document; with no choice nothing is
written, so results and old saves are what they were. `Runtime/Bust.cs` is the photographer's studio the portraits are taken in, a
long way under the rink. `Ui/LookEditor.cs` is the editor: "His look" on a player's card in a league, and the Players tab of the team
editor for the exhibition teams (kept in `looks.txt` beside the designs).

The team editor is worked from a gamepad as well as a mouse (`Ui/StudioPad.cs`):

| Press | What it does |
|---|---|
| Directions or left stick | from control to control; left and right move a slider |
| LB, RB | tab |
| LT, RT | piece of the uniform, layer of the logo, part of the face |
| A on the picture | picks the layer up: left stick moves it, right stick turns it (across) and sizes it (up and down), directions nudge |
| Right stick | turns the player, or comes closer |
| Y | skater or goalie; copies a layer in hand; picks several from the list; randomizes a face |
| X, right stick pressed | undo, redo |
| B | puts down, closes, then leaves |

Anything to be written (a league's name, the website's address and code, a search) opens `Ui/LetterBoard.cs`, letters to press; Select on
a league's page searches. The game-day pictures (`Gm/Faceoff.cs`) are brought down to the screen's range by `Shaders/Tone.shader`, which
keeps what's see-through in them; the camera's own grading doesn't.

Sliders are `Ui/Dial.cs`, the same with a mouse and a gamepad. Colours have three of them under the square, and letters have a board to
press. After a change the controls are drawn again, and `Kept` puts the gamepad back on the one it was on.

## Edges (stage 15.19)

The motions gone over against video from several sides (`docs/hockey-motion-notes.md`, "Edges, frame by frame"). His lean was capped at 26 degrees; players on
video go to twice that. Now stops, tight turns and backward skating sit down into the ice, checks drive off the back leg, passes finish where they went, and a hard
stop throws a sheet of snow. The lean, the feet and the hands have momentum, so nothing flips over in a frame.

## Bumps, boards and nets (stage 15.18, core 0.26.0)

Before this only a body check did anything to anybody. Measured over whole games, men skated through or into each other about
1,200 times a game without either noticing, and into the boards at more than 5 m/s some 150 times. Now contact counts, whoever meant it
(`Sim/Match.Bumps.cs`):

| What | What happens |
| --- | --- |
| Two men touch at `BumpAt` (0.8 m/s) or more | each takes his share of it by weight: a shove off his line, his shoulders turned, a sound, a rumble |
| Again before he's gathered himself | `PlayerState.Rocked` (0 to 1, gone in about half a second) makes him slower, looser with a pass or a shot, and easier to knock over |
| Into the boards | they give a little back; from `BoardsAt` it's a knock, and the glass there shivers |
| Over a man lying on the ice | from `TripAt` he may go over him |
| Into a goal frame hard enough (`PegsHold`) | it comes off its pegs and slides, play is blown dead, and the draw goes outside if the attackers did it |

- **They look where they're going.** `Steering.RoundMen` has the AI pick, of a few ways round a man in the way, the nearest to where it was
  going, stick to the side it picked, or ease up to let him through. It doesn't avoid the puck carrier, nor give way in a race for a loose puck.
- **What you see:** `SkaterMotion.Knocked` sways him with the knock and turns his shoulders, `RinkView.Shake` moves the panes, `RinkView.Nets` draws
  a net where it was shoved to, and the camera gives a few centimetres when it's your man.
- **Hands** only move fast when there's a puck or a play near them. Before, the blade could cross a man's body in a frame or two with the puck at
  the other end.
- `match-harness hits` counts bumps, men into the boards, trips and nets off (next to none between computer teams, about one in two games with a person driving the net; `rules.sliders.nets` makes it easier or stops it).

**Calibration**, 1,200 games. It had drifted over the 15.x stages (the first column is 0.25.0), so it was set again:

| | Before | Now | NHL |
| --- | --- | --- | --- |
| Goals a team | 3.74 | 3.13 | 3.05 |
| Shots on goal a team | 29.5 | 27.9 | 28.8 |
| Attempts a team | 70 | 59.8 | 57 |
| Save % | .877 | .893 | .901 |
| Hits a team | 25.4 | 22.9 | 22 |
| Blocks a team | 18.1 | 14.1 | 14 |
| Penalty minutes a team | 6.8 | 7.1 | 7.5 |
| Power-play % | 18.8 | 15.1 | 21 |
| Games to overtime | 13.3% | 13.7% | 23% |

Eleven of the fifteen measures are inside tolerance. The power play is the one to work on next: it spends nearly half its time breaking out and only a
fifth of it set up in the zone.

## The toe drag (stage 15.17, core 0.25.0)

Rolling the stick around the bottom used to slide the puck back on a flat blade, and pausing there wound up a slap shot. Now it's a toe drag, done one of two ways:

- *Rolled:* the right stick out to his forehand, then around the bottom along its rim.
- *Clicked:* the right stick clicked in and pulled down (within `SkillStick.ClickWait`, 0.4 s), from anywhere.

The puck is hooked with the toe of the blade and pulled in at 6 m/s (`Stick.DragSpeed`) to just in front of his feet, where it stays as long as the stick is held down: no windup builds. From there, up is a snap shot from in
close, on around to his backhand and up is a backhand, and back to the middle carries on handling it. Pulled straight down through the middle, without a click, is a slap shot as before. Rolled from the backhand side the puck comes
in the same way, off the blade instead of the toe. The Buttons layout keeps protecting the puck on the click, so there it's only rolled. The AI doesn't use it.

`IntentButtons.Toe` tells the core, `PlayerFrame.Toe` the animation. In `SkaterMotion` his wrists roll the stick 105 degrees over, so the blade stands on its toe with the heel up and its face looks back at him, the puck in front of
it; the top hand comes up and out in front of his chest, elbow down. `ToeDragTests` checks that for both hands, and that nothing jumps going in, coming out or shooting.

## The skill stick, as hockey games have it (stage 15.16, core 0.24.0)

From the sixth playtest: the skill stick was "broken", and should work as EA's NHL games have it. Ours moved the blade to wherever on the rink the stick pointed, so a push up only shot if he happened to be
facing up the screen, and a shot needed a flick of 5 stick lengths a second. Skating sideways, a push at the net was a deke. Now it's his own stick (`core/View/SkillStick.cs`), whichever way he faces:

| Right stick, with the puck | What he does |
|---|---|
| Left, right | handles it to his own left or right, in front of him, as far as it's pushed |
| Up | shoots, however fast it's pushed: a snap shot from the middle, a wrist shot from out wide on his forehand or off a short pull |
| Down, then up | a slap shot, once it's been held down for 8 ticks (0.13 s). Pulling back is the windup and the push only swings: 8 ticks, however long it was held. The longer the pull, the higher the stick and the harder the shot, up to 24 ticks (0.47.0) |
| Out to his backhand, then up | a backhand |
| Down, then let go | a fake |
| Rolled around the bottom | a toe drag (stage 15.17) |

- **It's relative to the player, never the screen** (the owner's call): right on the stick is his right even when he's coming down the screen at you, and up is ahead of him. `PadState.Up` says which way the camera had the stick, so that can be undone.
  Playing the **away** team, left and right match the screen instead, also the owner's call: they change over when he turns to skate toward the camera, but never while the stick is held to a side.
- **One push, one shot:** the stick has to have been down below 0.3 since the last shot, or since he got the puck, so a stick still held up when a pass arrives doesn't fire it.
- **Aim** is the left stick (or the cursor), exactly as for the shoot button, and it picks the height too (stage 15.26). How hard it goes is down to the shot and the shooter, not how fast the thumb moved.
- **After a shot** he finishes his swing before he turns (`Skating.FollowingThrough`), and a left stick still where it picked the corner doesn't steer for 0.6 s (`ShotPicker.ThumbStays`): he used to whip round to face it.
- **One-timer:** up while the pass is on its way, or back to wind up for it. To the side doesn't count.
- Without the puck his blade follows the stick the same way, and with the stick held out a flick up pokes ahead of him. A flick that throws a hit is the one thing that goes the way it points on the screen: it's aimed at a man, not at a side. The mouse's skill stick (middle button) works the same way as the gamepad's.
- Not there yet, from EA's list: the special dekes (between the legs, one-handed, the lacrosse move). They need motions of their own.
- `SkillStickTests.cs` covers each row from every facing. The build's self-check takes slap shots with a pretend gamepad.

## Shots that look like shots (stage 15.15, core 0.23.0)

From the owner's fifth playtest: the shooting was "completely janked". Seen frame by frame, he stood square to the net, feet side by side, and only his arms moved, between three poses with a stop at each.

- **`ShotMotion.cs`** holds each shot as a list of whole-body moments (skates, hips, chest, hands, blade), timed in seconds from when the puck leaves, with one smooth curve through them. The numbers come from
  slow-motion video and one motion-capture paper: `docs/hockey-motion-notes.md`, "Shots, frame by frame". To change a shot, use the animation studio or its lines in `Resources/Players/Shots.txt`.
- **`SkaterMotion.Shoot`** runs the clock. Up to the moment the puck leaves, the core's windup sets it; after that it's his own, so he follows through and holds his finish whatever the core has him do next.
  Until contact the blade is where the core has it, so the drawn stick meets the real puck. At speed he glides through it: skates run the way he's going, less turn, a lower finish.
- **The blade stays level** through a slap shot or one-timer (`Shots.Level`), and his palms stay over the shaft (`SkaterMotion.Held`). It used to take its angle from the way the shaft leaned, so it turned right over as the stick came up past level.
- **A puck already drawn back** used to be shot on the same tick, with no swing at all. Now the swing itself is always left (`ActionSpec.Swing`: 8 ticks for a slap shot, 4 for the rest), and held back long enough the stick goes up for a slap shot before he lets go.
- `ShotTests.cs` checks the shape: side on, hips before shoulders, weight onto the front foot, blade on the puck as it leaves, a held finish, and nothing that jumps. `HockeyGM > Pose gallery` shows every shot in twelve frames from the side and in front.

## Light, ice, cloth and the building (stage 15.14)

Only what's drawn changed; the core is the same. Everything is made in code or by `match/art/build_models.py`: there are no picture files here (the only ones are the
dressing room's, behind a league's pages: `match/art/room_pictures.py` and `build_room.py`, which say how to make them again).

- **Shaders** (`Assets/Match/Resources/Shaders`, there so a build keeps them; `Mats.Of(name)`): `Gear` for anything worn and most hard things, `Ice`, `Crowd`, `Glass`. `Gear.MadeOf` in
  `PlayerModel.cs` is the table of what each piece is made of. Weaves, grain, folds and skate marks are worked out in `Feel.cs`. They're laid on in the rest pose, which `Editor/PlayerModels.cs`
  keeps in mesh channels 2 and 3 when a model is imported, so nothing swims as he moves.
- **Ice** reflects the rink: `IceMirror` films it from below at half size before each picture, with a renderer that has no corner shading (`Assets/Settings/Mirror_Renderer.asset`).
- **Light** (`Lens.cs`): one shadow-casting light, four corner lamps, and one picture of the room for shiny things, taken again when the home team changes. The television look (`Resources/Look.asset`)
  is written by `HockeyGM > Make the look`; change the numbers in `Editor/LookMaker.cs`. Goal replays blur the stands (`Lens.Focus`).
- **The building** (`ArenaView.cs`): two decks, suites, a ribbon of lights with the home team's name, and a roof. A farm team's (`game.venue: "small"`) has nine rows, a bare wall and no scoreboard over centre ice. The people are drawn by `Fans.cs` (see "The people"). What hangs from the roof is on the layer
  `Layers.Rafters`, which a camera above it doesn't draw. The benches and penalty boxes (`RinkTrim.cs`) seat real player models, posed once and drawn as one mesh each.
- `ArtTests.cs` checks it. On the owner's computer (RTX 4070, 1600 x 900) the self-check went from 523 to 409 frames a second.

## The people

Players' heads come from scans of real people; their hair and beards are grown in Blender, and the crowd is made from formulas.

- **The heads** (`art/scan`): ICT-FaceKit (USC, MIT licence: the notice is beside it, and in every Windows build) is what sets of real, scanned faces have in common and how they
  differ. `prepare.py` makes one ordinary man of it, thirty-two men who differ from him as people do, twenty-nine sliders, and blinking, smiling and scowling, all in `scan.npz`, so the download
  isn't needed again. `skins.py` makes the skins, young and older, from MakeHuman's (CC0). `zones.py` says where hair grows.
- **Hair and beards** (`art/build_people.py`, about ten seconds): eleven haircuts, thirteen beards, brows and lashes, as strands grown over the skin, again inside a helmet and a mask. The file holds the middle line of
  each strand and the bit of skin it's tied to, so they fit any face:
  `blender -b --python-use-system-env -P match/art/build_people.py -- match/unity/Assets/Match/Resources/People`.
- **A look** (`core/Design/Look.cs`): two of the faces and how much of each, the sliders, skin, eyes, hair, beard, their colours, grey, weathering, eyebrows and hairline. `Look.Of(name, age)` gives
  everyone the same one every time. `Look.Drawn` keeps sliders that add up on the same part of a face from going further than people do. Looks written the first way ("1:") are still read.
- **On the player** (`Skull.cs`, `People.cs`): a man's face is worked out once, into a plain mesh, and kept inside his helmet or mask. Three distances: under his nose, across the rink, and the seats, with
  fewer triangles and fewer, wider locks each time; what a helmet hides isn't drawn. The first of these is most of what he takes to hold, so in a match it's made in the background when a camera comes
  near him, and the last ten men keep theirs (`Head.Nearer`). The rest are made on every core before the teams come out (`People.Expect`).
  On the owner's computer the self-check ran at 308 frames a second, against 267 for the build before it. Close the Unity editor before timing one: open for a day, it held 9 of the graphics card's 12 GB, and both ran at a third of that or less.
- **What hangs swings** (`Sway.cs`): five guide chains for long hair and three for a big beard, which bend and can't stretch, after Müller, Kim and Chentanez,
  [Fast Simulation of Inextensible Hair and Fur](https://matthias-research.github.io/pages/publications/FTLHairFur.pdf). Only worked out for whoever is seen close up.
- **Shaders:** `Skin` (light gets into it and comes out redder; stubble and a shaved head are painted hair by hair), `Eye`, `Hair` (strands with their own shine), all lit through `Lamps.hlsl`.
- **The customizer** (`LookEditor.cs`): a face to start from, one to mix in, sliders by the part of the face (he turns to show it), skin, hair and beard.
- **The crowd** (`Fans.cs`, `Fans.shader`): ten figures from `art/build_crowd.py` (their heads are a formula, `art/head.py`) at three sizes, sixteen ways to sit, clap and jump up. The
  graphics card bends each of about 9,800 people; what he wears comes from a list. They watch the puck. `Rooms.shader` works out the lit
  rooms behind the suites' windows and the ways out. Needs a card with compute buffers: without one the seats are empty.
- **A glove's cuff** has a bone of its own (`Cuff.L`, `Cuff.R`), which `PlayerModel.Turn` lines up with the forearm.

## Goalies who can be beaten, and players who look like players (stage 15.13, core 0.22.0)

From the owner's fourth playtest: goalies turned round to look behind their net and slid along a rail, and players handled the puck as if nursing a wound.
What the video and the reading showed, with links, is in `docs/hockey-motion-notes.md`.

**Goalies** (`Match.Goalie.cs`, `Match.Saves.cs`, `GoalieGear.cs`; `npm run match -- goalies <setups> --goals` says where each goal went in and what he was doing)

- **Puck behind the net:** he's against the post, facing the ice, and follows it with his head. He changes posts when it has clearly gone to the other side.
- **Nothing is decided beforehand.** He sees a shot after a moment and reads it a little wrong; reflexes and positioning are how soon and how wrong. Then the puck hits him or it doesn't.
- **A save costs him.** A leg kicked out has to be gathered before he can push or get up, and a push he has started he sees through, wherever the puck goes meanwhile.
  So rebounds, passes across and fakes find him down, or off his spot.
- **Alone with him** (`AI/Breakaway.cs`) a man shoots, or shows it on one side and takes it to the other.

**Skaters** (`SkaterMotion.cs`)

- **One motion** (`SkaterStride.cs`): the legs are slow waves, and hips, shoulders and arms follow them, each a little later. With the puck he keeps his shoulders still. No two men skate quite alike.
- **Two speeds.** The ordinary stride is easy; *all out* is its own motion, a button (click the left stick, Left Shift) and it costs energy. The computer uses it for races, open ice and getting back. A person's man (`IntentButtons.Person`) has an ordinary pace of 94% of his top speed instead of 84%, and goes all out by himself once the stick has been held right over one way for 40 ticks (`PadControl.Runs`): in the playtest nobody clicked, and the computer, all out a third of the time, was always a step faster. `npm run match -- feel match/fixtures` compares the two, and throws hits from every distance.
- **Hands.** The top hand has the knob, held like a sword; the bottom hand is halfway down, or swings. Two hands are the rule: one comes off for skating all out, or in his own end
  to put his stick in a passing lane (`Physics/Grip.cs`). Pokes, shielding the puck and gloving one down are one-handed too. When an arm can't get to the shaft the hand slides up it.
- **On the puck:** standing, a wide base with weight and hands going with it; at speed it's pushed out ahead with few touches. Without it he stands taller and looks around.
- **Shots:** standing, drawn from behind the back foot, the top hand pushed away from the body so the stick bends, and finished with the stick level at the net. In stride he never stops
  skating, and it's short and low. A one-timer waits with the blade up (`IntentButtons.Cocked`, for the picture only).
- `HockeyGM > Pose gallery` has a strip for each.

## Built for a controller (stage 15.12, core 0.21.0)

Matches are meant for a gamepad; the mouse and keyboard still work, and are what the manager's side of the game (and the team editor) is made for.

- **Two layouts** (`core/View/PadLayout.cs`), chosen in Settings or on the Controls page. *Skill stick*, the default, is laid out as hockey games are: the right stick handles the puck,
  shoots (back, then forward) and, without the puck, hits; RT passes, or picks another man; RB is a saucer pass, or a poke (hold it to keep the stick out); LB protects the puck, or
  lifts a stick; A shoots, X hits, B blocks, Y calls for the puck, LT skates backward. *Buttons* is the first layout, with a button for everything.
- **What a button means is settled when it's pressed.** A trigger held for a pass that's broken up doesn't jump to another man, and one that picked a man doesn't pass away the puck he gets.
- **The right stick** also takes a faceoff (flick it the way you want the draw to go as the puck lands) and, pushed up while a pass is coming, is the one-timer. The left stick aims its shots.
- **The device in use** (`Device.cs` in Unity) is the one touched last. Only that one plays, and every prompt is for it, with PlayStation names on a PlayStation pad. Before this, a
  mouse lying beside the gamepad aimed its passes and shots. If the gamepad is unplugged the game pauses.
- **Menus:** every match screen works from the d-pad or left stick, with A and B; the right stick scrolls, going back lands where you were, and left and right change a setting. The end
  of a period or a game waits a moment before it listens, so a press meant for the game doesn't skip it.
- **D-pad in a game:** up changes the camera, left and right zoom. In a replay: A pauses, LB and RB change the speed, left and right go back and forward.
- **Vibration** (`Rumble`) for hits by how hard they were, shots, blocks, the iron and goals; there's a setting for it.
- The build's self-check plays from the menu into a game, through a draw and out again with a pretend gamepad.

## Faceoffs, clears and pucks in the air (stage 15.11, core 0.20.0)

From the owner's third playtest: draws felt random, and the computer chipped every draw it won in its own end out past a defender who let it float by him.
`npm run match -- draws <setups>` reports who wins them and what happens next.

- **A draw is timed** (`core/Sim/Match.Faceoff.cs`). The linesman holds the puck out, shows it, and drops it after a wait nobody knows (`EarliestDrop` to `LatestDrop`).
  Swing as it lands: early or late counts against you, and a swing before he lets go is wasted.
- **And picked.** Before it falls each man picks with the stick: *pull* it back, *tie up* the other man, or *sweep* it to a side. Tie-up beats pull, pull beats
  sweep, sweep beats tie-up. The pick also says where the puck goes. Every centre has a favourite, which the panel shows, and the easier the level the more he sticks to it.
- **Then the ratings.** Timing, pick and the two faceoff ratings are added up with a little luck. Between two computer men the better one wins 57% when he's 5 to 15 better and
  about two in three beyond that.
- **Chip-outs** are for when there's nothing better, and less than that just after a won draw. Clean wins in his own end chipped out went from 70% to about 10%. With a man right on
  him he may also fire it the length of the ice, which is often an icing.
- **Gloves** (`core/Sim/Match.Glove.cs`): a puck off the ice and moving slowly within the other team's reach can be knocked down to a man's feet. The chance falls with its
  speed, and if it's behind him or over his head, and grows with his hands and his reading of the game. He won't skate to where a puck will be while it's still over his head.
- **Round the net:** a puck leaning on the back of the goal could be left there for half a minute, since a spot that close to the frame never counted as reachable.
  `NetGeometry.Way` now goes to just outside it first (`RoundTheNetTests`).
- **Drawn:** the linesman (`Linesman.cs`), a ring that closes on the dot as the puck falls, the picks and what beat what (`HudView`), and the glove hand going up.
- **Calibration** plays 96 games rather than 48: the same teams' power play came out anywhere from 9% to 14% over 48.

## Hits and ragdolls (stage 15.10, core 0.19.0)

A hit used to be a roll of the dice that put a man down or didn't. Now it's the collision (`core/Physics/BodyContact.cs`), and `npm run match -- hits <setups>`
reports how hard men meet and what it does to them.

- **The shove.** Two men trade momentum by their weights and closing speed. A man throwing a check adds the drive of his legs (60 to 260 N s, by checking,
  strength, how square he is and how tired), and it pushes back on him just as hard, so a small man can bounce off a big one and go down himself.
- **The jolt** is what that does to each man's speed. It's set against what he can take: his strength, checking and skating, and energy. Someone who sees it coming takes more, someone
  looking at the puck or hit from behind takes less, and so does a man side on, at full speed, shooting, or already stumbling. Shielding the puck helps, and so do the boards.
- **What happens** follows from the two, with a little luck: he feels it, he *stumbles* (slow and no stick for a quarter to three quarters of a second), he *falls* (1.1 to 1.8 s), or he's
  *flattened* (2.1 to 3.5 s). The harder he's rocked, the likelier the puck comes off his stick; good hands keep more of them.
- **Strength** has no rating of its own: it's his size, how thick he is for his height, and his checking.
- **Two men who just run into each other** ride off, so it's a stumble now and then. If one didn't see the other it's worse.
- Per game, both teams, over 64 games: 49 checks, of which 19 are bumps, 17 stumbles, 10 falls and 1.4 flattenings. The men flattened were 23 lb lighter than the hitter on average.
- **The ragdoll** (`Ragdoll.cs`): a man off his feet is fourteen weights joined by his bones, thrown by the shove, lift and spin the core worked out. He slides, folds, hits the boards
  and holds on to his stick. A man who only lost his feet draws himself in; a flattened one doesn't. He's gathered into the kneeling pose for the last
  0.85 s and gets up. It's drawing only: nothing in the match depends on it, and it runs on the frames alone, so replays show it too.
- Rebalanced with it: 200 games give 3.05 goals and 29.7 shots a team and a .901 save percentage, all on the NHL's figures. A goalie's ratings count for more than they did. The power
  play is still low (12 to 15%, against 21%).
- Stumbles sway his trunk, step a foot out and take his bottom hand off the stick. Hits sound as loud as they were hard.

## The goalie's body and a heavier puck (stage 15.9, core 0.18.0)

Asked for by the owner. The code is `core/Physics/GoalieGear.cs` (his gear and stances), `core/Sim/Match.Saves.cs` (moving, reaching, holding) and
`PuckPhysics.cs`; `npm run match -- goalies <setups>` reports which gear stops shots, what comes off it and how he moves (`--trace` shows goals that went in off him).

- **Ratings decide whether he gets there, physics decides the rest.** A shot's chance is `ShotQuality`'s, times where it's going (`Opening`: a third for one
  straight into him, up to 1.8 times for a corner he has to stretch for). If he stops it, a piece of gear gets to it; if it beats him he's late and short,
  and the puck goes by. A stopped puck then bounces off that gear like any other surface, and can still end up in the net.
- **Gear** is ten plates, placed by his stance: pads, blocker, glove, chest, mask, arms, stick. Pads and blocker are stiff foam (a shot comes
  back at about 12 m/s), the chest and arms are soft (under 5), and between his knees it dies. Good rebound control turns the pads out toward the corners.
- **Holding it:** the glove nearly always keeps what it catches; a puck square in the chest he folds over; a slow one at his feet with somebody coming he
  covers with the glove, if it's still there when it lands. Otherwise it's loose. With nobody near he plays it.
- **Stances:** standing; butterfly; RVH (the post-side pad along the ice, sealed on the post) for pucks beside and behind the net; VH (post leg upright) for a
  shooter at a dead angle. Dropping takes 0.2 s, getting up 0.45 to 0.75 s.
- **Edges:** shuffles for short moves, T-pushes over 0.55 m, slides when he's down, each with a push, a top speed and a stop.
- Every goalie catches with his left hand on the ice, as the model does, whatever his setup says.
- **The model:** each pad is a stiff piece on its own bone, about 7 cm of foam from the boot to the thigh and square at the top (`PILLOW` in `build_models.py`), with a stack inside the
  knee to kneel on. Down, it lies on its inner edge with its face to the shooter and the leg turned behind it.
- **Down, he's on his knees** (`SkaterMotion.GoalieBody`): the knee's place is set, on the stack behind the pad and close under him, and the rest follows. The thigh turns in at the hip as far as a goalie's
  goes, so the shin runs out and back more than the pad does; the pad turns a quarter round the leg to lie flat; the skate trails with its toe out, partly from the ankle and partly from the
  shin turning under a bent knee. `JointTests.HisKneesAreDownWhenHisPadsAre` holds it for the butterfly and both post stances.
- **The puck** is frozen rubber: what gives is the other thing. Each `Surface` has a hardness, falling with the speed of the hit, and a grip: steel posts ring,
  boards give back about a fifth of a hard shot, glass less, netting almost nothing, ice next to nothing. It rubs along a wall by how hard it's pressed on it, so a rim still
  goes round the corner. The starting points were a puck patent's 27 to 35% loss of bounce when frozen and WSU's finding that speed and temperature
  both matter; no measurement of pucks on boards or pads turned up, so those are set by eye.
- **Dump-ins** need a defender in the way (`Decisions.Challenged`): up ice within 4.5 m and near his path. A man chasing doesn't count.
- 200 games: 3.4 goals and 28 shots a team, save percentage .887, 25 hits. In 64 games, 30 dump-ins a team, none with the way clear; a save comes loose off the
  pads and blocker nearly every time, off the chest about half the time, and off the glove about a quarter.

## The second playtest (stage 15.8, core 0.17.0)

What the owner saw, and what changed. `npm run match -- habits <setups>` measures these the way a person watching sees them; the figures are from it,
0.16.0 first.

- **Pucks nobody went for.** Roles were held for three quarters of a second, so the nearest man could watch while another came from across the ice, and
  a person near the puck had it left to him. Now whoever gets there first goes (`TeamBrain.SendOne`); a person only if he's going for it.
- **Giving up the blue line.** Defencemen backed out as soon as the puck was loose. They hold the line until the other side has it and is coming out,
  then stay ahead of it (`HoldTheLine`). Both of them out of the zone with the puck in it: 15% of the time to 11%.
- **Defenders who watch.** The nearest man always goes at the carrier (`SendAtCarrier`, and `PressTheCarrier` on the kill), skates with him instead of
  stopping where he was (`Steering.Pursue`), closes right up on one who has slowed down, and plays the stick more often. Hits 23 a team to about 24.
- **Carriers who stand still.** Pressed, he turns away and keeps his feet moving (`TeamAI.Escape`); covered for half a second (a second on the power play)
  he has to make a play. Standing on it for a second: 17 times a game to almost never. On the power play everybody works around his spot
  (`Working`, `PowerPlayWalk`): standing still, 40% of the time to 12%.
- **Shots from the point, traffic, tips.** With the puck up high a forward stands in the goalie's eyes, and a point shot is worth more with a lane and with
  traffic in front (`Decisions.PointShot`, `TrafficShot`). Screens nearly double the chance of a shot going in. A shot passing a teammate's stick or
  body within 7 m of the net may be tipped (`Match.TryTips`): 12% for the worst hands to about 50% for the best, from `handling` and `offIQ`, better for
  men who live in front of the net and worse with a man on him. It changes direction, often on net, and the goalie was set for the first shot. It works for a
  person's skater too: be in the lane.
- **Aim assist** (`Match.Assisted`; the aiming and the numbers are now stage 15.26's): a person's shot from inside the attacking zone always goes at the net, leans to the side he's pointing as seen from the
  puck, and has 45% of the usual spread; a man on him widens it less. A flick of the skill stick roughly at the net counts. The rating still sets the spread.
- **Standing up.** From photographs: players coast nearly upright on soft knees and only get down to it to drive, turn, stop, shoot, hit or reach.
  `SkaterMotion.Work` (0 to 1) sets the hips, knees and trunk: 9 degrees forward coasting, 38 driving; it was 27 all the time.

**Balance:** defenders engage more, so fouls are called a little less often for each. The power play scores less than the NHL's (about 15%), and Pro is
harder: the scripted person wins 58% of games there, where it was 76%.

**The team editor:** the goalie on the mask art page has the big window (*Bigger sheet* swaps them), the wheel goes right in on the mask, and
dragging up and down looks at it from above or below. The mask has no chin colour of its own any more: put a shape there. (`chin` stays in the contract, and the website's
editor and its parked 3D match still paint it.)

**Pictures:** *Picture* on a logo's page, on jersey art and on mask art brings in a PNG (up to 10 MB and 4096 pixels a side) or an SVG (up to 2 MB, 4000 shapes) as a layer.
`core/Design/Svg.cs` reads the SVG itself (shapes, paths, groups, gradients, simple style sheets, reused parts; letters, effects and pictures inside it are left
out, and the editor says so) and paints it once. See-through margins are trimmed and the picture is kept at up to 1024 pixels as
`designs/pictures/<id>.png`; the layer's shape is `image.<id>`, so the design stays small, and it's still sound on a computer without the file.
`Picture.Shape` is the outline of what's in it, so a crest's edge, its zigzag stitches (in the picture's own colours) and its shadow
go round the picture and not round its frame.
*Copy code* leaves pictures out, and the website's checks refuse them. The mask is painted 2048 across now.

## One hand on the stick (stage 15.7, core 0.16.0)

Skaters used to keep both hands on the stick all game. Coaches teach the opposite: only the top hand most of the time (faster, better balanced), and the
second hand back on when he's in the play. `core/Physics/Grip.cs` decides it each tick, the same way for the AI and for people:

*(The rule itself was changed in stage 15.13: two hands unless he's skating all out or reaching into a lane in his own end. What follows is how it was.)*

- **Two hands:** near a loose puck, within 15 m of a teammate who has it (a pass may come), body to body or battling in front of his own net, handling the
  puck in traffic, and for every shot, pass, check, lift and faceoff.
- **One hand:** poking; checking the carrier from a stick's length away or more, the blade held in the lane toward the puck; backchecking, covering and
  chasing; well behind his own team's rush; changing; carrying the puck into open ice; and shielding it, the free arm out against the nearest man.
- The hand takes 9 ticks to come off or go back. Over two minutes of AI play skaters had a hand free 36% of the time, 3% within 12 m of a teammate with the puck.

**Defending with it.** Without the puck, left button or F (A or X on a gamepad) still pokes at once, now in one hand toward the cursor (up to 50 degrees
to either side) instead of straight ahead. Held down, the stick stays out (`IntentButtons.Reach`): 35 cm longer, following the cursor through a wide arc in
front of him. It's in the way of passes, and swung quickly across the carrier's puck it can knock it loose (`Match.Sweep`, the same odds as a poke, once every half
second). The price: one hand only knocks a hard pass down, and catching the man instead of the puck is the same foul.

**In the view**, the free arm swings with the stride, rides out for balance in a glide or a poke, and goes back to the shaft round the outside. The hand on
the stick now lies obliquely across the shaft, in line with the forearm (`SkaterMotion.Grip`).

**Calibration:** with sticks in lanes, defenders poked more and penalties went from 6.9 to 8.9 a game; they now poke from a little nearer and a missed one is
called slightly less often. 400 soaked games: 7.0 penalties, 5.7 goals, 26.8 shots a team, none stuck (6.9, 5.6 and 27.1 before).

## The equipment (stage 15.6)

Everything the players wear and carry was remodelled in `art/build_models.py` from photographs of real gear, side on, from behind and three-quarter:

- **Helmet**: a two-piece shell with a raised brow band, slots and wedge vents, clear ear loops and a chin strap, and a curved visor.
  **Skates**: a boot shaped from its side view, with a toe cap, tongue, laces, tendon guard, a holder with two towers and a runner with rolled ends.
  **Gloves**: a flared cuff, a wrist roll, and every finger in three blocks, closed round the shaft. **Pants, shin pads, sweater**: padded panels, a round
  knee over a flat shin, and folds in the cloth. **Stick**: a blade with a curve, rocker, round toe and tape.
- **Goalie**: leg pads as thin square slabs kicked forward over the skate, with calf wraps, a knee block and straps behind; a blocker with a thumb
  shield; a catcher that is a deep dish with a laced pocket and a one-piece thumb and cuff; and a paddle stick.
- Shapes come from `moulded` (a net of control points for half a piece, mirrored and smoothed by subdivision), `pad` (a stuffed block) and `loft`
  with a `bump` for folds. A glove is stiff to the end of its cuff: shared with the forearm, the cuff wrings when he turns his wrist.
- **Two builds of each man** (`near_and_far`): about 42,000 triangles for a skater and 57,000 for a goalie close up, 16,000 and 23,000 once he fills
  less than 30% of the screen's height (`PlayerModel.CloseUp`). The materials and the team designer's sheets are the same for both.

## Nets, masks and the puck (stage 15.5, core 0.15.0)

- **One net shape for everything** (`core/Rink/NetGeometry.cs`): the base pipe swells 8 in past each post and curves round the back, the shelf
  at the top is 20 in deep to the base's 40, and the netting hangs straight between. `Outline(k, z)` is what `RinkView` draws and what the puck
  hits; netting leans in, so a puck in the air glances up off it.
- **Nets are solid to skaters.** Until now they skated through them. `KeepOut` turns a man along the frame, a stick can't reach through the
  netting, and `Steering.RoundNet` takes the AI round by the shortest way. The goalie keeps his own routes. 600 games against
  the core before it: goals 6.3 and 6.4 a game, shots 31.0 and 30.5 a team, no stuck games in either.
- **The puck** is black and drawn at its real size, 7.6 cm by 2.5 (the owner, 2026-12-23), with a dark soft shadow straight below it that's never under
  2.4% of the screen's height (about 22 pixels at 900 lines), and widens and fades as it rises. No halo, no trail.
- **The goalie's mask** (`mask` in `art/build_models.py`) is a net of control points measured off photographs of a modern mask with a cat-eye
  cage, from the side, the front and below, then subdivided. From the side the chin drops nearly straight; from below it's a round U with the jaw
  running straight out to the ears. The cage (`CAGE_TOP`, `CAGE_SIDE`, `CAGE_LOW`, `CAGE_BARS`) has its own measurements: a level top bar in line
  with the top of the ear panels, straight sides well behind the opening, a soft point under the mouth, and eye bars standing out in front of the nose.
  The paint sheet grew from 78 x 29 to 78 x 40 (`Kit.MaskH`, `SHEET.mask`); layers people have placed stay at the same distance from the top.
- Men have faces now: eyes, brows and a nose show through the bigger opening.

## Sound, replays and the building (stage 14)

- **Recordings** (`Resources/Sounds`, 5.2 MB): sticks, pucks, boards, glass, posts, hits, skates, the whistle, the horn and the
  crowd, cut by `art/build_sounds.py` from recordings on freesound.org. Most were given to the public domain (CC0); eight are CC BY 4.0, which
  asks that who made them is named wherever the game goes. `Credits.txt` beside them lists every one. A knock starts within 4 ms of being played. The originals aren't in the repo.
- **What's made from those cuts** (the script's second step, `made`; it needs no recordings): pads, glove, blocks, the net, stick on stick, stick
  lifts and the buzzer, in several takes, light and heavy ("Pad Soft 1", "Pad Hard 1"). `core/Sound/Takes.cs` picks one that suits the force and
  wasn't just heard.
- **The crowd never goes round.** Its beds are 29 to 59 seconds long, made of overlapping scraps of the crowd recordings (`art/sounds`, most of them real games), half of
  them backwards, with any voice that stood out held down. `core/Sound/CrowdMix.cs` keeps two up, one to each side, and trades them at random, each
  time from a new place. Over five minutes the old loop matched itself completely (1.00) every 10.5 seconds; now no lag from 2 to 150 seconds gets above 0.06.
- **The rest is made from nothing** (`core/Sound/Synth.cs`, `SoundBank.cs`): the tunes and the menu's click. It can make all of them,
  and stands in for a recording that's missing. `npm run match -- sounds <folder>` writes them as .wav files.
- **`Ceiling`** sits with the ears and keeps a goal's horn, roar and crowd from crackling.
- **What to play** is worked out in the core (`core/Sound/Cues.cs`) from the match, one tick at a time: shots, saves, posts, boards, hits,
  skates, whistles, and how the crowd feels (`Buzz`, `Cheer`). It only reads, so live games and recordings sound the same and a game
  plays out the same with nobody listening. `SoundBooth` plays it; Settings has a volume each for effects, crowd and music.
- **Goals are shown again** (`GoalReplay.cs`) about a second and a half later, slower and from close by, off a tape of the last ten
  seconds (`core/View/FrameTape.cs`). The match waits and nothing in it changes. Space, Enter or a click skips. Games open with a card
  of both teams while the camera comes down. Settings turns both off; tests and `Hurry` skip them.
- **The building** (`RinkTrim.cs`, `ArenaView.cs`): the home team's boards among invented sponsors, both benches and penalty boxes with men in
  them, goal lights, a scoreboard above each end, and a home crowd that jumps after its goals. Scorers put their arms up.

## Players: models and motion (stage 9)

- **Models.** `art/build_models.py` builds the skater and the goalie in Blender and writes the
  FBX files in `unity/Assets/Match/Resources/Players`. Change the script, not the files:
  `blender -b -P match/art/build_models.py -- match/unity/Assets/Match/Resources/Players [preview folder]`.
  Each piece of gear is its own material slot (jersey, pants, socks, gloves, helmet, pads, mask and so on), so
  uniforms can colour them one by one, and the sweater's UVs are laid out for patterns, crests and numbers.
- **Sticks.** `art/build_sticks.py`, run the same way. The wide faces of the shaft are in line with the blade, and the shaft, the print, the
  blade, its tape and the grip are five materials. Tape and print are pieces of their own, shown or hidden by what he chose in the look editor's
  "Stick" tab (`Look.StickPart`, `PlayerModel.DressStick`). It's written after a ";" in his look, and what he leaves alone is the team's.
- **Motion** is computed, not recorded: `SkaterMotion` poses the bones every frame from what the core says, so it
  can't disagree with the game. The reasons behind each motion are in
  [docs/hockey-motion-notes.md](../docs/hockey-motion-notes.md).
  - *Legs:* glide, stride, crossover, backward C-cuts and the hockey stop share one stride clock and are mixed
    by weights from the physics (his push, his speed, which way he faces), so there are no states to jump
    between. Skates and body have inertia.
  - *Upper body:* shots, passes, pokes, lifts, checks and blocks are layered over the legs, timed to the core's
    windup, release and recovery, and an interrupted one dies away.
  - *Stick:* the blade is always where the core has it, both hands reach for the shaft, and hands stay out of
    his body.
  - *Goalie:* stance, shuffle, T-push, butterfly, and glove, blocker and pad saves toward the shot.
- **Looking at it:** the menu HockeyGM > Pose gallery (or `-executeMethod HockeyGM.Game.Editor.PoseGallery.Shoot
  -gallery <folder>`) photographs every motion as a strip of moments.
- **The check** (`PlayersMoveSmoothlyWithTheStickWhereTheCoreHasIt`, a minute of AI hockey): blade never off the
  core's by 12 cm (18 while the blade hops over a puck he's handling; not counted while he carries the stick his own way), a hand off the shaft in under 2% of frames, no skate through the ice, and joints faster
  than 12 m/s in under 0.05%.

## Interface and arena (stage 9.5)

- **Where it is.** `unity/Assets/Match/Runtime/Ui`: `GameUi` puts it on screen, `HudView` is what shows during play,
  `Screens` every menu, `Report` the box score, `Teams` the clubs you can pick, `Prefs` the remembered settings. It is
  UI Toolkit, laid out for 1920 x 1080 and scaled; all of its looks are in `Resources/UI/Match.uss`, in the web app's
  colours and Oswald (open licence, beside the font). `MatchApp` runs the same without any of it.
- **During play:** the score bug (shots, clock, power play and its time left, delayed penalties, pulled goalie), your
  player (energy, who a pass goes to, shot power, one-timer), the skill stick, and banners for goals, penalties and
  whistles. The bug and player card sit beside the ice in the overhead view.
- **Around it:** main menu with an AI game behind it, team picker (the six clubs in the fixtures, home or away,
  difficulty, period length), practice, replays, controls, settings. Esc or Start pauses; periods end with a report and
  wait for you; the final has the three stars.
- **The arena** (`ArenaView`, `RinkView`): ice with skate marks, full NHL markings, boards, rail and glass posts, string
  nets, and a bowl of about 4,000 people, mostly in the home team's colours.
- **Checks:** `InterfaceTests` (every pairing of teams, the HUD through a whole game, every screen and back, periods).
  `HockeyGM.exe -smoke <folder>` clicks through it all with a pretend mouse, plays a game to its final box score,
  opens the replay, and writes pictures and result.txt.

## Team designs (stage 9.6)

- **A design is data** (`TeamDesign` in the schema): a palette of 2 to 8 colours, a logo and a second one, and home, away
  and third uniforms down to the tape. A colour is `#rrggbb` or the palette's number ("0" to "7"), so changing a team
  colour changes everything that uses it. Usually 2 to 6 KB; never over 32.
- **The library** is `packages/sim-core/src/design-parts.json` and its twin in `unity/Assets/Match/Resources/Design`: 214
  shapes, the 32 clubs' marks, 26 fonts, 18 patterns, yokes, pad styles, kits and colour schemes. `art/build_parts.py`
  makes both, from `tools/logo-svgs.tsx`'s export of the web app's logos; never edit them by hand. Shapes and icons are drawn in `art/icons.py`, letters in `art/lettering.py`,
  and a few fonts come from the DejaVu faces in `art/fonts` (free to pass on; the licence is beside them).
- **Bends and sizes:** a slider bends text, shapes and marks alike, and another sets the size of letters. Imported pictures don't bend.
- **Drawn twice, the same:** `core/Design` (`Artist`, `Kit`, and `Raster`, which paints it) and `sim-core/src/design.ts`
  (the same steps, to SVG). `fixtures/design/everything.draw.txt` is what both must come to: change one side, change the
  other. `npm run match -- design <design.json> --parts <parts.json> --out <png>` lays a uniform out flat.
- **In the game:** `TeamKit` paints a uniform and each player's name and number for the models, whose texture layout is in
  `art/build_models.py`. The home logo is at centre ice. Without a design a club gets its own colours, mark and one of
  the kits.
- **The editor** (main menu, Design a team; `Ui/Studio*.cs`, `LayerCanvas`, `KitStage`): layers of shapes, marks and
  letters to move, stretch, turn, flip, mirror, group and reorder; solid, faded, glowing and see-through fills; every
  piece of the uniform with a player wearing it beside you; undo; and a code to copy and paste designs with. Designs are
  kept in the game's own folder (`persistentDataPath/designs`), one file a team. Its logic (`LayerBench`,
  `DesignHistory`, `DesignCode`) is in the core.
- **In the web app** (`web/src/design`, `pages/Design.tsx`): each team's page shows its three uniforms (Jerseys tab), and
  a manager designs their own team at *Design your team*: colours, both logos layer by layer, jerseys, gear, goalie, and
  the same share codes as the game. `design.save` (`server/src/routers/design.ts`) takes only the manager's own team and
  only what `designErrors` passes. Designs live in the league's archive (`league.designs`), so daily saves don't carry
  them; the overview has only a revision number, and a browser asks for the logos once each time it moves. The drawing
  code and library load when first needed. `buildMatchSetup` puts the design in the setup.
- **Fair play** (`KitCheck`): the visitors change if the two teams look alike, down to plain white or black; a number that
  can't be read is painted in one that can; a broken or oversized design is refused and the club's default worn.
- **In a friends' league** the game's editor opens on your own team (`LeagueView.Kept`), starts from what the league has, and sends what you make
  (`ServerLeague.SaveDesign`). Until the website has it, it's held in `designs/unsent`. Pictures go first (`design.addPicture`): the league keeps
  them in `design_pictures` (`server/src/pictures.ts`), checks each against its id, and drops what no design shows. The game fetches the ones it
  hasn't got before it draws anything (`Pictures.Fetch`); a page gets them from `/api/pictures/<id>.png`. At most 12 a design and 3 MB each.
- **Checks:** `DesignTests` (both renderers, any two teams told apart, numbers, the editor's logic) and
  `design.test.ts`; `server/test/phase47.test.ts` (saving, who may, what's refused, imports); `InterfaceTests` opens every page of the editor and wears what it made; the build's self-check makes
  a logo and a jersey with the pretend mouse.

## Several people in one match (stage S11)

The core takes any number of people on either side. This is the core only: the Unity app still has one person, and joining
in, pads and the camera are S12's.

- **`View/PeopleControl`** owns a `PersonControl` for each person. Each tick every person `Choose`s in order, then one `Produce`
  has the AI play once around all of them (`TeamAI.SetHuman`, then `AddHuman` for the rest) and puts each person's own input
  over it. The only person on a side plays exactly as he does without it. `Scripted/ScriptedPeople` stands in for them in tests.
- **Two ways to have a skater:** *switching*, as before, or *one position* (LW, C, RW, LD, RD) all game: he plays whoever has
  that place in the lines on the ice now, whichever line is on. While nobody does (a change, a penalty kill without it) his
  `Controlled` is -1 and the AI plays.
- **No two people have the same skater.** When an AI teammate gets the puck, the person whose skater is nearest him gets him;
  if somebody has him already, nobody moves. Nobody switches into a position somebody else keeps. A person with nobody left to
  have (five of them on a penalty kill) waits at -1.
- **Passes:** to another person's skater, the pass is that person's to take and the passer stays where he is. Someone who keeps
  a position stays with it, and the AI finishes his passes.
- **Faceoffs and shootouts:** one person takes the draw; people who switch take turns in a shootout.
- **Difficulty:** with people on both sides both teams' AI play at the setup's level.
- **Contract:** `people` (side, name, and a position if he keeps one) is optional in the setup and the result, beside
  `controlledSide`, which is null with people on both sides. `schemaVersion` is still 1: documents without the list read, and are
  written, as before. A result's list has to match its setup's.

## The core so far (stages 2 to 8, 10 and 12)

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
- **Real so far:** periods, overtime by the setup's rules (3-on-3 or sudden death), the shootout
  played out, units from the lines with shift timers and changes on the fly through the bench door,
  faceoffs from the faceoff rating at the right dot, the rules of stage 7, and the full box score,
  events, game-winner, decisions and stars.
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

## Online (stages S13 to S15)

`core/Online` is two to ten people playing one match from different computers, up to five a side: "Play online" on the main menu. The host gets a code of six
letters, the others type it, and nobody needs an account. It's tested over a pretend connection and a pretend relay (`core.tests/OnlineTests.cs`, `RelayTests.cs`,
`Tests/EditMode/OnlineTests.cs`), and over the real relay between two programs on one computer, not yet between two houses.

- **Unity Relay introduces them** (core 0.43.0): `RelayDesk` signs the computer in with Unity without a name or password and gets a place and its code over https, and `Relay`
  speaks the relay's own protocol through the same UDP port as the game. No Unity package is used: the netcode is ours, with its packets inside the relay's. The project's
  number is in `ProjectSettings.asset`, and Unity's number for the computer is kept in `relay.txt` beside the saves.
- **Straight when it can be, by the relay when it can't.** `Search` tries the host's addresses alone for 2.5 seconds, then both; whenever the straight way has been quiet for a
  second and a half the relay carries the game, and if it comes back the game goes back to it. So nearly nothing of the free allowance is used: 50 people at once on average over
  a month, and 150 GB. Two people who do need the relay use about 75 MB an hour. Without a card on the Unity account it stops when that's used up; it never costs anything.
- **The host's computer keeps the room** (`Lobby`; the others ask with `Caller`): names, places, moving and coming back. Friends' leagues still have theirs on the website, which
  knows whose game it is; the relay's code goes with it for two who can't reach each other. A league of your own is played with friends the first way.
- **Somebody to test with:** `npm run match -- friend <code>` joins a real room and plays, not well; without a code he hosts and says his. `--relay-only` for a friend whose router
  lets nobody in. `core/Scripted/PretendRelay.cs` is the relay for tests, as strict as the real one, with lag, loss and outages.

- **On screen:** `OnlineRoom` finds this computer's addresses, opens or joins the room and asks who's there; `OnlineScreen` shows it. `OnlineMatch` is one face
  for host and guest, and `MatchApp.OnlineUpdate` runs it: it always listens, and a pause or an intermission on one computer holds the game for both. Whoever joined can
  leave and come back with the same code; when the host leaves it's over. There are no goal replays or opening card, since the game can't stop for one person.
- **A computer with two networks** (Wi-Fi and a VPN) is reached by both at once. The host hears every way a guest has come by and answers the last one that worked.

- **Only controls are sent.** The core gives the same game from the same setup and controls on the same version, so every computer plays all of it (`OnlineGame`), and
  the host decides which controls go into which tick. The whole match is there on each: the heads-up display, the report, replays. The states are compared once a second.
- **What you do happens at once.** A `Guest` keeps two games: `Game` has only what the host has said, and `Shown`, which is drawn, is that one played on through his own
  controls that haven't got there yet, with everybody else going on as they were. Sixty times a second `Shown` is made again from `Game`, and where the guess
  was wrong the drawing is eased over. Shots, passes and pokes are in it, not only skating. Copying a match takes about 0.015 ms and a tick 0.02 ms (.NET 8 on a 2.1 GHz server).
- **More than two (S14):** the host says how many people are on each team, and the others take a place in the lobby (`OnlineRoom.Sit`; to the host whoever moves is a
  new guest with that place's code). From three people on a team each keeps a position; fewer go from man to man. The computer has the empty places. With more than two
  playing nobody waits long for one of them: 4 seconds for a lost connection, 45 for a pause, half a minute between periods. `core.tests/OnlineTests.cs` plays three a side to
  the end with somebody going, coming back and coming late. Ten people cost the host 2.8 Mbit/s of upload and next to no time.
- **A league's own game (S15)** is played this way from its page in GM mode (`Gm/PlayScreen.cs`): with friends on your team, in a solo league too, or in a friends' league
  against the other team's manager, whose home page then has "Join". The website keeps that manager's place (`Seat.kept`) and tells only the two of them which game it is, so
  only their computers send the result (`OnlineRoom.League`). Against each other it counts once both have sent the same one. If only one arrives the other manager is asked;
  no answer by the deadline is a yes, and a no gives the game to the sim. Until the puck is dropped either can call it off (`server/src/play.ts`, `phase55.test.ts`).
- **After adding a field to anything a match keeps**, run `npm run match -- copies match/core/Online/Copies.g.cs`. A test fails until then.
- **`Host`** plays everyone's controls as they come and sends each tick at once. It keeps every tick, so whoever comes late or comes back is sent them all and plays
  through to now. If someone goes quiet the game can hold (`Holding`), and after 15 seconds the AI plays for him until he's back.
- **`Door`:** one UDP port for everything. A public STUN server says what address it has from outside; it's free and is told nothing else.
- **The league site introduces the two managers of a friends' league's game** (`server/src/rooms.ts`, `online.*`), and tells each the addresses. The game itself never goes through
  the site. Only the people in a room learn each other's addresses.

The trial with made-up lag, a scripted person on each side:

| Connection | Round trip | In the host's game after (first version) | Skaters put right, worst 1% | Puck, worst 1% | Shots and passes undone |
|---|---|---|---|---|---|
| Same city | 20 ms and up | 34 ms (81) | 2 cm | 5 cm | 0 of 57 |
| Across the province | 40 ms and up | 81 ms (118) | 8 cm | 30 cm | 0 of 42 |
| Coast to coast | 90 ms and up | 141 ms (176) | 18 cm | 37 cm | 0 of 53 |
| Bad Wi-Fi | 60 ms and up, very uneven | 161 ms (203) | 25 cm | 61 cm | 0 of 46 |
| Overseas | 160 ms and up | 233 ms (283) | 47 cm | 122 cm | 1 of 51 |

- **What's left of the lag** is in the others: what they do shows late by about the time in the table, and somebody who turns suddenly is eased over. A poke that was there
  on your screen can miss in the host's game. Scripted people are steadier than real ones, so expect more of both.
- **For the screens:** draw with `Guest.Draw`, but take the score, the horn and the report from `Game`, so a goal that wasn't one is never celebrated.
- **Still to do:** the first match between two houses, and one between more.

### Goalies with the puck, dump-ins, and your own physics (core 0.34.0)

- **A goalie leaves his net** (`Match.Goalie.cs`, `GoaliePuckSpot`) for a puck the other team has put in and nobody can contest: out in front for one coming at him, behind
  only inside the trapezoid. He stays for one crossing in front of him, with one of theirs within 9 m of his net, or when a teammate can get it.
- **You have your goalie while he has the puck** (`PlayerSwitch.Keeps`, `PadControl.Keeper`): the left stick skates him, pass and saucer are the same, shoot or the right stick fires it
  out, protect covers it for a whistle. Buttons held when he becomes yours don't count until they're let go. After four seconds he decides for himself.
- **After its own dump-in** a side goes after it (`TeamAI.AfterIt`): the first man flat out, the second with him, even if it plays the trap. The corner is the one its men can win.
- **Your hits line up** (`Match.LineUp`): the man within 3.6 m you're nearly pointing at. The step on to him goes on a little longer if he's right there.
  Since 0.38.0 the last stride also closes on him however he's skating, and if you meet before the windup is done the hit goes off early instead of leaving you standing in it
  (`BodyContact.Hitting`): pressed with the man 1.2 to 1.6 m away it used to land one time in six and put the hitter off balance four times in ten. Now it lands over nine times in ten and seldom costs him his feet.
  Your man also sees anybody coming who isn't right behind him. All of it goes with `IntentButtons.Person`, which the computer never gets.
- **Sliders** (`rules.sliders`: `hitting`, `skating`, `shotPower`, `bounce`, `glide`, beside `contact`), each 1 when it's left out. In Settings under "How it plays", times whatever the league has set (`SIM_SLIDERS`: only what's changed is sent, with `nets`, `blocking`, `powerPlay`, `faceoffs` and `fatigue`); a friends' league has only its own.
- **Measured with** `npm run match -- dumps match/fixtures`, 48 games: the side that dumped it has it back within 8 seconds 50% of the time (36% before), and goalies go out 11 times a game (41 before).

### Ready for a friend's computer (S10, core 0.35.0)

- **Difficulty sliders** (`rules.sliders`: `opponents`, `opponentGoalie`, `teammates` 0.5 to 2, `aimHelp` 0 to 2), on top of the level chosen. `Difficulty.For` tunes a copy
  of the level for the computer's side against a person, or a person's own side against the computer; with people on both sides, or nobody, there are none.
  Left out, a game is the same to the last digit. Tried on a scripted person with `npm run match -- person match/fixtures --games 90 --level pro --opponents 2`
  (also `--goalie`, `--teammates`, `--aim`), 90 games each; he wins 77% on Pro with none set:

  | | At the least | At the most |
  |---|---|---|
  | Other team | 88% | 61% |
  | Their goalie | 83% | 71% |
  | Your teammates | 58% | 74% |
  | Aim help | 52% | 72% |

  Teammates and aim help do little above 100%: at 90 games those two are within luck of 77%.
- **Shown once** (`Prefs.ShownGame`, `ShownLeague`): the few controls a first game takes (`Screens.FirstGame`), and where everything is for a first team (`LeagueView.Welcome`).
- **Graphics** (`Quality.cs`): Low, Medium or High, guessed from the graphics card until it's set. A picture is about 2.5 million triangles, and High draws them again for
  the corners' shading, the ice's reflection and four parts of the shadows. On an RTX 4070 at 1080p, in the editor:

  | | Time on the graphics card | Without |
  |---|---|---|
  | High | 3.6 ms | |
  | Medium | 1.9 ms | corner shading, the crowd in the ice, half the shadow parts, some smoothing |
  | Low | 1.2 ms | also the ice's reflection, soft shadows, close-up fans, and a quarter of the picture's width and height |

  It hasn't been tried on a weak laptop. To measure one: `HockeyGM.exe -smoke <folder> -levels`, under a minute, writes `result.txt`; a build made with
  `PlayerBuilder.Measuring` adds the graphics card's own time. Time levels in short turns in no order: a card with less to do slows its clock, and then everything seems to cost the same.

### The animation studio, goalies' edges and an upright stance (core 0.36.0)

- **The animation studio** (main menu: `Ui/MoveStudio.cs` over `MoveDesk.cs`, `MoveRig.cs`) works on shots, passes, nine ways of skating and goalies' saves. Pick a frame and a joint, then drag it, pull one of
  its three arrows, turn one of its three rings, or use the dials. Every joint moves and turns on three axes. The stick tips, swings and rolls; the low hand goes up and down it, or off it. A changed frame becomes
  a moment (a yellow diamond) and the motion runs smoothly through them. "All of it" changes every moment by as much. A right shot is a left shot in a mirror, so one change does both.
- **What's changed goes on top** of what the game works out (`Moves.cs`, the poses; `Posing.cs`, a second pass over the posed man; `SkaterMoves.cs`, when each counts). It goes through `PlayerModel.Turn` like
  everything else, so no joint passes its range, and the studio says what falls short and by how much.
- **Saves.** Each has a spot the puck is going to, next to his body, and what he stops it with. In a match a shot on net picks the save nearest to where it will reach him (`SkaterMoves.Saving`), timed so that the
  hand or the pad is there when the puck is, and moved over to where the puck really is. Further than 45 cm from every save, he does what he did before. **How he looks is all it changes**: ratings and the core
  still decide if it goes in. Twenty come with the game.
- **Where it's kept.** The game's own are in `Resources/Players/Moves.txt`. What's changed on a computer goes to `moves.txt` in the game's data folder, only what differs, the last one beside it as `.old`. To make it
  everybody's, copy those movements into `Moves.txt`. An older `shots.txt` still counts, underneath.
- **Goalies on their edges** (`GoalieEdges.cs`): the skate with his weight on it stays where it is on the ice. Short moves are shuffles; long ones a T-push, lead skate turned to where he's going, and a stop on its
  inside edge; depth is C-cuts; turning to stay square is a step at a time, feet after shoulders. The research is in `docs/hockey-motion-notes.md`, "The goalie".
- **Skating is more upright**: hips and knees go down for hard acceleration and come up for a glide or a stand. Goals are celebrated (`TeamAI.Celebrate`), the scorer his own way.
- **`MoveTests`** covers the file, every joint, the mirror, undoing, and which save is picked.

### Injuries, and taking a game up partway (core 0.37.0)

- **Injuries** (`Match.Injuries.cs`): a man put down hard, or in the way of a hard shot, may be hurt. The chance grows with the hit, his proneness and the league's
  injury slider. He goes off as soon as he's up, his place in the lines is filled, and he doesn't come back. What he has and for how long is drawn as the stat sim
  draws it. What a side can risk in one game is limited (`MostRisk`) and let out as it goes by (`StillAtRisk`), since a person's men are put down twice as often as
  the computer's and used to be hurt two to three times as often: about 0.25 a team a game now, whoever plays, against the sim's 0.33. `match-harness hurt` measures it by cause. A side always keeps 14 healthy skaters. A goalie (one in eighty games) plays to the whistle and the backup comes in; a starter with five against him, or four on few shots, is pulled for the third period, as in the sim (core 0.38.0).
- **`MatchSetup.start`** (`Match.Start.cs`) starts a game partway: period, clock, score, everybody's numbers so far, who is in the box and for how long, and who is
  hurt. The first faceoff is where the last play before it would put it, and the result is the whole game's.
- **Watching** (`MatchApp.StartWatched`): the AI plays both teams at pro. 1×, 2×, 4× or 8× (LB and RB), or "To the end", which plays the rest as fast as
  the computer can. It has its own camera setting, broadcast to begin with.

### Four moves and callings (core 0.41.0)

- **`Match.Moves.cs`**: a one-handed shot with a man on him (*Free Arm*), a turn away from a check with the puck (*Spin*), standing up a hitter (*Reverse Hit*) and a pass that looks like a
  slap shot (*Slap Pass*). Only a player whose `skills` has them can do them; how is in the skill web's own words. `MovesTests`.
- **`Match.Callings.cs`**: what a calling's skills do, what goalies know of a shooter (`book-1` to `book-5`), and referees who watch or like somebody. Two new penalties, embellishment and
  unsportsmanlike conduct, are only ever called on somebody with `referees` in his setup. `CallingTests`.
- A game in which nobody has any `skills` is what it was, to the last digit.

### Scenes in a pro career (core 0.42.0)

- **`Career/Reel.cs`** cuts clips from a career's own game while it's played (`FrameTape` has the last seconds of it anyway): goals, set-ups, hits, and what the coach wants to show him. `Clip.cs` is one of them, with
  the setup in it, and `ReelShelf.cs` keeps the best 60 beside the save as `reel-*.clip`. `ClipTests`.
- **Unity, `Runtime/ClipFilm.cs`** films a clip: from the ice beside him, slowly from the net, and then his face; the coach's from up high, and stopped. With `alone` it's his goal again with nobody else in the building.
- **Unity, `Runtime/StageFilm.cs`** films scenes nobody played: `walk`, down the corridor before a night that counts (`SkaterMotion.Walk`: on his feet, not skating), and `cup`, a lap with it over his head (`SkaterMotion.Raise`). `talk` (`StageFilm.Talk.cs`) is two teammates in their stalls with their helmets off (`SkaterMotion.Sit`): it comes before the page with the answers, for the talks in `Moments.Seated`. Faces can't say words, so while a man talks the picture is over his shoulder, on whoever's listening. `office` is the same across the coach's desk (`Moments.Desk`); the coach is a player's body in a plain dark top.
- **Close-ups after a goal** stand in one place for the whole shot, chosen from the tape (`ClipFilm.Post`): where his face is seen for most of it and nobody's in the way.
  It writes the frames itself and the match's own `MatchView` draws them.
- **`MatchApp.Film.cs`** runs both in `Mode.Film`, turns the building's lights down (`Lens.Lit`) and sends everybody home (`Open`) when the scene wants that, and puts it all back in `Stop`.
- The two pictures of one stall are `stall` and `empty` in `match/art/build_room.py`.

### Penalties with a reason, sticks from behind, the flip and pinning (core 0.44.0)

- **Every call has a cause** (`Match.Rules.cs`, `HitFoul`): interference only on a man who has been without the puck for 0.8 s, charging by the hitter's own speed
  (never standing still), boarding and cross-checking from behind, roughing on a man already going down. A person's man is never called for only skating
  behind somebody. `Match.WhatFor` is the few words on the penalty banner.
- **A stick from behind** gets the puck about a third as often as from in front, a lift two thirds, and is called more. The AI pokes less from there.
- **The flip dump** (`ActionKind.FlipDump`, the block button with the puck): up over everybody, down past centre from your own half and in behind them from
  theirs. `Decisions.FlipSpot` picks the spot. Pucks sent up the ice from outside their zone stay under the glass (`UnderTheGlass`).
- **Pinning** (`Match.Pins.cs`): the check button held against a man with the puck on the boards. Strength and wind decide how long (1 to 3 s); he pushes off the boards
  to get out, a second man digs the puck out, and after 3.5 s it's whistled. *Win the Wall* lets him kick it free.
- **A lifted stick** jumps, is heard (`Sfx.Lift`) and felt in the pad.
- `match-harness fouls [--person]` counts the penalties, the pokes and lifts by side, what's sent and the pins. `PlaytestListTests`.

### What only the website had (core 0.50.0)

Compared page by page with the website, the game now has these too:

- **Simcasts.** A goal goes up over the ice with the crest, the scorer, who set it up and the score (`WatchScreen.Pop`). They're heard as well
  (`WatchScreen.Hear`): the horn and the roar at home, a groan the other way, whistles, faceoffs and the buzzer, and at the two slower speeds saves, blocks and
  hits, over a building that gets louder late in a close one (`LeaguePage.Noise`, which `MatchApp.Sounds` plays in the menus). The latest play lights up,
  the latest shot ripples, and the mouse on a shot says what it was.
- **Simcasts together.** In a friends' league a simcast is shared (`ILeague.Watch`, `WatchOn`, `RunWatch`; `SharedWatch`): whoever starts it, or the commissioner,
  runs it, and the others join from the home page or the schedule. The website tells the app who did what, only as far as it has been shown (`simcast.state` with `app`).
- **The commissioner.** Trades that wait for approval are at the top of Trades, to approve or veto; whether they wait, whether games between managers can be
  played, and how long the league waits for one are in the league's settings. So is how the league has moved on lately.
- **Who's in it.** There too the commissioner lets somebody else sim, takes a manager's team from him, makes a new code to join with, and sets when the league
  moves on by itself (`LeagueClock`: the website's usual times; others are set on the website). Making a code for a forgotten password stays on the website.
- **Filter** on a team's page narrows its roster as in a trade (`PlayerFilters`). Goal difference by game and points by season are columns (`ChartLine.Bars`).
- **Notices.** A chime (`Sfx.Chime`) for a new offer or notice and when it's your pick, the Trades tab lit while an offer waits, and a sign of what each
  notice is about (`NoticeSign`). What a sim did, or that it was stopped early, is said when it ends.
- **Numbers.** Charts say what's under the mouse; games on the home page have crests and dim the loser; a bar shows how much of the cap a team has spent.

The website has to be deployed with `simcast.state`'s `app` before simcasts together work, and with `seenBy`'s `boss` before the commissioner sees others' trades.

## Nobody stands like a statue (core 0.48.0)

- **Standing and coasting** he shifts his weight, breathes and looks round, on slow waves that never line up (`SkaterMotion.Drift`). In the stride his trunk goes down into a push and up out of it.
- **Passes, pokes, lifts and blocks** go through one curve for the whole body (`Swing` in `SkaterMotion.Playing`): hips, then chest, then arms, fastest at the puck.
- **Shots and passes off to the side** turn him toward where the puck is going (`SkaterFigure.Square`, from `ViewPlayer.Aim`), as far as the puck beside him allows. Drawing only: nothing in the game's results changes.
- `AliveTests` asks for a least amount of movement. What was measured is in `docs/motion-review.md`.

### Taking what's there (core 0.49.0)

From the owner watching the computer play itself: men on a breakaway pulled up and passed it back, nobody looked up the ice, passes went straight into sticks, and a side
that had lost the puck kept skating the wrong way.

- **In the clear** (`Decisions.InTheClear`: nobody but the goalie nearer the net) he goes at it all out, and only passes to a man going in with him.
- **The blue line** (`TeamAI.WaitForThem`): the carrier only eases off for a teammate who is really over it and won't be out in time. A man still onside is no reason to stop.
- **Ice in front of him** (`Decisions.RoomAhead`, `TeamBrain.OpenIce`): he picks the open way up, and skates all out from the first stride. A defenceman at the point with room steps in.
- **Passes**: a man standing in the lane counts (`InTheWay`; he was barely read before), going up the ice is worth something and going back costs, a man alone in the slot on a
  power play is what they're looking for, and a missed long pass isn't priced like a certain icing any more. Covered with nothing on, he skates on rather than throwing it away.
- **A pass back to the line** is met from behind (`ReceiveByLine`), so fewer slip out and put everybody offside.
- **Lost it** (`TeamAI.JustLostIt`): for a second and a half nobody goes up the ice for anything but the puck: they stop hard and come back.
- **Loose in their zone**, the first man goes flat out, whoever else is near.
- `match-harness chances` measures all of it (`--causes` breaks it down); `core.tests/ChancesTests.cs`.

### Your own menu music

Songs (mp3, ogg or wav) in the `Music` folder beside the saves (`AppData\LocalLow\DefaultCompany\Hockey Manager\Music`, made when the game starts) play in the menus, shuffled, one after another and
round again (`Jukebox.cs`). The folder is read again each time round, so songs can be added while the game runs. They fade out for a match and carry on after it, and their loudness is the
music setting. With none there the menus sound as before.

### Killer instinct (core 0.53.0)

From the owner watching the computer play itself: "any time they have a lane to the net or an opportunity for a shot they just stop and make a stupid pass". What was wrong,
from `match-harness attack` (what a man with a lane or a good shot does with it, which choice beat the shot, and why passes go back; `--trace N` follows some through, `--looks N` says
where everybody stood, `--level L` plays both sides at a level):

- **Not one scale.** His own shot paid for bodies in the way, for a man on him and for being taken now. A teammate's shot, his own a second later, and just standing there shielding
  the puck paid for none of it. So everything beat the shot: with a good one he shielded it on 55% of his looks and shot on 7%.
- **He wasn't skating at the net.** A lane needed nobody within five metres of it, so there never was one, and he went round the circle instead.
- **He was made to pass.** Covered for half a second, keeping it was struck off his list. More than half of the passes back in their zone were that.

What he does now, in this order because it falls out of one measure (`Decisions.ShotFrom`, `LaneIn`, `AttackFrom`: the shot that comes of it, whoever takes it, less for each second until then):

- **The shot, the lane, a better chance, and only then back.** Going back costs a share of what he could make of it himself (`TurnsAway`). Covered, holding on gets dearer but stays a choice.
- **A lane** (`WayTo`) is a way nobody can be in by the time he's there. `TeamBrain.Anchor` skates him down the same one. With none he takes the stride that opens one (`BetterIce`).
- **The others** (`AtTheNet`): the far man near the net, and the second forward in behind him when somebody goes in or it's shot. The defencemen stay.
- **Defending it**: somebody steps into the lane (`StepIntoTheLane`), and defencemen give ground in pairs to a man at speed.
- **Quicker, by the level** (`Difficulty`): `Snap` (how soon he sees an open man or an open shot), `Zip` (how hard he passes), sooner reactions, and from pro up sharper feet for the man at the
  puck. `Nose` keeps the rookie level down: it misses its lanes and doesn't close yours.
- **On the wall with a man on him** he moves it before he's pinned (`WallCost`), and checkers throw half as many body checks (`HitLooks`): with carriers taking it at them there were twice as many hits.

The same 48 games (60 minutes, pro, both teams together), before and after:

| | before | after |
|---|---|---|
| goals | 5.7 | 9.1 |
| shots on goal | 56 | 92 |
| attempts (about a third are blocked now) | 132 | 323 |
| with a good shot: took it / passed it back | 38% / 27% | 75% / 4% |
| with a lane and no shot: went for it / passed it back | 38% / 34% | 46% / 19% |
| ...and lost it | 9% | 17% |
| with a chance, heading at the net | 53% | 78% |
| passes back | 479 | 232 |
| the puck changed hands | 470 | 575 |
| rushes against with nobody back | 13.7 | 13.0 |
| icings | 11.8 | 13.1 |

The price is a busier game: about 88 whistles (61 before), 10 penalties (8) and 64 hits (50). Every level from pro up is harder to play against than it was.

### Games together add up (0.51.0)

Every two players keep the games they've been linemates or partners, for their whole careers and any team (`Chemistry.GamesTogether`,
twin of `sim-core/src/chemistry.ts`); a line knows each other as well as its pairs do on average. Before, whole lines were counted, up
to 30, and forgotten when the lines changed. A league from then has its lines split into pairs before its next game (`SplitLines`).
