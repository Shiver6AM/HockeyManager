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
| S6 (built, playing your own games waits for a run in Unity) | A playable season: Dashboard, Team and lines, Standings, Calendar, Scores, Box score, Player, Play the match | **first milestone: a whole season, played or simmed, in one program** |
| S7 | Building a team: Trades, Free agents, Re-sign, Waivers, Draft, Scouting, Off-season, Play-offs | ten seasons can be played through without the website |
| S8 | The rest: Stats, History, News, Teams, League settings, Fantasy draft, Simcast, the team designer | every page of the website has its place, and the site stops offering new solo leagues |
| S9 | Friends' leagues: sign-in, `ServerLeague`, live refresh, offers and notifications | one league, one manager on the website and one in Unity |
| S10 | Finish: a Windows download for friends, a check for updates, crash reports kept on the player's machine, settings, difficulty sliders, first-run help, weak laptops | a friend installs it and plays a season without asking anything |

Trades is the largest page (1,185 lines) and Simcast the most particular, since the 3D match can replace much of it: a game being simmed could be
watched in 3D.

## Risks

- **The engines drift apart.** A change to the season engine means changing both until the server moves over. The comparison runs with the tests, so
  drift fails at once. New engine features are best held until S3 is done, or added to TypeScript first.
- **Rebuilding 28 pages is most of the work**, more than the engine. S5 exists so that tables, filters and player cards are built once.
- **Speed in a browser.** The website keeps its own pages for friends' leagues. The full Unity game is for the desktop; nothing here puts the management screens in the web build.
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
