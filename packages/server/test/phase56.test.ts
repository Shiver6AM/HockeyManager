/**
 * Phase 56: the website hands out the code that signs the Windows game in. It went missing from the page once (stage 15),
 * with the server and the game still counting on it, and nobody could sign in. (Quick games need no account since they go by Unity Relay; friends' leagues do.)
 */
import { readFileSync } from 'node:fs';
import { expect, it } from 'vitest';

it('phase 56: the website gives out a sign-in code where the game says to look', () => {
  const read = (path: string) => readFileSync(new URL(`../../../${path}`, import.meta.url), 'utf8');
  expect(read('packages/web/src/components/SignIn.tsx')).toContain('trpc.play.code.mutationOptions()');
  // (The first page is for people with no team or no league yet.)
  for (const page of ['Leagues', 'Play']) expect(read(`packages/web/src/pages/${page}.tsx`)).toContain('<SignIn />');
  expect(read('match/unity/Assets/Match/Runtime/Ui/LeagueScreen.cs')).toContain("first page has a code for you");
});
