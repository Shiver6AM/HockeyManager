/** The logo editor: a stack of shapes, marks and letters to move, stretch, turn, colour and put in order. */
import type { DesignLayer } from '@hockey-gm/sim-core/src/contract';
import { Artist, PICTURE } from '@hockey-gm/sim-core/src/design';
import { useMemo, useRef, useState, type KeyboardEvent, type PointerEvent } from 'react';
import { Button, cx } from '../components/ui';
import { Choice, ColourRow, Fill, Opacity, Outline, Row, Section, Slide } from './controls';
import { logoSvg, PARTS } from './drawing';

export const FONTS = Object.entries(PARTS.fonts).map(([id, f]) => [id, f.name] as const);
const GROUPS = [...new Set(Object.values(PARTS.shapes).map((s) => s.group))];
const round = (v: number) => Math.round(v * 100) / 100;
const within = (v: number, lo: number, hi: number) => round(Math.max(lo, Math.min(hi, v)));

export interface Board {
  /** What to draw, as the inside of an SVG in the board's own units. */
  svg: string;
  /** Left, top, width and height. */
  box: [number, number, number, number];
  /** Where a new layer lands, and how big it is. */
  start: { x: number; y: number; size: number };
}

const nameOf = (l: DesignLayer) =>
  l.shape === 'text' ? `“${l.text ?? ''}”` : PICTURE.test(l.shape) ? l.text || 'Picture' : l.shape.startsWith('mark.') ? (PARTS.marks[l.shape.slice(5)]?.name ?? 'Team mark') : (PARTS.shapes[l.shape]?.name ?? l.shape);

interface Drag {
  how: 'move' | 'size' | 'turn';
  at: number;
  from: DesignLayer;
  x: number;
  y: number;
}

interface Props {
  layers: DesignLayer[];
  board: Board;
  palette: string[];
  max: number;
  onChange: (l: DesignLayer[], what: string) => void;
  /** Which side of the jersey new layers go on. */
  on?: DesignLayer['on'];
}

