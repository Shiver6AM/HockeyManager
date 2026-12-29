# How players skate, and what ours get wrong

Research from 2026-12-28. The game was changed to go by it in 0.48.0 (`SkaterMotion.Body`, `SkaterStride.cs`); "ours" below is from before that, at 0.46.3. Where this disagrees with
"How the body goes with a stride" in [hockey-motion-notes.md](hockey-motion-notes.md), go by this.

**In short:** the legs are roughly right and the body above them is close to frozen. A real skater's trunk is part of the stride: it
pitches, tips and turns with every push, and rises again in between. Ours is set to one angle and held there. That is what reads as
stiff, and holding one bend all the time is what reads as squatting.

How sure each figure is: **measured** (a study), **by eye** (read off video by us, good to 5 or 10 degrees), **opinion** (a coach).
Ours were measured in the game at 0.46.3. Lean is degrees forward from standing upright; a knee is 0 when straight.

## Real skaters against ours

| | Real | Ours | |
|---|---|---|---|
| Trunk lean, flat out: skate landing, then full push | 39, then 63 (measured, 10.1 m/s [1]); 25 to 35, then 50 to 60 (by eye [6]) | 28 to 34 throughout | too upright, and 6 degrees of movement where there should be about 23 |
| Trunk lean, first strides | much the same rise and fall (by eye [6][8]) | 56 to 60 throughout | locked in a deep bend |
| Trunk lean, carrying the puck hard | about 15, then about 50 (by eye [7]) | 32 to 37 one-handed, 36 to 40 two-handed | locked |
| Trunk, coasting | 10 to 15, always shifting a little (by eye [7]) | 16.5, **moving 0.0 in every direction** | a statue on skates |
| Knee at full push | 12 to 18 from his own standing pose (measured [2]); 43 on another method (measured [1]) | 37 flat out, 39 at a cruise, **62 with the puck, 66 off the mark** | the pushing leg never finishes; this is the squat |
| Knee as the skate lands | 70 to 75 [2]; 84 [1] (measured) | up to 93 flat out, 116 off the mark | too deep |
| Knees, coasting | 15 to 25 (by eye [7]) | 40 to 46 | sitting down when he should be standing |
| Shoulder line tipped, at full push | 25 to 30 (by eye, from behind [6]) | 8 to 14 | half of it |
| Shoulders turning, with the puck, at speed | tens of degrees each way (by eye [7]) | 3 in all, two-handed | held still on purpose; that's wrong at speed |
| Free hand at full push | flung out sideways, up to shoulder height (by eye [6][8]) | stays 80 to 90 cm up, by his hip; moves 11 cm sideways | it swings like a runner's |
| Time for a left and a right push | about 0.55 s flat out (by eye [8]) | 0.68 s | a little slow |
| Hips side to side | 13 to 42 cm a glide (measured, speed skaters [3]) | 15 cm easy, 24 flat out | about right |

## What the body does in a stride

1. **Landing.** Skate down close under him, knee at its deepest, trunk at its highest, shoulders nearly level. The free hand passes his body.
2. **Glide.** Short. The knee opens a little at once, then slowly; his weight goes on over this skate.
3. **Push.** Starts about halfway through the time he's on one leg, before the other skate lands ([4]). Hip, knee, then ankle straighten, and all of it
   speeds up towards the end: the knee curve in [2] is gentle for two thirds and steep for the last third.
4. **Full push.** The moment to get right. The trunk is at its lowest and lines up with the pushing leg, one slanted line from skate to
   head. The shoulder over that leg drops and the chest turns to the other side. The other arm is out and high.
5. **Recovery.** The knee folds, the skate comes in low under his hip, and the trunk *rises* as his feet pass.

So the trunk goes down and up **twice** a cycle, and tips and turns **once**. Both skates are down for 15 to 25% of it at full speed ([4], measured).

- **Turning.** Pushing right turns the trunk left ([5]). It balances the legs, which is why a still chest looks wrong even to somebody who can't say why.
- **Arms.** Coaches argue over forward-and-back or side to side. The video settles how it looks: more forward and back in the first strides, more sideways as the pushes go
  out to the side ([6]). The arm is highest just as the opposite skate leaves the ice ([5]).
- **Faster means further forward:** fast skaters lean about 10 degrees more than slow ones ([5], measured in 1977).

## What he does the rest of the time

- NHL forwards were on two skates, gliding, for about **39%** of a shift, and did any one thing for 1.87 s on average ([9], 12 forwards, 1992). Coasting and changing from one
  thing to another are seen more than the sprint is, so they matter more.
- **Coasting:** tall, soft knees, one skate a little ahead. He looks round, his weight wanders, the stick drifts, his shoulders follow his head.
- **Sprint to coast:** last push, then tall in about half a second in one smooth rise, legs first and trunk after ([8], 17.0 to 17.9 s).
- **Crossing over:** legs well over, trunk clearly more upright than the legs, chest turned into the bend ([8], [10]).
- **With the puck at speed:** one hand, stick far out in front, body as free as without it. It goes quiet when he glides to handle it or somebody is close, not while he's flying.

## Bends that look wrong

| Looks wrong | Looks right |
|---|---|
| Same bend all the time | Goes down into a push, comes up out of it |
| Bent at the waist over straight shins | Ankle, knee and hip bend together, knee out over the toe |
| Both knees deep at once | One deep, the other long |
| Low while coasting | Low is for working: pushing, stopping, turning, battling |
| Trunk and hips turn as one block | Hips, then chest, then shoulders, then arm, each a little later |

