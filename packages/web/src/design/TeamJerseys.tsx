/** A team's three uniforms, on its page. */
import { defaultDesign } from '@hockey-gm/sim-core/src/design';
import { useQuery } from '@tanstack/react-query';
import { useMemo } from 'react';
import { Link } from 'react-router-dom';
import { Card, ErrorBox, Spinner } from '../components/ui';
import { useLeague } from '../pages/LeagueLayout';
import { useTRPC } from '../trpc';
import { PARTS } from './drawing';
import { Gear, Jersey } from './Uniform';

export default function TeamJerseys({ team, mine }: { team: { id: string; abbr: string; name: string }; mine: boolean }) {
  const L = useLeague();
  const trpc = useTRPC();
  const q = useQuery({ ...trpc.design.team.queryOptions({ leagueId: L.id, teamId: team.id, rev: L.designs }), staleTime: Infinity, meta: { fixed: true } });
  const d = useMemo(() => q.data && (q.data.design ?? defaultDesign(PARTS, { abbr: team.abbr, colors: q.data.colors })), [q.data, team.abbr]);
  if (q.error) return <ErrorBox error={q.error} />;
  if (!d) return <Spinner />;
  return (
    <div className="space-y-4">
      {mine && (
        <Link to={`/league/${L.id}/design`} className="inline-flex rounded-lg bg-blueline px-3 py-1.5 text-sm font-semibold text-white hover:bg-blue-500">
          Design your team
        </Link>
      )}
      <div className="grid gap-4 xl:grid-cols-3">
        {(['home', 'away', 'third'] as const).map((w) => (
          <Card key={w} title={d[w].name || w}>
            <div className="grid grid-cols-2 gap-2">
              <Jersey design={d} wear={w} team={team.name} side="front" className="w-full" />
              <Jersey design={d} wear={w} team={team.name} side="back" className="w-full" />
            </div>
            <div className="mt-4 space-y-4">
              <Gear design={d} wear={w} team={team.name} />
              <Gear design={d} wear={w} team={team.name} goalie />
            </div>
          </Card>
        ))}
      </div>
    </div>
  );
}
