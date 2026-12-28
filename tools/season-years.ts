/**
 * Whole years of a league played out step by step, for comparing the two engines: season/core/ReferenceYears.cs is its twin
 * and has to do the same things in the same order. A league is described by a line of words:
 *
 *   <seed> <seasons> [draft|re-sign|season] [fantasy] [managed] [review] [sliders] [clock]
 *
 * With `managed`, three teams have managers who do a bit of everything, mostly at random: what they try is often refused, and
 * the refusals are compared too. What they'd be told about each step, and what the league calls the stage it's at, are the
 * server's (advance.ts, routers/leagues.ts).
 */
import {
  acceptCounter, advanceDays, aiAsk, askFromTeam, askingContract, assignScout, assignScoutTargets, assignToFarm, availableProspects, callUp, canExtend, claimOnWaivers,
  clearScoutPlan, createLeague, decideOfferSheet, demoteToProspects, describeAsset, deriveSeed, draftTick, fantasyAvailable, fantasyOnClock, fantasyPick, farmRoster,
  freeAgents, hireScout, hireSkillsCoach, hireStaff, holdLottery, makePick, minorLeagueOf, negotiateFreeAgent, nhlRoster, offerExtension, offersAreDeferred, offseasonStep,
  onTheClock, pauseDraftClock, placeBid, presimGame, priceByTerm, priorities, promoteProspect, proposeTrade, releasePlayer, releaseScout, releaseSkillsCoach, respondToTrade,
  reviewTrade, Rng, setCoachPlan, setScoutPlan, setTradeBlock, signProspectToFarm, skillsFor, submitResignOffer, teamInterest, teamPicks, tenderOfferSheet, termProfile, upcomingGames,
  walkAwayFromAward, withdrawBid, withdrawClaim, withdrawOfferSheet, withdrawResignOffer, withdrawTrade,
  type ContractOffer, type League, type Player, type Region, type ScheduledGame, type SkillsCoach, type StartPoint, type Team, type TradeAsset, playerValue,
} from '../packages/sim-core/src/index';
import { advanceNotices, snapshotForNotices } from '../packages/server/src/advance';
import { potentialView } from '../packages/server/src/routers/data';
import { stageLabel } from '../packages/server/src/routers/leagues';
import { publicPlayer } from '../packages/server/src/views';
import { hashString } from '../packages/sim-core/src/rng';
import { canonical, type Shape } from './season-types';

const as = (name: string): Shape => ({ kind: 'object', name });
const list = (xs: unknown[], name: string) => JSON.stringify(xs.map((x) => canonical(x, as(name))));
const REGIONS = ['auto', 'west', 'ontario', 'usa', 'sweden', 'russia', 'atlantis'];
const NEEDS = ['C', 'W', 'D', 'G', 'young', 'prospects', 'picks', 'veteran', 'cap-space', 'luck'];

