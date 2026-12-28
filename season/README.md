# The season engine in C#

The league side of the game (seasons, trades, contracts, scouting...) is being moved from TypeScript
(`packages/sim-core`) to C#, for the standalone Windows version. `docs/unity-standalone-plan.md` is the plan. The website
keeps its TypeScript engine, and the two have to agree: the same league, the same seed, the same results.

```
season/core/         the engine: plain C#, no Unity code, no packages (also the Unity package com.hockeygm.season)
season/core.tests/   its tests
season/harness/      a command line for it
season/fixtures/     answers and documents written by the TypeScript engine
tools/season-*.ts    the generator, the fixtures and the comparison
```

```bash
cd season && dotnet test HockeyGM.Season.sln
npm run season:check                     # leagues at every stage of a year, through both engines
npm run season:check -- my-league.json   # the same for a real one (League settings -> Download league data)
npm run season:check -- years 10         # ten years of three leagues (a few minutes)
npm run calibrate -- 10 cs               # calibrate's figures from seasons this engine played
npm run season:types                     # after changing a type a league document uses
npm run season:fixtures                  # then this, for the documents the tests read
```

## Built so far

**S1, numbers and data.** A league document can be read and written back without a character changing.

- **Shared maths.** JavaScript leaves the last digit of `Math.exp` and friends to the engine, and C# to its runtime. One
  digit is enough to change a goal, so both engines use their own copy of the same routines:
  `packages/sim-core/src/detmath.ts` and `core/Maths/JsMath.cs`. Change neither alone. A sim-core test fails if the sim
  uses `Math.exp`, `log`, `pow`, `sin` or `cos` directly. `x ** 2` is fine: it's `x * x`.
- **Random draws.** `Rng` is `rng.ts`, draw for draw.
- **League types.** `core/Model/League.g.cs` is generated from `sim-core/src/types.ts`, with the code to read and write
  each class, so nothing needs reflection. Numbers are `double` throughout, as in JavaScript: an `int` would divide
  differently. A field from a later version is kept as it was and mentioned in the notes; a missing one that the types
  say must be there is an error.
- **JavaScript's habits** that results depend on: `JsMap` keeps an object's key order (whole numbers first, then as
  added), `Js.Sort` is stable, `Js.Round` rounds halves up, `Js.Fixed` is `toFixed`, and `JsNumber` writes numbers with
  the same digits. Use these when porting, not `Dictionary`, `List.Sort`, `Math.Round` or `ToString`.
- **Canonical form.** Documents are compared with every object's fields in alphabetical order. Maps keep their own order,
  which has to match, because the engine draws random numbers while walking them.

`Reference.Check` compares some 9,700 answers with the TypeScript engine's. It runs under dotnet and in Unity's editor
tests (`SeasonTests`), and it's part of the engine so that a finished build can run it too.

**S2, playing games.** All of `core/Engine`: ratings, traits, positions, systems and role skills, chemistry, lines, the
schedule, the game engine with its play-by-play, standings, and what keeps a team able to dress a lineup (call-ups, the
farm, waivers, cap room). Each file names its TypeScript twin.

- **The proof** is `ReferenceSeason` and its twin `tools/season-games.ts`: 1,312 games with injuries, waivers and call-ups
  between them, then 60 more with a play-by-play. Every box score, lineup and transaction has to be the same text.
  `season:check` does it for two leagues (the second with every slider moved and no free agents) and says where the first
  difference is. The tests compare hashes of the same steps with `fixtures/season.txt`, under dotnet and in Unity.
- **After changing the sim** in `sim-core`, a sim-core test fails until the C# twin has the change too and the fixtures
  are written again (`npm run season:fixtures`).
- **Sums stay in the TypeScript order.** `a + b + c` and `a + (b + c)` can differ in the last digit, and so can
  `x * 0.1` and `x / 10`. When a draw is skipped or moved, everything after it changes.
- **Caches** compare what they were worked out from. Role skills used to be remembered by a sum of the ratings in
  TypeScript, which can stay the same when two of them change; that made a result depend on when the server last
  started. Both engines now compare the ratings themselves.

**S3, the whole year round.** Everything else a league does: `LeagueYear` (the calendar and the play-offs), `Offseason`
(the summer, stage by stage), `Drafts`, `FreeAgency`, `Signings`, `Negotiation`, `RestrictedFreeAgents`, `Trades`,
`TradeBlocks`, `AiOffers`, `Scouting`, `Skills`, `Staff`, `Development`, `Performance`, `Finances`, `News` and the rest, and
`LeagueMaker`, which makes a new league at any of its starting points, with or without a fantasy draft.