export function Layers({ layers, board, palette, max, onChange, on }: Props) {
  const [picked, setPicked] = useState<number | null>(null);
  const [adding, setAdding] = useState<string | null>(null);
  const [words, setWords] = useState('');
  const svg = useRef<SVGSVGElement>(null);
  const drag = useRef<Drag | null>(null);
  const at = picked !== null && picked < layers.length ? picked : null;
  const l = at === null ? null : layers[at];
  const unit = board.box[2] / 100;

  const change = (i: number, o: Partial<DesignLayer>, what = Object.keys(o)[0]) => onChange(layers.map((x, k) => (k === i ? clean({ ...x, ...o }) : x)), `${what} ${i}`);
  const set = (o: Partial<DesignLayer>, what?: string) => at !== null && change(at, o, what);
  const point = (e: PointerEvent) => {
    const p = new DOMPoint(e.clientX, e.clientY).matrixTransform(svg.current!.getScreenCTM()!.inverse());
    return [p.x, p.y] as const;
  };
  /** A point in a layer's own upright box. */
  const local = (x: number, y: number, o: DesignLayer) => {
    const r = (-(o.r ?? 0) * Math.PI) / 180;
    return [(x - o.x) * Math.cos(r) - (y - o.y) * Math.sin(r), (x - o.x) * Math.sin(r) + (y - o.y) * Math.cos(r)] as const;
  };
  const grab = (e: PointerEvent, how: Drag['how'], i: number) => {
    const [x, y] = point(e);
    drag.current = { how, at: i, from: layers[i], x, y };
    svg.current!.setPointerCapture(e.pointerId);
    e.stopPropagation();
  };
  const down = (e: PointerEvent) => {
    const [x, y] = point(e);
    const hit = (o: DesignLayer) => {
      const [a, b] = local(x, y, o);
      return Math.abs(a) <= o.w / 2 && Math.abs(b) <= o.h / 2;
    };
    // Whatever is picked stays picked while the pointer is on it, so a layer underneath can be dragged.
    if (l && at !== null && hit(l)) return grab(e, 'move', at);
    let i = layers.length - 1;
    while (i >= 0 && !hit(layers[i])) i--;
    setPicked(i < 0 ? null : i);
    if (i >= 0) grab(e, 'move', i);
  };
  const moved = (e: PointerEvent) => {
    const g = drag.current;
    if (!g || !layers[g.at]) return;
    const [x, y] = point(e);
    const o = g.from;
    if (g.how === 'move') {
      if (x !== g.x || y !== g.y) change(g.at, { x: within(o.x + x - g.x, -200, 300), y: within(o.y + y - g.y, -200, 300) }, 'move');
    } else if (g.how === 'turn') {
      const r = (Math.atan2(y - o.y, x - o.x) * 180) / Math.PI + 90;
      const snapped = e.shiftKey ? Math.round(r / 15) * 15 : Math.round(r);
      change(g.at, { r: ((snapped + 540) % 360) - 180 }, 'turn');
    } else {
      const [a, b] = local(x, y, o);
      if (e.shiftKey) change(g.at, { w: within(Math.abs(a) * 2, 0.5, 400), h: within(Math.abs(b) * 2, 0.5, 400) }, 'size');
      else {
        const k = Math.max(0.5 / Math.min(o.w, o.h), Math.hypot(a, b) / Math.hypot(o.w / 2, o.h / 2));
        change(g.at, { w: within(o.w * k, 0.5, 400), h: within(o.h * k, 0.5, 400) }, 'size');
      }
    }
  };
  const add = (shape: string, text?: string) => {
    if (layers.length >= max) return;
    const font = 'varsity';
    const ratio = text ? new Artist(PARTS, palette).words(text, font, 0).ratio : (PARTS.shapes[shape]?.ratio ?? 1);
    const { x, y, size } = board.start;
    const layer: DesignLayer = {
      shape,
      ...(text ? { text, font } : {}),
      x,
      y,
      w: Math.max(0.5, round(ratio >= 1 ? size : size * ratio)),
      h: Math.max(0.5, round(ratio >= 1 ? size / ratio : size)),
      fill: shape.startsWith('mark.') ? { kind: 'solid', a: '0', b: '1' } : { kind: 'solid', a: '1' },
      ...(on ? { on } : {}),
    };
    onChange([...layers, layer], 'add');
    setPicked(layers.length);
    setAdding(null);
    setWords('');
  };
  const order = (by: number) => {
    if (at === null || at + by < 0 || at + by >= layers.length) return;
    const out = [...layers];
    [out[at], out[at + by]] = [out[at + by], out[at]];
    onChange(out, 'order');
    setPicked(at + by);
  };
  const copy = () => {
    if (at === null || !l || layers.length >= max) return;
    onChange([...layers.slice(0, at + 1), { ...l, x: round(l.x + 4 * unit), y: round(l.y + 4 * unit) }, ...layers.slice(at + 1)], 'copy');
    setPicked(at + 1);
  };
  const remove = () => {
    if (at === null) return;
    onChange(
      layers.filter((_, i) => i !== at),
      'remove',
    );
    setPicked(null);
  };
  const keys = (e: KeyboardEvent) => {
    if (!l) return;
    const step = (e.shiftKey ? 5 : 0.5) * unit;
    const by = ({ ArrowLeft: [-step, 0], ArrowRight: [step, 0], ArrowUp: [0, -step], ArrowDown: [0, step] } as Record<string, [number, number]>)[e.key];
    if (by) set({ x: within(l.x + by[0], -200, 300), y: within(l.y + by[1], -200, 300) }, 'nudge');
    else if (e.key === 'Delete' || e.key === 'Backspace') remove();
    else return;
    e.preventDefault();
  };
  const buttons: Array<[string, () => void, boolean?]> = [
    ['Forward', () => order(1)],
    ['Back', () => order(-1)],
    ['Copy', copy],
    ['Flip', () => set({ flipX: !l?.flipX }), l?.flipX],
    ['Flip over', () => set({ flipY: !l?.flipY }), l?.flipY],
    ['Mirror', () => set({ mirror: !l?.mirror }), l?.mirror],
    ['Delete', remove],
  ];

  return (
    <div className="space-y-3">
      <svg
        ref={svg}
        viewBox={board.box.join(' ')}
        tabIndex={0}
        aria-label="Design board: drag a layer to move it, or use the arrow keys"
        className="mx-auto block w-full max-w-md touch-none rounded-lg border border-rink-600 bg-[repeating-conic-gradient(#26344f_0_25%,#1c2a44_0_50%)] bg-[length:24px_24px] focus:border-blueline focus:outline-none"
        onPointerDown={down}
        onPointerMove={moved}
        onPointerUp={() => (drag.current = null)}
        onPointerCancel={() => (drag.current = null)}
        onKeyDown={keys}
      >
        <g dangerouslySetInnerHTML={{ __html: board.svg }} />
        {l && at !== null && (
          <g transform={`translate(${l.x} ${l.y}) rotate(${l.r ?? 0})`} fill="none" stroke="#fff" strokeWidth={0.5 * unit}>
            <rect x={-l.w / 2} y={-l.h / 2} width={l.w} height={l.h} stroke="#000" strokeWidth={1.1 * unit} strokeOpacity=".6" />
            <rect x={-l.w / 2} y={-l.h / 2} width={l.w} height={l.h} strokeDasharray={2 * unit} />
            <path d={`M0 ${-l.h / 2}V${-l.h / 2 - 5 * unit}`} />
            <circle cx="0" cy={-l.h / 2 - 5 * unit} r={2 * unit} fill="#3b82f6" className="cursor-grab" onPointerDown={(e) => grab(e, 'turn', at)} />
            <rect x={l.w / 2 - 2 * unit} y={l.h / 2 - 2 * unit} width={4 * unit} height={4 * unit} fill="#3b82f6" className="cursor-nwse-resize" onPointerDown={(e) => grab(e, 'size', at)} />
          </g>
        )}
      </svg>
      <p className="text-center text-xs text-ice-400">Drag to move. The square resizes (hold Shift to stretch) and the dot turns.</p>

      <Section
        title={`Layers (${layers.length} of ${max})`}
        action={
          <Button variant="secondary" className="px-2 py-1 text-xs" disabled={layers.length >= max} onClick={() => setAdding(adding ? null : GROUPS[0])}>
            {adding ? 'Close' : 'Add a layer'}
          </Button>
        }
      >
        {adding && (
          <div className="space-y-2 rounded-lg border border-rink-600 bg-rink-900 p-2">
            <div className="flex flex-wrap gap-1 text-xs">
              {[...GROUPS, 'Team marks', 'Letters'].map((g) => (
                <button key={g} type="button" onClick={() => setAdding(g)} className={cx('rounded px-2 py-1 font-semibold', adding === g ? 'bg-rink-600 text-white' : 'text-ice-400 hover:text-ice-100')}>
                  {g === 'Marks' ? 'Simple marks' : g}
                </button>
              ))}
            </div>
            {adding === 'Letters' ? (
              <form
                className="flex gap-2"
                onSubmit={(e) => {
                  e.preventDefault();
                  if (words.trim()) add('text', words.trim());
                }}
              >
                <input className="slot" aria-label="New letters" maxLength={16} placeholder="Up to 16 letters" value={words} onChange={(e) => setWords(e.target.value)} />
                <Button type="submit" disabled={!words.trim()}>
                  Add
                </Button>
              </form>
            ) : (
              <Shelf group={adding} palette={palette} onPick={add} />
            )}
          </div>
        )}
        <ol className="max-h-56 space-y-0.5 overflow-y-auto" aria-label="Layers, front to back">
          {layers
            .map((x, i) => (
              <li key={i}>
                <button
                  type="button"
                  onClick={() => setPicked(i)}
                  aria-pressed={i === at}
                  className={cx('flex w-full items-center gap-2 rounded px-2 py-1 text-left text-sm', i === at ? 'bg-rink-600 text-white' : 'text-ice-300 hover:bg-rink-800')}
                >
                  <Thumb layer={x} palette={palette} id={`thumb${i}`} />
                  <span className="truncate">{nameOf(x)}</span>
                </button>
              </li>
            ))
            .reverse()}
        </ol>
      </Section>

      {l && (
        <Section title={nameOf(l)}>
          <div className="flex flex-wrap gap-1">
            {buttons.map(([name, go, pressed]) => (
              <Button key={name} variant={pressed ? 'primary' : 'secondary'} className="px-2 py-1 text-xs" onClick={go}>
                {name}
              </Button>
            ))}
          </div>
          {l.shape === 'text' && (
            <>
              <Row label="Letters">
                <input className="slot max-w-56" aria-label="Letters" maxLength={16} value={l.text ?? ''} onChange={(e) => set({ text: e.target.value })} />
              </Row>
              <Choice label="Font" value={l.font ?? 'oswald'} options={FONTS} onChange={(font) => set({ font })} />
              <Slide label="Bend" value={l.bend ?? 0} min={-300} max={300} step={5} unit="°" onChange={(bend) => set({ bend })} />
            </>
          )}
          {PICTURE.test(l.shape) ? null : l.shape.startsWith('mark.') ? (
            <>
              <ColourRow label="First colour" value={l.fill.a} palette={palette} onChange={(a) => set({ fill: { ...l.fill, a } }, 'first')} />
              <ColourRow label="Second colour" value={l.fill.b ?? '1'} palette={palette} onChange={(b) => set({ fill: { ...l.fill, b } }, 'second')} />
            </>
          ) : (
            <Fill label="Colour" clear value={l.fill} palette={palette} onChange={(fill) => set({ fill })} />
          )}
          {!PICTURE.test(l.shape) && <Outline value={l.line} palette={palette} max={8} onChange={(line) => set({ line })} />}
          <Opacity label="Layer opacity" value={l.opacity} onChange={(opacity) => set({ opacity })} />
          <Slide label="Width" value={l.w} min={0.5} max={Math.max(140 * unit, l.w)} step={0.1} onChange={(w) => set({ w })} />
          <Slide label="Height" value={l.h} min={0.5} max={Math.max(140 * unit, l.h)} step={0.1} onChange={(h) => set({ h })} />
          <Slide label="Turn" value={l.r ?? 0} min={-180} max={180} unit="°" onChange={(r) => set({ r })} />
        </Section>
      )}
    </div>
  );
}

