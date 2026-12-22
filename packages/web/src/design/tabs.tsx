/** The design editor's tabs, one for each part of a team's look. */
import type { TeamDesign, Uniform } from '@hockey-gm/sim-core/src/contract';
import { DESIGN_LIMITS, drawingSvg, Kit, SHEET } from '@hockey-gm/sim-core/src/design';
import { useEffect, useMemo, useState } from 'react';
import { Button, ErrorBox } from '../components/ui';
import { dropColour, readCode, writeCode } from './code';
import { Choice, Colour, ColourRow, Fill, Outline, Pattern, Row, Section, Slide, Stripes } from './controls';
import { logoSvg, PARTS } from './drawing';
import { FONTS, Layers, type Board } from './Layers';
import { Jersey, type Wear } from './Uniform';

/** Change a copy of the design (or of the uniform being edited). Changes named the same, close together, undo together. */
export type Edit = (what: string, fn: (d: TeamDesign) => void) => void;
export type Dress = (what: string, fn: (u: Uniform) => void) => void;
interface OneUniform {
  d: TeamDesign;
  wear: Wear;
  team: string;
  dress: Dress;
}

const ART = [
  ['logo', 'Logo'],
  ['alt', 'Second logo'],
  ['none', 'None'],
] as const;
const YOKES: Array<readonly [string, string]> = [['', 'None'], ...Object.entries(PARTS.yokes).map(([k, y]) => [k, y.name] as const)];
const PADS = Object.entries(PARTS.pads).map(([k, v]) => [k, v.name] as const);

export function ColoursTab({ d, wear, team, edit, onUse }: { d: TeamDesign; wear: Wear; team: string; edit: Edit; onUse: (d: TeamDesign) => void }) {
  const p = d.palette;
  return (
    <>
      <Section title="Team colours">
        <p className="text-xs text-ice-400">Everything in a team colour follows it. The first two are the team's colours around the league.</p>
        <div className="flex flex-wrap gap-2">
          {p.map((c, i) => (
            <div key={i} className="text-center">
              <input
                type="color"
                aria-label={`Team colour ${i + 1}`}
                value={c.toLowerCase()}
                onChange={(e) => edit(`palette ${i}`, (o) => void (o.palette[i] = e.target.value))}
                className="h-12 w-14 cursor-pointer rounded border border-rink-500 bg-transparent p-0"
              />
              {i > 1 && (
                <button type="button" className="block w-full text-[11px] text-ice-400 hover:text-red-300" onClick={() => onUse(dropColour(d, i))}>
                  Remove
                </button>
              )}
            </div>
          ))}
          {p.length < 8 && (
            <button type="button" className="h-12 w-14 rounded border border-dashed border-rink-500 text-xl text-ice-400 hover:text-white" aria-label="Add a colour" onClick={() => edit('add colour', (o) => void o.palette.push('#c4c9cf'))}>
              +
            </button>
          )}
        </div>
      </Section>
      <Section title="Colour schemes">
        <div className="grid grid-cols-2 gap-1.5">
          {PARTS.schemes.map((c) => (
            <button
              key={c.name}
              type="button"
              className="flex items-center gap-2 rounded border border-rink-700 p-1.5 text-left text-xs hover:border-blueline"
              onClick={() => edit(`scheme ${c.name}`, (o) => void (o.palette = [...c.colors, ...o.palette.slice(c.colors.length)]))}
            >
              <span className="flex shrink-0 overflow-hidden rounded">
                {c.colors.map((x, i) => (
                  <span key={i} className="h-6 w-3.5" style={{ background: x }} />
                ))}
              </span>
              {c.name}
            </button>
          ))}
        </div>
      </Section>
      <Section title="Ready-made kits">
        <p className="text-xs text-ice-400">A place to start. A kit replaces all three uniforms.</p>
        <Kits d={d} wear={wear} team={team} edit={edit} />
      </Section>
    </>
  );
}

