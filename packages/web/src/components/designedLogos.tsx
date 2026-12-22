/**
 * The logos managers have made for their teams (the design editor), for TeamLogo to use wherever a team shows up.
 * Nothing is asked for, and the drawing code isn't even loaded, until some team in the league has one.
 */
import type { DesignLayer } from '@hockey-gm/sim-core/src/contract';
import { useQuery } from '@tanstack/react-query';
import { createContext, useContext, useMemo, type ReactNode } from 'react';
import { useTRPC } from '../trpc';

const Logos = createContext<ReadonlyMap<string, string>>(new Map());

export function DesignedLogos({ leagueId, rev, children }: { leagueId: string; rev: number; children: ReactNode }) {
  const trpc = useTRPC();
  const forever = { enabled: rev > 0, staleTime: Infinity, meta: { fixed: true }, placeholderData: <T,>(before: T) => before };
  const logos = useQuery({ ...trpc.design.logos.queryOptions({ leagueId, rev }), ...forever });
  const draw = useQuery({ queryKey: ['design-drawing'], queryFn: () => import('../design/drawing'), ...forever });
  const made = useMemo(() => {
    const out = new Map<string, string>();
    if (rev && logos.data && draw.data)
      for (const [abbr, d] of Object.entries(logos.data)) out.set(abbr, draw.data.logoSvg(d.palette, d.logo as DesignLayer[], MARK));
    return out;
  }, [rev, logos.data, draw.data]);
  return <Logos.Provider value={made}>{children}</Logos.Provider>;
}

/** Stands in for the page-unique part of gradient names. */
const MARK = '__logo__';

/** A team's own logo as the inside of a 100 x 100 SVG, if it has one. `id` must be unique on the page. */
export function useDesignedLogo(abbr: string, id: string): string | undefined {
  return useContext(Logos).get(abbr)?.replaceAll(MARK, `dl${id}`);
}
