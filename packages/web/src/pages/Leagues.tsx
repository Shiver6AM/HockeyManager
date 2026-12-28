import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { Link, useLocation, useNavigate } from 'react-router-dom';
import { ChangePassword } from '../components/ChangePassword';
import { SignIn } from '../components/SignIn';
import { Badge, Button, Card, Empty, ErrorBox, Spinner, TeamChip } from '../components/ui';
import { dayLabel, PHASE_LABEL } from '../format';
import { useTRPC } from '../trpc';
import { Field } from './Login';

export function LeaguesPage() {
  const trpc = useTRPC();
  const qc = useQueryClient();
  const nav = useNavigate();
  const me = useQuery(trpc.auth.me.queryOptions());
  const leagues = useQuery(trpc.leagues.mine.queryOptions());
  const [name, setName] = useState('');
  const [code, setCode] = useState('');
  const [start, setStart] = useState<'re-sign' | 'draft' | 'season'>('re-sign');
  const [fantasy, setFantasy] = useState(false);
  const create = useMutation(trpc.leagues.create.mutationOptions({ onSuccess: (r) => nav(`/league/${r.id}/teams`) }));
  const join = useMutation(trpc.leagues.join.mutationOptions({ onSuccess: (r) => nav(`/league/${r.id}/teams`) }));
  const logout = useMutation(trpc.auth.logout.mutationOptions({ onSuccess: () => qc.resetQueries() }));
  // Arriving from a league that was just deleted.
  const notice = (useLocation().state as { notice?: string } | null)?.notice;
  const [changing, setChanging] = useState(false);
  const [noticeShown, setNoticeShown] = useState(true);

  return (
    <div className="mx-auto max-w-4xl px-4 py-8">
      <header className="mb-8 flex items-center justify-between">
        <div>
          <h1 className="font-display text-2xl font-semibold tracking-wide text-white uppercase">Your leagues</h1>
          <p className="text-sm text-ice-400">Signed in as {me.data?.displayName}</p>
        </div>
        <div className="flex gap-2">
          <Button variant="ghost" onClick={() => setChanging(true)}>
            Change password
          </Button>
          <Button variant="ghost" onClick={() => logout.mutate()}>
            Log out
          </Button>
        </div>
      </header>

      {changing && <ChangePassword username={me.data?.username ?? ''} onClose={() => setChanging(false)} />}

      {notice && noticeShown && (
        <div className="mb-6 flex items-start justify-between gap-3 rounded-lg border border-warn/40 bg-warn/10 px-4 py-3 text-sm text-ice-100" role="status">
          <span>{notice}</span>
          <button className="text-ice-400 hover:text-white" onClick={() => setNoticeShown(false)} aria-label="Dismiss">
            ✕
          </button>
        </div>
      )}

      {leagues.isLoading ? (
        <Spinner />
      ) : leagues.data?.length ? (
        <div className="mb-8 grid gap-3 sm:grid-cols-2">
          {leagues.data.map((l) => (
            <Link
              key={l.id}
              to={`/league/${l.id}`}
              className="group rounded-xl border border-rink-700 bg-rink-900 p-4 transition hover:border-rink-500 hover:bg-rink-850"
            >
              <div className="flex items-start justify-between gap-3">
                <div>
                  <h2 className="font-semibold text-white group-hover:underline">{l.name}</h2>
                  <p className="mt-0.5 text-xs text-ice-400">
                    {l.season}-{String(l.season + 1).slice(2)} · {PHASE_LABEL[l.phase]} · {dayLabel(l.season, l.day)}
                  </p>
                </div>
                {l.myTeam ? <TeamChip team={l.myTeam} /> : <Badge tone="warn">No team</Badge>}
              </div>
              <div className="mt-3 flex gap-2 text-xs text-ice-400">
                <span>{l.members} managers</span>
                {l.isCommissioner && <Badge tone="info">Commissioner</Badge>}
              </div>
            </Link>
          ))}
        </div>
      ) : (
        <Card className="mb-8">
          <Empty>You're not in any leagues yet. Create one or join with an invite code.</Empty>
        </Card>
      )}

      <div className="grid gap-4 sm:grid-cols-2">
        <Card title="Create a league">
          <form
            className="space-y-3"
            onSubmit={(e) => {
              e.preventDefault();
              create.mutate({ name, start, fantasy });
            }}
          >
            <Field label="League name" value={name} onChange={setName} placeholder="e.g. Friday Night Hockey" />
            <fieldset className="space-y-1.5">
              <legend className="mb-1 text-[11px] font-semibold tracking-wider text-ice-500 uppercase">Start</legend>
              {(
                [
                  ['re-sign', 'Offseason: the week before free agency', 'The draft just happened. Re-sign your players, then chase free agents.'],
                  ['draft', 'Offseason: the entry draft', 'Start on draft day, then re-sign and free agency.'],
                  ['season', 'Opening night', 'Rosters are set; the 82-game season starts right away.'],
                ] as const
              ).map(([v, label, help]) => (
                <label key={v} className="flex cursor-pointer items-start gap-2 rounded-md p-1.5 hover:bg-rink-850">
                  <input type="radio" name="start" className="mt-1" checked={start === v} onChange={() => setStart(v)} />
                  <span>
                    <span className="text-sm text-ice-100">{label}</span>
                    {v === 're-sign' && <span className="ml-1.5 text-[11px] text-ice-500">(default)</span>}
                    <span className="block text-xs text-ice-500">{help}</span>
                  </span>
                </label>
              ))}
            </fieldset>
            <label className="flex cursor-pointer items-start gap-2 rounded-md border border-rink-700 p-2 hover:bg-rink-850">
              <input type="checkbox" className="mt-1" checked={fantasy} onChange={(e) => setFantasy(e.target.checked)} />
              <span>
                <span className="text-sm text-ice-100">Fantasy draft</span>
                <span className="block text-xs text-ice-500">
                  Every player goes into one pool and the 32 teams draft new rosters (23 rounds, snake order) before the league starts. Managers claim teams
                  first, then the commissioner starts the draft.
                </span>
              </span>
            </label>
            <p className="text-xs text-ice-400">Generates 32 teams. You'll be the commissioner; pick your advance mode in settings.</p>
            <ErrorBox error={create.error} />
            <Button type="submit" disabled={create.isPending || name.trim().length < 3}>
              {create.isPending ? 'Generating league…' : 'Create league'}
            </Button>
          </form>
        </Card>
        <Card title="Join a league">
          <form
            className="space-y-3"
            onSubmit={(e) => {
              e.preventDefault();
              join.mutate({ inviteCode: code });
            }}
          >
            <Field label="Invite code" value={code} onChange={setCode} placeholder="8-character code from your commissioner" />
            <ErrorBox error={join.error} />
            <Button type="submit" variant="secondary" disabled={join.isPending || code.trim().length < 4}>
              Join league
            </Button>
          </form>
        </Card>
        <ImportLeague />
        <SignIn />
      </div>
    </div>
  );
}