function Kits({ d, wear, team, edit }: { d: TeamDesign; wear: Wear; team: string; edit: Edit }) {
  const { palette, logo, alt } = d;
  // (Only the colours and logo matter here, so dragging a slider elsewhere doesn't redraw them.)
  const kits = useMemo(
    () => Object.entries(PARTS.kits).map(([id, k]) => ({ id, name: k.name, d: { version: 1, palette, logo, ...(alt ? { alt } : {}), home: k.home, away: k.away, third: k.third } satisfies TeamDesign })),
    [palette, logo, alt],
  );
  return (
    <div className="grid grid-cols-3 gap-2">
      {kits.map((k) => (
        <button key={k.id} type="button" className="rounded border border-rink-700 p-1 text-xs hover:border-blueline" onClick={() => edit(`kit ${k.id}`, (o) => void Object.assign(o, structuredClone({ home: k.d.home, away: k.d.away, third: k.d.third })))}>
          <Jersey design={k.d} wear={wear} team={team} side="front" className="w-full" />
          {k.name}
        </button>
      ))}
    </div>
  );
}

export function LogoTab({ d, edit }: { d: TeamDesign; edit: Edit }) {
  const [which, setWhich] = useState<'logo' | 'alt'>('logo');
  const layers = d[which] ?? [];
  const board: Board = { svg: logoSvg(d.palette, layers, 'board'), box: [-4, -8, 108, 112], start: { x: 50, y: 50, size: 40 } };
  return (
    <>
      <div className="flex flex-wrap gap-2">
        <Button variant={which === 'logo' ? 'primary' : 'secondary'} onClick={() => setWhich('logo')}>
          Logo
        </Button>
        <Button
          variant={which === 'alt' ? 'primary' : 'secondary'}
          onClick={() => {
            if (!d.alt) edit('second logo', (o) => void (o.alt = structuredClone(o.logo)));
            setWhich('alt');
          }}
        >
          {d.alt ? 'Second logo' : 'Add a second logo'}
        </Button>
      </div>
      <Layers key={which} layers={layers} board={board} palette={d.palette} max={DESIGN_LIMITS.logo} onChange={(l, what) => edit(`${which} ${what}`, (o) => void (o[which] = l))} />
    </>
  );
}