- **The proof** is `ReferenceYears` and its twin `tools/season-years.ts`: a league made and played for years, with three
  managers who trade, sign, draft, scout and hire, mostly at random. What they're refused is compared as well as what they
  do. `season:check` plays a year of four leagues, `season:check -- years 10` ten years of three, and the tests one
  (`fixtures/years.txt`). To see how a step came out, `season-harness years <file> <spec> <step>` writes its text.
- **Where to call in.** `LeagueMaker.Create`, `LeagueYear.Days`, `Offseason.Step`, and the public methods of the classes above
  for what a manager does. A refusal is an `InvalidOperationException` whose message is meant for the player.
- **Nothing reads the clock.** `Offseason.Step` and the draft's timer are given the time.
- **What a result depends on is in the document.** The coaches' plans for the week used to be kept in memory only, so a league
  closed mid-week played on differently; `practice` on a team holds them now. `phase50.test.ts` closes a league after every day.
- **`Memo`** keeps an answer only while something is being worked out inside `Memo.Within`, which must not change the league.

**S4, solo leagues.** `core/Leagues` does for one player on this computer what the website's server does for a group.

- **`ILeague`** is all a screen knows about a league. `LocalLeague` is a solo one and `ServerLeague` a friends' league on the
  website (S9). What each screen reads and does is added with the screen.
- **`LeagueReads`** is every page's reading, shared by the two. `ServerLeague` keeps a copy of the league with the others' secrets taken
  out (`packages/server/src/mirror.ts`), brings over only the pieces that have changed, and asks the website to do whatever is done. The
  website stays the referee.
- **`LocalLeague`** works on other threads, one thing at a time, and raises its events on the thread it was opened on. A change
  that's refused or goes wrong half way leaves the league as it was. A long advance can be watched and stopped.
- **`SaveFolder`** is the list of leagues: create, import, open, copy, rename, delete. Each has a folder:

  ```
  league-1a2b3c4d/league.save      the league: a line about it for the list, then the document, compressed
                  league.bak       the save before, used if that one is damaged
                  games-2026.dat   the season's box scores, added to as games are played
                  open.lock        held while it's open, so it can't be open twice
  ```

- **Saving** happens after every change, in the background, and every half minute of a long advance. A save is written beside
  the old one and then takes its place, so a crash leaves one or the other. If it can't be written, `SaveProblem` says
  why and it's tried again; closing waits for it, and a new league isn't started until its first save is down.
- **Older saves:** `SaveFile.Format` is the version. Changing what a document means takes a new number and a step in
  `SaveFile`'s upgrades that turns the last version's text into this one's. A newer save than the game knows is refused.
- **From the website:** `LeagueImport` reads the file from League settings -> Download league data. The player picks a team, and
  the AI takes any other that had a manager. The site's box scores stay behind.
- **`Notices` and `Calendar`** are the server's `advance.ts` notices and `stageLabel`, and are compared with them, step by
  step, in `ReferenceYears`.

**S5, the frame and the first two screens.** In `match/unity/Assets/Match/Runtime/Gm`, styled by `Resources/UI/League.uss`.

- **What a page shows** comes from `core/Leagues/Pages.cs`: `ILeague.Home`, `Team`, `Player` and `Search` give copies, worked out
  on another thread. Nothing hidden goes in them. A ceiling is the player's own scouts' read, and a draft prospect they haven't
  watched has no ratings at all (`Scouted`). `npm run season:check` compares what's shown for every player with the website's.
- **`LeagueView`** is the frame: the rail of pages, a bar along the bottom (a gamepad's buttons and what they do, or things to press
  with a mouse: moving the league on, the inbox, search), a player's card at the side, and where you've been, for Back. Pages still
  to come are faint in the rail.
- **`Room`** is the club's own dressing room behind the pages: its colour, its crest on the carpet, its sweaters with their names and
  numbers, and who's next on the screen. `match/art/build_room.py` built and lit it once in Blender, in layers; `Room` paints what a
  club changes on another thread and `Room.shader` adds the layers up, about half a second for one it hasn't shown yet. A page asks
  for one with `LeaguePage.Room`. **`Faceoff`** takes the two players' pictures for the day of a game. **`Numbers`** is who wears what.
