# A fighting system: what it would take

Asked for on 2026-12-28 ("Look into a fighting system"). The whole of it was built the same day, stages 1 to 3
(core 0.45.0): see "Fights" in [match/README.md](../match/README.md). What follows is the plan as it was chosen.

## What there is now

- In a played game, a hit that knocks somebody down has a 3% chance (times the league's Fighting slider, 0 to 3) of a fight. At the next
  whistle the hitter and the nearest opponent get five minutes each. Nobody sees a fight: it's a line in the play-by-play and two men in the box.
- It comes to about 0.25 a game. The NHL was at 0.23 early in 2024-25.
- Simulated games have their own (0.15 a game, more for enforcers), with the same slider. So majors, box scores and the news already know fights.
- Pro career has two places waiting for it: the skill "Nobody Touches Him" ("when somebody tests it you have to fight") and a scene that ends in one.

## Recommendation

Build it, as something you play, rare, and easy to refuse. A fight should come out of the game (a hit on your best player, a run at your goalie,
a rival) and not from a button pressed for the energy bonus. In EA's NHL games you double-tap Y, and players complain on the forums about being
asked to fight over and over. That's the thing to avoid.

### How one starts

1. Something causes it: a big hit on a star, a hit from behind, a goalie run over, or two men who have been at each other all night. The game keeps a
   short memory of who did what to whom.
2. At the whistle that man's nearest tough teammate comes over. You see his name and "Y: drop the gloves". Do nothing for two seconds and you skate away. No penalty, no nagging.
3. You can ask for one yourself by holding Y after a whistle or at a faceoff. The other man says yes or no by the kind of player he is (enforcers
   and grinders often, snipers almost never), the score, and his coach. Once refused, he isn't asked again that night.
4. Goalies don't fight. A third man never joins in.

### The fight, on a gamepad

| | |
|---|---|
| Right stick up / down | Overhand / uppercut |
| Left stick | Pull him in, push him off, turn him |
| Left trigger | Hold his sweater. Without a grip your punches throw you off balance |
| Right trigger | Tuck your chin and tie him up |

It isn't a health bar. Each man has **balance** and **wind**. Punches cost wind, a missed one costs balance, and whoever loses his balance goes
down, which ends it. Nobody down after about 20 seconds: the linesmen step in. Size, strength, checking and the enforcer's style decide the odds; timing
decides the rest. This is what we already work out for hits and for pinning, so the numbers have a base.

### What it does

- Five minutes each and no power play, as now. A man who started it with somebody who didn't want to: two more and ten, and his team is short.
- The winner's bench gets a small lift for a couple of shifts, the loser's a smaller one. Kept small, so it's never the smart way to win.
- Both come out tired, and now and then one is hurt (a hand, his head), by the league's injury slider.
- In a career: what the room, the coach and the other teams think of him, and later a few enforcer skills on the Grit branch.

### Online

It only happens if both people say yes. In league games a computer's man can ask, and a person can always refuse.

## What it takes

| Stage | What | Size |
|---|---|---|
| 1 | Causes, asking and refusing, the instigator, and the fight itself in the match core, with tests. Watchable with plain poses | Medium |
| 2 | The look: gloves and sticks dropped on the ice, bare hands, two men holding each other's sweaters, punches, the fall, linesmen, crowd and sound | Large, and the risk |
| 3 | Leagues and career: who fights whom, rivalries, news, injuries, the coach's word on it, skills | Small to medium |

Stage 2 is the hard part. Two bodies locked together is something the animation hasn't done yet: hands have to stay on the other man's sweater
while both move. The arm limits, collisions and falls we have are the right pieces. Hands without gloves would have to be modelled.

**The smaller version**, if that's too much: scrums. After a whistle men come together, shove and are pulled apart, with the odd roughing pair or fight that ends in
one short exchange you only watch. That's stage 1 and about a third of stage 2, and none of it is wasted if the rest comes later.

**Settings:** the league's Fighting slider stays the only one. At 0 nobody ever asks.