export function JerseyTab({ d, wear, dress }: OneUniform) {
  const p = d.palette;
  const u = d[wear];
  const j = u.jersey;
  return (
    <>
      <Section title="Jersey">
        <Row label="Name">
          <input className="slot max-w-56" aria-label="Uniform name" maxLength={24} value={u.name} onChange={(e) => dress('name', (x) => void (x.name = e.target.value))} />
        </Row>
        <Fill label="Body" value={j.base} palette={p} onChange={(f) => dress('base', (x) => void (x.jersey.base = f))} />
        <ColourRow label="Collar" value={j.collar} palette={p} onChange={(c) => dress('collar', (x) => void (x.jersey.collar = c))} />
        <Row label="Sleeves">
          <label className="flex items-center gap-2 text-sm">
            <input type="checkbox" checked={!!j.sleeves} onChange={(e) => dress('own sleeves', (x) => void (x.jersey.sleeves = e.target.checked ? { kind: 'solid', a: '1' } : undefined))} />
            A colour of their own
          </label>
        </Row>
        {j.sleeves && <Fill label="Sleeve fill" value={j.sleeves} palette={p} onChange={(f) => dress('sleeves', (x) => void (x.jersey.sleeves = f))} />}
        <Choice label="Yoke" value={j.yoke?.style ?? ''} options={YOKES} onChange={(style) => dress('yoke', (x) => void (x.jersey.yoke = style ? { style, fill: x.jersey.yoke?.fill ?? { kind: 'solid', a: '1' } } : undefined))} />
        {j.yoke && <Fill label="Yoke fill" value={j.yoke.fill} palette={p} onChange={(f) => dress('yoke fill', (x) => void (x.jersey.yoke!.fill = f))} />}
      </Section>
      <Section title="Pattern">
        <Pattern jersey value={j.pattern} palette={p} onChange={(v) => dress('pattern', (x) => void (x.jersey.pattern = v))} />
      </Section>
      <Stripes title="Body stripes" on="body" value={j.stripes} palette={p} max={DESIGN_LIMITS.stripes} onChange={(v) => dress('stripes', (x) => void (x.jersey.stripes = v))} />
      <Stripes title="Sleeve stripes" on="sleeves" value={j.stripes} palette={p} max={DESIGN_LIMITS.stripes} onChange={(v) => dress('stripes', (x) => void (x.jersey.stripes = v))} />
      <Section title="Crest and patches">
        <Choice label="Crest" value={j.crest.art} options={[ART[0], ART[1], ['name', 'Team name'], ART[2]]} onChange={(art) => dress('crest', (x) => void (x.jersey.crest.art = art))} />
        <Slide label="Size" value={j.crest.size} min={8} max={48} step={0.5} onChange={(v) => dress('crest size', (x) => void (x.jersey.crest.size = v))} />
        <Slide label="Lower" value={j.crest.y} min={10} max={70} step={0.5} onChange={(v) => dress('crest y', (x) => void (x.jersey.crest.y = v))} />
        {j.crest.art !== 'name' && <Outline value={j.crest.line} palette={p} max={3} onChange={(v) => dress('crest line', (x) => void (x.jersey.crest.line = v))} />}
        <Choice label="Shoulders" value={j.shoulders.art} options={ART} onChange={(art) => dress('shoulders', (x) => void (x.jersey.shoulders.art = art))} />
        {j.shoulders.art !== 'none' && <Slide label="Patch size" value={j.shoulders.size} min={4} max={16} step={0.5} onChange={(v) => dress('patch size', (x) => void (x.jersey.shoulders.size = v))} />}
      </Section>
      <Section title="Numbers">
        <Choice label="Font" value={j.number.font} options={FONTS} onChange={(font) => dress('number font', (x) => void (x.jersey.number.font = font))} />
        <Fill label="Colour" value={j.number.fill} palette={p} onChange={(f) => dress('number fill', (x) => void (x.jersey.number.fill = f))} />
        <Slide label="Size" value={j.number.size} min={18} max={36} step={0.5} onChange={(v) => dress('number size', (x) => void (x.jersey.number.size = v))} />
        <Outline value={j.number.line} palette={p} max={4} onChange={(v) => dress('number line', (x) => void (x.jersey.number.line = v))} />
        <Outline label="Second line" value={j.number.line2} palette={p} max={4} onChange={(v) => dress('number line2', (x) => void (x.jersey.number.line2 = v))} />
        <Row label="Sleeves">
          <label className="flex items-center gap-2 text-sm">
            <input type="checkbox" checked={j.number.sleeves} onChange={(e) => dress('sleeve numbers', (x) => void (x.jersey.number.sleeves = e.target.checked))} />
            Numbers on the sleeves
          </label>
        </Row>
      </Section>
      <Section title="Name bar">
        <Choice label="Font" value={j.name.font} options={FONTS} onChange={(font) => dress('name font', (x) => void (x.jersey.name.font = font))} />
        <ColourRow label="Colour" value={j.name.fill} palette={p} onChange={(c) => dress('name fill', (x) => void (x.jersey.name.fill = c))} />
        <Slide label="Size" value={j.name.size} min={4} max={9} step={0.1} onChange={(v) => dress('name size', (x) => void (x.jersey.name.size = v))} />
        <Outline value={j.name.line} palette={p} max={2} onChange={(v) => dress('name line', (x) => void (x.jersey.name.line = v))} />
      </Section>
    </>
  );
}

const SIDES = ['front', 'back', 'sleeves'] as const;

