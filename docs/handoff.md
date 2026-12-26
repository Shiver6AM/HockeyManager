# Handoff: work done away from Unity (25 December 2026)

Branch `unity-check`, on top of `unity-league-pages`. It holds everything below. Nothing is merged to `main` and nothing here should be
until the owner says "merge". It was opened in Unity and checked on 26 December (below).

## What's in it

- Playing your own league games in 3D (`Gm/PlayScreen.cs`, `season/core/Leagues/LocalLeague.Play.cs`).
- Several people on one team, on one computer (`View/PeopleControl.cs`): the core only, no screens yet.
- Online play hosted by a player's computer (`match/core/Online`, rooms in `packages/server/src/rooms.ts`): no screens yet.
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

## Still to do

- Screens for people sharing a computer and for online play (S12, S13), then friends' leagues (S9).
- Another team's lines and systems from its page; releasing a team, which the website can do.
- To ask the owner: should Waivers, Re-sign, Playoffs and Scouting have menu entries of their own in season? They're views now.

## Know before changing it

- After adding a field to the match's classes, run `npm run match -- copies match/core/Online/Copies.g.cs`.
- After changing the AI: the calibration test, then `npm run match -- tactics match/fixtures` and `turnovers match/fixtures`.
- The core is 0.31.0: recordings from older versions don't replay.
