# Lineup, Staff and Settings

Web: `LinesBoard`, `LinePins`, `TacticsPanel`, `PlayerPeek`, `SkillsCoaches`, `FrontOffice` (tabs of `Team.tsx`) and `LeagueSettings.tsx`.
Unity: `LineupScreen`, `StaffScreen`, `SettingsScreen`. Presses are counted once the page is open. Not yet seen running in Unity.

## Lineup, Lines & special teams / Other situations (web: Lines editor)

**Shown, in order:** who sets the lines and what that means; better players sitting out, and for whom; injured men in the lineup; scratches; forward lines beside
defense and goalies; power play beside penalty kill. The other view has the same top, then 4-on-4 and 3-on-3, 4-on-3 and 3-man kill, extra attacker and shootout.
**A card:** name, goals and assists (or wins, or how long he's hurt), rating and its change, positions (red when he doesn't play there), age, potential. On a special unit: the spot, his bonus in it, name, rating, position, potential.

| Action | Web | Unity before | Unity now |
|---|---|---|---|
| Swap two players | drag + Save: 2. Tap, tap, Save: 3 | spot, then his row in the sheet: 2 | press one, press the other: 2, or one drag. No Save |
| Dress a scratch, fill a special-unit spot | the same | 2, in the sheet | 2, or one drag |
| Coach sets the lines, on or off | 1 | 2 (Tell the coach, Set by), or Systems and 1 | 1 |
| Auto-fill best lineup | 1 + Save | 2 | 1 |
| Reset | 1 | Undo: 1 | Undo, a change at a time: 1 |
| Stats and situational skills | 1 (the i) | – | 1 (the i, or X) |

**Was missing:** the scratches as something to pick up (three were listed), who is dressed in place of a better man, the injured warning, the player's stats and skills, lines and special teams on one page.
**Gamepad:** A picks him up and puts him down, B lets go, X is his stats and skills.

**Different on purpose**
- Saved at once, so there's no Save button. If the league won't take the lines yet (two men hurt at once), they stay on the page as "not used yet" until the next change fixes them, or Undo.
- A spot can be pressed first and then who should have it. On the web that takes another start.
- A dark line over the cards says what a unit's chemistry is made of (a tooltip on the web), and what a swap would do to both lines before it's made.
- On the lines the rating is what he is *in that spot* (the checklist's "fit for the spot"). On the web it's his overall, with a tooltip.
- Special units show the bonus as a colored number, not a shaded card (the look), and each unit has its own total. Units of five or six leave out age.
- "Next formation" is kept on the power play. Nothing follows the mouse while dragging: the card he'd land on lights up.

## Lineup, Player placement (web: a card in the Lines editor)

**Shown:** what it does; how many are set; men on the farm or hurt with a placement; forwards, defense, goalies with rating, positions and where they are now.

| Action | Web | Unity before | Unity now |
|---|---|---|---|
| Place him on a line, pair or position | open the list, choose: 2 | his spot, Tell the coach, choose: 3 | a button in his row: 1 |
| Clear his | 1 | 3 | 1 (press it again, or ×) |
| Clear all | 1 | 1, under Systems | 1 |

**Was missing:** the whole table (only the man in a chosen spot could be told, so never a scratch), and placements of men on the farm.
**Different:** a view of its own, as the table is long. Buttons in place of two lists. A row opens his page.

## Lineup, Systems (web: Systems)

**Shown, in order:** what fit and rating points mean; forward and defense ice time; forecheck, offensive-zone style, power-play formation, penalty kill, each choice with its whole description, fit, worth and the coach's pick; the spots of each formation; role skills.
Choosing one: 1 press everywhere. **Was missing:** the full descriptions, the formations' spots, role skills; ice time was in a sheet.
**Different:** ice time is minutes in numbers rather than small bars. "Coach's picks" (X) takes all four at once, which the web can't.

## Staff, Front office (web: Front office)

**Shown:** everybody with job, rating, what he gets you, salary, years; beside it the owner (goal, confidence, last review), the season's finances and past seasons.

| Action | Web | Unity before | Unity now |
|---|---|---|---|
| Replace a coach, trainer or head scout | Replace, Hire: 2 | his row, the man in the sheet, Hire him: 3 | Replace, Hire: 2, under his row |
| Hire for an empty job | 2 | 3 | 2 |
| Let somebody go | 1 | row, Let him go, yes: 3 | 1, with the settlement on the button |

**Different:** skills coaches and scouts are listed here too (the web has them only under Coaching and Draft), as the checklist asks for everybody. Pressing a row opens what more there is about him: how the coach's team plays, what a teacher is good at.
"Owner and money" was a view of its own; it's beside the staff as on the web.

## Staff, Coaching (web: Coaching)

**Shown:** how it works; a column for each coach (salary, years, specialties, auto or manual, ratings, who he works with, on what, progress, gain a season); available coaches with a filter.

| Action | Web | Unity before | Unity now |
|---|---|---|---|
| Auto or manual | 1 | 1 to auto (X), a pop-up for manual | 1 |
| Change what a player works on | Edit plan, open, choose, Save: 4 | coach, skill, choose, That's the plan: 4 | his skill, choose: 2 |
| Add a player | Edit plan, Add, open, choose, Save: 5 | coach, Add, choose, skill, save: 5 | Add a player, choose: 2 |
| Drop a player | Edit plan, ×, Save: 3 | coach, Drop, save: 3 | ×: 1 |
| Hire | 1 | press in the sheet, yes: 2 | 1, in the row |
| Let go | 1 | 2 | 1 |

**Was missing:** specialties in words, the filter, why somebody can't be hired. **Different:** no Edit and Save: each change counts at once.

## Settings (web: League settings)

**Shown:** the simulation sliders with their help and how many are changed; trades and the deadline; playing games yourself; the league's data. Game, Sound and Controls are the game's own.
Every setting is one press or a slide, and counts at once (web: change + Save sliders). Back to normal: 2 (web: Reset, Save: 2). Save a copy: 1. Delete: 2 (web: type the league's name).
**Was missing:** how many sliders are changed, "Off" at zero, what the trade deadline and short periods do; level and periods are now greyed when games by hand are off.
**Left out, as they're for a league shared online:** how it advances, commissioner's trade approval, invites, members, advance history, how long the league waits. League history is under News.

## Not done

- Another team's lines and systems, which the web shows on its team page: `ILeague.Lineup` is only about your own team.
