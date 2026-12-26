# The league's own pages: standings, schedule, games, players, news

Presses are with a mouse, from the page's own section on the rail. "–" is not possible. A press on a view along the top counts.

## Standings.tsx and Teams.tsx → `StandingsScreen`

Views: Divisions, Wild card, Conferences, League, Teams, Charts (LT and RT).

| Website, in order | Layout | Unity before | Unity now |
|---|---|---|---|
| How the playoffs and ties work | A line over the tables | One line under Divisions only | The line, over every table |
| #, team, seed (M1, WC2), GP, W, L, OTL, PTS, P%, RW, GF, GA, Diff, last ten, streak | Tables two abreast, or full width | Divisions had no Diff or streak; the seed was last | The same columns in the same order in every view |
| Division, wild card, conference, league | Views | No conferences. The race showed one conference | All four, both conferences side by side |
| Goals for and against; points percentage | Charts under every view | A view of its own | The same view |
| Teams: by division, all-time leader with points and games, rating, who runs it | Two abreast | Columns in League, without games | A view, laid out as on the website |
| Team stats: per game, PP and PK with counts, best and worst quarter coloured | Under the teams | Players, Teams: places in the league, no counts, no colour | Players, Teams, with the counts and colours |

| Action | Where on the website | Web | Before | Now |
|---|---|---|---|---|
| Open a team | Its name | 1 | 1 | 1 |
| Take over a team | Manage, in its row | 1 | 3 (team page, then its bar) | 1, in its row |
| Open a team's all-time leader | His name | 1 | – | 1 |
| Sort | Any heading | 1 | 1, not in the race | 1, everywhere |
| See the other conference's race | Both are shown | 0 | 1 | 0 |

On purpose: charts and team stats are views and not under the tables, so a gamepad reaches them with a trigger. Conferences and League also have ROW, points from a spot
and the last ten game by game, since there's room. The chart of goals is of season totals with fewer goals against at the bottom, not per game and turned over.

## Calendar.tsx and Scores.tsx → `ScheduleScreen` (Month, List, Whole league)

| Website, in order | Layout | Unity before | Unity now |
|---|---|---|---|
| Month with the day's number of games, our opponent and result, dates that matter | Grid | No number of games, no dates | All of it |
| Previous, today, next | Over the grid | No way back to today | The same (right stick pressed, on a gamepad) |
| The day: dates, every game with its score, sim to this date | Beside the grid | Eight games at most; followed the mouse, so it changed on the way to it | Every game; changes when a day is pressed |
| Key dates, with those gone by, how far off, and going to them | Beside the grid | Four to come, not to press | All, to press |
| The offseason in order | Beside the grid | – | The same |
| Scores: a day's games | Cards, a day at a time | Fifteen days on a page | The same fifteen days |

| Action | Where on the website | Web | Before | Now |
|---|---|---|---|---|
| Box score of our game | The day, then "Final" | 2 | 1 | 1, on the day or in the list |
| Sim to a day | The day, then the button beside it | 2 | 1, but only to our own games, and the button changed if the mouse crossed another day on its way | 1, on the day (it shows under the mouse), in List and in Whole league; any day |
| Watch a game that's on | Simcast, then the game | 2 | 1 for ours, 2 for others | 1: on the day, in List and Whole league, in the bracket |
| Box score of another game | The day, then the game | 2 | 2 | 2 (1 on Whole league, after its view) |

On purpose: List, and our goals and goalie, aren't on the website and stay. "After that" beside the month went: List has it.

## Playoffs.tsx → `ScheduleScreen` (Playoffs)

| Website, in order | Layout | Unity before | Unity now |
|---|---|---|---|
| The champion | Top | In the sheet beside it | In the middle, over the Final |
| Bracket: West, the Final, East, seven columns | Across the page | Two halves, one over the other, and a sheet | As on the website |
| A series: teams, wins, its last game | In the bracket | No game | The last game, or tonight's with Watch |
| Every series, game by game | Opens under the bracket | One series at a time, in the sheet | Under the bracket, always open |

| Action | Web | Before | Now |
|---|---|---|---|
| Open a team | 1 | – | 1 |
| Box score of a series' game | 1 or 2 | 2 | 1 |
| Watch tonight's game | 2 | 2 | 1 |

On purpose: before the playoffs it shows who would meet, which the website doesn't.

## BoxScore.tsx → `GameScreen`