function manage(L: League, T: Team, rng: Rng, now: number, log: string[]): void {
  const act = (what: string, f: () => string | void) => {
    let said: string;
    try {
      said = f() ?? 'done';
    } catch (e) {
      said = (e as Error).message;
    }
    log.push(`${T.id} ${what}: ${said}`);
  };
  /** Try something now and then, with one of a list (if there are any). */
  const maybe = <X>(chance: number, what: string, from: X[], f: (x: X) => string | void) => {
    if (!rng.chance(chance) || !from.length) return;
    const x = rng.pick(from);
    act(what, () => f(x));
  };
  const os = L.offseason;
  const players = (ids: string[]) => ids.map((id) => L.players[id]).filter(Boolean);
  const offerNear = (ask: ContractOffer): ContractOffer => {
    const salary = Math.round((ask.salary * (0.75 + rng.next() * 0.35)) / 25_000) * 25_000;
    const years = ask.years + rng.int(-1, 1);
    return rng.chance(0.2) ? { salary, years, twoWay: true } : { salary, years };
  };

  // Drafts
  const fantasy = fantasyOnClock(L);
  if (L.fantasy && fantasy) {
    maybe(0.1, 'fantasy list', [0], () => {
      const pool = fantasyAvailable(L);
      (L.fantasy!.lists ??= {})[T.id] = Array.from({ length: 5 }, () => rng.pick(pool).id);
      L.fantasy!.auto[T.id] = rng.chance(0.4);
    });
    if (fantasy.teamId === T.id) maybe(0.9, 'fantasy pick', fantasyAvailable(L), (p) => fantasyPick(L, T.id, p.id));
  }
  if (os?.stage === 'draft') {
    maybe(0.1, 'draft list', [0], () => {
      (os.draftLists ??= {})[T.id] = Array.from({ length: 10 }, () => rng.pick(os.draft.classIds));
    });
    if (onTheClock(L)) maybe(onTheClock(L)!.teamId === T.id ? 0.9 : 0.01, 'draft', availableProspects(L).slice(0, 40), (p) => makePick(L, T.id, p.id));
    if (os.draft.clock) maybe(os.draft.clock.paused ? 0.3 : 0.01, 'pause', [true, false], (on) => pauseDraftClock(L, now, on));
  }
  if (os?.stage === 'fantasy-draft') return; // (nobody has a roster yet)
  const some = T.roster.length > 0; // (it can all be traded away)

  // Trades
  for (const t of (L.trades ?? []).filter((x) => x.status === 'pending' || x.status === 'awaiting-approval')) {
    if (!rng.chance(0.25)) continue;
    act(t.id, () => {
      if (t.status === 'awaiting-approval') reviewTrade(L, t.id, rng.chance(0.7));
      else if (t.toTeam === T.id || rng.chance(0.1)) respondToTrade(L, t.id, T.id, rng.chance(0.6));
      else withdrawTrade(L, t.id, T.id);
      return `${t.status} ${t.note ?? ''}`;
    });
  }
  maybe(0.12, 'trade', Object.values(L.teams).filter((t) => t.id !== T.id), (other) => {
    const assetsOf = (team: Team) => {
      const assets: TradeAsset[] = [];
      for (let n = rng.int(1, 2); n > 0; n--) {
        const kind = rng.next();
        if (kind < 0.55 && team.roster.length) {
          const id = rng.pick(team.roster);
          assets.push(rng.chance(0.15) ? { kind: 'player', id, retain: rng.pick([0.25, 0.5, 0.6]) } : { kind: 'player', id });
        } else if (kind < 0.75 && team.prospects?.length) assets.push({ kind: 'player', id: rng.pick(team.prospects) });
        else {
          const picks = teamPicks(L, team.id);
          if (picks.length) assets.push({ kind: 'pick', key: rng.pick(picks) });
        }
      }
      return assets;
    };
    const give = assetsOf(T);
    const get = assetsOf(other);
    const t = proposeTrade(L, T.id, other.id, give, get);
    let said = `${t.status} ${t.note ?? ''}`;
    if (t.status === 'rejected') {
      const ask = aiAsk(L, other.id, T.id, give, get);
      if (ask) said += ` They ask for ${ask.map((a) => describeAsset(L, a)).join(' and ')}.`;
      if (ask && rng.chance(0.6)) said += ` ${proposeTrade(L, T.id, other.id, [...give, ...ask], get).status}`;
    }
    return said;
  });
  maybe(0.04, 'block', some && teamPicks(L, T.id).length ? [0] : [], () =>
    setTradeBlock(L, T, {
      players: [rng.pick(T.roster), rng.pick(T.roster), rng.pick(Object.keys(L.players))],
      picks: [rng.pick(teamPicks(L, T.id))],
      needs: [rng.pick(NEEDS), rng.pick(NEEDS)] as never,
      note: 'Make me an offer. '.repeat(rng.int(1, 15)),
    }));

  // Staff, coaches, scouts
  maybe(0.02, 'hire staff', L.staffPool ?? [], (s) => String(hireStaff(L, T, s.id).settlement));
  maybe(0.03, 'hire coach', [...(L.skillsCoachPool ?? []), ...(L.goalieCoachPool ?? [])], (c) => hireSkillsCoach(L, T, c.id).name);
  const coaches: SkillsCoach[] = [...(T.skillsCoaches ?? []), ...(T.goalieCoach ? [T.goalieCoach] : [])];
  maybe(0.02, 'release coach', coaches, (c) => String(releaseSkillsCoach(L, T, c.id).settlement));
  maybe(0.05, 'coach plan', some ? coaches : [], (c) =>
    setCoachPlan(T, c.id, {
      auto: rng.chance(0.3),
      assignments: Array.from({ length: rng.int(1, 5) }, () => {
        const p = L.players[rng.pick(T.roster)];
        return { playerId: p.id, skill: rng.chance(0.4) ? ('auto' as const) : rng.pick(skillsFor(p)) };
      }),
    }, L));
  maybe(0.03, 'hire scout', L.scoutPool ?? [], (s) => hireScout(L, T, s.id).name);
  maybe(0.02, 'release scout', T.scouts ?? [], (s) => String(releaseScout(L, T, s.id).settlement));
  maybe(0.08, 'scout', T.scouts ?? [], (s) => {
    const targets = () => {
      const cls = players(L.draftClass?.ids ?? []);
      if (!cls.length) return { league: 'nowhere', ids: [] as string[] };
      const { league } = minorLeagueOf(L, rng.pick(cls));
      const there = cls.filter((p) => minorLeagueOf(L, p).league === league).map((p) => p.id);
      return { league, ids: Array.from({ length: rng.int(1, 4) }, () => rng.pick(there)) };
    };
    switch (rng.int(0, 3)) {
      case 0:
        return assignScout(T, s.id, rng.pick(REGIONS.slice(0, 6)) as Region);
      case 1: {
        const t = targets();
        return assignScoutTargets(L, T, s.id, t.league, t.ids);
      }
      case 2:
        return setScoutPlan(L, T, s.id, Array.from({ length: rng.int(1, 4) }, () => (rng.chance(0.3) ? { weeks: rng.int(1, 6), assignment: 'players' as const, targets: targets() } : { weeks: rng.int(1, 9), assignment: rng.pick(REGIONS) as Region })));
      default:
        return clearScoutPlan(T, s.id);
    }
  });

  // Contracts
  maybe(0.1, 'extend', players(T.roster).filter((p) => canExtend(L, p) && !p.extension), (p) => {
    const offer = offerNear(askFromTeam(L, p, T));
    if (offersAreDeferred(L)) return submitResignOffer(L, T, p, offer).message;
    const r = offerExtension(L, T, p, offer);
    return r.result === 'counter' && rng.chance(0.5) ? `${r.message} ${offerExtension(L, T, p, r.counter).message}` : r.message;
  });
  for (const id of Object.keys(os?.responses ?? {})) if (os!.responses![id].teamId === T.id && rng.chance(0.2)) act(`counter ${id}`, () => acceptCounter(L, T, L.players[id]));
  if (os?.stage === 're-sign') {
    const ours = Object.keys(os.expiring).filter((id) => L.players[id]?.teamId === T.id);
    maybe(0.5, 'let go', ours, (id) => void (os.resign[id] = false));
    maybe(0.5, 'qualify', ours, (id) => void ((os.qualified ??= {})[id] = rng.chance(0.8)));
    maybe(0.1, 'take back', ours, (id) => withdrawResignOffer(L, T, id));
  }
  if (os?.stage === 'free-agency') {
    for (let i = 0; i < 2; i++) maybe(0.8, 'bid', freeAgents(L), (p) => placeBid(L, T, p, offerNear(os.freeAgentAsks[p.id])));
    maybe(0.1, 'drop bid', freeAgents(L), (p) => withdrawBid(L, T, p.id));
    const cases = Object.keys(os.rfa ?? {});
    maybe(0.5, 'offer sheet', cases, (id) => {
      const c = os.rfa![id];
      tenderOfferSheet(L, T, L.players[id], { salary: Math.round((c.qualifyingOffer.salary * (0.95 + rng.next() * 2)) / 25_000) * 25_000, years: rng.int(1, 8) });
    });
    maybe(0.05, 'drop sheet', cases, (id) => withdrawOfferSheet(L, T, id));
    for (const id of cases) if (os.rfa![id].sheet && os.rfa![id].teamId === T.id && rng.chance(0.6)) act(`decide on ${id}`, () => decideOfferSheet(L, T, id, rng.chance(0.5)));
  }
  if (os?.stage === 'training-camp') for (const id of Object.keys(os.rfa ?? {})) if (os.rfa![id].teamId === T.id && rng.chance(0.4)) act(`walk away from ${id}`, () => walkAwayFromAward(L, T, id));
  if (!L.fantasy || L.fantasy.done) {
    maybe(0.06, 'sign', freeAgents(L), (p) => negotiateFreeAgent(L, T, p, offerNear(askingContract(L, p)), askingContract(L, p)).message);
    const nhl = nhlRoster(L, T);
    if (nhl.length > 21) maybe(0.06, 'to the farm', nhl, (p) => assignToFarm(L, T, p));
    maybe(0.05, 'call up', farmRoster(L, T), (p) => callUp(L, T, p));
    maybe(0.2, 'claim', L.waivers ?? [], (w) => claimOnWaivers(L, T, w.playerId));
    maybe(0.05, 'drop claim', L.waivers ?? [], (w) => withdrawClaim(L, T, w.playerId));
    maybe(0.01, 'release', players([...T.roster, ...(T.prospects ?? [])]), (p) => releasePlayer(L, T, p));
    maybe(os ? 0.1 : 0.02, 'promote', players(T.prospects ?? []), (p) => (rng.chance(0.5) ? promoteProspect(L, T, p) : signProspectToFarm(L, T, p)));
    maybe(0.02, 'send back', players(T.roster), (p) => demoteToProspects(L, T, p));
  }
  if (rng.chance(0.02)) T.autoLines = rng.chance(0.6);

  // Watching a game ahead of time, and asking about a player
  maybe(0.05, 'watch', upcomingGames(L), (g) => {
    const { result, events } = presimGame(L, g.id);
    return `${result.homeScore}-${result.awayScore} in ${events.length} events`;
  });
  maybe(0.05, 'ask about', Object.values(L.players), (p: Player) => {
    const i = teamInterest(L, p, T);
    const t = termProfile(L, p);
    return [priorities(p).join('/'), i.score, i.label, i.utility, ...i.factors.map((f) => `${f.label} ${f.effect}`), t.moneyWeight, t.shortPenalty, t.longEffect, t.label, ...priceByTerm(L, p, T).map((x) => x.salary)].join(', ');
  });
}

