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
