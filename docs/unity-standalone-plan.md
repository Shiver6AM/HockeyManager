# Hockey GM as a standalone Unity game: the plan

Written 2026-12-22, for the owner to agree before any of it is built. The playable match (stages 1 to 15.7 of
[playable-3d-build-plan.md](playable-3d-build-plan.md)) is done. This is the next project: one program, installed on a computer, with every
management screen and the match in it. The website and its browser match keep running throughout, and in the end the website is only for friends' leagues.

## Summary

- **Port the season engine to C#**, rather than running the TypeScript one beside the game, and prove it by making both engines produce the same
  league, number for number, from the same seed.
- **Two kinds of league:** *solo*, kept on the player's own computer and playable offline, and *friends*, kept on today's server, with the Unity game as
  another way in beside the website.
- **One set of screens for both.** The screens talk to one interface, and don't know which kind of league is behind it.
- **Playable early:** the first milestone is a whole solo season with plain screens. Everything after it is depth.

## What there is to move

| Part | Size today | In the standalone game |
|---|---|---|
| Season engine, `sim-core` | 13,800 lines of TypeScript, 48 files, no I/O | ported to a C# library beside the match core |
| League rules in the server (`advance.ts`, routers, `views.ts`, `records.ts` and so on) | about 6,700 of its 7,650 lines | the parts a solo league needs, ported on top of the engine |
| Accounts, database, notifications, hosting | about 900 lines | stays on the server, for friends' leagues |
| Web pages | 28 pages, 8,700 lines, and shared parts | rebuilt in UI Toolkit, which the match's menus already use |
| Match core, 3D match, league games, team designs | already C# and Unity | as they are |
| Tests | 314 in TypeScript | the engine's tests ported with each part |

## The three decisions

### 1. The engine: port it

| Option | For | Against |
|---|---|---|
| **Port to C# (recommended)** | One language in the game, fast, works offline. The match core is already C# with the same rules. | A second engine to keep in step while the website still runs the TypeScript one. |
| Ship Node beside the game | Nothing to port. | A second program hidden inside the first: larger and slower to start. It's the two-program setup you didn't want. |
| Always play through the server | Least work. | No offline play, and everyone's solo seasons land on the hosting bill. |

**How the port is proved.** Every random choice already goes through one seeded 32-bit generator, so the same seed should give the same league in either
language. A tool writes the TypeScript engine's state after every simulated day and every off-season step; the C# tests replay the same seed and compare
the whole document. A difference points at one day and one field. The places the two languages can differ are known, and are settled first:

- `Math.exp`, `log`, `pow`, `sin` and `cos` (43 uses) can differ in the last digit, so both sides use one shared implementation, as the match core
  already does for its own maths (`DetMath`).
- Sorting (83 places) has to be stable in C# as it is in JavaScript, and text ordering (4 places) the same.
- The order JavaScript walks an object's keys in, numbers before names, wherever the engine depends on it.

### 2. Friends' leagues: leave them on the server

The Unity game signs in to the same account and uses the same API as the website, so a league can have some managers on each. Solo leagues never touch the
server. When the C# engine has matched the TypeScript one for a while, the server can be moved to it and the second copy retired. That's a separate decision
and nothing here depends on it.

### 3. Where the screens get their data: one interface

`ILeague` has the reads and actions the website's API has today. `LocalLeague` answers from the ported engine and a save file; `ServerLeague` answers from the
website's API. Every screen is written once against the interface and tested against both.

## The order of work

One pull request per stage, as with the match, each ending in something that runs.

