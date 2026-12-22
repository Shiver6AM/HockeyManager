/** Design your team: its colours, logo and three uniforms. The playable game draws the same design on the players. */
import type { TeamDesign } from '@hockey-gm/sim-core/src/contract';
import { defaultDesign, designErrors } from '@hockey-gm/sim-core/src/design';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useEffect, useMemo, useState } from 'react';
import { Link } from 'react-router-dom';
import { Button, Card, cx, ErrorBox, Spinner } from '../components/ui';
import { logoSvg, PARTS } from '../design/drawing';
import { ArtTab, ColoursTab, GearTab, GoalieTab, JerseyTab, LogoTab, ShareTab, type Dress, type Edit } from '../design/tabs';
import { Gear, Jersey, type Wear } from '../design/Uniform';
import { useTRPC } from '../trpc';
import { useLeague } from './LeagueLayout';

const WEARS: Array<[Wear, string]> = [
  ['home', 'Home'],
  ['away', 'Away'],
  ['third', 'Third'],
];
const TABS = [
  ['colours', 'Colours'],
  ['logo', 'Logo'],
  ['jersey', 'Jersey'],
  ['art', 'Jersey art'],
  ['gear', 'Player gear'],
  ['goalie', 'Goalie'],
  ['share', 'Share'],
] as const;
type Tab = (typeof TABS)[number][0];

export default function DesignPage() {
  const L = useLeague();
  const trpc = useTRPC();
  const team = L.teams.find((t) => t.id === L.myTeamId);
  // (The revision it was opened at: a change elsewhere in the league must not reload the editor under you.)
  const [rev] = useState(L.designs);
  const q = useQuery({
    ...trpc.design.team.queryOptions({ leagueId: L.id, teamId: team?.id ?? '', rev }),
    enabled: !!team,
    staleTime: Infinity,
    meta: { fixed: true },
  });
  if (!team) return <ErrorBox error={new Error('You need a team first: managers design their own.')} />;
  if (q.error) return <ErrorBox error={q.error} />;
  if (!q.data) return <Spinner />;
  const first = defaultDesign(PARTS, { abbr: team.abbr, colors: q.data.colors });
  return <Editor key={team.id} leagueId={L.id} team={team} first={first} saved={q.data.design ?? first} />;
}

interface Steps {
  before: TeamDesign[];
  now: TeamDesign;
  after: TeamDesign[];
  what: string;
  when: number;
}

const typing = (e: KeyboardEvent) => {
  const t = e.target as HTMLElement;
  return t instanceof HTMLTextAreaElement || (t instanceof HTMLInputElement && t.type === 'text');
};

