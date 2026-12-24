import { describe, expect, it } from 'vitest';
import { advanceDays, autoLines, DEFAULT_TACTICS, generateLeague, healthyRoster, playsPos, roleSkill, type Lines, type Player } from '../src/index';

/** Every team's automatic lines in a few leagues, with its players by id. */
const teams: Array<{ lines: Lines; at: (id: string) => Player; dressed: Player[] }> = [];
for (const seed of [4001, 4002]) {
  const L = generateLeague({ seed });
  advanceDays(L, 1); // (players' other positions are worked out as the season starts)
  for (const t of Object.values(L.teams)) {
    const lines = autoLines(healthyRoster(L, t), t.tactics ?? DEFAULT_TACTICS);
    const at = (id: string) => L.players[id];
    teams.push({ lines, at, dressed: [...lines.forwards.flat(), ...lines.defense.flat()].map(at) });
  }
}
const group = (p: Player) => (p.pos === 'D' ? 'D' : 'F');
/** Teams that dressed the usual twelve forwards and six defensemen, so that nobody has to fill in. */
const usual = teams.filter((t) => t.dressed.filter((p) => p.pos === 'D').length === 6);

describe('automatic 4-on-4, 3-on-3 and penalty-kill units', () => {
  it('has teams to look at', () => expect(usual.length).toBeGreaterThan(40));

  it('put forwards in the forward spots and defensemen on defense', () => {
    for (const { lines, at } of usual) {
      const shape = (u: string[]) => u.map((id) => group(at(id))).join('');
      expect(lines.fourOnFour!.map(shape)).toEqual(['FFDD', 'FFDD']);
      expect(lines.threeOnThree!.map(shape)).toEqual(['FFD', 'FFD', 'FFD']);
      expect(lines.pk.map(shape)).toEqual(['FFDD', 'FFDD']);
      expect(shape(lines.pk3!)).toBe('FDD');
    }
  });

  it('list the center first, and the winger beside him', () => {
    for (const { lines, at } of usual) {
      for (const [a, b] of [...lines.fourOnFour!, ...lines.threeOnThree!].map((u) => u.map(at))) {
        // Nobody who plays center is on the wing of someone who doesn't.
        if (playsPos(b, 'C')) expect(playsPos(a, 'C')).toBe(true);
      }
    }
  });

  it('spread the centers over the overtime units', () => {
    for (const { lines, at } of usual) {
      const units = lines.threeOnThree!.map((u) => u.slice(0, 2).map(at));
      const best = units.map((u) => Math.max(...u.map((p) => roleSkill(p, 'transition'))));
      const top = units.flat().map((p) => roleSkill(p, 'transition')).sort((x, y) => y - x);
      // Each unit still has one of the three best skaters...
      expect(best.sort((x, y) => y - x)).toEqual(top.slice(0, 3));
      // ...and two centers don't share a unit while another has none.
      const without = units.filter((u) => !u.some((p) => playsPos(p, 'C'))).length;
      const doubled = units.filter((u) => u.every((p) => playsPos(p, 'C'))).length;
      expect(Math.min(without, doubled)).toBe(0);
    }
  });

  it('still use the best players for the job', () => {
    for (const { lines, at, dressed } of usual) {
      const skill = (p: Player) => roleSkill(p, 'transition');
      const forwards = dressed.filter((p) => p.pos !== 'D').sort((a, b) => skill(b) - skill(a));
      expect(new Set(lines.threeOnThree!.flatMap((u) => u.slice(0, 2)))).toEqual(new Set(forwards.slice(0, 6).map((p) => p.id)));
      // Playing the right spot is worth about a point, never more: nobody much better is left out of the first unit.
      const first = lines.fourOnFour![0];
      const worst = Math.min(...first.slice(0, 2).map((id) => skill(at(id))));
      for (const p of forwards) if (!first.includes(p.id)) expect(skill(p)).toBeLessThanOrEqual(worst + 1);
    }
  });
});
