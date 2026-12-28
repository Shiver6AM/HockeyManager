# Home, a team, a player

Presses are counted from the page itself, on the web / in Unity before / in Unity now. "2" for letting somebody go is the button and "are you sure".

## Home (web: `Dashboard.tsx`, `HeaderActions.tsx`, `LeagueLayout.tsx`; Unity: `HomeScreen.cs`)

On the day of a game the two teams, over their two players, are the first thing, and everything else on Home is under them on the same page, by scrolling.

| On the web, in order | Unity before | Unity now |
|---|---|---|
| Champions | Yes | Same |
| Fantasy draft, "you're on the clock"; a new league and where it opens | Only the stage | Both said, with "Go to the draft" |
| Today's games, all of them, own first | Three, and "8 more" | All, two to a line |
| Yesterday's results, all of them; All scores | Three | All, with the link |
| The calendar: how far to move the league on | The bar at the bottom | Also a row of buttons on the page |
| Your team: record, points, place; next game | Next game, division table | A line for your team as well |
| Healthy men scratched ahead of weaker ones | Missing | A warning, to the lines |
| A trade offer is waiting | Missing from the page | A warning with what's in it, to Trades |
| Everyone who's hurt, with what | Five, without what | All, with what |
| Five points leaders; Stats | Without the link | Same |
| Ten stories, in full; All news | Four, cut off at the end of the line | Ten, in full, and the link |

| Action | Where on the web | Presses |
|---|---|---|
| Sim a day | Calendar, header | 1 / 1 / 1 |
| Sim a week, to the deadline, to the playoffs, to the end | Calendar | 1 / 2 / 1 |
| Go to the draft | Card | 1 / 2 / 1 |
| Open a game, player, team, story | Its row | 1 / 1, or 2 on the day of a game / 1 |
| Look at your lines | Warning | 1 / 1 on the rail / 1 |
| Let the coach drop hurt men from the lines | Not there | – / 1 / 1 |
| Choose a team to run | Teams, button in the row | 2 / 3 / 2 ("Manage" in the row) |

Different on purpose: no "ready" button or list of managers (there's one manager until leagues are shared); the division table, last five, dates and news
filter stay, from the checklist; the dressing room and the game day page stay.

## A team (web: `Team.tsx`, `RosterTables.tsx`, `ContractsTab.tsx`, `RosterMoves.tsx`, `FranchiseRecords.tsx`; Unity: `TeamScreen.cs`, `RosterMoves.cs`)

The sheet beside the table is gone. Every table goes across the page, and what can be done with a man is in his row.

| On the web, in order | Unity before | Unity now |
|---|---|---|
| Record, points, place, division | No points | Same |
| Payroll, cap, room; money to men who've left; who runs it; healthy, contracts, farm team | Some, on some views | Lines over the roster, and who's hurt with what |
| Stats: this season, a past one, all time | This season only | A button on the bar |
| Forwards, defense, goalies, farm | Skaters, goalies | Same as the web, the farm's goalies apart |
| Name, style, position, age, height, weight, OVR, potential, value, GP, G, A, P, +/-, PIM, hits, ice time, salary, years, expiry, the new deal agreed | No height, weight, value, PIM, hits, ice time, expiry or new deal | All of them, on Overview |
| Goalies' GP, W, L, OTL, SV%, GAA, SO; the farm's W and SV% | Partly | All |
| Ratings, in the same table | A view | A view |
| Contracts: the cap by season, room if offers are taken | Under the first table | First, as on the web |
| Open offers, seasons and status | Missing | Table |
| Cap hit, one-way or two-way and the farm salary, seven seasons, interest and why | No cap hit or farm salary | All |
| Only those running out | Missing | A button on the bar |
| Lines (another team's) | A view, with its systems | A view |
| Prospects: potential, league, club, region, stats, drafted | No region or GAA | All |
| Trends | No goal difference by game | All |
| Schedule: last five, next five | Missing | A view |
| Records: top five in four things, all-time scoring with years and points a game, best seasons, goalies with years, most wins in a season | No top fives, years, points a game or most wins | All |

| Action | Where on the web | Presses |
|---|---|---|
| Extend (opens the offer) | Row, on Roster and Contracts | 1 / 3 / 1 |
| Send down, call up | Row | 1 / 3, or 4 with waivers / 1 |
| Release | Row | 2 / 4 / 2 |
| Several up and down at once, with what it comes to | "Roster moves", tick, make them | 2 and 1 a man / missing / the same |
| Sign a prospect; let him go | Row | 1; 2 / 2; 3 / 1; 2 |
| Trade for another team's man | His page | 2 / 3 / 1 |
| His page | His name | 1 / 2 / 1 |
| Another season's stats | A list | 2 / missing / 2 |
| Running out only | A box to tick | 1 / missing / 1 |
| Another team's staff | A tab | 1 / 1 / 1 |

Different on purpose:

- Ratings are a view of their own: the web's table is wider than the screen and is scrolled sideways, which a gamepad can't do well. The buttons are on all three views.
- Injuries are in words over the table, with a note by the name, rather than a column that is nearly always empty.
- Traits are on Ratings and style on Overview, so rows stay one line high.
- The farm is under the main roster on Contracts, so there's no switch between them.
- One's own lines, systems and staff are on the rail, a press from anywhere.
- "Send down" doesn't ask, even when he has to clear waivers, as on the web. The button says so when pointed at, and so does the line afterwards.
- "Trade for" in the rows of other teams isn't on the web's; it saves a press.
- "Roster moves" goes man for man, one up for one down, rather than all at once: if one is refused, those before it stand.
- Uniforms aren't on the team's page.

## A player (web: `Player.tsx`; Unity: `PlayerScreen.cs`)

| On the web, in order | Unity before | Unity now |
|---|---|---|
| Name, positions, age, size, team, injury, drafted | Yes | Same |
| Overall, coachability, scouts' grade | Yes | Same |
| The season against what's expected, and what it does for him | Skills only | On Overview too, and the parts of it on Skills |
| Contract, farm salary; your offer; his answer | No farm salary or answer | All |
| Traits | Four | All |
| Ratings, and what coaching has added | Without what's added | All |
| Role skills, and what coaching has added | On Skills, without what's added | On Overview and Skills, with it |
| Awards | On Skills, six | All, on both |
| Who's coaching him, on what, how fast | On Skills | On both |
| Injuries: date, how bad, how long, out now, since when | Five, without how bad or when | All |
| Points (or save percentage) and overall by season | Missing | Two charts on Career |
| Career: every column, regular season and playoffs, the total | No total, S%, GS or GA; some left out for width | All, the first season first, with a total |
| Junior and the farm: a goalie's numbers, +/-, PIM, whose he was | Missing | All |
| Players who have retired | No page | A page: career, awards, the best he was |

| Action | Where on the web | Presses |
|---|---|---|
| Trade for him | By his name | 1 / 1 / 1 |
| His team | By his name | 1 / 1 / 1 |
| Regular season or playoffs | A switch | 1 / 0 / 0 |
| Extend, call up, release | Not there | – / 1, 1, 2 / the same |
| Send down | Not there | – / 1, or 2 with waivers / 1 |

Different on purpose: three views, from the checklist, where the web has one long page; his portrait, on this page only; last games, trade value, wants to stay
and what a skills coach could add stay, from the checklist. `PlayerPeek.tsx` belongs to the lines editor.

New on the team page: "Design" opens the team editor on that team, in a league on this computer. What's made there is what it wears in its games. In a friends' league it's there on your own team, and what's made goes to the league for everybody.