/** Shapes and letters straight onto the jersey. */
export function ArtTab({ d, wear, team, dress }: OneUniform) {
  const [on, setOn] = useState<(typeof SIDES)[number]>('front');
  const all = d[wear].jersey.art ?? [];
  const board: Board = useMemo(() => {
    const kit = new Kit(PARTS, d, d[wear], team);
    const sheets = on === 'sleeves' ? [kit.sleeve()] : on === 'back' ? [kit.body(), kit.letters('PLAYER', '19')] : [kit.body()];
    const middle = on === 'sleeves' ? SHEET.sleeve[0] / 2 : SHEET[on];
    const w = on === 'sleeves' ? SHEET.sleeve[0] : SHEET.body[0] / 2;
    const h = sheets[0].h;
    return {
      svg: `<svg x="${-w / 2}" y="0" width="${w}" height="${h}" viewBox="${middle - w / 2} 0 ${w} ${h}">${sheets.map((x, i) => drawingSvg(x, `art${i}`)).join('')}</svg>`,
      box: [-w / 2, 0, w, h],
      start: { x: 0, y: on === 'sleeves' ? 30 : 45, size: 14 },
    };
  }, [d, wear, team, on]);
  const side = (l: { on?: string }) => (l.on ?? 'front') === on;
  const mine = all.filter(side);
  return (
    <>
      <div className="flex gap-2">
        {SIDES.map((k) => (
          <Button key={k} variant={on === k ? 'primary' : 'secondary'} className="capitalize" onClick={() => setOn(k)}>
            {k}
          </Button>
        ))}
      </div>
      <Layers
        key={on}
        layers={mine}
        on={on}
        board={board}
        palette={d.palette}
        max={DESIGN_LIMITS.art - (all.length - mine.length)}
        onChange={(l, what) =>
          dress(`art ${on} ${what}`, (u) => {
            const next = [...all.filter((x) => !side(x)), ...l];
            u.jersey.art = next.length ? next : undefined;
          })
        }
      />
    </>
  );
}

export function GearTab({ d, wear, dress }: OneUniform) {
  const p = d.palette;
  const u = d[wear];
  return (
    <>
      <Section title="Socks">
        <Fill label="Colour" value={u.socks.base} palette={p} onChange={(f) => dress('socks', (x) => void (x.socks.base = f))} />
        <Pattern value={u.socks.pattern} palette={p} onChange={(v) => dress('sock pattern', (x) => void (x.socks.pattern = v))} />
      </Section>
      <Stripes title="Sock stripes" on="body" value={u.socks.stripes ?? []} palette={p} max={DESIGN_LIMITS.stripes} onChange={(v) => dress('sock stripes', (x) => void (x.socks.stripes = v))} />
      <Section title="Pants">
        <Fill label="Colour" value={u.pants.base} palette={p} onChange={(f) => dress('pants', (x) => void (x.pants.base = f))} />
        <Row label="Side stripe">
          <input type="checkbox" aria-label="Side stripe" checked={!!u.pants.side} onChange={(e) => dress('pants side', (x) => void (x.pants.side = e.target.checked ? { kind: 'solid', a: '1' } : undefined))} />
          {u.pants.side && <Colour label="Side stripe" value={u.pants.side.a} palette={p} onChange={(a) => dress('pants side colour', (x) => void (x.pants.side = { ...x.pants.side!, a }))} />}
        </Row>
      </Section>
      <Section title="Gloves">
        <ColourRow label="Glove" value={u.gloves.base} palette={p} onChange={(c) => dress('glove', (x) => void (x.gloves.base = c))} />
        <ColourRow label="Cuff" value={u.gloves.cuff} palette={p} onChange={(c) => dress('cuff', (x) => void (x.gloves.cuff = c))} />
        <ColourRow label="Finger rolls" value={u.gloves.rolls} palette={p} onChange={(c) => dress('rolls', (x) => void (x.gloves.rolls = c))} />
      </Section>
      <Section title="Helmet, skates and stick">
        <ColourRow label="Helmet" value={u.helmet} palette={p} onChange={(c) => dress('helmet', (x) => void (x.helmet = c))} />
        <ColourRow label="Skates" value={u.skates} palette={p} onChange={(c) => dress('skates', (x) => void (x.skates = c))} />
        <ColourRow label="Blade holders" value={u.holders} palette={p} onChange={(c) => dress('holders', (x) => void (x.holders = c))} />
        <ColourRow label="Stick" value={u.stick.shaft} palette={p} onChange={(c) => dress('shaft', (x) => void (x.stick.shaft = c))} />
        <ColourRow label="Tape" value={u.stick.tape} palette={p} onChange={(c) => dress('tape', (x) => void (x.stick.tape = c))} />
      </Section>
    </>
  );
}

