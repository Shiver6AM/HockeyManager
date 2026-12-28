import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useState, type FormEvent } from 'react';
import { Field } from '../pages/Login';
import { useTRPC } from '../trpc';
import { Button, ErrorBox, Modal, Spinner } from './ui';

export function ChangePassword({ username, onClose }: { username: string; onClose: () => void }) {
  const trpc = useTRPC();
  const [current, setCurrent] = useState('');
  const [password, setPassword] = useState('');
  const [again, setAgain] = useState('');
  const qc = useQueryClient();
  const passwords = useQuery(trpc.auth.passwords.queryOptions());
  // (Asked before he changes it: an account made while the site wanted no passwords has none yet.)
  const [first, setFirst] = useState(false);
  const has = passwords.data?.mine && !first;
  const change = useMutation(
    trpc.auth.changePassword.mutationOptions({
      onSuccess: () => {
        setFirst(!has);
        void qc.invalidateQueries({ queryKey: trpc.auth.passwords.queryKey() });
      },
    }),
  );
  const title = has ? 'Change password' : 'Set a password';
  const differs = !!again && again !== password;

  const submit = (e: FormEvent) => {
    e.preventDefault();
    change.mutate({ current, password });
  };

  return (
    <Modal title={title} onClose={onClose}>
      {passwords.isLoading ? (
        <Spinner />
      ) : change.isSuccess ? (
        <div className="space-y-4">
          <p className="text-sm text-ice-100" role="status">
            Your password is {has ? 'changed' : 'set'}. You're logged out everywhere else, the Windows game included: sign in there again with a new code.
          </p>
          <Button onClick={onClose}>Done</Button>
        </div>
      ) : (
        <form onSubmit={submit} className="space-y-3">
          {/* (Hidden: so a password manager knows whose password this is.) */}
          <input type="text" autoComplete="username" value={username} readOnly hidden />
          {passwords.data && !passwords.data.required && (
            <p className="text-sm text-ice-300">This site isn't asking for passwords at the moment. Yours will be needed if that changes.</p>
          )}
          {has && <Field label="Current password" type="password" value={current} onChange={setCurrent} autoComplete="current-password" />}
          <Field label="New password" type="password" value={password} onChange={setPassword} autoComplete="new-password" placeholder="At least 8 characters" />
          <Field label="New password again" type="password" value={again} onChange={setAgain} autoComplete="new-password" />
          {differs && <p className="text-xs text-warn">The two new passwords aren't the same.</p>}
          <ErrorBox error={change.error} />
          <Button type="submit" disabled={change.isPending || (has && !current) || password.length < 8 || again !== password}>
            {change.isPending ? 'Please wait…' : title}
          </Button>
        </form>
      )}
    </Modal>
  );
}
