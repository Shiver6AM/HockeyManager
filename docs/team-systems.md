# Team systems: who does what

A team's systems are chosen on Lineup, Systems. What each asks of every player is written once, in `match/core/AI/SystemsBook.cs`:
spots for each place the puck can be, with the strong side (the puck's) and the weak side. The AI skates to them (`Anchors.Spot`
asks the book first) and the board on the Systems page draws them, so the picture is what's played.

F1, F2 and F3 are jobs, not positions: F1 is the first forward to the puck, F3 the last. D1 is the defenseman on the strong side.
`TeamBrain` gives the jobs to whoever is best placed and changes them as the puck moves, which is how a man covers for another.

## Forecheck

| | Aggressive, 2-1-2 | Balanced, 1-2-2 | Trap, 1-3-1 |
| --- | --- | --- | --- |
| F1 | In hard, takes the body | Angles him to one side, takes away the pass back | Waits up ice and turns the play to one side |
| F2 | In too: takes away the way behind the net, picks up the loose puck | The strong-side wall | The strong-side wall, up by the red line |
| F3 | High in the slot, above the puck | The middle; first one back | The weak-side wall, and in to the middle |
| D1 | Goes down the wall on a puck coming up it | Holds the line | The middle of the three |
| D2 | The middle of the line | The middle of the line | Alone at the back; gets the pucks shot in |

When D1 goes down the wall in a 2-1-2, F3 takes his point and F2 takes F3's slot. Through the middle of the ice the same system
sets how early they stand up and who holds the middle.

## Offense

| | Cycle | Crash the net | Shoot from the point | Rush |
| --- | --- | --- | --- | --- |
| F1 | Brings it up the wall and sends it back down | Gets it to the net | Works it up to the point | Wide with speed |
| F2 | Gets the puck sent down | On top of the goalie | In the goalie's eyes | Drives the far post |
| F3 | High; goes down into the slot when F1 comes up | The other side of the net | Halfway up the wall, or the weak circle | The trailer |
| D1 | Keeps it in | Keeps it in | Shoots, or across to D2 | Keeps it in |
| D2 | Safety | Safety | The second shot | Joins on the weak side |

A defenseman with the puck up at the line keeps his job, and a forward goes to the wall for him; one who has gone down low with it is
covered at the point by a forward.

## Up the ice, and when it's lost

Bringing it up, F1 is wide with it, F2 goes through the middle, F3 trails, D1 follows about 10 m behind and D2 is the last man, 14 m
or more back. A defenseman who carries it past the red line has a forward stay back for him. When it's lost:

- The man nearest goes at the puck. The last man back doesn't, unless he's 6 m closer than anybody else.
- With nobody behind him the last man gives ground in front of the carrier, at his speed, until the circles (`TeamAI.BackUp`).
- Nobody goes off for a change while the other team is on its way, and one forward stays on their puck until somebody fresh is up there (`Match.Bench.cs`).
- Nobody of theirs is left behind the last man (`TeamBrain.StayBack`), and the defensemen go hard as soon as one is closing on them.
- Defensemen change only with the puck ours or deep in the other end, and turn back if it comes out.

`npm run match -- turnovers match/fixtures` counts what comes of it (`--person` with somebody playing, `--trace` for each one). Clean
breakaways after a turnover, both teams: 6.5 a game before this and 3.4 after; with a person playing, 14.9 and 4.3 (24 games of each).
Since core 0.32.0 more passes get through: 3.7 and, with a person, 4.5.

## Our own end

The same whatever the forecheck: one man on the puck, the center helping low, D2 in front of the net, the strong-side winger on the
wall and the point, the weak-side winger in the high slot.

## Special teams

The formations' spots are in `Playbook.cs`. Umbrella: one at the top, two at the flanks, two low. 1-3-1: a point, both walls, the
bumper between the killers, one in front. Overload: four on one side and a point on the other. Box: four stay between the puck and
the net. Diamond: one up high, one on each side, one at home. Pressure: the nearest goes at the puck and the other three hold a triangle;
when the puck changes sides, two trade jobs.

## Where it comes from

Ice Hockey Systems (2-1-2, 1-3-1, power play), The Coaches Site (offensive-zone and neutral-zone forechecks, low-to-high offense),
Weiss Tech Hockey (1-2-2, penalty kill), HockeyShare (box and one, rush lanes), Hockey's Arsenal (three-on-two rushes), Human Kinetics
(defensemen in the attack), CEP and AJHL coaching material (own-end coverage). Coaches differ on details; where they do, the book has
the commonest version. The positions are ours, tuned so that games stay in the NHL's ranges (`CalibrationTests`).

## Changing it

Change the pages in `SystemsBook.cs`, then run the calibration test and `npm run match -- tactics match/fixtures --games 100`: no system
should win much more or less than half against the others with the same players.
