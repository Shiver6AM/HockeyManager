/** A uniform as it looks on a rack: the jersey front and back, and the rest of the gear beside it. */
import type { TeamDesign } from '@hockey-gm/sim-core/src/contract';
import { drawingSvg, Kit, SHEET, type Drawing } from '@hockey-gm/sim-core/src/design';
import { useId, useMemo } from 'react';
import { PARTS } from './drawing';

export type Wear = 'home' | 'away' | 'third';

/** Part of a flat sheet, as wide and tall as given, centred on `at`. */
function Cut({ d, id, at, w, h, x, y, scale = 1 }: { d: Drawing[]; id: string; at: number; w: number; h: number; x: number; y: number; scale?: number }) {
  const html = useMemo(() => d.map((o, i) => drawingSvg(o, `${id}${i}`)).join(''), [d, id]);
  return <svg x={x} y={y} width={w * scale} height={h * scale} viewBox={`${at - w / 2} 0 ${w} ${h}`} dangerouslySetInnerHTML={{ __html: html }} />;
}

const TORSO = 'M56 7Q65 13 74 7L92 13Q94 24 93 36L94 82Q65 87 36 82L37 36Q36 24 38 13Z';
const SLEEVE = 'M-10 0Q0 -4 10 0L9 60Q0 62 -9 60Z';

export function Jersey({ design, wear, team, side, name = 'PLAYER', number = '19', className }: { design: TeamDesign; wear: Wear; team: string; side: 'front' | 'back'; name?: string; number?: string; className?: string }) {
  const id = `j${useId().replace(/[^a-zA-Z0-9]/g, '')}`;
  const kit = useMemo(() => new Kit(PARTS, design, design[wear], team), [design, wear, team]);
  const body = useMemo(() => [kit.body(), ...(side === 'back' ? [kit.letters(name, number)] : [])], [kit, side, name, number]);
  const sleeve = useMemo(() => [kit.sleeve(), kit.sleeveNumber(number)], [kit, number]);
  const collar = kit.colour(design[wear].jersey.collar);
  return (
    <svg viewBox="4 2 122 86" className={className} role="img" aria-label={`${design[wear].name || wear} jersey, ${side}`}>
      <defs>
        <clipPath id={`${id}t`}>
          <path d={TORSO} />
        </clipPath>
        <clipPath id={`${id}s`}>
          <path d={SLEEVE} />
        </clipPath>
        <linearGradient id={`${id}l`}>
          <stop offset="0" stopColor="#000" stopOpacity=".28" />
          <stop offset=".25" stopColor="#000" stopOpacity="0" />
          <stop offset=".6" stopColor="#fff" stopOpacity=".05" />
          <stop offset="1" stopColor="#000" stopOpacity=".28" />
        </linearGradient>
      </defs>
      {[-1, 1].map((s) => (
        <g key={s} transform={`translate(${65 + s * 18} 18) rotate(${-s * 28})`}>
          <g clipPath={`url(#${id}s)`}>
            <Cut d={sleeve} id={`${id}${s < 0 ? 'a' : 'b'}`} at={SHEET.sleeve[0] / 2 - s * 4} w={22} h={62} x={-11} y={-2} />
            <rect x="-11" y="-4" width="22" height="68" fill={`url(#${id}l)`} />
          </g>
          <path d={SLEEVE} fill="none" stroke="#000" strokeOpacity=".45" strokeWidth=".5" />
        </g>
      ))}
      <g clipPath={`url(#${id}t)`}>
        <Cut d={body} id={`${id}c`} at={side === 'front' ? SHEET.front : SHEET.back} w={60} h={80} x={35} y={7} />
        <rect x="35" y="5" width="60" height="84" fill={`url(#${id}l)`} />
      </g>
      <path d={TORSO} fill="none" stroke="#000" strokeOpacity=".45" strokeWidth=".5" />
      {side === 'front' && <path d="M56 7Q65 3 74 7Q65 13 56 7Z" fill="#000" fillOpacity=".55" />}
      <path d={side === 'front' ? 'M56 7Q65 13 74 7' : 'M56 7Q65 13 74 7Q65 5 56 7Z'} fill={side === 'front' ? 'none' : collar} stroke={collar} strokeWidth="2.6" strokeLinejoin="round" strokeLinecap="round" />
    </svg>
  );
}

/** One flat piece of gear with rounded corners. */
function Piece({ label, d, at, w, h, height, round = 3, shape }: { label: string; d: Drawing[]; at: number; w: number; h: number; height: number; round?: number; shape?: string }) {
  const id = `p${useId().replace(/[^a-zA-Z0-9]/g, '')}`;
  return (
    <figure className="text-center">
      <svg viewBox={`0 0 ${w} ${h}`} height={height} width={(height * w) / h} className="mx-auto overflow-hidden" style={{ borderRadius: shape ? 0 : round * 2 }} role="img" aria-label={label}>
        {shape && (
          <clipPath id={`${id}clip`}>
            <path d={shape} />
          </clipPath>
        )}
        <g clipPath={shape && `url(#${id}clip)`}>
          <Cut d={d} id={id} at={at} w={w} h={h} x={0} y={0} />
        </g>
      </svg>
      <figcaption className="mt-1 text-[11px] text-ice-400">{label}</figcaption>
    </figure>
  );
}