- **A page** is a `LeaguePage`: it asks for its data, and draws it, full width, in a column beside the room, or over the whole
  screen (`Shape`). `HomeScreen` and `TeamScreen` are the two the design is agreed
  on; `PickTeamScreen` is the choice of a team. To add one, give it a line in `LeagueView.Rail`.
- **`DataTable`** is every table: columns that sort, drop out when it's narrow, and rows that open something. A team is three of them
  joined, forwards, defence and goalies, and everyone on the main roster is on one screen.
- **The look:** flat dark panels and plain type (Barlow Condensed, open licence, beside the font) on the room, one light bar for what's
  chosen, and amber only for what needs seeing to: someone hurt, a contract in its last year, a team over the cap.
- **Mouse, keyboard or gamepad.** A step keeps to its column (`Screens.Across`), the shoulder buttons go from page to page, the
  triggers from view to view, the right stick sorts a table (across by another column, pressed the other way up), Y moves the league
  on and X opens the inbox. Ctrl+F searches. Settings has four text sizes.
- **`LeaguesScreen`** lists the leagues on this computer: new, open, rename, copy, delete, and bring one from the website. New
  leagues begin on opening night, at the draft or in the week before free agency, with ready-made rosters or a fantasy draft.

**Playing the team's own games (S6).** "Play it" on the day of a game, or in a series, asks for a level and a length (`PlayScreen`) and starts the 3D match.

- **`PlayedGames`** is sim-core's `match.ts` in C#: `Next` says whether the next game can be played, `Setup` writes a MatchSetup, and `Book` checks a
  MatchResult and keeps it in `presimmed`, where the day finds it instead of simming the game. The match is a library of its own, so the two only share the contract's JSON.
- **`ILeague.PlayOwnGame` and `BookOwnGame`.** Nothing is written when a game starts, so leaving it half way loses nothing and it can't count twice.
- **`Screens.PlayOwn` and `Book`** start it and hand back the result. The league stays open behind the match.
- **`ILeague.WatchOnIce` and `BookWatched`** do the same for any of the day's games with nobody playing. `GameSim.Upto` plays a simcast again up to a second and
  stops there, so the match can take it up (`MatchSetup.start`). Left before the end, nothing changes.

**Pro career, stage 1** (`docs/pro-career-plan.md`): one player, in a league of his own. Its own entry on the main menu, and its own folder of saves (`careers`, beside `leagues`).

- **`core/Careers`**: `Careers` moves him along (camp, nights he sits, experience and levels, what the coach thinks of him, offers when his contract is up), `CoachBook` judges a
  game from what the match's watcher saw, and `SkillWeb` is the web: what's next to what, what a road costs, what can be given back. `SkillWeb.g.cs` is written from
  `docs/pro-career-web.html` by `npm run career:web`. Everything is kept in the league's document, as `League.career`; the engine only looks at it if it's there.