| Website, in order | Layout | Unity before | Unity now |
|---|---|---|---|
| Teams, home and away, score, how it ended, the day, playoff game, played on the ice | Top | No home and away | All of it |
| Shots, power play, faceoffs, hits, blocks, penalty minutes | A strip of tiles | A column in the middle | The strip, and attempts |
| Scoring by period, "No scoring", shootout | Left, two thirds | One list | By period |
| Three stars, with their team | Right | Under the goals, no team | Right, with the team and what he did |
| Penalties with minutes; injuries with the team | Right | Minutes only over two; no team for injuries | All of it |
| Skaters: G, A, P, +/-, shots, hits, blocks, PIM, FO, ice time; forwards then defense | Two tables | No P; by points | The same columns and order, sorted together |
| Goalies: SA, GA, SV%, GAA, ice time, decision | Under each | No GA, GAA or decision | All of it |

Every name opens his page in 1 press (web 1, before 1). On purpose: goals by period in numbers, and the page of a game still to come, which the website doesn't have.

## Stats.tsx → `PlayersScreen`

Views: Skaters, Goalies, Rookies, Prospects, Teams, Awards. No sheet beside any of them.

| Website, in order | Layout | Unity before | Unity now |
|---|---|---|---|
| Season back and forward, all time, regular season or playoffs | A bar on top | In a pop-up | On the bar on top |
| Awards this season | Cards | The same | The same |
| Leaders: ten in points, goals, assists, plus/minus, power-play goals, hits; goalies' wins, SV%, GAA, shutouts, and the fewest games to count | Cards | Five of each; no wins or GAA | Ten of each, in the website's order; the trophies' races after |
| All skaters, 20 columns | Table | All, but columns dropped out | All of them fit |
| All goalies: GP, GS, W, L, OTL, SA, GA, SV%, GAA, SO, minutes | Table | No GS or minutes | The same, in the same order |
| Position: all, F, D. All time: active only | Over the table | Pop-up; no F, no active only | Over the table, with C, LW and RW too |
| Top 100 prospects or undrafted: league, club, rights, drafted, GP to PIM, P/GP | Table | No P/GP; which hundred in a pop-up; no position | All, over the table |
| Watchlist star, and how many are on it | In the row | "His page puts him on it" | Watch, in the row, and the number |

| Action | Web | Before | Now |
|---|---|---|---|
| Open a player | 1 | 1 | 1 |
| Watch an undrafted player | 1 | 3 and back | 1 |
| Change position, whose, age or columns | 1 | 3 (open, choose, done) | 1 |
| Another season, or all time | 1 | 3 | 1 |
| Regular season or playoffs | 1 | 3 | 1 |

On purpose: skaters, goalies and leaders are views, not one long page; ratings, contracts, rookies, age and whose they are stay (the checklist has them). A trade isn't
started here because it isn't on the website: his page is one press away. The pop-up stays on X for a gamepad that is far down a table.

## News.tsx and History.tsx → `NewsScreen`

Views: All, My team, Moves, Inbox, History, The summer.

| Website, in order | Layout | Unity before | Unity now |
|---|---|---|---|
| Show: all, on the ice, moves, injuries, honors; my team only | Over the list | No filter for stories | Over the list; my team is a view |
| Stories, newest first: what kind, headline, teams, date | One list | 60; the latest blown up; moves in a sheet beside it | One list of 200, with the kind |
| Players named in a headline, and teams | Links | One player a story | Each of them |
| Champions: season, champion, runner-up, MVP | Table, two thirds | One season at a time | The table; a season's trophies open under it |
| Hall of Fame | Under it | 20, in the sheet | Under it, all |
| Titles; all-time points, goals, goalie wins, ten each, retired marked | Right | Five to seven each | Ten each, marked |

| Action | Web | Before | Now |
|---|---|---|---|
| Choose which stories | 1 | – | 1 |
| Open the second player in a story | 1 | 2 | 1 |
| Open a story's team | 1 | – if it names a player | 1 |
| See an earlier season's champion | 0 | 1 a season | 0 |
| Its trophies | – | 1 a season | 1 |

On purpose: every move in the league has its own view, since the sheet beside the news went. The inbox and the summer are other pages on the website.

## Simcast.tsx → `WatchScreen`

| Website, in order | Layout | Unity before | Unity now |
|---|---|---|---|
| Score, clock, shots, power play, empty net | Top | The same | The same |
| Rink, key, and which period's shots | Left | No choice of period | Follows the period, or any other, or all |
| Pause, speeds, skip, to the end, leave, how far along | Under the rink | Over the plays; no leave, no progress | Under the rink |
| Play by play with the team and the score | Right | No team or score | Both, for the period chosen |
| Box score: every skater, goalies, +/- and ice time at the end | Under both | Seven skaters, goalies in words | Everybody, both teams at once |

Pause, speed, skip and to the end are 1 press, as before. New here, and not on the website: "Watch in 3D" takes the game up on the ice from that second. On purpose: no list of who's watching (that is the online league's), and games are picked on the schedule.

Notices: a press opens the page it's about, and each player named in one is a link. While he's on another page a trade offer says so as it comes in, "Trades" on the rail counts the offers waiting, and the days to the deadline are on every page for the last three weeks.
