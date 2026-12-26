# Playable games: in-game AI plan

Written Dec 21, 2026. Live version: [Playable games: in-game AI plan](https://claude.ai/artifact/6Ag1B4Fs3NNRNFrhHLdEFe).

## Summary

Build the in-game AI as a plain C# library with no Unity code in it, render it in Unity from the start, and connect it to HockeyManager through a JSON match contract. Nothing has to be ported later, and the current web app, server and statistical sim stay as they are.

- **AI design:** six layers. A team brain reads the situation, roles are assigned to skaters each tick, each role has a target spot, the puck carrier scores his options, steering moves the skaters, and the goalie has his own system.
- **Testing:** AI-vs-AI games run headless by the thousand and are checked against the same NHL stat targets `npm run calibrate` uses today.
- **Common failures** (swarming the puck, double-chasing, jittery decisions, exploitable moves, stat inflation) each have a planned fix and an automated test.
- **Timeline:** about 6–7 months part-time to a playable single-player match, with a go / no-go check on whether playing is fun at around month 2.

## Engine and language

Recommended: a C# match core with no engine dependencies, plus Unity as the renderer and input layer from the first prototype. Unity is the long-term home, so writing the AI in TypeScript first would mean writing it twice.

| Option | For | Against |
| --- | --- | --- |
| **C# core + Unity renderer (recommended)** | No port later. The core runs headless under `dotnet` for AI-vs-AI testing. Unity is already familiar to you. | Two languages in the project. The prototype is a Unity build rather than a page inside the web app. |
| TypeScript core + PixiJS now, Unity later | Fastest first prototype, inside the existing app. Reuses the current calibration tooling directly. | The whole AI gets ported to C# later, with re-tuning, which is roughly the cost of the first build again. |
| AI written as Unity MonoBehaviours | Quickest start in Unity. | Can’t be tested headless at scale. Logic gets tied to frame rate and scene objects, which makes calibration and tuning slow. |

Rules for the core, so it stays portable and testable:

- No `UnityEngine` references. It has its own vector maths, and Unity only reads its state each frame to draw.
- A fixed time step (60 updates per second) that doesn’t depend on frame rate.
- One seeded random number generator per match, so a game can be replayed exactly on the same build.
- All tuning numbers (role weights, decision weights, playbooks, difficulty) in JSON files, not in code.

## Architecture

HockeyManager and the Unity app talk only through two JSON documents, so each side can change without breaking the other.

```
 HockeyManager (today)                         Unity app (desktop)
 web app, server, DB      -- MatchSetup -->    +-------------------------------------+
 sims unplayed games         (lineups,         | Unity: rink, audio, controller      |
 stats, development           ratings,         +------------------+------------------+
 holds games to play          playbooks)                 state out | input in
          ^               <-- MatchResult --   +------------------v------------------+
          |                  (box score,       | C# match core (no Unity code)       |
          | rosters in,       events, seed)    |  1. team brain picks the situation  |
          | results checked                    |  2. roles assigned to each skater   |
          |                                    |  3. positioning + influence map     |
 Headless test harness (dotnet) -- runs ------>|  4. puck carrier scores options     |
 thousands of AI-vs-AI games       same core   |  5. steering within skating limits  |
 box scores vs calibrate targets               |  6. goalie system                   |
                                               |  fixed 60 Hz step, seeded RNG, JSON |
                                               +-------------------------------------+
```

- **MatchSetup** (server to game): both lineups and line deployment, each player’s ratings, archetype and fatigue, the teams’ playbooks, difficulty, the seed, and the rules in force (OT format, shootout).
- **MatchResult** (game to server): the same box score the statistical sim produces today, plus an event log (goals, penalties, shots with locations) and the seed and build version.
- **Waiting to be played:** a scheduled game a manager chooses to play is held until it’s played or a deadline passes, then simmed as usual. The server checks each result for impossible values before recording it.
- **Unplayed games** keep using the current TypeScript sim, so league days don’t slow down.

## The AI layers

The AI makes decisions top-down: the team decides what kind of play is happening, each skater is given a role in it, and only then does each player choose his own movement and puck decisions. EA’s NHL 27 moved to this model, which it calls “Cohesive AI”, where the five skaters act as a unit instead of as individuals ([EA, NHL 27 gameplay blog](https://www.ea.com/games/nhl/news/nhl-27-gameplay-presentation)).

1. **Team brain (5 times a second).** Reads the possession state (ours, theirs, loose), zone, score, time left, strength (even, PP, PK, empty net) and line fatigue. It picks one situation, such as breakout, neutral-zone regroup, forecheck, offensive-zone cycle, defensive-zone coverage, PP setup or PK box, plus the team’s playbook values for it.
2. **Role assignment (each team-brain tick).** Each situation defines its roles (F1 puck pressure, F2 support, F3 high, strong-side D, weak-side D, and so on). A utility score (closeness, facing, current role, the player’s position and archetype) feeds the same Hungarian matching `lines.ts` already uses, so every role is filled exactly once.
3. **Positioning.** Each role has an anchor spot relative to the puck and the zone, such as “weak-side D: inside the far post, level with the puck.” An influence map of a 2 m grid over the rink nudges the anchor toward open ice and passing lanes and away from defenders. The same approach drives the bots in the ball game Steel Circus ([Seifried](https://philippseifried.com/blog/2019/12/ai-in-steel-circus-part-1/)).
4. **Puck decisions (puck carrier, 4–10 times a second by rating).** Scores shoot, each pass, carry, protect, dump, chip off the boards and change. Each option’s score combines success chance, value if it works and danger if it fails. The choice is made from the top options with some randomness, not always the single best.
5. **Movement.** Steering behaviours (arrive, pursue, intercept, separation, boards avoidance), limited by skating ratings: top speed, acceleration, turn rate and stopping distance. This is the approach in the [Tuts+ hockey AI series](https://code.tutsplus.com/series/create-ai-for-a-hockey-game-using-steering-behaviors--cms-604).
6. **Goalie (own system).** Stays on an arc that cuts down the angle to the puck, sets a depth by shooter distance, shifts across on passes after a reaction delay, then makes a save chosen from save types with an outcome based on ratings. Rebound direction comes from the `rebounds` rating.

Line changes and faceoffs sit beside these layers. The bench decides changes from fatigue and the line deployment settings, and faceoffs reuse the existing faceoff rating.

## Ratings, archetypes and difficulty

Every existing rating gets an on-ice job, so a player the game rates well actually plays better, both when you control him and when the AI does.

| Rating | On-ice effect |
| --- | --- |
| skating | Top speed, acceleration, turn rate, stopping distance |
| shooting | Shot speed and accuracy spread; one-timer quality |
| passing | Pass accuracy, which passes are considered (stretch, saucer, cross-ice), how risky a pass he’ll attempt |
| handling | Chance of losing the puck under pressure; deking; receiving bad passes |
| offIQ | How often he rethinks with the puck, how noisy those choices are, how well he finds open ice |
| defIQ | Reaction delay on defence, gap control, reading passing lanes |
| checking | Hit success and power, winning board battles, stick lifts |
| faceoffs | Faceoff win chance (as in the sim today) |
| discipline | Chance a risky defensive play becomes a penalty |
| endurance | How fast he tires; fatigue lowers speed and slows decisions |
| goalie reflexes / positioning / rebounds / mental | Reaction delay / arc and depth error / rebound control / getting worse after goals against and late in games |

**Archetypes** (Sniper, Playmaker, Power Forward, Two-Way, Speedster, Grinder, Enforcer, Generational, Offensive D, Shutdown D, Two-Way D) shift the weights in puck decisions and positioning. A Sniper scores shooting higher and drifts to shooting spots. A Playmaker scores passes higher. A Shutdown D rarely pinches. A Grinder goes to the boards and the net front. The same weights could later shape the statistical sim, so a player has one identity everywhere.

**Team playbooks** are a few numbers per team: forecheck aggression, carry vs dump, D pinch rate, how high the weak-side D plays, and how risky passes are. EA’s NHL 27 builds a playbook for each team from NHL positional data ([EA](https://www.ea.com/games/nhl/news/nhl-27-gameplay-presentation)). Here they would be coach or GM settings, used by both the playable engine and the sim.

**Difficulty never gives the AI abilities a person doesn’t have.** It changes reaction delay, how often players rethink, how much randomness goes into decisions, and how quickly the team doubles the puck carrier. EA Air Hockey’s AI used the player’s own controls and varied how often it re-evaluated between difficulty levels ([Game Developer](https://www.gamedeveloper.com/game-platforms/-i-ea-air-hockey-i-designing-a-one-button-mobile-game-part-two)). NHL 27 scales its goalies’ anticipation and reflexes the same way.

## Common failures and fixes

Most bad sports AI comes from a handful of known failures. Each has a planned fix and an automated check, so a later tuning change can’t quietly bring one back.

| Failure | Why it happens | Fix | Automated check |
| --- | --- | --- | --- |
| **Swarming:** four or five players chase the puck | Every player decides alone and the puck looks best to all of them | Roles are assigned once per team: only F1 may pressure the puck, F2 only on a trigger (a puck on the boards, a bad touch) | Average distance from each skater to his nearest teammate; count of ticks with 3 or more skaters within 4 m of the puck |
| **Double-chasing a loose puck** | Two players both think they’re closest | Loose-puck retrieval is a role: the one with the shortest time to arrive takes it, and the next becomes support | Count of ticks with two same-team skaters both targeting the puck |
| **Jitter:** players flip between decisions or roles every tick | Scores that are nearly tied swap order constantly | Hysteresis: a new role or decision needs about a 15% better score to replace the current one; minimum hold times; commitments (once a pass starts, it finishes) | Role changes per player per minute; direction reversals per second |
| **Robotic perfection:** the AI always makes the best play | Choosing the single top score every time | Choose among the top options, weighted, with randomness from offIQ and difficulty; reaction delays from ratings | Pass completion and shot conversion stay inside NHL ranges at each difficulty |
| **Exploits:** one move works every time (cross-crease pass, wraparound, the same deke) | A fixed response to a fixed situation | Ordinary hockey responses close the hole (goalie anticipation on passes into the crease, weak-side D covering the back post), and a scripted test bot repeats each known exploit | Exploit-bot scoring rate below a cap for each move |
| **Ping-pong passing and stuck on the boards** | The carrier never finds an option good enough to shoot or carry | Each option’s score includes time on the puck and shot-clock-style pressure; puck protection and chip-outs are options too | Seconds per possession; share of time the puck is in the corners |
| **Rules blindness:** offside, icing, too many men | AI positioning ignores the blue line | The offside line is a hard limit in positioning; the carrier checks icing before dumping; line changes only happen near the bench | Offside and icing rates per game compared with NHL rates |
| **Bad line changes** | Tired players stay on, or change during an odd-man rush | The bench decides changes from fatigue and the game state, and never changes the last defender while the other team is attacking | Average shift length near the TOI the sim produces today |
| **Goalie too good or too bad** | Saves solved by geometry alone | Save outcome comes from ratings and shot quality, calibrated against save percentage by shot type | League save % in the NHL range; save % gap between top and bottom goalies |
| **Stat inflation in played games** | A person beats easy AI over and over | Played games on easy count less toward development; difficulty is shown with the result; commissioner setting for a minimum difficulty | Compare box scores from played games against the sim’s per difficulty |
| **Teammates ignore you** | AI positions for its own plan, not around the person | The person’s skater is a fixed role input: teammates take the other roles around him, and pressing pass asks the best-scored teammate to get open | In test games with a scripted “human”, pass options available per possession |

## Milestones

The first 9 weeks build just enough to play a rough game against the AI, and the fun check decides whether the remaining 19 weeks are worth doing. These are estimates for part-time work with Claude writing most of the code.

| Weeks | Milestone |
| --- | --- |
| 0–2 | Skeleton, contract, harness |
| 2–4 | Skating and puck physics |
| 4–6 | Roles and positioning |
| 6–9 | Puck decisions, basic goalie |
| **9** | **Fun check: go / no-go** |
| 9–12 | Rules and line changes |
| 12–16 | Tactics, PP/PK, full goalie |
| 16–19 | Calibration, failure tests |
| 19–22 | Difficulty, teammate support |
| 22–25 | HockeyManager integration |
| 25–28 | Polish and playtesting |

- **Fun check passes if:** a 5-on-5 game with one controlled skater is fun to play for 10 minutes, the AI doesn’t swarm or double-chase in the scenario tests, and headless games score within about 20% of NHL rates.
- **Done when:** a manager can choose to play a scheduled game from HockeyManager, the result is recorded like a simmed game, every check in the failure table passes, and calibration over 1,000 headless games sits inside the current tolerances.
- The failure tests aren’t left to week 16. Each check is added in the milestone that builds the behaviour it covers; weeks 16–19 are for tightening them as a set.

## Testing and tuning

The AI is tuned mostly by machine: thousands of headless games and a small set of staged scenarios, with a person watching only to judge how it feels.

- **Headless calibration.** A `dotnet` command-line tool plays a full league’s worth of AI-vs-AI games using real rosters exported from HockeyManager, writes box scores as JSON, and a small TypeScript script compares them with the targets `npm run calibrate` already checks (goals, shots, save %, PP %, points distribution). It runs in minutes, with no Unity needed.
- **Scenario tests.** Fixed starting positions with an expected result range: 2-on-1, 3-on-2, breakaway, a PP setup against a box PK, a dump-in retrieval, a defensive-zone faceoff loss. These are the checks for the failure table above.
- **Exploit bots.** Scripted players that repeat one move all game. Each must stay under a scoring cap.
- **Debug overlay in Unity.** Shows each skater’s role, target spot, current decision and its score, the influence map as a heat map, and the team brain’s situation. Most tuning is watching for a strange play and reading why it happened.
- **Replays.** With a seeded random number generator and a fixed time step, any odd game can be replayed exactly from its seed and inputs, so a bug report is a seed and a timestamp.
- **Playtest check.** At each milestone you play a set number of games and rate them for fun, fairness and whether the AI felt smart. A falling score stops the next milestone.

## Open questions

- [ ] Camera and look: top-down 2D-style, or a low 3D broadcast angle? It changes how much animation work the match needs.
- [ ] Control one skater at a time (EA-style), or a whole-team arcade mode with switching?
- [ ] Should played games be optional per game, or only for marquee games (playoffs, rivalries)?
- [ ] Which difficulty counts as normal for stats and development, and should commissioners set a minimum?
- [ ] Desktop only, or also a Unity WebGL build later for players in the browser?
- [x] Is online head-to-head ever a goal? Yes (2026-12-24), with co-op and team against team: S11 to S15 in [unity-standalone-plan.md](unity-standalone-plan.md#multiplayer-in-3d). One player's computer runs the game, so fixed-point maths isn't needed.