- **`LocalLeague`** has a career's own calls (`Leagues/CareerPage.cs`): `MyCareer`, `CareerGame`, `BookCareerGame`, `CareerOn`, `TakeSkill`, `GiveSkillBack`, `AcceptOffer`. A league with a career in it has no manager.
- **On the ice** (`match/core`): `PlayerSetup.skills` tells the match what he can do and `Sim/Match.Skills.cs` does it; without any, games are what they were to the last digit.
  `Sim/Match.Minds.cs` has the skills that change what the others think (the teams' AI asks it), and `Sim/Match.Calls.cs` those with a button: what he calls travels in his input as
  `ActionKind.Call`, from the list on the D-pad (`View/CallMenu.cs`, `Ui/CallsPanel.cs`); what he's let see is drawn by `IceMarks.cs`. `match-harness skills match/fixtures --games 100` measures what each is worth.
  `Career/Watcher.cs` writes down his shifts, passes, chances and slips, and changes nothing.
- **Unity** (`Runtime/Career`): `CareersScreen` lists careers and makes one, `CareerView` and `CareerPages` are its pages, `SkillWebView` the web to walk about on. `MatchApp.StartCareer`
  gives a person only his own skater, and skips ahead while he's on the bench (`Prefs.Bench`).

**Pro career, stage 2, choices.** Off the ice (`core/Careers`):

- **`Scenes.cs`** picks a scene by how well it fits the day, shows it and does what was answered; **`SceneBook.cs`** and `SceneBook.World.cs` hold all of them. To add one: when it fits and who is in it,
  what is said, and answers that each change something he notices within ten games. At least one answer must cost no nerve. `{mate}` in a text is that person's last name, and `{points:8}` how many of eight games
  he'd have to score in for it to be worth promising (a little more than he does now).
- **`Life.cs`** is what they act on: nerve, nature, regard, promises that are counted game by game, clocks for what's coming, effects that last some games, and what his evenings go to. Kept in `League.career.life`.
- **`Marks.cs`**: what happened to him, in the sockets of the skill web. What a mark does to the skills near it is worked out for each night (`Marks.Worth`), so nothing has to be undone.
- **`core.tests/LifeTests.cs`** has a robot that lives careers and lists scenes nobody sees and answers that change nothing: `ROBOT=100 dotnet test season/core.tests --filter ARobot` for a longer look.
- **Unity**: `Runtime/Career/CareerScenes.cs`, the scene page, what came of it, and the "Off the ice" page.

**Pro career, stage 3, what he's worth and what it costs** (`core/Careers`):

- **`Talks.cs`**: his contract summer, a day at a time: a week with his own team, then either anybody (`open`) or his team with the last word (`restricted`: a qualifying offer, offer
  sheets they can match, arbitration, or staying at home). `Ask` changes one thing in one offer: money, years, a no-trade clause, a bonus, or keeping a friend for a cut of his own pay.
  Each team has a limit and only so much patience. Who speaks for him matters: a friend tells him the limits, a firm pushes harder for 6%, and doing it himself costs nerve.
- **`Body.cs`**: wear in his legs, hands, back and shoulders, and head, from what really happens in his games. From 27 every summer takes some of it off his ratings; the summer scene
  is where he works on it, or has the operation.
- **`SceneBook.Business.cs`**: scenes about an agent, deadline day hour by hour, a trade he can refuse, waivers, the concussion room, the summer and the hearing.
- What he's paid goes in the bank (`CareerBusiness.saved`), and enough of it lets him say no: to a trade, or to an offer.
- A knock on the head can end a career (stage 7).
- **`core.tests/BusinessTests.cs`** has the rules; `ROBOT=6 ROBOT_YEARS=12` with the robot above lives whole careers and prints them season by season, with pay, savings and wear.
- **Unity**: `Runtime/Career/CareerMoney.cs`, the talks page, and the money and body on "Off the ice".

**Pro career, stage 4, his people** (`core/Careers`):

- **`People.cs`**: five men at most who are his, out of everybody he's been good to. Each wants one of eight things (`Wants`), told in two scenes weeks apart, and each could teach him one named skill
  (`CareerLife.lesson`, `taught`): it costs games and no point, and three is the most he'll ever have. The player drafted beside him is compared with him for life.
- **`Votes`** (same file): the room decides about its coach, and about who wears the C. Three days, four talks, and every man listens to one thing: the room, winning, or what he'd get. It goes by his real loyalty, ambition and greed.
- **One phone call**: a scene marked `Big` lets him ring somebody first (`Scenes.Ring`). Every answer is really tried on a copy of the league, and whoever he rang names the best one for what they know about: home for what it'll take out of him,
  the agent for the people who pay him, a friend for the room.
- **Long fuses**: `Cast.Light("f-...")` in an answer, and the scene of the same name goes off years later, with what he did shown above it. Scenes he's been through come round less and less.
- **`SceneBook.People.cs`** and **`SceneBook.Stories.cs`** have the scenes; `core.tests/PeopleTests.cs` plays every answer of every scene there is.
- **Unity**: `Runtime/Career/CareerPeople.cs`, the people page, the vote, and the calls above a scene's answers.

**Pro career, stage 4, on the ice** (`core/Careers/Callings.cs`, and `match/core/Sim/Match.Callings.cs`):

- **Callings**: six of them, each for something he did. What counts toward them is in `CareerLife.facts` (`booed:TEAM`, `beauties`, `goals`, `right`, `straight`), counted after each game;
  `Career.called` has the ones he may answer and `Career.calling` the one he did. A skill of a calling costs a point from something big (`Callings.Big`: a series, the letter, every 250th game).
- **The book on him**: the watcher counts which of five spots each shot goes to (`spot-1` to `spot-5`), a game's shots count 2% less with each game after it, and other teams' goalies are told in their own
  `skills` (`book-1`…: 1 is nothing, up to 2 where they wait, under 1 where they don't expect him). They move sooner and guess better there, and worse where he never goes.
- **Referees**: `referees` in his `skills`, 10 for somebody they have no view of, less for penalties, arguing and going down, more for clean nights.
- **Stars**: skaters of 84 and up have a keystone of their own by their kind (`Callings.Star`), always the same one, in a career's games only. He knows it once he has played them, or with *Film Room*.
- **At his back**: of the friends who'd do anything for him, the one who hits hardest has *Nobody Touches Him* for him.
- **`core.tests/CallingTests.cs`** in both `season` and `match`. **Unity**: `Runtime/Career/CareerCallings.cs`.

**Pro career, stage 5, scenes** (`core/Careers/Moments.cs`):

- **`Moments.Next`** works out from his page (`CareerPage`) and from what he has seen whether there's anything to show him, and never changes the league. What happens once (weight 100 and up) comes when it
  happens; of the small ones there's one in twelve days at most. **`Moments.Walk`** says whether he walks out to tonight's game: his first, a playoffs' first, and the first for another team.
- **`MomentsSeen`** is kept beside the save in `seen.txt`, not in the league: a career from before there were scenes begins with none of what it missed.
- **`LocalLeague.CareerScene`**: both teams as the match would get them, for a scene that's acted out. Nothing about it can go into the league.
- **Unity**: `Runtime/Career/CareerStills.cs` draws the stills (draft day, his stall, the line-up sheet, the paper, a television, a phone, the letter, a bus, the lights) over his page: A goes on, B is enough.
  The ones on the ice are in `match/README.md`. `core.tests/MomentsTests.cs`, `CareerScreenTests`, `StageFilmTests`.

**Pro career, stage 6, the farm** (`core/Careers/Elsewhere.cs`, scenes in `SceneBook.Farm.cs`):

- The big league only knows him as one of his team's farm players. What's kept of the other league is its table and his line in it (`Career.away`),
  and what he did there in other years (`Career.spells`). Its teams (`farm:HAL`) are made when they're needed, out of the real farm players and enough
  others (`extra:` ids) to fill a bench, and never stay in the league.
- **`Elsewhere.Within(league, ...)`** puts him on his farm team, does something, and puts everything back. Whatever is about "his team" (the coach, lines, scenes,
  the page, the match) goes through it, so none of it needs to know. A move asked for in there waits until it's over.
- Down: the last cut of camp (`Careers.AfterCamp`; under 29 of the coach's trust he goes, from 33 he stays, in between it's a coin), or the general manager's office when he
  has sat five of eight. Up: `Elsewhere.Wanted`, after six games there and with that coach's trust, more likely when they're short of men or a scout has noticed him.
- About 72 games, three a week, a quarter less experience from each. Sixteen make the playoffs, four rounds, best of five. Winning them is worth a skill point. Two winters
  of twenty games leave a mark (Bus Legs).
- A scene has a `Place`: "big" (the default), "farm" or "any". The match gets `game.venue: "small"`, and Unity builds `ArenaView`'s small building for it.
- `core.tests/ElsewhereTests.cs`, and `CareerScreenTests.TheFarmHasAPageAndABuildingOfItsOwn`.

**Pro career, stage 6, how it begins** (`core/Careers/Openings.cs`, scenes in `SceneBook.Openings.cs` and `SceneBook.Junior.cs`):

- `Career.way` is how highly he was picked: undrafted (20, one year), late (19, round six, three years) or top (18, three years, a bad team). `Career.opening` is where he comes from.
  They're separate, so there are twelve. The way decides how good he is and what the coach starts with; the place only moves what he's good at.
- `Openings.Seen` is how each of them is watched: a high pick loses trust faster and gains it slower in his first year, a late one is hardly noticed for 15 games, and a name is believed slowly.
- **`Tongue`** is how much an import understands (`Life.Facts["words"]`, of 100). Words he doesn't know yet are holes in what's said to him. A word, once known, stays known, names are
  always heard, and nobody at home talks to him in English. What a scene tells him to do (its terms) never has holes.
- A high pick is asked at the end of camp whether he'd rather go back to **junior**: `Elsewhere` with the kind "junior", where every player is made up, his team isn't good, and nobody can
  call him up. The next autumn he's at camp again.
- `core.tests/OpeningsTests.cs`, and `CareerScreenTests.AHighPickFromAbroadGoesBackToJunior`. The robot in `LifeTests` begins every way.

**Pro career, stage 6, Europe and his country** (`core/Careers/Elsewhere.Abroad.cs`, scenes in `SceneBook.Abroad.cs`):

- **Europe** (`Away.kind` "europe"): 14 made-up teams, two games a week, eight in the play-offs. There's an offer from it every summer his contract is up (`CareerOffer.kind` "abroad"), and
  sometimes on the farm. He belongs to nobody in the big league while he's there (`Player.teamId` is empty, `Business.abroad` has what he's paid), and nobody can sign him until the summer.
  Then anybody can, and he starts with camp. Somebody who grew up with English is the one who hears holes there, and an import isn't.
- **His country** ("juniors" at 18 and 19 in the week before Christmas, "country" every fourth February): eight nations, a group of four, a semifinal, and a final or a game for bronze.
  The juniors are made up; the big one has the league's real players, picked by nationality. `Elsewhere.Asked` says whether they want him. His own team plays without him, his promises
  and clocks wait (`Away.promises`), and where he was before (junior, the farm, Europe) waits in `Away.back`. He comes back tired.
- **The league stops for the big tournament** (`Elsewhere.Stop`), in careers only: every game from day 125 on comes twelve days later. The schedule itself is made as before, since the website makes the same one. Whoever isn't asked, or stays, has twelve days off (the scene `still-days`). The farm and Europe play on.
- `core.tests/AbroadTests.cs`, and `CareerScreenTests.HePlaysForHisCountry`.

**Pro career, stage 7, the long run** (`core/Careers/Ending.cs`, `Becoming.cs`, `OtherLife.cs`, `Succession.cs`, scenes in `SceneBook.Long.cs`):

- **Stopping**: he can say in the winter that it's his last (from 30, `Ending.Tell`), stop in any summer (`Ending.Stop`), be stopped by a doctor, or have a last tryout go wrong. From 34, under an overall of 64,
  nobody offers more than a tryout. Then there's `Career.ended`: what it came to, whether a team hangs his number up (years there, points and Cups), the Hall, and what became of everybody in `CareerLife.known`.
- **Becoming somebody else** (`Becoming`): twice at most, six years apart, from 23, in the summer. The points come back, he moves toward another kind of player, and the first season is spent learning.
- **The other life** (`OtherLife`): when he signs and another team wanted him too, the league as it was that day is kept beside the save (`other-life.gz`, only the biggest such day). When it's over it's played
  out with the other signature on it, about two seconds a season. What he put into the skill web later he gets there too, a year at a time. `CareerEnd.other` keeps what came of it.
- **After it** (`Succession`): both begin in a copy of the league, so the career itself stays. *A team to manage*: a league like any other, in which he's in the books as retired (`you-1`), and whoever loved playing
  with him signs there for less, or for more if he didn't (`Negotiation.InterestIn`). *The next one*: the next opening night with somebody new, or a young one he knew as he is, and one thing left to him: the stick,
  the grudge, or a skill. `League.before` has everybody who had a career there.
- `core.tests/EndingTests.cs` and `SuccessionTests.cs`; `ROBOT=12 ROBOT_YEARS=6 ROBOT_OLDER=11` with the robot in `LifeTests` sends old players to their ends.
- **Unity**: `Runtime/Career/CareerOver.cs`; the last skate and his number going up are in `StageFilm.cs`. The film of it all is the best clip of every year (`ReelShelf` always keeps two of each).

**Pro career, his stall** (`core/Careers/Wants.cs`, scenes in `SceneBook.Tape.cs`):

- **Three things he wants** (`CareerLife.wants`): `Wants.Could` works out what his life has to offer (win it here, never play for them, captain before 25, one more year with somebody), the same all season.
  `Wants.Look` settles them after each day and each step of the summer: one he gets is a skill point and nerve, one he can't have any more costs nerve, and so does taking one down. An offer says which of them
  it would end (`OfferTold.Against`), and `Wants.Judge` settles the rest when he stops.
- **The routine** (`CareerLife.routine`): after a good night there may be something he did before it (`nextStep`) to keep. Each step calms him before every game, and each may go wrong, more often on the road;
  the longer the routine, the more that costs. It ends the run of *Creature of Habit* as well.
- `core.tests/WantsTests.cs`. **Unity**: `Runtime/Career/CareerTape.cs`.

**Pro career, his fights** (`core/Careers/Scraps.cs`, scenes in `SceneBook.Scraps.cs`): who he fought, how it went and whether it's settled. The room, the
coach and the equipment man have a word the next day, his hands and head wear, and when the two teams meet again the other man may come over. The coach likes
one when they're behind, minds one with a lead in the third, and minds an instigator most. `core.tests/ScrapTests.cs`.

**Working in an open editor.** The project has Unity's Pipeline package, so the `unity` command can recompile, run the tests, press
play, take pictures and build in the editor that's open (`unity command`). It isn't in the finished game.