| Stage | What | Finished when |
|---|---|---|
| S1 (built, see `season/README.md`) | Numbers and data: shared maths, generator, league types, reading and writing a league document, the comparison tool | a real league document survives a round trip unchanged |
| S2 (built) | Playing games: ratings, lines, chemistry, systems, the game engine, schedule, standings | an 82-game season matches the TypeScript one exactly |
| S3 (built) | The year round: play-offs, awards, development, performance, draft, contracts, free agents, waivers, trades, AI managers | ten seasons match exactly, and `calibrate`'s figures with them |
| S4 (built) | Solo leagues: `ILeague`, `LocalLeague`, saves (several slots, autosave, versions that upgrade old saves), import of a league from the website | a solo league can be created, advanced, closed and reopened |
| S5 (built, the look waits for the owner) | The frame: title screen, league list, navigation, tables, player links, search, controller and mouse, text size | the design system is agreed on two real screens before the rest are built |
| S6 (built) | A playable season: Dashboard, Team and lines, Standings, Calendar, Scores, Box score, Player, Play the match | **first milestone: a whole season, played or simmed, in one program** |
| S7 (built) | Building a team: Trades, Free agents, Re-sign, Waivers, Draft, Scouting, Off-season, Play-offs | ten seasons can be played through without the website |
| S8 (built; the site still offers new solo leagues) | The rest: Stats, History, News, Teams, League settings, Fantasy draft, Simcast, the team designer | every page of the website has its place, and the site stops offering new solo leagues |
| S9 (done) | Friends' leagues: sign-in, `ServerLeague`, live refresh, offers and notifications | one league, one manager on the website and one in Unity |
| S10 (built, but for the public download) | Finish: a Windows download for friends, a check for updates, crash reports kept on the player's machine, settings, difficulty sliders, first-run help, weak laptops | a friend installs it and plays a season without asking anything |
| S11 (built) | Several people in one match: the core takes any number of people on either side, instead of one person on one side | scripted games with 1 on 1, 2 together, 2 on 2 and 5 on 5 people run to the end, and a game with one person plays exactly as before |
| S12 (dropped by the owner on 2026-12-26) | Together on one computer: co-op, head to head and team against team, one controller each | each of the three is played through as a full game on one screen |
| S13 (built, waits for a trial between two houses) | Online for two: co-op and head to head, with invitations, lag and dropped connections dealt with | two people on different home connections finish a game of each, and agree it feels right |
| S14 (built, waits for a trial with real people) | Online team against team: up to five people a side, a lobby, positions | a game with at least three people a side is finished, with someone leaving and coming back |
| S15 (built, waits for the website to be merged) | Multiplayer games that count: friends' league games played by both managers, and team-mates invited in | a friends' league game between two managers is played online, and its result is in the standings |

