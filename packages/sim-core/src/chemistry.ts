/**
 * Line chemistry and slot fit.
 *
 * Two things make a line more than the sum of its ratings:
 * - **Complementary styles.** A forward line wants a playmaker, a finisher and
 *   someone who goes to the net or wins pucks back; three snipers step on each
 *   other's toes. A defense pair wants a puck mover and a stay-at-home partner.
 * - **Familiarity.** Linemates who keep playing together read each other
 *   better. It builds over roughly 15 games, and they never lose it: every two
 *   players keep the games they've been linemates or partners for as long as
 *   they play, whoever else was with them and whichever team it was for.
 *
 * Slot fit is the same idea on special teams: how well a player suits his
 * spot compared with his own other skills (a sniper on the flank, not in front
 * of the net), so the same five players do better in the right spots.
 *
 * Every effect is a rating adjustment for the players on the ice, centred so
 * that a typical line is neutral and league scoring stays calibrated.
 */
import { roleSkill, roleSkills, type Role, type Slot } from './systems';
import type { League, Player, PlayerId, Team } from './types';

export const CHEMISTRY = {
  /** Rating points per point of style complementarity above a typical line. */
  styleK: 0.25,
  /** Typical complementarity (sum of best specialist edges), measured on generated rosters. */
  styleCenterF: 19.8,
  styleCenterD: 12.3,
  /** Rating points for a fully familiar line vs a typical one, and for a brand new one. */
  famMax: 1.2,
  famNew: -1.2,
  /** Games together to become fully familiar, and the typical familiarity (neutral). */
  famGames: 15,
  famCenter: 0.6,
  /** Cap on the total chemistry adjustment, in rating points. */
  cap: 3.5,
  /** Rating points per point of slot edge (player's skill at the slot minus his own average). */
  slotK: 0.75,
  slotCap: 6,
  /** Typical edge of a well-placed player, by situation (so good placement is neutral). */
  slotCenter: { pp: 6.4, pk: 4.5, ev: 6.1 },
  /**
   * Typical spread (sd) of a player's skills across a situation's roles. A
   * player's baseline edge scales with his own spread, so specialists gain in
   * their spots and lose outside them, while all-rounders are fine anywhere.
   */
  slotSdRef: { pp: 5.17, pk: 4.83, ev: 5.52 },
};

export const F_JOBS: Role[][] = [['halfWall'], ['oneTimer', 'bumper'], ['netFront', 'forecheck']];
export const D_JOBS: Role[][] = [['point', 'transition'], ['pkDefense']];
export const F_STYLE: Role[] = ['netFront', 'bumper', 'halfWall', 'oneTimer', 'forecheck', 'transition'];
export const D_STYLE: Role[] = ['point', 'transition', 'pkDefense'];

/** A player's skill at a role minus his own average over a set of roles (his relative strength). */
export function roleEdge(p: Player, role: Role, over: Role[]): number {
  let m = 0;
  for (const r of over) m += roleSkill(p, r);
  return roleSkill(p, role) - m / over.length;
}

/**
 * How well a unit's styles complement each other: for each job, the best edge
 * any member has at it. Higher is better; three identical players score low.
 */
export function styleComplement(players: Player[], defense: boolean): number {
  const jobs = defense ? D_JOBS : F_JOBS;
  const over = defense ? D_STYLE : F_STYLE;
  let total = 0;
  for (const job of jobs) {
    let best = -Infinity;
    for (const p of players) for (const r of job) best = Math.max(best, roleEdge(p, r, over));
    total += best;
  }
  return total;
}

export const unitKey = (ids: PlayerId[]) => [...ids].sort().join('|');

/** Every two of them. */
export function pairsOf(ids: PlayerId[]): [PlayerId, PlayerId][] {
  const out: [PlayerId, PlayerId][] = [];
  for (let i = 0; i < ids.length; i++) for (let j = i + 1; j < ids.length; j++) out.push([ids[i], ids[j]]);
  return out;
}

/** Games two players have been linemates or partners, in their whole careers. (Each team keeps the games played for it.) */
export function gamesTogether(league: League, a: PlayerId, b: PlayerId): number {
  const key = unitKey([a, b]);
  let games = 0;
  for (const id in league.teams) games += league.teams[id].chemistry?.[key] ?? 0;
  return games;
}

/** The same for every two of these players who have any, by unitKey. */
export function pairGames(league: League, ids: Iterable<PlayerId>): Record<string, number> {
  const of = new Set(ids);
  const out: Record<string, number> = {};
  for (const t of Object.values(league.teams))
    for (const [key, games] of Object.entries(t.chemistry ?? {}))
      for (const [a, b] of pairsOf(key.split('|'))) if (of.has(a) && of.has(b)) out[unitKey([a, b])] = (out[unitKey([a, b])] ?? 0) + games;
  return out;
}

/** Familiarity 0 (never together) … 1 (fully familiar): how well every two of them know each other, on average. */
export function familiarity(league: League, ids: PlayerId[]): number {
  const pairs = pairsOf(ids);
  let sum = 0;
  for (const [a, b] of pairs) sum += Math.min(1, gamesTogether(league, a, b) / CHEMISTRY.famGames);
  return pairs.length ? sum / pairs.length : 0;
}