/** Bring a league back from its export file (League settings → Download league data). */
function ImportLeague() {
  const nav = useNavigate();
  const qc = useQueryClient();
  const [file, setFile] = useState<File | null>(null);
  const [name, setName] = useState('');
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const submit = async () => {
    if (!file) return;
    setBusy(true);
    setError(null);
    try {
      const res = await fetch(`/api/leagues/import${name.trim() ? `?name=${encodeURIComponent(name.trim())}` : ''}`, {
        method: 'POST',
        credentials: 'include',
        headers: { 'content-type': 'application/octet-stream' },
        body: file,
      });
      const body = (await res.json().catch(() => ({}))) as { id?: string; error?: string; message?: string };
      if (!res.ok || !body.id) throw new Error(body.error ?? body.message ?? `Import failed (${res.status})`);
      await qc.invalidateQueries();
      nav(`/league/${body.id}/teams`);
    } catch (e) {
      setError((e as Error).message);
    } finally {
      setBusy(false);
    }
  };
  return (
    <Card title="Import a league">
      <div className="space-y-3">
        <p className="text-sm text-ice-300">
          Rebuild a league from the file its commissioner downloaded (League settings → Download league data), to restore it or start a copy. You become
          its commissioner. Accounts aren't in the file, so teams that had managers go back to the AI until people join and claim them, and past box
          scores aren't included.
        </p>
        <label className="block text-sm text-ice-200">
          League file
          <input
            type="file"
            accept=".json,.gz,application/json,application/gzip"
            className="mt-1 block w-full text-sm text-ice-300 file:mr-3 file:rounded-md file:border-0 file:bg-rink-700 file:px-3 file:py-1.5 file:font-semibold file:text-ice-50 hover:file:bg-rink-600"
            onChange={(e) => setFile(e.target.files?.[0] ?? null)}
          />
        </label>
        <Field label="Name (optional)" value={name} onChange={setName} placeholder="Keep the league's own name" />
        {error && <p className="rounded-lg border border-goal/40 bg-goal/10 px-3 py-2 text-sm text-red-200">{error}</p>}
        <Button variant="secondary" disabled={!file || busy} onClick={() => void submit()}>
          {busy ? 'Importing…' : 'Import league'}
        </Button>
      </div>
    </Card>
  );
}
