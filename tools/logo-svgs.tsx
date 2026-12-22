/**
 * The web app's team logos as plain SVG, for match/art/build_parts.py to turn into design-library marks.
 * The two team colours come out as #000001 and #000002 so they can be told from the artwork's own.
 *
 *   npx tsx --tsconfig packages/web/tsconfig.json tools/logo-svgs.tsx <out.json>
 */
import { writeFileSync } from 'node:fs';
import { createElement } from 'react';
import { renderToStaticMarkup } from 'react-dom/server';
import { FRANCHISES } from '../packages/sim-core/src/names';
import { TeamLogo } from '../packages/web/src/components/TeamLogo';

const out: Record<string, { name: string; svg: string }> = {};
for (const f of FRANCHISES)
  out[f.abbr] = {
    name: `${f.city} ${f.name}`,
    svg: renderToStaticMarkup(createElement(TeamLogo, { team: { ...f, colors: ['#000001', '#000002'] }, size: 100, wordmark: true })),
  };
writeFileSync(process.argv[2], JSON.stringify(out));
console.log(`${Object.keys(out).length} logos`);