S11 to S15 were asked for by the owner on 2026-12-24. S11 and S12 come right after S6, since they need nothing from S7 to S10; see [Multiplayer in 3D](#multiplayer-in-3d).

Trades is the largest page (1,185 lines) and Simcast the most particular, since the 3D match can replace much of it: a game being simmed could be
watched in 3D.

## Multiplayer in 3D

Asked for by the owner on 2026-12-24. None of it is built. Today one person plays one side, and everyone else on the ice is the AI.

| Way to play | Who's on the ice | On one computer | Online |
|---|---|---|---|
| **Co-op** | two or more people on the same team, against the AI | S12 | S13 for two, S14 for more |
| **Head to head** | one person on each team | S12 | S13 |
| **Team against team** | two or more people on each team, even or uneven | S12, as many as there are controllers for | S14, up to five a side |

The AI plays every skater nobody has, and both goalies. People playing in goal isn't part of this.

### S11: several people in one match

Nothing new to see, but the rest stands on it. One person a side is built into these:

- `TeamAI` keeps one human for each side (`_human`, `SetHuman`). It needs a set of them, and brains that leave all of them alone.
- `PersonControl` picks a skater as if nobody else were picking. Two people must never have the same man, and a pass to a team-mate someone
  else is playing goes to that person instead of switching the passer to him.
- `Difficulty.For` plays the side without a person at the chosen level. With people on both sides, both AIs play at the same level.
- `MatchSetup.controlledSide` and its twin in `MatchResult` name one side. The contract needs a list of people: side, name, and a position if he keeps one. Old
  setups and results still have to be read, by the server too.
- `MatchApp` has one `PersonControl`, and `Device` one gamepad.

Two ways to have a skater, for every kind of game: *switching*, as now, or *one position* kept all game, with the AI taking it over when his line is off.

### S12: together on one computer

Dropped by the owner on 2026-12-26: several people play online only. Kept here in case it's wanted later.

- Press a button to join, then pick a side. Any mix of gamepads, and one person on keyboard and mouse.
- One camera for everyone, which keeps all of them in the picture. No split screen. The skill stick already goes by the player, not the screen.
- A ring, a name and a colour for each person; pass targets, shot aim and rumble go to the right one.
- Anyone can pause. A controller that comes unplugged pauses the game, and the AI can take over.

### S13: online for two

- **A player's computer runs the game** (host-authoritative), decided by the owner on 2026-12-25: no paid server and no paid relay. (Since 2026-12-27 Unity Relay's free allowance introduces
  the players without the website or an account, and carries the game when their routers won't: see `match/README.md`.) The others send it their controls
  and are sent the state of the ice. The core's results only have to repeat on the same build, so the computers don't have to agree to the last digit.
- **They connect directly.** The league site, which is already running, only introduces them: who's playing, and at what address. Where a home router won't allow it,
  the game tries the other player as the host, and then says plainly what to change. What works on real home routers is part of the trial below.
- **Feel comes first.** Before menus, a trial with made-up lag: your own skater answers at once and is corrected quietly, and everyone else is drawn slightly in the past.
  The puck on your stick, pokes and hits are the hard part. The trial decides how much lag is playable, and the rest is built only if it feels right.
- Friends join by invitation or a code. No strangers and no ranked play.
- Everyone needs the same version of the game: this uses the check for updates from S10.
- A lost connection pauses the game, then the AI takes over until he's back. If the host goes, the game ends.

### S14: online team against team

- A lobby: sides, positions, ready, and the AI for every empty place. Uneven sides are allowed.
- Positions are kept by default once there are three or more people on a side, so nobody fights over the puck.
- Joining late, leaving and coming back. The host's upload and computer have to carry up to nine others, measured before it's promised.

### S15: games that count

- When two managers in a friends' league meet, they can agree to play it online. If they don't by the deadline, it's played as it is today.
- Managers can invite friends onto their team for a game. The host's result is checked by the league site as now, and by the other side agreeing to it.
- Solo leagues can use online co-op from S13 on, since those games are still a person's team against the AI.

### For the owner to decide

1. **Most people in one online game** (before S14). The plan says ten, five a side. *Recommended: get three a side right first.*

## Risks

- **The engines drift apart.** A change to the season engine means changing both until the server moves over. The comparison runs with the tests, so
  drift fails at once. New engine features are best held until S3 is done, or added to TypeScript first.
- **Rebuilding 28 pages is most of the work**, more than the engine. S5 exists so that tables, filters and player cards are built once.
- **Speed in a browser.** The website keeps its own pages for friends' leagues. The full Unity game is for the desktop; nothing here puts the management screens in the web build.
- **Lag can spoil the 3D game online.** Stick and puck control need quick answers. S13 starts with a trial for that reason, and S12 is worth having without it.
- **Some home routers will stop a direct connection.** Unity Relay carries the game then, within its free allowance.
- **The host could cheat**, and has no lag himself, since his computer runs the game. That's accepted among friends, and it's one reason there's no play against strangers.
- **A solo save can be edited by its owner.** That's fine for solo play, and it's why solo leagues can't be moved into a friends' league.

## Decided by the owner (2026-12-22)

1. **Windows only.** No Mac build, and no work spent on one.
2. **The website ends up only for friends' leagues.** Solo play moves to the Unity game. Nothing is taken off the site until a solo league can be
   brought across (S4) and played through in Unity without it (S7). Then the site stops offering new leagues for one person, and says where solo play went.
   Today the site doesn't tell the two kinds apart, so existing one-person leagues stay open there until their manager has moved them.
3. **Given to friends, for now.** A Windows download they unzip or install, with a check for a newer version. It won't be code-signed, so Windows warns the first
   time it's opened; the first-run notes say so. Steam is a maybe for much later, so nothing is built for it now, and nothing should rule it out.

**If it ever goes on Steam:** the league uses the names of real clubs (the Regina Pats, Milwaukee Admirals and Houston Aeros among them). A
game sold or listed publicly would need made-up names and logos, or permission. The port keeps names and logos as data, apart from the
code, so they can be replaced then.
