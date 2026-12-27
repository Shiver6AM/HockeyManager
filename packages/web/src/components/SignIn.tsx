import { useMutation } from '@tanstack/react-query';
import { useTRPC } from '../trpc';
import { Button, Card, ErrorBox } from './ui';

/** A one-time code for the Windows game: it has no other way to sign in. On the first page too, for people with no team or no league yet. */
export function SignIn() {
  const trpc = useTRPC();
  const code = useMutation(trpc.play.code.mutationOptions());
  return (
    <Card title="Sign in to the Windows game">
      <ol className="list-decimal space-y-1 pl-5 text-sm text-ice-300">
        <li>Open Hockey GM on your computer and choose “Friends' leagues” or “Play online”.</li>
        <li>
          Type this address: <span className="font-mono text-white select-all">{window.location.origin}</span>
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
