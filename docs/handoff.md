# Handoff: work done away from Unity (25 December 2026)

Branch `unity-check`, which holds everything below and the whole stack of pull requests under it (79 and 86 to 106). The owner said "merge" on
26 December; it went to `main` in one pull request.

## What's in it

- Playing your own league games in 3D (`Gm/PlayScreen.cs`, `season/core/Leagues/LocalLeague.Play.cs`).
- Several people on one team, on one computer (`View/PeopleControl.cs`): the core only, no screens yet.
- Online play, hosted by a player's computer (`match/core/Online`, rooms in `packages/server/src/rooms.ts`, "Play online" on the main menu). It needs the
  website to have been deployed from this.
- Crash logs and the update check.
- League screens laid out like the website. Rules in `docs/ui-parity/README.md`, an inventory for each group beside it.
- Team systems, the board that shows them, and what everybody does on a turnover: `docs/team-systems.md`.
- The roadmap, with the multiplayer stages: `docs/unity-standalone-plan.md`.

## First, in Unity: done on 26 December

- It compiles; LeagueScreenTests, LeagueTests, InterfaceTests, UpkeepTests and the match core's tests pass.
- Nearly every league view was looked at. Fixed: words cut short in tables (columns now share a row by what's in them), the gamepad
  jumping to the top after a press in a table that had dropped a column, a drag in Lineup landing on the wrong spot, overlapping boards
  in Players, Awards. The playoffs, the draft and the summer were gone
  through later that day, and Home now says what there is to do at each step of the summer.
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

- The rest of the 23 December playtest list (core 0.34.0): goalies step out for a puck dumped in on them and stay home for one crossing in front; you have your goalie
  while he has the puck (skate, pass, fire it out, cover it); a side goes after what it dumps in; your hits line up with the man you're nearly pointing at; and
  "How it plays" in Settings has sliders for hitting power, skating, shots, boards, puck slide and contact. They count in your own games and solo leagues,
  never in a friends' league. A man lying on the ice no longer twitches (`SkaterMotion.Ease`).

- Ready for a friend's computer (S10, core 0.35.0). Settings has four difficulty sliders on top of the level (other team, their goalie, your teammates, aim help) and
  "Graphics" (Low, Medium, High), which starts at what the graphics card can do. A first game starts with the few controls it takes, a first team
  with where everything is, once each. Not done: a public download, which the owner hasn't asked for.

- The animation pass (core 0.36.0): skating more upright, shots, goalies who push off and turn on their edges, twenty saves by where the puck comes, celebrations. **The animation studio** in the main menu moves and
  turns every joint in shots, passes, skating and saves, and new saves are made in it (`match/README.md`, "The animation studio").

- Sticks are customized in the look editor's "Stick" tab: colours, blade tape, grip and print (`Look.StickPart`, `PlayerModel.DressStick`). What isn't chosen stays the team's.
- Online with up to five a side (S14), and league games that count (S15): "Online" in `match/README.md`. A result between two managers counts once both computers have sent the
  same one; silence by the deadline is a yes, and a no gives the game to the sim. That was my choice, for the owner to confirm.

- Any game of a solo league's day can be watched in 3D, AI against AI: from its opening faceoff, or from any second of its simcast (`GameSim.Upto` stops the
  sim there, `MatchSetup.start` and `Match.TakeUp` carry on from it, `MatchApp.StartWatched` shows it, `ILeague.BookWatched` keeps how it ended). Leaving early
  changes nothing: the simcast's result stands, or the game is still to be played. In a friends' league only your own game can be, from where it's played.

- Men get hurt in games on the ice, about as many as in the sim (core 0.37.0, `Match.Injuries.cs`): put down hard, or blocking a hard shot. Before, whoever played
  their own games never lost anybody. The league and the server check that the days fit the injury.

## Known faults

- None open. (The roster with more than 24 men was the test counting players who were still on waivers.)

## Playtest-25 (core 0.38.0)

- Goalies: thicker pads, knees driven down to the ice in the butterfly and at the posts; they get hurt or pulled, and the backup comes in.
- From the owner's playtest, "hitting is broken" and "way slower than the AI": see "Your hits line up" and "Two speeds" in `match/README.md`. `npm run match -- feel match/fixtures` measures both.
- Skating is one flowing motion now (`SkaterStride.cs`; "How the body goes with a stride" in `docs/hockey-motion-notes.md`): arms against legs, shoulders against hips, a stride of his own for every man. The owner wants it built from how a body moves, not from frames, and doesn't want their own "Striding" edit used.
- The editor's tests free what they make (`[ExecuteAlways]` on the views): before that a whole run used up 57 GB and took the editor down.
- Online: a place somebody left can be taken again, one player with a different game doesn't end it for the rest, the router's opening is kept open, and "Gone quiet" says who has stopped answering.
- League games are worn in the designs made here, a team's page opens the team editor on it, notices open what they're about, trade offers and the deadline show on every page.

## Playtest-26 (core 0.38.1)

- When your goalie gets the puck and you become him, the stick you were already holding doesn't skate him out of his net: let it go, or push it another way (`PadControl.Keeper`). The buttons already worked like that.
- `npm run match -- dumps match/fixtures [--person]` lists every goal scored with the goalie more than 4 m from his net. The scripted person used to skate his goalie up the ice, which cost him a goal every three games; he passes or covers it now.

## Playtest-27 (core 0.38.1)

- Stops, cuts, weaving and pivots: skates and hands no longer jump from one frame to the next, and his top hand stays on the stick when he leans hard with the puck ("Joins" in `docs/hockey-motion-notes.md`).

## Since playtest-27

- Speeding up backward he sits low and pushes wide C-cuts, then rises at speed; before, he stood nearly upright throughout.
- Turning while going backward his feet cross over; before, he only made C-cuts.

## Still to do

- Sharing one computer (S12) was dropped by the owner on 2026-12-26.
- The first online game between two houses, and with more people.
  Tried on one computer on 26 December against the real server (not the tests' stand-in): a code from the website, both signed in, a room, and the
  two games in step. The website had lost its sign-in code in stage 15, so nobody new could have signed in; it's back, on the first page and on Play
  (`components/SignIn.tsx`), and needs its own merge to `main`.
- The match on the website is still core 0.16.0. The server leaves players' chosen looks out of the games it hands to that one (`setupFor` in `play.ts`): it won't open
  a game with anything in it that it doesn't know. Remember that when a league's match setup gets a new field.

## Know before changing it

- After adding a field to the match's classes, run `npm run match -- copies match/core/Online/Copies.g.cs`.
- After changing the AI: the calibration test, then `npm run match -- tactics match/fixtures` and `turnovers match/fixtures`; `dumps match/fixtures` for dump-ins and goalies leaving their nets.
- The core is 0.38.1: recordings from older versions don't replay.