Coaches disagree about sitting deep ("like on a stool" against "outdated"). The owner's eye and the footage both go against it.

## What that means for our code

In the order I'd do it. All of it is in `SkaterMotion.Body` and `SkaterStride.cs`.

1. **Give the trunk its pitch.** It has a wave already, twice a cycle, but only 1.5 degrees each way. Flat out it wants about 10 to 12, lowest at full push, on top of a lean of
   about 45; easy strides perhaps 4 to 6. The eyes have to stay level through it, or the head will nod.
2. **Let the pushing leg finish.** Ask for a knee of 15 to 20 at full push and let the hips and trunk go where that puts them. At the moment the reach is cut short
   (`Nearer`) and hip height is held, so the knee takes up the slack.
3. **Stand him up to coast,** knees 20 or so, and give him something to do: weight from skate to skate, breathing, shoulders after the head, all slow and never repeating.
4. **Tip and turn the shoulders more:** 25 degrees of tip flat out, coming from the spine as a curve and not from one joint.
5. **Free the body with the puck** by how fast he's going and whether he's really handling it. `_quiet` now goes by having the puck.
6. **Throw the free arm out and up,** sideways at speed, forward and back off the mark, a little after the shoulder.
7. **Off the mark, rise and fall** with each step in place of one deep crouch.
8. **Changes:** legs lead, trunk follows about 0.1 s later, half a second from sprint to standing tall.

Things to watch: the owner has already said players looked "too leaned over" and like "they're squatting", so more lean belongs only in the push and
the sprint, never in the average. Both hands have to stay on the stick when they should, and joint limits stay as they are (the trunk may go 70 forward).

**How we'd know:** the same table, measured again, and side-by-side pictures with [6] and [7]. The test to add is a floor, not only a ceiling: `StrideTests`
checks that nothing moves too suddenly, so a frozen chest passes it.

## Making it flow

- Keep what we have: slow waves on one clock, no key poses, and differences that die away when a move changes. The last is the same idea as
  [inertialization](https://gdcvault.com/play/1025165/Inertialization-High-Performance-Animation-Transitions) (Gears of War 4).
- Overlap is delay plus a little give: each part follows the one below it through a soft spring, so it also carries on a touch when the legs stop.
  We have the delay, but only 0.02 of a cycle, about 0.015 s, which nobody can see. Three to five times that is worth trying (our judgement).
- [An Indie Approach to Procedural Animation](https://gdcvault.com/play/1020049/Animation-Bootcamp-An-Indie-Approach) (David Rosen, 2014) is about fluid movement from very few poses. We've only read its description.
- We found no hockey motion capture free to download. The free sets have walking, running and dancing.

## Sources

1. [Wu et al. 2015, forward and backward skating](https://ojs.ub.uni-konstanz.de/cpa/article/view/6664/6022). Seven college players on ice, from the side, stick in hand. Trunk is given from the horizontal; turned round here.
2. [Buckeridge et al. 2015, PLOS ONE](https://journals.plos.org/plosone/article?id=10.1371/journal.pone.0127324). Eighteen players on ice; our figures are read off its Figure 7. Nothing on the trunk.
3. [Liu et al. 2024](https://www.mdpi.com/2306-5354/11/9/899). Elite *speed* skaters, for scale only. They hold the trunk far lower and steadier than hockey players do.
4. [Marino, Biomechanics of Power Skating](https://ojs.ub.uni-konstanz.de/cpa/article/view/1382/1401), a review.
5. [Hayward, University of Manitoba thesis](https://mspace.lib.umanitoba.ca/server/api/core/bitstreams/fd43a014-d636-4072-b492-7a29d8e8bb7a/content), its review of trunk and arms. It also asks for a trunk lean of 50 to 60, as teaching. Its own arm tests were done standing still.
6. Video: [The Forward Stride Analyzed](https://www.youtube.com/watch?v=lp9UytYV33E). From behind 1:44 to 3:00, from the side 7:46 to 8:52. **The best single reference.**
7. Video: [McDavid's stride in slow motion](https://www.youtube.com/watch?v=B4TOqFktwBg). With the puck 2:48 to 3:02, coasting into a turn 4:46 to 5:03.
8. Video: [McDavid, fastest skater 2024](https://www.youtube.com/watch?v=FS3lLXolAeI), at true speed. Start 0:03, full speed 0:09, easing off 0:17.
9. [Bracko on NHL shifts](https://members.thecoachessite.com/article/using-nhl-data-to-improve-skating-performance-of-young-players-1), read only as a search summary.
10. Video: [NHL crossovers compiled](https://www.youtube.com/watch?v=E5JeUxWVp1A).

Coaching pieces behind the table of bends: [The Hockey News](https://thehockeynews.com/news/all-access/a-harmony-of-motion-what-sets-the-worlds-best-skaters-apart),
[Jack Han](https://jhanhky.substack.com/p/dynamic-posture-101-656), [Robbie Glantz](https://www.hockeyplayer.com/paid/publish/printer_331.shtml),
[Train 2.0](https://train2point0.beehiiv.com/p/counterintuitive-forward-stride-advice).

**Couldn't get:** McGill's skating theses and EA's articles on its own skating (closed to us or gone). Nobody we found has published how far the shoulders tip and turn, so those are by eye.
