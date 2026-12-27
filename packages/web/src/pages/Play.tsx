/**
 * Play your team's next game yourself: what the game is, what the league is waiting for while someone plays, and a
 * code that signs the Windows game in (for its leagues and for playing online; it has no other way in).
 */
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { Link } from 'react-router-dom';
import { SignIn } from '../components/SignIn';
import { Badge, Button, Card, Empty, ErrorBox, Spinner, TeamChip } from '../components/ui';
import { dayLabel, timeUntil } from '../format';
import { LEVELS } from '../levels';
import { useTRPC } from '../trpc';
import { useLeague } from './LeagueLayout';

/** The match is a page of its own (public/ice): it wants the whole window and all the memory it can get. */
const onTheIce = (leagueId: string, practice = false) => `/ice/index.html?league=${encodeURIComponent(leagueId)}${practice ? '&menu=1' : ''}`;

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
              {(next.state === 'ready' || next.state === 'playing') && (
                <a
                  href={onTheIce(L.id)}
                  className="mt-4 inline-flex items-center justify-center rounded-lg bg-blueline px-5 py-2.5 text-base font-semibold text-white transition hover:bg-blue-500"
                >
                  {next.state === 'playing' ? 'Start it over' : 'Play this game'}
                </a>
              )}
              {next.why && <p className="mt-3 text-sm text-ice-300">{next.why}</p>}
              {next.state === 'played' && (
                <Link to={`/league/${L.id}/simcast`} className="mt-2 inline-block text-sm font-semibold text-blueline hover:underline">
                  Watch it back as a simcast
                </Link>
              )}
            </>
          )}
          <p className="mt-4 text-xs text-ice-400">
            Once you start, nobody can sim the league until your result is in, or for {rules.hours} hour{rules.hours === 1 ? '' : 's'} at most. If you
            leave part way, start the game again before then. The result counts in the standings and stats when the league sims the day.
          </p>
        </Card>
        <HowTo leagueId={L.id} />
        <SignIn />
      </div>
    </div>
  );
}

const KEYS: [string, string, string][] = [
  ['Skate', 'W A S D', 'Left stick'],
  ['Pass, shoot', 'Left, right mouse button', 'A, RT'],
  ['Handle the puck', 'Hold the middle button and move the mouse', 'Right stick'],
  ['Check, poke', 'Space, F', 'B, X'],
  ['Switch player', 'E', 'RB'],
  ['All the controls', 'H, during a game', ''],
];

function HowTo({ leagueId }: { leagueId: string }) {
  return (
    <Card title="Before you start">
      <p className="text-sm text-ice-300">
        It runs here in your browser, on a computer with a mouse and keyboard or a gamepad. The first time it downloads the rink, which takes a minute or so.
      </p>
      <table className="mt-3 w-full text-left text-sm">
        <thead className="text-xs text-ice-400">
          <tr>
            <th className="py-1 font-semibold">Controls</th>
            <th className="py-1 font-semibold">Mouse and keyboard</th>
            <th className="py-1 font-semibold">Gamepad</th>
          </tr>
        </thead>
        <tbody className="divide-y divide-rink-700/60 text-ice-200">
          {KEYS.map(([what, keys, pad]) => (
            <tr key={what}>
              <td className="py-1.5 pr-3 font-semibold text-white">{what}</td>
              <td className="py-1.5 pr-3">{keys}</td>
              <td className="py-1.5">{pad}</td>
            </tr>
          ))}
        </tbody>
      </table>
      <p className="mt-3 text-sm text-ice-300">
        New to it?{' '}
        <a href={onTheIce(leagueId, true)} className="font-semibold text-blueline hover:underline">
          Practise, or play a game that doesn't count
        </a>
      </p>
    </Card>
  );
}
