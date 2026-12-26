# The draft, scouting, the fantasy draft and the off-season

Web: `pages/{Draft,Scouting,FantasyDraft,Offseason}.tsx`, `components/{DraftRoom,ClassTable,ScoutSchedule}.tsx`. Unity: `DraftScreen`, `DraftScreen.Scouts`, `FantasyScreen`,
`ProspectScreen`, and `DraftRoom` for what the two drafts share. Presses are with a mouse, from the view the action is on. With a gamepad, X does a row's first
action and right on the d-pad goes along the rest.

## The draft room (Draft.tsx)

One page per view instead of cards round a table: The board, My list, Watching, Draft order, Central Scouting, Scouts. Whose pick it is stands over all of them.

| Information, in the web's order | Before | Now |
|---|---|---|
| Lottery: teams, odds as a bar and a number; the draw, live; who moved up and from where | Side sheet, no bar, no "from" | Along the top until it's held; afterwards Draft order, The lottery |
| Clock: team, round and pick, whose it was, time left, paused | Side sheet and title | Along the top |
| Trades stay open; what happens if time runs out | Missing | A line under the clock |
| Central Scouting: overall or in four lists, edition and date, moves | Ten names on the sheet | A view, 128 names overall or 64 a list |
| Prospects: Pos, Age, Ht, Wt, Nat, League, Club, GP, G, A, P, P/GP, OVR, Grade, CSS and its move, Projection, Confidence, Style | No Age, Nat, P/GP, goalies' wins, or rank in his own list | All of them; the list rank is the tip on CSS |
| How many prospects and how many scouted; who is followed | Only how many | All; followed is an F by his name, and a filter |
| My list: place, name, grade | A view | A view, with every column of the board |
| Order by round, who was taken, who's on the clock | 22 picks on the sheet, and Taken | Draft order: a round at a time, Taken, or Yours |

| Action | Where on the web | Web | Before | Now, and where |
|---|---|---|---|---|
| Draft him | Row | 1 | 2 (his page, Draft him) | 1, row |
| Watch, stop watching | Star in the row | 1 | 2 (his page) | 1, row |
| + List | Row | 1 | 2 (his page) | 1, row; the same button takes him off |
| Move up, down, remove | List's row | 1 | 2 (choose him, sheet) | 1, row; also Top |
| Draft from the list | – | – | 2 | 1, row |
| Position, scouted only | Over the table | 1 | 3 (Filter, pick, Done) | 1, over the table |
| Region | Over the table | 2 | 3 | 2, over the table; then its leagues |
| Trade for a pick | Order's row | 1 | 1, only the pick on the clock and only the team put in the deal | 1, any row, with that pick in the deal |
| Hold the lottery, live or not | Card | 1 | 1 | 1, along the top |
| Start, pause, resume, skip to my pick | Clock | 1 | 1 | 1, along the top |
| Sim the rest | Clock, asks first | 2 | 2 | 2, along the top |

## Scouting (Scouting.tsx, ScoutSchedule.tsx)

The view "Scouts": regions, your scouts, and scouts available, one table under another. Rankings and class are the views beside it.

| Information, in the web's order | Before | Now |
|---|---|---|
| What scouting does, the head scout and his rating | Missing | A line at the top |
| Regions: leagues, prospects, how sure, who is there now, what each scout has seen | No "there now" | All |
| Your scouts, how many, what they cost together | No total | All |
| Each: rating, best read, how he knows each region, salary, years, where he is, what he adds a day | No "a day" | All in his row |
| Following whom and how sure; schedule with dates | Side sheet | Under his row (Send); the next stop is in the row |
| Letting go costs this much | Only that it costs | On the button |
| Scouts available | Table, Hire on the sheet | Table, Hire in the row |

| Action | Web | Before | Now, and where |
|---|---|---|---|
| Send him to a region, or leave it to the head scout | 2 (the select) | 3 (choose him, Send, where) | 2: Send, where; under the row |
| Follow particular prospects | 3 and one each (select, league, save) | Only from a prospect's page, or whole groups being watched | 4 and one each: Send, Specific prospects, league, Follow. 3 if they're the ones you watch |
| Schedule: stops, weeks, order, dates, save, clear | 1 to open | 2 to open; no reordering or dates; only watched prospects | 1 to open, under the row; all of it |
| Let go | 1 | 3 (choose, let go, yes) | 1, row |
| Hire | 1 | 2 | 1, row |

## The fantasy draft (FantasyDraft.tsx)

Views: Available, Your team, Your list, Picks so far. Whose pick it is, and the rules, over them. Forwards, defense, goalies, picks left, cap room and payroll are in the title line.

Was missing: pick of how many, the rules and what comes after, payroll in sight, Ht and Wt always, filters by type, years, how his deal ends, overall and health.

| Action | Web | Before | Now, and where |
|---|---|---|---|
| Draft him | 1 | 2 (choose him, sheet) | 1, row. Greyed with the reason if he can't be taken |
| + List, remove | 1 | 2 | 1, row; also Up, Down and Top |
| Let the computer pick | 1 | 2 | 2, along the top |
| Start the draft | 1 | 1 | 1, along the top |
| Position | 2 | 3 | 1, over the table |
| His page | 1 | 2 | 1, the row |

## A prospect's page (ProspectScreen)

Keeps its portrait and the board beside it. Everything on it stays as it was; the row buttons mean nobody has to come here to draft, list or watch him.

## The off-season (Offseason.tsx)

No page of its own: News, The summer has the steps, the biggest gains and drops, who retired and the lottery; moving on is Y, or the button at the bottom. Missing there
(those files belong to another group):

- What to do in this step, in a sentence, and a button to where it's done: the draft room, your expiring contracts, free agents, your team. One press from the summer page, and from
  Home, which only shows the champions.
- "You haven't decided about 3 of your own men" says so but leads nowhere: it should open Free agents, Your own.
- While the draft is on, whose pick it is.
- Retired: how many seasons he played (`SummerPage.Retired` has it), and a row that opens.

## Different on purpose

- **Views, not cards.** The list and the order would leave the board too narrow at this type size. Each is one press of LT or RT away.
- **Buttons at the end of the row**, as in every table here. The web has them at the start.
- **How sure** is a colored number without a bar: a bar in each of 200 rows is noise. Regions keep theirs.
- **Letting the computer pick** in the fantasy draft asks first: here it makes all your picks at once and can't be undone.
- **Extra**: filters for C, wing, not scouted, climbing and followed; a scout's known regions as numbers rather than bars; Draft on your own list.
- **Not shown**: true potential, or anything about a prospect nobody has scouted beyond his size, club and numbers, as on the web.
