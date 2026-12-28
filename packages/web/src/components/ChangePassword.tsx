import { useMutation } from '@tanstack/react-query';
import { useState, type FormEvent } from 'react';
import { Field } from '../pages/Login';
import { useTRPC } from '../trpc';
import { Button, ErrorBox, Modal } from './ui';

export function ChangePassword({ username, onClose }: { username: string; onClose: () => void }) {
  const trpc = useTRPC();
  const [current, setCurrent] = useState('');
  const [password, setPassword] = useState('');
  const [again, setAgain] = useState('');
  const change = useMutation(trpc.auth.changePassword.mutationOptions());
  const differs = !!again && again !== password;

  const submit = (e: FormEvent) => {
    e.preventDefault();
    change.mutate({ current, password });
  };

  return (
    <Modal title="Change password" onClose={onClose}>
      {change.isSuccess ? (
        <div className="space-y-4">
          <p className="text-sm text-ice-100" role="status">
            Your password is changed. You're logged out everywhere else, the Windows game included: sign in there again with a new code.
          </p>
          <Button onClick={onClose}>Done</Button>
        </div>
      ) : (
        <form onSubmit={submit} className="space-y-3">
          {/* (Hidden: so a password manager knows whose password this is.) */}
          <input type="text" autoComplete="username" value={username} readOnly hidden />
          <Field label="Current password" type="password" value={current} onChange={setCurrent} autoComplete="current-password" />
          <Field label="New password" type="password" value={password} onChange={setPassword} autoComplete="new-password" placeholder="At least 8 characters" />
          <Field label="New password again" type="password" value={again} onChange={setAgain} autoComplete="new-password" />
          {differs && <p className="text-xs text-warn">The two new passwords aren't the same.</p>}
          <ErrorBox error={change.error} />
          <Button type="submit" disabled={change.isPending || !current || password.length < 8 || again !== password}>
            {change.isPending ? 'Please wait…' : 'Change password'}
          </Button>
        </form>
      )}
    </Modal>
  );
}
