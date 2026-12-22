/**
 * Team designs: the web app and Unity must draw the same thing. match/fixtures/design has one design that uses
 * everything, what the C# core draws for it (DesignTests.cs writes it), and the designs teams start with.
 *
 *   HGM_GOLDEN=1 npx vitest run packages/sim-core/test/design.test.ts   rewrites teams.json (this side's file)
 */
import { readFileSync, writeFileSync } from 'node:fs';
import { describe, expect, it } from 'vitest';
import { defaultDesign, describe as line, designErrors, Kit, Artist, type DesignParts, type Drawing } from '../src/design';
import type { TeamDesign } from '../src/contract';
import { FRANCHISES } from '../src/names';

const url = (p: string) => new URL(`../../../match/${p}`, import.meta.url);
const text = (p: string) => readFileSync(url(p), 'utf8').replace(/\r\n/g, '\n');
const parts = JSON.parse(readFileSync(new URL('../src/design-parts.json', import.meta.url), 'utf8')) as DesignParts;
const everything = () => JSON.parse(text('fixtures/design/everything.design.json')) as TeamDesign;

/** The drawings of a design, named as the C# test names them. */
function drawings(d: TeamDesign): Array<[string, Drawing]> {
  const kit = new Kit(parts, d, d.home, 'Everything');
  const artist = new Artist(parts, d.palette);
  // The website still paints a mask's chin, as its own 3D match does; Unity's version left it to the shapes (stage 15.8).
  const mask = kit.mask();
  mask.items = mask.items.filter((i) => !line(i).startsWith('M26 40C'));
  return [
    ['logo', artist.logo(d.logo)],
    ['alt', artist.logo(d.alt!)],
    ['body', kit.body()],
    ['sleeve', kit.sleeve()],
    ['letters', kit.letters('Béland-Ž', '87')],
    ['sleeve number', kit.sleeveNumber('87')],
    ['socks', kit.socks()],
    ['pants', kit.pants()],
    ['pad', kit.gear('pad')],
    ['blocker', kit.gear('blocker')],
    ['trapper', kit.gear('trapper')],
    ['mask', mask],
  ];
}

/** The words of a line, and its numbers to compare loosely: the last bit of a cosine may differ. */
const split = (s: string) => ({ words: s.replace(/-?\d+(\.\d+)?/g, '#'), numbers: (s.match(/-?\d+(\.\d+)?/g) ?? []).map(Number) });

describe('team designs', () => {
  it('draws exactly what the C# core draws', () => {
    const want = text('fixtures/design/everything.draw.txt').trimEnd().split('\n');
    const got = drawings(everything()).flatMap(([name, d]) => [`= ${name} ${d.w} x ${d.h}`, ...d.items.map(line)]);
    expect(got.length).toBe(want.length);
    got.forEach((g, i) => {
      const [a, b] = [split(g), split(want[i])];
      expect(a.words).toBe(b.words);
      expect(a.numbers.length).toBe(b.numbers.length);
      const off = a.numbers.findIndex((n, k) => Math.abs(n - b.numbers[k]) > 0.0151);
      expect(off, `line ${i}: ${a.numbers[off]} for ${b.numbers[off]}`).toBe(-1);
    });
  });

  it('gives every team a sound design to start from', () => {
    const teams = [...FRANCHISES.map(({ abbr, colors }) => ({ abbr, colors })), { abbr: 'XYZ', colors: ['#123456', '#ffffff'] }];
    const designs = teams.map((t) => ({ abbr: t.abbr, colors: t.colors, design: defaultDesign(parts, t) }));
    for (const d of designs) expect(designErrors(d.design, parts), d.abbr).toEqual([]);
    // Four in full and the rest by name, for the C# side to come to the same.
    const file = designs.map((d, i) => (i % 8 === 0 ? d : { abbr: d.abbr, colors: d.colors }));
    if (process.env.HGM_GOLDEN) writeFileSync(url('fixtures/design/teams.json'), JSON.stringify(file) + '\n');
    expect(file).toEqual(JSON.parse(text('fixtures/design/teams.json')));
  });

  it('is the library Unity has', () => {
    expect(parts).toEqual(JSON.parse(text('unity/Assets/Match/Resources/Design/parts.json')));
  });

  it('turns away what is broken or too big', () => {
    expect(designErrors(everything(), parts)).toEqual([]);
    const broken: Array<[string, (d: TeamDesign) => void]> = [
      ['the shape nothing', (d) => (d.logo[0].shape = 'nothing')],
      ['the shape constructor', (d) => (d.logo[0].shape = 'constructor')],
      ['a colour', (d) => (d.home.jersey.base.a = 'red')],
      ['palette', (d) => (d.palette = ['#ffffff'])],
      ['41 layers', (d) => (d.logo = Array.from({ length: 41 }, () => d.logo[0]))],
      ['17 stripes', (d) => (d.away.jersey.stripes = Array.from({ length: 17 }, () => d.home.jersey.stripes[0]))],
      ['out of range', (d) => (d.logo[0].w = 4000)],
      ['pads', (d) => (d.third.goalie.style = 'x')],
      ['over 32 KB', (d) => (d.home.jersey.art = d.away.jersey.art = d.third.jersey.art = d.alt = Array.from({ length: 24 }, () => ({ ...d.logo[0], x: 1.23456789012345, y: 1.23456789012345, w: 1.23456789012345, h: 1.23456789012345, r: 1.23456789012345, line: { color: '#123456', width: 1.23456789012345 }, fill: { kind: 'linear' as const, a: '#123456', b: '#123456', angle: 1.23456789012345, aOpacity: 0.123456789012345, bOpacity: 0.123456789012345 } })))],
    ];
    for (const [what, breakIt] of broken) {
      const d = everything();
      breakIt(d);
      expect(designErrors(d, parts).join('; '), what).toContain(what);
    }
  });
});