export interface Chemistry {
  /** Total rating adjustment for the unit. */
  total: number;
  style: number;
  familiarity: number;
  /** 0–1 familiarity, for display. */
  fam: number;
}

/** Chemistry of a forward line or defense pair. */
export function unitChemistry(league: League, players: Player[], defense: boolean): Chemistry {
  const C = CHEMISTRY;
  const center = defense ? C.styleCenterD : C.styleCenterF;
  const style = C.styleK * (styleComplement(players, defense) - center);
  const fam = familiarity(league, players.map((p) => p.id));
  // Linear from famNew (0 games) to famMax (fully familiar), then shifted so typical familiarity is neutral.
  const at = (x: number) => C.famNew + (C.famMax - C.famNew) * x;
  const famAdj = at(fam) - at(C.famCenter);
  const total = Math.max(-C.cap, Math.min(C.cap, style + famAdj));
  return { total, style, familiarity: famAdj, fam };
}

/** Leagues from before counted whole lines, and forgot them: what's there goes to every two on the line. */
export function splitLines(team: Team) {
  const chem = team.chemistry ?? {};
  for (const key of Object.keys(chem)) {
    const ids = key.split('|');
    if (ids.length < 3) continue;
    const games = chem[key];
    delete chem[key];
    for (const p of pairsOf(ids)) chem[unitKey(p)] = (chem[unitKey(p)] ?? 0) + games;
  }
}

/** After a game: every two who dressed on the same forward line or as a pair have a game more together. */
export function recordChemistry(team: Team) {
  const chem = (team.chemistry ??= {});
  const used = new Set([...team.lines.forwards, ...team.lines.defense].flatMap(pairsOf).map(unitKey));
  for (const k of used) chem[k] = (chem[k] ?? 0) + 1;
}

/** Before a new season: pairs with somebody who's gone for good are forgotten. */
export function forgetGone(league: League) {
  for (const t of Object.values(league.teams))
    for (const key of Object.keys(t.chemistry ?? {})) if (key.split('|').some((id) => !league.players[id])) delete t.chemistry![key];
}

/** Roles a slot competes against when judging a player's fit for it. */
export const SLOT_BASIS: Record<'pp' | 'pk' | 'ev', Role[]> = {
  pp: ['point', 'halfWall', 'oneTimer', 'bumper', 'netFront'],
  pk: ['pkForward', 'pkDefense'],
  ev: ['netFront', 'bumper', 'halfWall', 'oneTimer', 'point', 'transition'],
};

/**
 * Rating adjustment for a player in a special-teams slot: his edge at the
 * slot's role over his own average at that situation's roles, minus the edge a
 * well-placed player typically has (so good placement is neutral and poor
 * placement costs).
 */
export function slotBonus(p: Player, slot: Slot, situation: keyof typeof SLOT_BASIS): number {
  return slotBonusOf(roleSkills(p), slot, situation);
}

/** The same, from a precomputed role-skill table (the game engine's hot path). */
export function slotBonusOf(roles: Record<Role, number>, slot: Slot, situation: keyof typeof SLOT_BASIS): number {
  const C = CHEMISTRY;
  const basis = SLOT_BASIS[situation];
  let m = 0;
  for (const r of basis) m += roles[r];
  m /= basis.length;
  let v2 = 0;
  for (const r of basis) v2 += (roles[r] - m) * (roles[r] - m);
  const spread = Math.max(0.3, Math.min(2, Math.sqrt(v2 / basis.length) / C.slotSdRef[situation]));
  const v = C.slotK * (roles[slot.role] - m - C.slotCenter[situation] * spread);
  return Math.max(-C.slotCap, Math.min(C.slotCap, v));
}

/**
 * Arrange a unit's players across its spots so each plays to his strengths
 * (the sum of slot edges is highest). Tries every arrangement (units are 3–6).
 */
export function arrangeUnit(players: Player[], slots: Slot[], basis: Role[]): Player[] {
  const n = players.length;
  // Score of each player in each spot, computed once.
  const score = players.map((p) => {
    const roles = roleSkills(p);
    let m = 0;
    for (const r of basis) m += roles[r];
    m /= basis.length;
    return slots.map((sl) => (sl ? roles[sl.role] - m + 0.01 * roles[sl.role] : 0));
  });
  const idx = players.map((_, i) => i);
  let best = [...idx];
  let bestScore = -Infinity;
  const permute = (k: number, acc: number) => {
    if (k === n) {
      if (acc > bestScore) {
        bestScore = acc;
        best = [...idx];
      }
      return;
    }
    for (let i = k; i < n; i++) {
      [idx[k], idx[i]] = [idx[i], idx[k]];
      permute(k + 1, acc + (k < slots.length ? score[idx[k]][k] : 0));
      [idx[k], idx[i]] = [idx[i], idx[k]];
    }
  };
  permute(0, 0);
  return best.map((i) => players[i]);
}
