# Handoff: work done away from Unity (25 December 2026)

Branch `unity-check`, on top of `unity-league-pages`. It holds everything below. Nothing is merged to `main` and nothing here should be
until the owner says "merge". It was opened in Unity and checked on 26 December (below).

## What's in it

- Playing your own league games in 3D (`Gm/PlayScreen.cs`, `season/core/Leagues/LocalLeague.Play.cs`).
- Several people on one team, on one computer (`View/PeopleControl.cs`): the core only, no screens yet.
- Online play for two, hosted by a player's computer (`match/core/Online`, rooms in `packages/server/src/rooms.ts`, "Play online" on the main menu). The live website has no
  rooms until this is merged.
- Crash logs and the update check.
- League screens laid out like the website. Rules in `docs/ui-parity/README.md`, an inventory for each group beside it.
- Team systems, the board that shows them, and what everybody does on a turnover: `docs/team-systems.md`.
- The roadmap, with the multiplayer stages: `docs/unity-standalone-plan.md`.

## First, in Unity: done on 26 December

- It compiles; LeagueScreenTests, LeagueTests, InterfaceTests, UpkeepTests and the match core's tests pass.
- Nearly every league view was looked at. Fixed: words cut short in tables (columns now share a row by what's in them), the gamepad
  jumping to the top after a press in a table that had dropped a column, a drag in Lineup landing on the wrong spot, overlapping boards
  in Players, Awards. Not seen yet: the draft, the summer and the playoffs under way.
- A league game was started with "Play it" and part of a period played. On turnovers the nearest man closes and the others drop back; in
  2 of 12 one of theirs was a step behind everybody after three seconds.

## What the owner has asked for

- Multiplayer isn't hosted on a paid server of its own: a player's computer hosts.
- The fewest presses for anything that matters: actions in the table row, no side sheets to act in, as true to the website as it can be.
  Gamepad navigation where it makes sense, such as between the main screens.
- Portraits only on a player's own page. The players behind Home on game day stay.
- The systems on the team page decide everybody's default job, by the strong and weak side of the puck.
- Matching the NHL's numbers doesn't matter much. Scoring should be consistent across the game's leagues.
- Keep token use modest; rough answers to rough questions.
- Re-sign and Playoffs are in the menu only while they're on (`LeagueView.On`); Waivers and Scouting stay views (26 December).

- The owner's list of eight, 26 December (core 0.32.0). A puck no longer slows on the goal line (it was being held by the mesh as it crossed). With the stick a pass
  goes to somebody within 40 degrees of where it points, or into the open ice there. The others read a pass from when it leaves (they'd been counting how long it was
  carried). On our side of their line nobody goes back with it while a man further up is open, a forward already up ice stays there, and the last man keeps 7 m behind theirs.
- Line changes (core 0.33.0): nobody goes off while the other team is on its way, men still far from the bench turn back, and one forward stays on
  their puck until somebody fresh is up there (`Match.Bench.cs`).

- Friends' leagues (S9), "Friends' leagues" in the main menu: sign in, join with a code, take a team, and run it on the same pages as a solo league
  (`ServerLeague`). What the others do comes in by itself. Leagues are still made on the website, and simmed games are watched there. Tried with a local
  server and two managers: joining, an offer accepted, a sim by the commissioner, and a game played while the league waited for it. It needs
  the server on this branch, so it can't work with the live website until this is merged; the same goes for playing online by code.

## Known faults

- Once in a while a league starts a season with more than 24 men on a roster: `server.test.ts` ("runs an offseason with human decisions") uses random leagues, and
  failed on that once in five runs on 26 December. The simulation wasn't touched on that branch, so it's older.

## Still to do

- Sharing one computer (S12) was dropped by the owner on 2026-12-26.
- Customizing sticks, when the owner asks. They were remade on 26 December (`match/art/build_sticks.py`): shaft, print, blade, tape and grip are separate materials.

### Backlog

- A broad animation pass, asked for on 2026-12-26: above all skating, shooting, goalies' saves and celebrations.

## Know before changing it

- After adding a field to the match's classes, run `npm run match -- copies match/core/Online/Copies.g.cs`.
- After changing the AI: the calibration test, then `npm run match -- tactics match/fixtures` and `turnovers match/fixtures`.
- The core is 0.33.0: recordings from older versions don't replay.