export function* yearSteps(spec: string): Generator<[string, string]> {
  const words = spec.split(' ');
  const has = (w: string) => words.includes(w);
  const start = (['draft', 're-sign', 'season'] as StartPoint[]).find(has);
  const L = createLeague({ seed: Number(words[0]), name: 'Reference years', start, fantasy: has('fantasy'), humans: has('managed') ? { HAL: 'user-1', QUE: 'user-2', VIC: 'user-3' } : undefined });
  if (has('sliders')) L.settings.sim = { injuryRate: 1.7, scoring: 0.9, trades: 2.5, retirement: 1.5, development: 1.3, penalties: 1.2, pace: 1.1, hitting: 1.4, blocking: 0.8, powerPlay: 1.2, faceoffs: 2, fatigue: 1.3, chemistry: 1.5, surprises: 2.2, draftDepth: 1.9, scoutErrors: 0.6, tradeCalls: 1.5, tradePrice: 1.15, asking: 1.1, capGrowth: 2.4, waiverClaims: 1.6 };
  if (has('review')) L.settings.tradeReview = 'commissioner';
  const whole = () => JSON.stringify(canonical(L));
  yield ['new', whole()];
  const until = L.season + Number(words[1]) + (L.phase === 'offseason' ? 1 : 0);
  let now = 1_780_000_000_000;
  for (let step = 0; L.season < until; step++) {
    const name = `${L.season} ${L.offseason?.stage ?? L.phase} ${step}`;
    const log: string[] = [];
    now += 45_000;
    if (has('managed')) {
      const rng = new Rng(deriveSeed(L.seed, `managers:${step}`));
      for (const t of Object.values(L.teams)) if (t.controller.kind === 'human') manage(L, t, rng, now, log);
    }
    let games = '[]';
    const before = snapshotForNotices(L);
    let played: ScheduledGame[] = [];
    const phases: string[] = [];
    const summer = L.phase === 'offseason';
    const d = L.offseason?.stage === 'draft' ? L.offseason.draft : undefined;
    if (!summer) {
      const r = advanceDays(L, 1);
      games = list(r.games, 'ScheduledGame');
      played = r.games;
      phases.push(...r.phaseChanges);
      // (Left out from here on, as the site leaves them out of a league's document.)
      for (const g of r.games) (g.result as { box: unknown }).box = null;
    } else if (has('clock') && d?.lotteryHeld === false) holdLottery(L, { live: true, now });
    else if (has('clock') && d?.clock) log.push(`${draftTick(L, now)} picks on the clock`);
    else {
      const r = offseasonStep(L, { force: !has('managed') || L.season % 2 === 0, now });
      log.push(`${r.from} to ${r.to}: ${r.note}`);
      phases.push(r.to);
    }
    const told = advanceNotices(L, before, { fromDay: 0, toDay: 0, games: played, phaseChanges: phases as never });
    for (const n of told.team) log.push(`${n.teamId} is told (${n.kind}, ${n.link}${(n.players ?? []).map((p) => `, ${p.id} ${p.name}`).join('')}): ${n.text}`);
    log.push(...told.all.map((x) => `All are told: ${x}`), stageLabel(L, now));
    yield [name, `[${JSON.stringify(log)},${games},${list(L.transactions.slice(-60), 'Transaction')},${list((L.news ?? []).slice(-30), 'NewsItem')},${list((L.trades ?? []).slice(-8), 'TradeProposal')}]`];
    // (During the draft there's a step for each pick: a look at everything now and then will do.)
    if (step % 25 === 0 || (summer && !d && L.offseason?.stage !== 'fantasy-draft')) yield [`${name} league`, whole()];
  }
  yield ['end', whole()];
  // Everyone as the pages show him, to one team.
  const viewer = L.teams.HAL;
  const shown = Object.values(L.players).map((p) => {
    const x = publicPlayer(L, p);
    const look = potentialView(L, viewer.id, p);
    const worth = Math.round(Math.min(1, Math.sqrt(Math.max(0, playerValue(L, viewer, p))) / 30) * 100);
    return [x.id, x.age, x.height, x.weight, x.overall, x.ovrChange ?? '-', look.grade, look.projection, worth, x.coachabilityLabel, ...x.traits.map((t) => `${t.tierName} ${t.label}`)].join(' ');
  });
  yield ['shown', shown.join('\n')];
}

export const yearHashes = (spec: string): string => [...yearSteps(spec)].map(([name, text]) => `${name}\t${hashString(text)}\n`).join('');

// `tsx tools/season-years.ts <file> <spec>`: the hashes, written to a file (season-check.ts runs these beside each other).
// With a step's name at the end, its text instead.
if (process.argv[1]?.endsWith('season-years.ts')) {
  const { closeSync, openSync, writeSync } = await import('node:fs');
  const [file, spec, wanted] = process.argv.slice(2);
  const out = openSync(file, 'w');
  for (const [name, text] of yearSteps(spec)) {
    if (!wanted) writeSync(out, `${name}\t${hashString(text)}\n`);
    else if (name === wanted) {
      writeSync(out, text);
      break;
    }
  }
  closeSync(out);
}
