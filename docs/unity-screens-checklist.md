# League screens: what goes where, and the look

What each Unity league screen has to show, so nothing the web version has gets lost, and the look the owner picked
("Heat", 2026-12-23). The drawings are on the owner's private design canvas; this file is the list to build from.

Rules for every screen:

- A table with a salary in it also has years left.
- Wherever a player's overall is shown, the change since the end of last season is beside it: ▲ up, ▼ down, nothing when
  it hasn't moved or he has no season on record. (Web: `RatingChange`; the number is `ovrChange` in `server/src/views.ts`.)
- Extra pages are tabs on LT and RT, never new menu entries.

## Heat

Dark grey pages (`#121417`, panels `#1C2025`, menu `#16191D`, lines `#2C3239`), text `#EDEFF2`, quieter text `#A2AAB5`.
IBM Plex Sans Condensed. The dressing room stays behind Home and the front door only. Yellow `#F0DC64` marks where you
are, as a bar or an outline, and fills the main button. A selected row is `#3A424D` with white text.

One scale for quality, five colours:

| | Tag | Letters on it | As text | Overall, ratings, skills, fit as a position | Potential | Staff, scouts, regions |
|---|---|---|---|---|---|---|
| Green | `#3FBF7F` | `#06210F` | `#5FD598` | 80 and up | A+, A | 78 and up |
| Lime | `#A7D65C` | `#16240A` | `#A7D65C` | 75 to 79 | A-, B+ | 68 to 77 |
| Yellow | `#F0DC64` | `#2A2407` | `#F0DC64` | 70 to 74 | B, B- | 58 to 67 |
| Orange | `#F2A950` | `#2B1803` | `#F2A950` | 65 to 69 | C+, C, C- | 45 to 57 |
| Red | `#E8775C` | `#2B0B04` | `#F59078` | under 65 | D, F | under 45, or plain in a wide table |

- Now is a solid tag. Potential is a letter on a faint tint of the same colour, so the two aren't mixed up.
- Rating and skill bars are filled in their level's colour.
- Chemistry, fit, gains and drops are signed and coloured as text; plain when they're near zero.
- Team ratings all fall between 66 and 76, so they have their own cut-offs: 72.6, 71.4, 70.2, 69.
- Prospects on the draft board: the grade is coloured, today's overall isn't.
- Never coloured: salary, years, age, trade value, stats, how sure the scouts are.
- The number or letter always shows. Nothing depends on seeing colour.

## Screens and tabs

- [x] **Home**: next game; a warning when a hurt man is in the lines; division table; last five; hurt; tonight's other
  games; last night's results; points leaders; news with a filter; dates to know.
- [x] **My team, Overview / Season / Ratings**: skaters and goalies, change beside overall, traits, earlier seasons, dead
  money, number of contracts, league rank; extend, send down, call up, release.
- [x] **My team, Contracts**: every season of every deal, one-way or two-way, when he's a free agent and what kind, whether
  he wants to stay; per season: men signed, salaries, money to men who've left, offers out, cap room. The farm team too.
- [x] **My team, Prospects**: unsigned ones and the farm, with where they play and when they were drafted.
- [x] **My team, Trends**: points against the playoff pace, goals for and against, power play, penalty kill.
- [x] **My team, Records**: all-time scoring, best seasons, goalies.
- [x] **Player, Overview**: ten ratings, contract, buyout cost, wants to stay, traits, trade value, season, last games.
- [x] **Player, Skills**: ten role skills, season against what's expected, what a skills coach could add, injuries, awards.
- [x] **Player, Career**: one row a season, with playoffs.
- [x] **Lineup, Even strength**: chemistry for each line and pair and why, games together, each man's fit for the spot, both
  lines before and after a swap.
- [x] **Lineup, Power play**: fit and skill by spot, formation, how long each unit plays.
- [x] **Lineup, Other units**: short-handed, 4 on 4, overtime, 4 on 3, killing with three, goalie pulled, shootout.
- [x] **Lineup, Systems**: how well each suits the players and what it's worth, ice time, who sets the lines, orders to the coach.
- [x] **Staff, Who works here**: rating, what each one gets you, pay, who could be hired.
- [x] **Staff, Skills coaching**: who each coach works with, on what, how close the next step is, coaches for hire.
- [x] **Staff, Owner and money**: goal, confidence, last review, crowd, income and costs, seasons before.
- [x] **Standings, Divisions / Wild card / League / Charts**, with points percentage, regulation wins, last ten, and the
  teams list (rating, best scorer, who runs it, take over).
- [x] **Schedule, Month / List / Whole league / Playoffs**, and watching a game live with shots, play by play and box score.
- [x] **Players, Skaters / Goalies / Rookies / Prospects / Teams / Awards**, with filters, seasons and search.
- [x] **News, All / My team / Inbox / History / The summer**, with every move around the league.
- [x] **Trades, The deal / Offers / Who wants what / Shop a player**: value of each man and of each side, salary kept,
  cap room and strength before and after, trade block, trades around the league.
- [x] **Free agents, Overview / Ratings / Size and traits / Restricted / Waivers / Your own**: last season's stats, what he
  wants, how he feels about you and why, teams in on him, when he decides, offer sheets and their cost, waiver order.
- [x] **Draft, The board / My list / Watching / Draft order / Scouts**: size, league, grade, how sure, central ranking and the
  change in it; scouts' strengths, trips and hires; the fantasy draft.
- [x] **Settings, This league**: the sliders, playing your own games, deadline, a copy of the save, deleting it.
- [x] **After a game**: goals, team numbers, both line-ups, penalties, three stars.