/** Socks, pants, gloves, helmet and stick, or the goalie's pads and mask. */
export function Gear({ design, wear, team, goalie }: { design: TeamDesign; wear: Wear; team: string; goalie?: boolean }) {
  const u = design[wear];
  const kit = useMemo(() => new Kit(PARTS, design, u, team), [design, u, team]);
  const d = useMemo(() => ({ socks: [kit.socks()], pants: [kit.pants()], pad: [kit.gear('pad')], blocker: [kit.gear('blocker')], trapper: [kit.gear('trapper')], mask: [kit.mask()] }), [kit]);
  const c = (x: string) => kit.colour(x);
  if (goalie)
    return (
      <div className="flex flex-wrap items-end justify-center gap-x-3 gap-y-2">
        <Piece label="Mask" d={d.mask} at={SHEET.mask[0] / 2} w={SHEET.mask[0]} h={SHEET.mask[1]} height={64} round={8} />
        <Piece label="Pads" d={d.pad} at={SHEET.pad[0] / 2} w={30} h={SHEET.pad[1]} height={110} round={4} />
        <Piece label="Blocker" d={d.blocker} at={SHEET.blocker[0] / 2} w={22} h={SHEET.blocker[1]} height={64} />
        <Piece label="Glove" d={d.trapper} at={SHEET.trapper[0] / 2} w={SHEET.trapper[0]} h={SHEET.trapper[1]} height={64} round={12} />
      </div>
    );
  return (
    <div className="flex flex-wrap items-end justify-center gap-x-3 gap-y-2">
      <figure className="text-center">
        <svg viewBox="0 0 44 34" height={64} className="mx-auto" role="img" aria-label="Helmet">
          <path d="M4 24Q2 4 22 3Q41 4 41 22L40 27L31 27L29 21L9 23L8 27L4 27Z" fill={c(u.helmet)} stroke="#8a9bb4" strokeOpacity=".5" />
          <path d="M12 9Q21 5 31 9M16 14L27 14" stroke="#000" strokeOpacity=".3" strokeWidth="1.5" fill="none" />
        </svg>
        <figcaption className="mt-1 text-[11px] text-ice-400">Helmet</figcaption>
      </figure>
      <figure className="text-center">
        <svg viewBox="0 0 36 44" height={64} className="mx-auto" role="img" aria-label="Gloves">
          <path d="M7 2L29 2L30 15L6 15Z" fill={c(u.gloves.cuff)} stroke="#000" strokeOpacity=".5" />
          <path d="M6 15L30 15L31 38Q18 44 7 38L2 26Z" fill={c(u.gloves.base)} stroke="#000" strokeOpacity=".5" />
          {[19, 25.5, 32].map((y) => (
            <rect key={y} x="9" y={y} width="20" height="4.6" rx="2" fill={c(u.gloves.rolls)} stroke="#000" strokeOpacity=".35" strokeWidth=".6" />
          ))}
        </svg>
        <figcaption className="mt-1 text-[11px] text-ice-400">Gloves</figcaption>
      </figure>
      <Piece label="Pants" d={d.pants} at={SHEET.pants[0] / 2} w={44} h={SHEET.pants[1]} height={64} shape="M4 0H40L44 33Q34 36 24 34L22 13L20 34Q10 36 0 33Z" />
      <Piece label="Socks" d={d.socks} at={SHEET.sock[0] / 2} w={18} h={SHEET.sock[1]} height={90} />
      <figure className="text-center">
        <svg viewBox="0 0 40 30" height={64} className="mx-auto" role="img" aria-label="Skates">
          <path d="M10 2L24 2L25 11L35 15Q38 17 37 20L9 20Q7 10 10 2Z" fill={c(u.skates)} stroke="#8a9bb4" strokeOpacity=".7" strokeWidth=".7" />
          <path d="M9 20L37 20L34 25L12 25Z" fill={c(u.holders)} stroke="#000" strokeOpacity=".5" strokeWidth=".7" />
          <path d="M8 26.5L38 26.5" stroke="#cfd6de" strokeWidth="1.6" />
        </svg>
        <figcaption className="mt-1 text-[11px] text-ice-400">Skates</figcaption>
      </figure>
      <figure className="text-center">
        <svg viewBox="0 0 26 90" height={90} className="mx-auto" role="img" aria-label="Stick">
          <path d="M20 2L11 78L3 86" stroke="#8a9bb4" strokeWidth="6.4" strokeLinecap="round" strokeLinejoin="round" fill="none" strokeOpacity=".55" />
          <path d="M20 2L11 78" stroke={c(u.stick.shaft)} strokeWidth="3" />
          <path d="M11 78L3 86" stroke={c(u.stick.tape)} strokeWidth="5" strokeLinecap="round" />
          <path d="M20 2L19 13" stroke={c(u.stick.tape)} strokeWidth="3.4" />
        </svg>
        <figcaption className="mt-1 text-[11px] text-ice-400">Stick</figcaption>
      </figure>
    </div>
  );
}
