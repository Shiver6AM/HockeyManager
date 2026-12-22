/** Drawing team designs with sim-core's renderer and parts library (big, so it's its own bundle: load with import()). */
import type { DesignLayer } from '@hockey-gm/sim-core/src/contract';
import { Artist, drawingSvg } from '@hockey-gm/sim-core/src/design';
import { DESIGN_PARTS as PARTS } from '@hockey-gm/sim-core/src/design-library';

export { PARTS };

/** A logo as the inside of a 100 x 100 SVG. */
export function logoSvg(palette: string[], layers: DesignLayer[], id: string): string {
  return drawingSvg(new Artist(PARTS, palette).logo(layers), id);
}
