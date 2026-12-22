/** The design editor's controls: palette colours, fills, outlines, sliders and pickers. */
import type { DesignFill, DesignLine, DesignPattern, DesignStripe } from '@hockey-gm/sim-core/src/contract';
import type { ReactNode } from 'react';
import { cx } from '../components/ui';
import { PARTS } from './drawing';

export function Row({ label, children }: { label: string; children: ReactNode }) {
  return (
    <div className="flex flex-wrap items-center gap-x-3 gap-y-1">
      <span className="w-24 shrink-0 text-xs font-semibold text-ice-400">{label}</span>
      <div className="flex min-w-0 flex-1 flex-wrap items-center gap-2">{children}</div>
    </div>
  );
}

export function Section({ title, children, action }: { title: string; children: ReactNode; action?: ReactNode }) {
  return (
    <section className="space-y-2 border-t border-rink-700/60 pt-3 first:border-0 first:pt-0">
      <div className="flex items-center justify-between">
        <h3 className="font-display text-sm font-semibold tracking-wide text-ice-100 uppercase">{title}</h3>
        {action}
      </div>
      {children}
    </section>
  );
}

export function Slide({ label, value, min, max, step = 1, onChange, unit = '' }: { label: string; value: number; min: number; max: number; step?: number; onChange: (v: number) => void; unit?: string }) {
  return (
    <Row label={label}>
      <input type="range" aria-label={label} className="min-w-24 flex-1 accent-blueline" min={min} max={max} step={step} value={value} onChange={(e) => onChange(Number(e.target.value))} />
      <span className="tabular w-12 text-right text-xs text-ice-300">
        {Math.round(value * 100) / 100}
        {unit}
      </span>
    </Row>
  );
}

/** Opacity is kept from 0 to 1 and shown as a percentage. */
export const Opacity = ({ label = 'Opacity', value, onChange }: { label?: string; value: number | undefined; onChange: (v: number) => void }) => (
  <Slide label={label} value={Math.round((value ?? 1) * 100)} min={0} max={100} unit="%" onChange={(v) => onChange(v / 100)} />
);

export function Choice<T extends string>({ label, value, options, onChange }: { label: string; value: T; options: ReadonlyArray<readonly [T, string]>; onChange: (v: T) => void }) {
  return (
    <Row label={label}>
      <select aria-label={label} className="slot max-w-56" value={value} onChange={(e) => onChange(e.target.value as T)}>
        {options.map(([v, name]) => (
          <option key={v} value={v}>
            {name}
          </option>
        ))}
      </select>
    </Row>
  );
}

export function Colour({ value, palette, onChange, label }: { value: string; palette: string[]; onChange: (c: string) => void; label: string }) {
  const own = value.startsWith('#');
  return (
    <div className="flex flex-wrap items-center gap-1" role="group" aria-label={label}>
      {palette.map((c, i) => (
        <button
          key={i}
          type="button"
          title={`Team colour ${i + 1}`}
          aria-label={`${label}: team colour ${i + 1}`}
          aria-pressed={value === String(i)}
          onClick={() => onChange(String(i))}
          className={cx('h-6 w-6 rounded border', value === String(i) ? 'border-white ring-2 ring-blueline' : 'border-rink-500')}
          style={{ background: c }}
        />
      ))}
      <input
        type="color"
        title="Another colour"
        aria-label={`${label}: another colour`}
        value={own ? value.toLowerCase() : (palette[Number(value)] ?? '#808080').toLowerCase()}
        onChange={(e) => onChange(e.target.value)}
        className={cx('h-6 w-9 cursor-pointer rounded border bg-transparent p-0', own ? 'border-white ring-2 ring-blueline' : 'border-dashed border-rink-500')}
      />
    </div>
  );
}

export const ColourRow = ({ label, ...rest }: { label: string; value: string; palette: string[]; onChange: (c: string) => void }) => (
  <Row label={label}>
    <Colour label={label} {...rest} />
  </Row>
);

const KINDS = [
  ['solid', 'Solid'],
  ['linear', 'Fade'],
  ['radial', 'Glow'],
  ['none', 'Clear'],
] as const;

