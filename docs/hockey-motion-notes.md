# Hockey motion notes

Newer: [skating-research.md](skating-research.md) on how the body goes with a stride, and [motion-review.md](motion-review.md), which checks every motion in the game.

What real hockey movement looks like, for the stage 9 animations: what the sources say, then how the
motions join. Where a line has no source it's marked as our own choice.

## Skating

- **Forward stride.** Three phases a leg: glide on one skate, push on one skate, push with both down
  ([PLOS ONE 2015](https://www.ncbi.nlm.nih.gov/pmc/articles/PMC4431820/)). At weight acceptance the hip is near 85 degrees and
  the knee near 96 ([Konstanz](https://ojs.ub.uni-konstanz.de/cpa/article/view/6664/6022)): they sit low. The first two or
  three strides are more like running; by the third it turns to a glide with deeper knee bend.
- **Backward.** C-cuts: both skates stay on the ice, one pushes round in a half circle off its inside
  edge and comes back under the body while the other glides straight
  ([Konstanz](https://ojs.ub.uni-konstanz.de/cpa/article/view/1699)). Hips stay square
  ([Ice Hockey Systems](https://icehockeysystems.com/node/154936)).
- **Crossovers and tight turns.** Knees near 90 degrees, shoulders level; the lower body tilts into the
  turn and the upper body away from it
  ([HockeyShot](https://hockeyshot.com/blogs/training-academy/tight-turns-tips)). In a tight turn the skates are close together,
  inside skate leading, weight toward the back of the blades; he crosses over out of it.
- **Stops.** Hips turn about 90 degrees and both skates go across: outside skate on its inside edge,
  inside skate on its outside edge. The deeper the knees, the quicker the stop
  ([Wikipedia](https://en.wikipedia.org/wiki/Hockey_stop), [How To Hockey](https://howtohockey.com/how-to-hockey-stop/)).

### How the body goes with a stride (`SkaterStride.cs`)

The owner's rule: understand how the body moves and build from that; don't copy frames, and don't pin him to poses. Not every stride looks alike.

- **Arms.** Without the puck the arm goes forward as the leg on its own side pushes back, like walking, so the two turn him opposite ways and
  he goes straight. It goes slantwise, from beside the hip to in front, elbow bent about 90 degrees all out, and doesn't cross his middle
  ([Competitive Edge](https://compedgept.com/blog/arm-swing-mechanics-in-hockey-skating-a-biomechanical-framework-for-speed-efficiency-and-performance/),
  [Clark Skate](https://clarkskate.com/arm-swing-and-upper-body-movement-in-forward-skating/)). Coaches don't agree on forward-and-back or sideways; ours is in between.
- **Chest and hips.** The hips turn with the pushing leg, the shoulders against them, a moment later. Nobody gives degrees: 6 and 12 all out are our
  choice, 5 with both hands on the stick.
- **Weight** goes over the skate he's gliding on, one long sway from side to side, and his trunk tips over it.
- **Lean.** Faster skaters lean further forward ([Competitive Edge](https://compedgept.com/blog/ice-hockey-biomechanics/)). Ours: 13 degrees or so coasting, 30 all out, nearly 60 for the first strides.
- **Starting.** The first three or four strides are short, quick and like running, the skates turned right out; after that they lengthen and go out to the side.
- **With the puck** we found no measurements. Ours: the legs do the skating, a little narrower, and the shoulders keep to a third of their turn; one hand on the stick gives him some of the swing back.

What makes it flow: the tables in `SkaterMotion` say roughly where a skate goes, and `Cycle` turns each into three slow waves, so nothing starts or stops
short. Everything above the legs is a wave on the same clock, a little later the further it is from them. Weights change by `Flow`, which gathers speed and loses it.
Reach has a soft end (`Nearer`), not a wall. `StrideTests` holds how suddenly anything may change direction. Each man has his own length, width, rhythm, arms and
bend (`Own`), and his strides wander a little.

**Joins.** The core drives a figure through stops, cuts, turns, weaving and going from forward to backward in `StrideTests.GoingFromOneThingToAnotherNothingJumps`.
What had jumped: the heel, lifted afresh every frame where an ankle goes no further (`_heel` rises and settles now); an elbow that could swing right round in one
frame (`Arm.SweepSpeed`; shots are free of it); and a top hand that liked a place over his skates while he was leaning a foot inside them.

**Getting going backward** he sits down into it and cuts wide, then comes up as he reaches his speed: `_drive` goes by the way he's moving, not the way he faces.

**Crossing over backward.** The outside skate cuts out, then comes across in front of the other; the inside leg is drawn under him onto its outside edge and
pushed right out ([How To Hockey](https://howtohockey.com/how-to-perform-backwards-crossovers-step-by-step-instruction)). `BackOutside`, `BackInside`; the timing is the forward crossover's.

### Edges, frame by frame (stage 15.19)

Read off video from the front, the side and behind; angles are by eye.

| Motion | What he's doing | Video |
|---|---|---|
| Hard stop | sits back 35 to 40 degrees with his skates out ahead of him, lead leg nearly straight, the other well bent, trunk folded a little forward; then rises as he slows. Snow goes out in a thick white sheet to about his hips | [Hockey Stop](https://www.youtube.com/watch?v=VEEyfIMEoiU) |
| Tight turn at speed | legs 45 to 55 degrees over, both out to the side of him, hips low, trunk much more upright than his legs | [How to Tight Turn](https://www.youtube.com/watch?v=o7TrmZqMNLE) |
| Backward | hips low, feet well apart, one long C-cut at a time out to nearly a leg's length | [Slo-Mo: Full Backward Crossovers](https://www.youtube.com/watch?v=CFgq-GNZOO4) |
| Check | knees bent and wide, then up and through off the back leg with the shoulder; the push goes on through contact | [Delivering Huge Checks](https://www.youtube.com/watch?v=YwrKZ1Sbge0) |

In `SkaterMotion` the lean comes from how hard the ice is pushing him (up to `MostLean`), and it has momentum: he swings over from one edge to the
other through standing up. Feet and hands have a top speed of their own.

## Shots

- **Slap shot.** Six phases: backswing, downswing, preload, load, release, follow-through. The stick hits
  the ice before the puck and bends, then gives that energy to the puck
  ([The Sport Journal](https://thesportjournal.org/article/biomechanics-of-ice-hockey-slap-shots-which-stick-is-best/)).
- **Wrist shot.** The more the trunk first turns away from the net, the faster the shot
  ([Robbins et al.](https://informahealthcare.com/doi/abs/10.1080/02640414.2020.1853336)). So the shoulders wind and
  unwind; it isn't only the arms.
- **What six situations look like on video** (stage 15.13):
  - *Handling it standing still:* feet about twice shoulder width; trunk, hands and weight go with the puck; quick taps broken by one long reach
    ([4 Stickhandling Drills](https://www.youtube.com/watch?v=lmXxo56t_8o)).
  - *Handling it at speed:* mostly a quiet glide with the blade far out in front, and few touches ([NHL Super Slow Mo](https://www.youtube.com/watch?v=RS5MJt3-STQ)).
  - *In the zone without it:* fairly upright, gliding, stick low to one side, head turning ([Crosby's First Shift](https://www.youtube.com/watch?v=9-NwFZhj5sw)).
  - *Shooting standing still:* starts behind the back foot and ends with arms and stick level at the target, back leg stretched out behind
    ([Wrist + Snap Shot demos](https://www.youtube.com/watch?v=7Odr0W21kLM)).
  - *One-timer:* a wide base, the blade up above his head before the puck comes, a high finish ([Like Laine](https://www.youtube.com/watch?v=mNpCAwfhVPg)).
  - *Shooting in stride:* no stop, a short low finish, and he keeps gliding ([Tim Turk](https://www.youtube.com/watch?v=iEivZGkDEgE)).
  - Skating clips ([Skate Like McDavid](https://www.youtube.com/watch?v=Gv3FjI69mHU)) show all-out speed. Most of a shift isn't skated like that, so it's a motion of its own.
- **Hands on the stick** (the owner): the top hand always has the knob, held like a sword. The bottom hand is halfway down the shaft to shoot, handle or await the puck, and comes
  off for skating as hard as he can, or in the defensive zone to cut off a passing lane.
- We found no phase times in milliseconds. Ours are `ActionSpec`'s windup, release and recovery.

### Shots, frame by frame

Read off a slap shot filmed from the side at 120 frames a second ([Upper Corner Hockey](https://www.youtube.com/watch?v=0GOBq5a57xI)), Chara's in slow motion
([108.8 mph](https://www.youtube.com/watch?v=S54KKuci71o)) and wrist shots at both speeds ([iTrain Hockey](https://www.youtube.com/watch?v=7Odr0W21kLM)). Angles are by eye.

| When (slap shot) | What he's doing |
|---|---|
| top of the backswing | side on, feet under him, top hand out from his chest, low hand at shoulder height, blade above and behind his head |
| all the way back | the blade stays level with the ice, toe out in front of him, face turning down as the shaft comes up; the wrists don't roll, both palms stay over the shaft, and the low arm ends up stretched back |
| 0.25 s before | the front foot strides at the net while the stick is still up |
| 0.05 to 0.1 s before | hips opening, shoulders still turned; the shaft passes level behind him |
| contact | puck level with the front foot, weight on that bent knee, back leg straight behind, hands ahead of the blade |
| 0.1 s after | shoulders past square, back to where his chest was, arms long |
| 0.25 s after, and on | stick level at the net, back skate off the ice behind him, and he stays there; no snapping back |

- At impact the puck is 0.95 to 0.97 m out from the line between his skates, and on the blade for 0.020 s, 0.015 s for a one-timer
  ([Swarén et al. 2019](https://www.scitepress.org/publishedPapers/2019/83516/pdf/index.html), two professionals).
- A wrist shot is the same body with the puck on the blade throughout: from beside the back foot, hands ahead of it, to out past the front one.

### Hands and arms (stage 15.23)

Read off stickhandling ([one](https://www.youtube.com/watch?v=JOz2qtbo2qs), [two](https://www.youtube.com/watch?v=lmXxo56t_8o)), wrist and snap shots
([iTrain Hockey](https://www.youtube.com/watch?v=7Odr0W21kLM)) and a slap shot ([Upper Corner Hockey](https://www.youtube.com/watch?v=0GOBq5a57xI)). By eye, but for the numbers in the last line, which are ours.

- **The grip never changes** (the owner's rule, with a photo of a puck carrier). The top hand has its palm on the wide outside of the shaft, the low hand on the wide inside, both with
  the thumb along the narrow top edge or curling over it. That's so handling the puck, passing, shooting or just holding the stick: no hand comes off to take it from the other side.
- **The top hand turns the stick; the low hand steers it.** The top one has it fast, so however the stick turns, that wrist turned it. The low one is a loose ring: the stick rolls inside it to cup
  the puck or drag it with the toe, while that hand stays as its own arm likes it.
- **So a slap shot goes back toe up, the face a little open.**
- The low arm hangs nearly straight down; the top elbow is bent about square, like holding a sword.
- The hands are 45 to 50 cm apart to handle the puck, about 55 to shoot.
- **Waiting for a pass** he's bent well over with the blade fairly near. Upright, with the blade far out, the low arm can't reach the shaft without dragging the top hand in to his belly and folding that wrist.
- **Wrist and snap:** loaded, he's over the puck with the low arm straight down and the top hand out from his body. Through the release that hand goes further out and up, which bends the shaft. Then both hands come up in front of his chest.
- **Slap** (the owner's own footage, from the front and low down): taken back, the stick is level at his waist, the top hand at his front hip with that arm hanging, the low arm long and straight behind him. At the puck the top hand is
  pushed out from his body and up near shoulder height with the low arm straight down, his weight on the shaft. After it both hands are by his face and the blade is up over his front shoulder. A one-timer is the same.
- **Backhand** (the same footage, and [iTrain Hockey](https://www.youtube.com/watch?v=TNUMvDmg4ZA)): side-on and fairly upright. The top hand stays back by its hip, elbow behind him; the low arm goes nearly straight across him. The puck comes from
  beside the back foot, he goes on to the front one, and the blade swings on up past his other shoulder, round the top hand still at its hip.
- What we hold an arm to (`Arm.cs`): a forearm turns 80 degrees either way from thumb-up, a wrist bends 50, both comfortably about half that. Whipping through a shot goes past it for a few hundredths of a second.

### The toe drag

- It starts with the puck out wide on the forehand, arms reaching. The wrists roll over so the toe points down at the ice on the far side of the puck, heel up, and the face of the blade looks back at him.
- A forearm alone doesn't turn that far: that elbow comes up over the hand, out to the side, and the shoulder does the rest. In the game that gives 75 degrees round the shaft, the most a real arm would there.
- The top hand does the turning, out in front of his body; the low hand guides, and pulls the puck in toward his feet. It's pulled straight back, in a J, or in a wide U across his body.
- Then the wrists roll back and he shoots at once from in close, or takes it on across. (howtohockey.com, hockeyshot.com and hockeymonkey.com all teach it this way.)

## The goalie

- **T-push.** Head and eyes go first. The lead heel comes back toward the drive leg and the lead skate
  turns to the target; the drive leg pushes off its inside edge and lifts; the lead leg stops him, on its
  inside edge ([CEP goaltending](https://cdn2.sportngin.com/attachments/document/0138/6318/CEP_Technical_Goaltending_I.pdf)).
- **Which push.** A shuffle for a short way: toes ahead, off the inside edge, in his stance all along. A T-push for a long one, his weight going from the back foot to the front. C-cuts for depth: weight
  on the heels going out, on the toes going back, always the inside edge ([Hockey Canada](https://hockeysask.ca/pub/Coaching/goaltending-1_reference-material_2021-en.pdf),
  [Gaudiel on the T-push](https://gaudielgoaltending.blogspot.com/2009/02/lateral-movement-and-t-push.html), [IIHF](https://www.iihf.com/en/coaching/19530/t-push-with-stops)).
- **Squaring up.** He turns first, then pushes: the lead leg cuts back to bring his body round while the back leg loads. So the feet come one at a time.
- **Butterfly slide.** The lead knee is down first, the drive leg pushes, the stick stays over the
  five-hole. **Recovery:** look, lead leg under the body, up on the back leg and push
  ([Hockey Alberta](https://www.hockeyalberta.ca/uploads/source/Intro_To_Hockey/HockeyAlbertaGoaltenderGuide.pdf)).

- **Saves by where it comes.** Glove: caught in front, shoulders leaning to it. Blocker: the wrist turns it to the corner. Stick: a half circle that steers it to the corner, pads behind. Body: elbows in,
  shoulders rolled over it, the glove folding it in. Half-butterfly: one pad out and the other leg under him. Toe: the skate pointed at the puck
  ([Hockey Canada](https://hockeysask.ca/pub/Coaching/goaltending-1_reference-material_2021-en.pdf), [half butterfly and stick saves](https://cdn2.sportngin.com/attachments/document/0042/0154/Triggered_Movements_Half_Bfly__Stick_Saves_.pdf),
  [skate saves](https://bostonhockeyeducation.blogspot.com/2010/11/skate-saves.html)).
- **Pads in the butterfly.** The pad is a stiff board hung loosely on the leg: strapped at the calf and knee, tied by a toe lace, never fastened
  to the thigh. When he drops, the leg turns inside it, the pad rolls onto its inner edge and lies flat with its face to the shooter
  ([Goalie Monkey on strapping](https://www.goaliemonkey.com/learn/goalie-strapping-guide)).
- **Behind the net.** He seals the post and follows the puck with his head, chest to the ice ([NHL.com](https://www.nhl.com/news/rvh-goalie-technique-under-microscope-318463586)).
- **After a kick save** he brings the leg back under him before he can push or stand ([InGoal](https://ingoalmag.com/2020/04/06/pro-drills-tallas-luongo-and-reimer-proper-leg-recovery-moving-forward/)).
- **RVH.** The post-side pad lies along the ice with the skate or shin on the post, the other leg is up on its edge to push, and he leans into the
  post with the short side sealed. It's for pucks below the goal line and tight to the net
  ([Goalie Monkey](https://www.goaliemonkey.com/learn/performing-the-reverse-vertical-horizontal), [InGoal](https://ingoalmag.com/2018/06/29/how-sweden-invented-the-rvh/)).
- **VH.** The post-side pad stands up against the post and the other lies flat. It covers the top corner better at a dead angle, and he moves worse out of it
  ([InGoal](https://ingoalmag.com/2024/07/09/joseph-woll-explains-time-and-place-when-vh-might-save-rvh-fail/)).

## What a body can do

The owner's rule: nobody is ever drawn in a pose a person couldn't get into. `Joints.cs` has the range of every joint, and
`PlayerModel.Turn`, the only line in the game that turns a bone, keeps to it, so it holds for a stride, a shot, a save, a fall,
a man on the bench and a linesman alike. `JointTests` goes through all of them. Don't loosen a figure to get a pose to work: fix the pose.

| Joint | Range used, degrees | Where from |
| --- | --- | --- |
| Shoulder | 160 up, 52 back, 50 across in front, 80 turned in, 60 to 95 out | tables, less for shoulder pads; the 50 across is a judgement (the shoulder blade comes round with it) |
| Elbow | 0 to 145 | tables |
| Forearm | 80 each way | tables |
| Wrist | 65 to the palm or back, 22 to the thumb, 38 to the little finger | tables, less for a glove |
| Hip | 122 forward, 22 back, 50 out (65 bent), 28 across, 45 in, 55 out | tables; a goalie 56 in, since the ice pushes him past what he could turn himself |
| Knee | 0 to 150 | tables |
| Trunk over hips | 50 turned, 70 forward, 25 back, 35 to the side | golf and pitching studies for the turn (41 to 45 is usual), judgement for the rest |
| Neck | 75 turned, 50 forward, 60 back, 40 to the side | tables, the turn a little less for the collar |
| Ankle in a skate | 35 down, 33 up, 20 tipped, 25 turned | judgement: a laced boot stops it well short of a bare one |

Tables: [CDC](https://archive.cdc.gov/www_cdc_gov/ncbddd/jointrom/index.html), [WikEM](https://wikem.org/wiki/Joint_ROM_(Table)),
[Australian DVA](https://clik.dva.gov.au/revocation-garp-4/medical-impairment/part-system-specific-assessment/chapter-3-impairment-spine-and-limbs/part-35-ranges-joint-movement/table-351-average-ranges-joint-movements),
[hips](https://pmc.ncbi.nlm.nih.gov/articles/PMC8167346/table/table1-1941738120953418). Goalies' hips:
[butterfly study](https://pubmed.ncbi.nlm.nih.gov/26122387). Trunk: [pitchers](https://pmc.ncbi.nlm.nih.gov/articles/PMC3418115),
[golfers](https://www.mytpi.com/en/articles/swing/x-factor-why-more-isn't-always-better?search=Hip).

Clamping alone would leave a hand short of the stick, so the animation is built to ask for what a body can do: hips sit back so the
ankles can bend, a trunk that's twisted far takes the hips with it, shoulders come round to bring the low arm across, elbows and knees
swing round to where the joint allows, and the low hand lets go when the blade is right at his feet.

## How the motions blend (our design)

- **Two layers.** The legs and hips play skating; the trunk, arms and stick play the action on top. Both
  always run, so a shot in full stride keeps striding. A slap shot and a body check borrow the legs too
  (a planted front foot), eased in over the windup and out over the recovery.
- **One stride clock.** Glide, stride, crossover and C-cut share a phase from 0 to 1, left push then right
  push, moved on by the push the core gives. Every blend matches phase, so a foot that's down in one
  motion is down in the other.
- **Weights from the core, not from states.** Stride by forward acceleration, crossover by sideways
  acceleration, stop by braking, backward by facing against velocity. They change smoothly because the
  physics does, so most joins need no transition of their own.
- **Set joins** where the weight has to move to the other foot: stop then push-off (he leaves on the
  skate that braked), forward to backward and back (hips open, one foot turns, then the other), tight turn
  into crossovers, butterfly to standing.
- **Interrupts.** A hit, a lost puck or a cancelled shot can come at any moment: keep the joint speeds and
  let the difference die away over about 0.15 s (inertial blending), rather than cross-fading two poses.
- **Last, always:** the hands and blade go to the core's stick position, and planted skates stay planted.