/** Leave out what's at its default, so a code to share stays short. */
function clean(l: DesignLayer): DesignLayer {
  const o = { ...l };
  for (const k of ['flipX', 'flipY', 'mirror', 'r', 'bend', 'line'] as const) if (!o[k]) delete o[k];
  if (o.opacity === 1) delete o.opacity;
  return o;
}

function Thumb({ layer, palette, id }: { layer: DesignLayer; palette: string[]; id: string }) {
  const html = useMemo(() => {
    const k = 92 / Math.max(layer.w, layer.h);
    return logoSvg(palette, [{ ...layer, x: 50, y: 50, w: layer.w * k, h: layer.h * k, mirror: false, line: layer.fill.kind === 'none' && layer.line ? { ...layer.line, width: 5 } : undefined }], id);
  }, [layer, palette, id]);
  return <svg viewBox="0 0 100 100" className="h-6 w-6 shrink-0 rounded bg-rink-500/50" dangerouslySetInnerHTML={{ __html: html }} />;
}

function Shelf({ group, palette, onPick }: { group: string; palette: string[]; onPick: (shape: string) => void }) {
  const items = useMemo(() => {
    const list: Array<[string, string, number]> =
      group === 'Team marks'
        ? Object.entries(PARTS.marks).map(([id, m]) => [`mark.${id}`, m.name, 1])
        : Object.entries(PARTS.shapes)
            .filter(([, s]) => s.group === group)
            .map(([id, s]) => [id, s.name, s.ratio]);
    return list.map(([shape, name, ratio]) => {
      const fill: DesignLayer['fill'] = shape.startsWith('mark.') ? { kind: 'solid', a: '0', b: '1' } : { kind: 'solid', a: '#e6edf6' };
      return { shape, name, html: logoSvg(palette, [{ shape, x: 50, y: 50, w: ratio >= 1 ? 90 : 90 * ratio, h: ratio >= 1 ? 90 / ratio : 90, fill }], 'shelf') };
    });
  }, [group, palette]);
  return (
    <div className="grid max-h-60 grid-cols-6 gap-1 overflow-y-auto sm:grid-cols-8">
      {items.map((i) => (
        <button key={i.shape} type="button" title={i.name} aria-label={i.name} onClick={() => onPick(i.shape)} className="rounded border border-rink-700 bg-rink-800 p-1 hover:border-blueline">
          <svg viewBox="0 0 100 100" dangerouslySetInnerHTML={{ __html: i.html }} />
        </button>
      ))}
    </div>
  );
}