export function GoalieTab({ d, wear, team, dress }: OneUniform) {
  const p = d.palette;
  const g = d[wear].goalie;
  const board: Board = useMemo(() => {
    const [w, h] = SHEET.mask;
    const svg = `<svg x="${-w / 2}" y="0" width="${w}" height="${h}" viewBox="0 0 ${w} ${h}">${drawingSvg(new Kit(PARTS, d, d[wear], team).mask(), 'mask')}</svg>`;
    return { svg, box: [-w / 2, 0, w, h], start: { x: 0, y: 10, size: 9 } };
  }, [d, wear, team]);
  return (
    <>
      <Section title="Pads, blocker and glove">
        <Choice label="Style" value={g.style} options={PADS} onChange={(v) => dress('pads', (x) => void (x.goalie.style = v))} />
        <ColourRow label="Base" value={g.base} palette={p} onChange={(c) => dress('pad base', (x) => void (x.goalie.base = c))} />
        <ColourRow label="Main trim" value={g.one} palette={p} onChange={(c) => dress('pad one', (x) => void (x.goalie.one = c))} />
        <ColourRow label="Second trim" value={g.two} palette={p} onChange={(c) => dress('pad two', (x) => void (x.goalie.two = c))} />
      </Section>
      <Section title="Mask">
        <Fill label="Shell" value={g.mask.base} palette={p} onChange={(f) => dress('mask', (x) => void (x.goalie.mask.base = f))} />
        <ColourRow label="Chin" value={g.mask.chin} palette={p} onChange={(c) => dress('chin', (x) => void (x.goalie.mask.chin = c))} />
        <ColourRow label="Cage" value={g.cage} palette={p} onChange={(c) => dress('cage', (x) => void (x.goalie.cage = c))} />
        <Choice label="Sides" value={g.mask.art} options={ART} onChange={(art) => dress('mask art', (x) => void (x.goalie.mask.art = art))} />
        <Pattern value={g.mask.pattern} palette={p} onChange={(v) => dress('mask pattern', (x) => void (x.goalie.mask.pattern = v))} />
      </Section>
      <Section title="Mask art">
        <Layers layers={g.mask.layers ?? []} board={board} palette={p} max={DESIGN_LIMITS.mask} onChange={(l, what) => dress(`mask ${what}`, (u) => void (u.goalie.mask.layers = l.length ? l : undefined))} />
      </Section>
    </>
  );
}

export function ShareTab({ d, onUse }: { d: TeamDesign; onUse: (d: TeamDesign) => void }) {
  const [code, setCode] = useState('');
  const [paste, setPaste] = useState('');
  const [note, setNote] = useState<string | null>(null);
  const [error, setError] = useState<unknown>(null);
  useEffect(() => {
    let stale = false;
    setNote(null);
    void writeCode(d).then((c) => !stale && setCode(c));
    return () => void (stale = true);
  }, [d]);
  const copy = () =>
    navigator.clipboard.writeText(code).then(
      () => setNote('Copied.'),
      () => setNote('Your browser blocked copying. Select the code and copy it yourself.'),
    );
  const use = () =>
    readCode(paste).then(
      (x) => {
        setError(null);
        setPaste('');
        onUse(x);
      },
      (e: unknown) => setError(e),
    );
  return (
    <>
      <Section title="This design as a code">
        <p className="text-xs text-ice-400">Send it to a friend, or paste it into the team editor in the playable game.</p>
        <textarea readOnly aria-label="Design code" className="slot block h-24 w-full rounded-md border border-rink-600 bg-rink-800 p-2 font-mono text-xs break-all" value={code} onFocus={(e) => e.target.select()} />
        <Button variant="secondary" onClick={() => void copy()}>
          Copy
        </Button>
        {note && <span className="ml-2 text-xs text-ice-300">{note}</span>}
      </Section>
      <Section title="Use a code">
        <textarea
          aria-label="Paste a design code"
          className="block h-24 w-full rounded-md border border-rink-600 bg-rink-800 p-2 font-mono text-xs break-all"
          placeholder="HGM1-…"
          value={paste}
          onChange={(e) => setPaste(e.target.value)}
        />
        <Button disabled={!paste.trim()} onClick={() => void use()}>
          Use it
        </Button>
        <p className="text-xs text-ice-400">It replaces the whole design here. Nothing is saved until you press Save, and Undo brings yours back.</p>
        {!!error && <ErrorBox error={error} />}
      </Section>
    </>
  );
}
