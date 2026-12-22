/**
 * Play your team's next game yourself, in the desktop app: what the game is, a code that signs the app in, and
 * what the league is waiting for while someone plays.
 */
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { Link } from 'react-router-dom';
import { Badge, Button, Card, Empty, ErrorBox, Spinner, TeamChip } from '../components/ui';
import { dayLabel, timeUntil } from '../format';
import { LEVELS } from '../levels';
import { useTRPC } from '../trpc';
import { useLeague } from './LeagueLayout';

export function PlayPage() {
  const L = useLeague();
  const trpc = useTRPC();
  const qc = useQueryClient();
  const status = useQuery(trpc.play.status.queryOptions({ leagueId: L.id }));
  const release = useMutation(trpc.play.release.mutationOptions({ onSuccess: () => qc.invalidateQueries() }));
  const [giving, setGiving] = useState<number | null>(null);
  if (status.error) return <ErrorBox error={status.error} />;
  if (!status.data) return <Spinner />;
  const { next, playing, rules, canRelease } = status.data;
  const mine = L.teams.find((t) => t.id === L.myTeamId);
  return (
    <div className="space-y-5">
      <h1 className="font-display text-2xl font-semibold tracking-wide text-white uppercase">Play a game yourself</h1>

      {playing.length > 0 && (
        <Card title="On the ice now">
          <ul className="divide-y divide-rink-700/60">
            {playing.map((p) => (
              <li key={p.gameId} className="flex flex-wrap items-center gap-3 py-2 text-sm">
                <TeamChip team={p.team} />
                <span className="flex-1 text-ice-200">
                  <span className="font-semibold text-white">{p.mine ? 'You are' : `${p.by} is`}</span> playing on {LEVELS[p.difficulty]}
                  {p.starts > 1 && <span className="text-ice-400"> (started {p.starts} times)</span>}. The league waits until{' '}
                  {new Date(p.until).toLocaleTimeString([], { hour: 'numeric', minute: '2-digit' })} ({timeUntil(p.until)}).
                </span>
                {(p.mine || canRelease) &&
                  (giving === p.gameId ? (
                    <span className="flex gap-2">
                      <Button variant="danger" disabled={release.isPending} onClick={() => release.mutate({ leagueId: L.id, gameId: p.gameId }, { onSettled: () => setGiving(null) })}>
                        Yes, sim it instead
                      </Button>
                      <Button variant="ghost" onClick={() => setGiving(null)}>
                        Cancel
                      </Button>
                    </span>
                  ) : (
                    <Button variant="ghost" onClick={() => setGiving(p.gameId)} title="The game can't be played after this">
                      Sim it instead…
                    </Button>
                  ))}
              </li>
            ))}
          </ul>
          <ErrorBox error={release.error} />
        </Card>
      )}

      <div className="grid gap-5 lg:grid-cols-2">
        <Card title="Your next game">
          {!mine ? (
            <Empty>Claim a team to play its games.</Empty>
          ) : !next ? (
            <Empty>{L.phase === 'offseason' ? 'No games in the offseason.' : 'No game is set for your team yet.'}</Empty>
          ) : (
            <>
              <div className="flex items-center gap-3">
                <TeamChip team={next.opponent} />
                <div>
                  <p className="font-semibold text-white">
                    {next.side === 'home' ? `${next.opponent.city} at ${mine.city}` : `${mine.city} at ${next.opponent.city}`}
                  </p>
                  <p className="text-xs text-ice-400">
                    {dayLabel(L.season, next.day, { weekday: 'long', month: 'long', day: 'numeric' })}
                    {next.playoff && ` · Playoffs, game ${next.gameNumber}`}
                  </p>
                </div>
                <span className="ml-auto">
                  {next.state === 'ready' ? <Badge tone="good">Ready to play</Badge> : next.state === 'playing' ? <Badge tone="info">In play</Badge> : null}
                </span>
              </div>
              {next.why && <p className="mt-3 text-sm text-ice-300">{next.why}</p>}
              {next.state === 'played' && (
                <Link to={`/league/${L.id}/simcast`} className="mt-2 inline-block text-sm font-semibold text-blueline hover:underline">
                  Watch it back as a simcast
                </Link>
              )}
            </>
          )}
          <p className="mt-4 text-xs text-ice-400">
            Once you start, nobody can sim the league until your result is in, or for {rules.hours} hour{rules.hours === 1 ? '' : 's'} at most. If the app
            closes part way, start the game again before then. The result counts in the standings and stats when the league sims the day.
          </p>
        </Card>
        <SignIn />
      </div>
    </div>
  );
}

/** A one-time code for the desktop app. */
function SignIn() {
  const trpc = useTRPC();
  const code = useMutation(trpc.play.code.mutationOptions());
  const server = window.location.origin;
  return (
    <Card title="Sign the desktop app in">
      <ol className="list-decimal space-y-1 pl-5 text-sm text-ice-300">
        <li>Open Hockey GM on your computer and choose “League game”.</li>
        <li>
          Type this address: <span className="font-mono text-white select-all">{server}</span>
        </li>
        <li>Get a code here and type it in. You only do this once per computer.</li>
      </ol>
      {code.data && (
        <div className="mt-4">
          <p aria-label="Sign-in code" className="inline-block rounded-lg border border-dashed border-rink-500 bg-rink-850 px-4 py-2 font-mono text-3xl tracking-[0.2em] text-white select-all">
            {code.data.code}
          </p>
          <p className="mt-1 text-xs text-warn">Good for {code.data.minutes} minutes, once. It signs in as you, so don't share it.</p>
        </div>
      )}
      <Button className="mt-4" disabled={code.isPending} onClick={() => code.mutate()}>
        {code.data ? 'Get another code' : 'Get a code'}
      </Button>
      <ErrorBox error={code.error} />
    </Card>
  );
}
