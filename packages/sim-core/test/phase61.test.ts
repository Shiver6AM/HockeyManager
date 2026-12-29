import { describe, expect, it } from 'vitest';
import {
  advanceToDeadline,
  advanceToEndOfSeason,
  BURY_EXEMPT,
  capChange,
  capFor,
  capHitIn,
  capRoom,
  capSeason,
  executeTrade,
  generateLeague,
  offseasonStep,
  payroll,
  qualifyingOffer,
  RESIGN_DAYS,
  submitResignOffer,
  type League,
  type TradeAsset,
} from '../src/index';

/** One sum for the cap: from the day the summer starts it's next season's, and it's the same number at every stage. */
describe('cap room', () => {
  const teams = (L: League) => Object.values(L.teams);
  const rooms = (L: League, season?: number) => teams(L).map((t) => capRoom(L, t, season));
  const summer = () => {
    const L = generateLeague({ seed: 31 });
    advanceToDeadline(L);
    return L;
  };

  it('only moves when somebody signs or leaves, from the winter to opening night', () => {
    const L = summer();
    const first = L.season;
    const forecast = capFor(L, first + 1);
    advanceToEndOfSeason(L);
    const winter = rooms(L, first + 1);
    offseasonStep(L, { force: true }); // the draft
    expect(capSeason(L)).toBe(first + 1);
    // Only those who retired come off what was forecast.
    rooms(L).forEach((r, i) => expect(r).toBeGreaterThanOrEqual(winter[i]));
    expect(rooms(L).filter((r, i) => r === winter[i]).length).toBeGreaterThan(8);
    while (L.offseason!.stage !== 're-sign' || L.offseason!.resignDay !== RESIGN_DAYS) offseasonStep(L, { force: true });
    // Free agency opens: only those kept that day go on. The deals that ended were off already.
    const os = L.offseason!;
    const hit = () => new Map(teams(L).flatMap((t) => t.roster.map((id) => [id, capHitIn(L, L.players[id])] as const)));
    // (The last answers are given as the week ends.)
    const [before, was] = [rooms(L), hit()];
    offseasonStep(L, { force: true });
    expect(os.stage).toBe('free-agency');
    const now = hit();
    const undecided = (id: string) => !!os.expiring[id] && was.get(id) === 0;
    for (const [id, h] of now) if (!undecided(id)) expect(h).toBe(was.get(id));
    for (const [id, h] of was) if (!now.has(id)) expect(h).toBe(0);
    teams(L).forEach((t, i) => expect(before[i] - capRoom(L, t)).toBe(t.roster.filter(undecided).reduce((s, id) => s + now.get(id)!, 0)));
    while (L.phase === 'offseason') offseasonStep(L, { force: true });
    // The cap the summer went by is the one the season has.
    expect(L.settings.salaryCap).toBe(forecast);
    expect(capFor(L)).toBe(forecast);
  }, 60_000);

  it('counts deals agreed and qualifying offers the moment they are made, and refuses what is over it', () => {
    const L = summer();
    advanceToEndOfSeason(L);
    offseasonStep(L, { force: true });
    const os = L.offseason!;
    const t = teams(L).find((x) => x.roster.some((id) => os.expiring[id] && L.players[id].contract!.expiresAs === 'RFA' && !L.players[id].farm))!;
    t.controller = { kind: 'human', userId: 'me' } as never;
    const id = t.roster.find((x) => os.expiring[x] && L.players[x].contract!.expiresAs === 'RFA' && !L.players[x].farm)!;
    const p = L.players[id];
    const room = capRoom(L, t);
    (os.qualified ??= {})[id] = true;
    const must = qualifyingOffer(p, L).salary;
    expect(capRoom(L, t)).toBe(room - must);
    // His new deal takes the place of it.
    p.extension = { salary: 3_000_000, years: 2 };
    expect(capRoom(L, t)).toBe(room - 3_000_000);
    expect(capRoom(L, t, L.season + 2)).toBe(capFor(L, L.season + 2) - payroll(L, t, L.season + 2));
    delete p.extension;
    // What has been bought out counts against the room to keep him too.
    (t.deadCap ??= []).push({ playerName: 'Gone', amount: room - must, fromSeason: L.season + 1, untilSeason: L.season + 1 });
    expect(capRoom(L, t)).toBe(0);
    expect(() => submitResignOffer(L, t, p, { salary: must + 25_000, years: 2 })).toThrow(/cap/);
    expect(() => submitResignOffer(L, t, p, { salary: must, years: 1 })).not.toThrow();
  }, 60_000);

  it('after a trade is what was said before it, on the farm and with salary retained too', () => {
    const L = generateLeague({ seed: 32 });
    const [a, b] = teams(L);
    const pick = (t: typeof a, farm: boolean) => t.roster.map((id) => L.players[id]).find((p) => !!p.farm === farm && p.contract!.yearsLeft > 1)!;
    const [x, y] = [pick(a, false), pick(b, false)];
    y.farm = true;
    y.contract!.salary = 4_000_000;
    const give: TradeAsset[] = [{ kind: 'player', id: x.id, retain: 0.5 }];
    const get: TradeAsset[] = [{ kind: 'player', id: y.id, retain: 0.25 }];
    expect(capChange(L, get, [])).toBe(3_000_000 - BURY_EXEMPT);
    for (const season of [L.season, L.season + 1]) {
      const M = structuredClone(L);
      const [ra, rb] = [a, b].map((t) => capRoom(M, M.teams[t.id], season));
      const [ca, cb] = [capChange(M, get, give, season), capChange(M, give, get, season)];
      executeTrade(M, a.id, b.id, give, get);
      expect(M.players[y.id].farm).toBe(true);
      expect(capRoom(M, M.teams[a.id], season)).toBe(ra - ca);
      expect(capRoom(M, M.teams[b.id], season)).toBe(rb - cb);
    }
  });
});
