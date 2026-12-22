/** Team designs: logos and uniforms managers make for their own teams (match/README.md, stage 9.6). */
import { DESIGN_LIMITS, designErrors, FRANCHISES, type Contract, type Team } from '@hockey-gm/sim-core';
import { DESIGN_PARTS } from '@hockey-gm/sim-core/src/design-library';
import { z } from 'zod';
import { mutateLeague } from '../advance';
import { readLeague } from '../state';
import { badRequest, memberProcedure, router } from '../trpc';

/** The colours a team started with (a saved design changes `team.colors`). */
const firstColors = (t: Team): [string, string] => FRANCHISES.find((f) => f.abbr === t.abbr)?.colors ?? t.colors;

export const designRouter = router({
  /** Every designed team's logo, by abbreviation: asked for once, and again when the overview's `designs` moves. */
  logos: memberProcedure.input(z.object({ rev: z.number().int() })).query(async ({ ctx, input }) => {
    const L = await readLeague(ctx.db, input.leagueId);
    const out: Record<string, { palette: string[]; logo: Contract.DesignLayer[] }> = {};
    for (const [id, d] of Object.entries(L.designs ?? {})) out[L.teams[id].abbr] = { palette: d.palette, logo: d.logo };
    return out;
  }),

  /** One team's whole design, or null for the one every team starts with (made from its first colours). */
  team: memberProcedure.input(z.object({ teamId: z.string(), rev: z.number().int() })).query(async ({ ctx, input }) => {
    const L = await readLeague(ctx.db, input.leagueId);
    const team = L.teams[input.teamId];
    if (!team) throw badRequest('No such team');
    return { design: L.designs?.[input.teamId] ?? null, colors: firstColors(team) };
  }),

  /** Save your own team's design (as JSON text), or null to go back to the one it started with. */
  save: memberProcedure.input(z.object({ json: z.string().max(DESIGN_LIMITS.bytes).nullable() })).mutation(async ({ ctx, input }) => {
    const teamId = ctx.membership.teamId;
    if (!teamId) throw badRequest('You do not manage a team');
    let design: Contract.TeamDesign | null = null;
    if (input.json !== null) {
      try {
        design = JSON.parse(input.json) as Contract.TeamDesign;
      } catch {
        throw badRequest('That is not a team design');
      }
      const errors = designErrors(design, DESIGN_PARTS);
      if (errors.length) throw badRequest(`This design can't be used. ${errors[0]}`);
    }
    await mutateLeague(ctx.db, input.leagueId, (L) => {
      const team = L.teams[teamId];
      const { [teamId]: before, ...others } = L.designs ?? {};
      if (!design && !before) return;
      L.designs = design ? { ...others, [teamId]: design } : others;
      L.designsRev = (L.designsRev ?? 0) + 1;
      // The team's colours everywhere else follow its design.
      const [a, b] = design ? design.palette.map((c) => c.toLowerCase()) : firstColors(team);
      team.colors = [a, b];
    });
    return { ok: true };
  }),
});
