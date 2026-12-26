# Trades, free agents, waivers, re-signing

Web: `pages/{Trades,FreeAgents,Waivers,Resign}.tsx`, `components/{TradeSearch,OfferForm,RfaPanels,PlayerFilters}.tsx`.
Unity: `Runtime/Gm/{TradesScreen,FreeAgentsScreen,OfferPanel,ManSheet,Moves,Filters}.cs`. Presses are counted from the screen and view the action is on.

## Trades

Web, top to bottom: title and deadline; three tabs; offers for you, your open proposals (over every tab); the tab; recent trades. The standings with every team's goal are down
the right. Unity has the same, with the standings as a fourth view.

| Shown | Web | Unity before | Unity now |
|---|---|---|---|
| Offers for you: team, days left, pitch, both sides | cards over every tab | a view of its own | rows over every view |
| Trade with: rank, record, points, goal; needs, block, note | a list, and a line under the deal | team's head | one line over the deal |
| Deal: each man's overall, age, ceiling, pay, value; totals in salary and value | two halves | narrow middle column | two halves over the lists |
| Their interest and why; cap change; kept salary | under the halves | bottom of the middle column | under the halves, plus cap, strength and healthy men before and after |
| Lists: type, overall, ceiling, value, pay, years, status after, block | two tables each side with filters | no type, status, block or filters | all of it, with the web's nine filters |
| Search: 24 filters, stat and rating ranges; stats of the season chosen | a form over the results | 5 filters | all of them; every match rather than the first 100 |
| Your block; everyone else's; what each team wants | tab | a popup and three names a team | the web's tab: your needs, note and list, a table of everybody on a block, a table of wants |

| Action | Where on the web, and presses | Before | Now |
|---|---|---|---|
| Accept or decline an offer | on it, 1 | popup, 2 | in the row, 1 |
| Counter | on it, 1 | popup, 2 | the row, or its button, 1 |
| Withdraw a proposal | on it, 1 | popup, 2 | in the row, 1 |
| Put in, take out | row or ×, 1 | 1 | row, or Take out, 1 |
| Keep part of his salary | list, 2 | 1 to 5 (one step a press) | popup, 2 |
| What would they want, and add it | 2 | 2 | 2, in the page |
| Make the trade | 1 | popup, 2 | 1 |
| Choose the team | list, 2 | 2 | 2 |
| Put on or take off the block | in the row, 1 | popup, 3 | in the row, 1 |
| Say what's needed | 1 | popup, 3 | 1 |
| Trade for somebody found, or on a block | in the row, 1 | row, 1 (block: none) | in the row, 1 |
| His page | his name, 1 | none | his name, or the row, 1 |

## Free agents

| Shown | Web | Unity before | Unity now |
|---|---|---|---|
| Cap room, payroll, contracts, healthy men, offers out | a card | no payroll | beside the title |
| Your offers: what, when he decides | a card | on the sheet | the first rows, with a Yours column |
| Market: 19 columns | one table | 14, in a narrow table | all of the web's in Overview (the last of these notes says what drops out first) |
| Pending free agents: team, status, asks, outlook, two filters | a table over the market | mixed with the market | a list of its own, one press from the market |
| Filters | 12 | 8, in a popup | all 12, in a line |
| Offer: agent's read, estimate by length, kind, offers left, cap, interest and reasons, priorities | under the row | sheet; no read, limits or room | under the row, all of it |
| Signings, and who turned down everything | a card beside | behind a filter | the Signed view |
| Offer sheets: qualifying offer, interest, cost in picks | a list with buttons | sheet | Restricted: table, cost over it and in the form |
| Your restricted men: sheet signed, what you'd get, award | re-sign page | sheet | Restricted: in the row, and spelled out under the table |

| Action | Web | Before | Now |
|---|---|---|---|
| Offer at his price | 2 | 2 | 2 |
| Use an estimate for another length | 1 | none | 1 |
| Take his counter | 1 | 1 | 1 |
| Withdraw an offer or a sheet | 1 | 2 | 1 |
| Match, or take the picks | 1 | 2 | 1 |
| Walk away from an award (asks first) | 2 | 3 | 2 |
| His page | 1 | 2 | 1 |

## Waivers

| | Web | Before | Now |
|---|---|---|---|
| Player, traits, team, position, age, overall, ceiling, cap hit, years, kind, placed | table | no traits | all, plus stats |
| Your place in line; "you'd have to send someone down" | text over it, in the row | sheet | over the table, in the row |
| Recent moves; the whole order and who's exempt (Unity only) | list; none | under it; sheet | under the table, side by side |
| Claim, withdraw the claim | in the row, 1 | 2 | in the row, 1 (greyed, with the reason, if it can't be) |

## Your own (web: Expiring contracts)

| | Web | Before | Now |
|---|---|---|---|
| Next season's cap: committed, with deals, left | card on top | under the table | line on top |
| Interest, stats, asks, qualifying offer and how he'd answer, where it stands | in his row | partly on the sheet | in his row |
| What he said | in his row | sheet | under the table, and in the form |
| Offer or revise | 2 | 2 | 2 |
| Take his counter | in the row, 1 | 2 | in the row, 1 |
| Withdraw, qualify, let go, undo | in the row, 1 | 2 | in the row, 1 |
| Qualify them all | 1 | 2 | 1 |

## Different on purpose

- **The standings are a view, not a column beside the trade.** Both lists get half the page each, and the same table holds what every team wants and who's on its block.
- **A team is always chosen in Build a trade** (the first by name), so the page is never empty. Each team's deal is remembered, as on the web.
- **Offers start as one-way deals.** The web starts asks under $1M as two-way, which established men want more for: then his price wouldn't be enough.
- **Pending and available are one press apart** rather than one above the other: both run to hundreds.
- **Number filters are two dials** (at least, at most), as a gamepad can't type.
- **A row in the deal lists puts him in the deal**, as on the web, so there it's his name that opens his page: X on a gamepad.
- **No trade approval by a commissioner**: a league played alone has none.
- When there isn't room, a free agent's length wanted (it's in the form), nationality, then career games drop out first. "Size and traits" has the rest.