function Editor({ leagueId, team, first, saved }: { leagueId: string; team: { id: string; name: string }; first: TeamDesign; saved: TeamDesign }) {
  const trpc = useTRPC();
  const qc = useQueryClient();
  const [s, setS] = useState<Steps>({ before: [], now: saved, after: [], what: '', when: 0 });
  const [kept, setKept] = useState(() => JSON.stringify(saved));
  const [tab, setTab] = useState<Tab>('colours');
  const [wear, setWear] = useState<Wear>('home');
  const d = s.now;
  const text = JSON.stringify(d);
  const original = JSON.stringify(first);
  const changed = text !== kept;
  const problem = useMemo(() => designErrors(d, PARTS)[0], [d]);
  const save = useMutation(trpc.design.save.mutationOptions({ onSuccess: () => qc.invalidateQueries({ queryKey: trpc.leagues.overview.queryKey({ leagueId }) }) }));

  /** Change the design. Steps of one drag (the same `what`, close together) are undone together. */
  const put = (next: TeamDesign, what: string) =>
    setS((o) => {
      const when = Date.now();
      const same = o.what === what && when - o.when < 900 && o.before.length > 0;
      return { before: same ? o.before : [...o.before.slice(-99), o.now], now: next, after: [], what, when };
    });
  const undo = () => setS((o) => (o.before.length ? { before: o.before.slice(0, -1), now: o.before.at(-1)!, after: [o.now, ...o.after], what: '', when: 0 } : o));
  const redo = () => setS((o) => (o.after.length ? { before: [...o.before, o.now], now: o.after[0], after: o.after.slice(1), what: '', when: 0 } : o));
  const edit: Edit = (what, fn) => {
    const next = structuredClone(d);
    fn(next);
    // (Through JSON: a choice that was taken away is left out, not kept as undefined.)
    put(JSON.parse(JSON.stringify(next)) as TeamDesign, what);
  };
  const dress: Dress = (what, fn) => edit(`${wear} ${what}`, (o) => fn(o[wear]));

  useEffect(() => {
    const keys = (e: KeyboardEvent) => {
      if (!(e.ctrlKey || e.metaKey) || typing(e)) return;
      const k = e.key.toLowerCase();
      if (k === 'z' && !e.shiftKey) undo();
      else if (k === 'y' || k === 'z') redo();
      else return;
      e.preventDefault();
    };
    window.addEventListener('keydown', keys);
    return () => window.removeEventListener('keydown', keys);
  }, []);
  useEffect(() => {
    if (!changed) return;
    const stay = (e: BeforeUnloadEvent) => e.preventDefault();
    window.addEventListener('beforeunload', stay);
    return () => window.removeEventListener('beforeunload', stay);
  }, [changed]);

  const one = { d, wear, team: team.name, dress };
  return (
    <div className="space-y-4">
      <div className="flex flex-wrap items-center gap-3">
        <div className="mr-auto">
          <h1 className="font-display text-2xl font-semibold tracking-wide text-white uppercase">Design the {team.name}</h1>
          <p className="text-sm text-ice-400">
            Everyone in the league sees it, and your players wear it in the playable game.{' '}
            <Link className="text-blue-300 hover:underline" to={`/league/${leagueId}/team/${team.id}`}>
              Back to the team
            </Link>
          </p>
        </div>
        <Button variant="secondary" onClick={undo} disabled={!s.before.length}>
          Undo
        </Button>
        <Button variant="secondary" onClick={redo} disabled={!s.after.length}>
          Redo
        </Button>
        <Button variant="secondary" onClick={() => put(first, 'original')} disabled={text === original}>
          Original look
        </Button>
        <Button disabled={!changed || !!problem || save.isPending} onClick={() => save.mutate({ leagueId, json: text === original ? null : text }, { onSuccess: () => setKept(text) })}>
          {save.isPending ? 'Saving…' : changed ? 'Save' : 'Saved'}
        </Button>
      </div>
      {save.error && <ErrorBox error={save.error} />}
      {problem && <ErrorBox error={new Error(`This can't be saved yet. ${problem}`)} />}

      <div className="grid gap-4 lg:grid-cols-[minmax(0,1fr)_minmax(22rem,30rem)]">
        <Card className="self-start lg:sticky lg:top-28">
          <div className="mb-3 flex items-center gap-1">
            {WEARS.map(([w, name]) => (
              <button
                key={w}
                type="button"
                aria-pressed={wear === w}
                onClick={() => setWear(w)}
                className={cx('rounded-md px-3 py-1 text-sm font-semibold', wear === w ? 'bg-rink-600 text-white' : 'text-ice-400 hover:text-ice-100')}
              >
                {name}
              </button>
            ))}
            <LogoView design={d} />
          </div>
          <div className="mx-auto grid max-w-5xl grid-cols-2 gap-2">
            <Jersey design={d} wear={wear} team={team.name} side="front" className="w-full" />
            <Jersey design={d} wear={wear} team={team.name} side="back" className="w-full" />
          </div>
          <div className="mt-4">
            <Gear design={d} wear={wear} team={team.name} goalie={tab === 'goalie'} />
          </div>
        </Card>

        <Card>
          <div className="mb-3 flex flex-wrap gap-1 border-b border-rink-700 pb-3 text-sm">
            {TABS.map(([k, name]) => (
              <button key={k} type="button" aria-pressed={tab === k} onClick={() => setTab(k)} className={cx('rounded-md px-3 py-1 font-semibold', tab === k ? 'bg-rink-600 text-white' : 'text-ice-400 hover:text-ice-100')}>
                {name}
              </button>
            ))}
          </div>
          <div className="space-y-4">
            {(tab === 'jersey' || tab === 'art' || tab === 'gear' || tab === 'goalie') && (
              <p className="text-xs text-ice-400">
                Editing the <strong className="text-ice-100">{wear}</strong> uniform. Switch uniforms above the preview.
              </p>
            )}
            {tab === 'colours' && <ColoursTab d={d} wear={wear} team={team.name} edit={edit} onUse={(x) => put(x, 'colour removed')} />}
            {tab === 'logo' && <LogoTab d={d} edit={edit} />}
            {tab === 'jersey' && <JerseyTab {...one} />}
            {tab === 'art' && <ArtTab key={wear} {...one} />}
            {tab === 'gear' && <GearTab {...one} />}
            {tab === 'goalie' && <GoalieTab key={wear} {...one} />}
            {tab === 'share' && <ShareTab d={d} onUse={(x) => put(x, 'code')} />}
          </div>
        </Card>
      </div>
    </div>
  );
}

function LogoView({ design }: { design: TeamDesign }) {
  const html = useMemo(() => logoSvg(design.palette, design.logo, 'view'), [design.palette, design.logo]);
  return <svg viewBox="-2 -2 104 104" className="ml-auto h-16 w-16" role="img" aria-label="Logo" dangerouslySetInnerHTML={{ __html: html }} />;
}