/** One colour, a fade between two, a glow from the middle, or nothing. Fades can run out to see-through. */
export function Fill({ label, value: f, palette, onChange, clear = false, plain = false }: { label: string; value: DesignFill; palette: string[]; onChange: (f: DesignFill) => void; clear?: boolean; plain?: boolean }) {
  const set = (o: Partial<DesignFill>) => onChange({ ...f, ...o });
  const faded = f.kind === 'linear' || f.kind === 'radial';
  return (
    <div className="space-y-1.5">
      <Row label={label}>
        <div className="inline-flex overflow-hidden rounded-md border border-rink-600 text-xs">
          {KINDS.filter(([k]) => clear || k !== 'none').map(([k, name]) => (
            <button
              key={k}
              type="button"
              aria-pressed={f.kind === k}
              className={cx('px-2 py-1 font-semibold', f.kind === k ? 'bg-rink-600 text-white' : 'text-ice-400 hover:text-ice-100')}
              onClick={() => set(k === 'linear' || k === 'radial' ? { kind: k, b: f.b ?? (f.a === '1' ? '0' : '1'), ...(k === 'linear' ? { angle: f.angle ?? 90 } : {}) } : { kind: k })}
            >
              {name}
            </button>
          ))}
        </div>
        {f.kind !== 'none' && <Colour label={label} value={f.a} palette={palette} onChange={(a) => set({ a })} />}
      </Row>
      {faded && (
        <>
          <ColourRow label="To" value={f.b ?? f.a} palette={palette} onChange={(b) => set({ b })} />
          {f.kind === 'linear' && <Slide label="Direction" value={f.angle ?? 0} min={-180} max={180} step={5} unit="°" onChange={(angle) => set({ angle })} />}
        </>
      )}
      {!plain && f.kind !== 'none' && <Opacity label={faded ? 'Opacity, first' : 'Opacity'} value={f.aOpacity} onChange={(aOpacity) => set({ aOpacity })} />}
      {!plain && faded && <Opacity label="Opacity, last" value={f.bOpacity} onChange={(bOpacity) => set({ bOpacity })} />}
    </div>
  );
}

export function Outline({ label = 'Outline', value, palette, max = 6, onChange }: { label?: string; value: DesignLine | undefined; palette: string[]; max?: number; onChange: (l: DesignLine | undefined) => void }) {
  return (
    <div className="space-y-1.5">
      <Slide label={label} value={value?.width ?? 0} min={0} max={max} step={0.1} onChange={(width) => onChange(width ? { color: value?.color ?? '2', width } : undefined)} />
      {value && <ColourRow label={`${label} colour`} value={value.color} palette={palette} onChange={(color) => onChange({ ...value, color })} />}
    </div>
  );
}

const PATTERNS: Array<readonly [string, string]> = [['', 'None'], ...Object.entries(PARTS.patterns).map(([id, p]) => [id, p.name] as const)];

export function Pattern({ value: p, palette, onChange, jersey }: { value: DesignPattern | undefined; palette: string[]; onChange: (p: DesignPattern | undefined) => void; jersey?: boolean }) {
  const set = (o: Partial<DesignPattern>) => p && onChange({ ...p, ...o });
  return (
    <div className="space-y-2">
      <Choice label="Pattern" value={p?.id ?? ''} options={PATTERNS} onChange={(id) => onChange(id ? { on: 'all', size: 1.5, angle: 0, fill: { kind: 'solid', a: '1' }, opacity: 0.35, ...p, id } : undefined)} />
      {p && (
        <>
          {jersey && (
            <Choice
              label="Where"
              value={p.on}
              options={[
                ['all', 'Whole jersey'],
                ['body', 'Body only'],
                ['sleeves', 'Sleeves only'],
              ]}
              onChange={(on) => set({ on })}
            />
          )}
          <Fill label="Colour" value={p.fill} palette={palette} onChange={(fill) => set({ fill })} />
          <Opacity label="Strength" value={p.opacity} onChange={(opacity) => set({ opacity })} />
          <Slide label="Size" value={p.size} min={0.5} max={5} step={0.1} onChange={(size) => set({ size })} />
          <Slide label="Turn" value={p.angle} min={-180} max={180} step={5} unit="°" onChange={(angle) => set({ angle })} />
        </>
      )}
    </div>
  );
}

/** Bands round a jersey or sock: a list, drawn in order. */
export function Stripes({ value, on, title, palette, max, onChange }: { value: DesignStripe[]; on: 'body' | 'sleeves'; title: string; palette: string[]; max: number; onChange: (s: DesignStripe[]) => void }) {
  const mine = value.map((s, i) => [s, i] as const).filter(([s]) => s.on === on);
  const set = (i: number, o: Partial<DesignStripe>) => onChange(value.map((s, k) => (k === i ? { ...s, ...o } : s)));
  return (
    <Section
      title={title}
      action={
        <button type="button" className="text-xs font-semibold text-blue-300 hover:underline disabled:opacity-40" disabled={value.length >= max} onClick={() => onChange([...value, { on, at: mine.length ? Math.min(95, mine.at(-1)![0].at + 10) : 20, size: 5, fill: { kind: 'solid', a: '1' } }])}>
          Add a stripe
        </button>
      }
    >
      {!mine.length && <p className="text-xs text-ice-400">No stripes.</p>}
      {mine.map(([s, i], n) => (
        <div key={i} className="space-y-1.5 rounded-lg border border-rink-700 p-2">
          <div className="flex items-center justify-between text-xs text-ice-300">
            <span>Stripe {n + 1}</span>
            <button type="button" className="font-semibold text-red-300 hover:underline" onClick={() => onChange(value.filter((_, k) => k !== i))}>
              Remove
            </button>
          </div>
          <Fill label="Colour" plain value={s.fill} palette={palette} onChange={(fill) => set(i, { fill })} />
          <Slide label="Height" value={s.at} min={0} max={100} unit="%" onChange={(at) => set(i, { at })} />
          <Slide label="Width" value={s.size} min={0.3} max={40} step={0.1} onChange={(size) => set(i, { size })} />
        </div>
      ))}
    </Section>
  );
}
