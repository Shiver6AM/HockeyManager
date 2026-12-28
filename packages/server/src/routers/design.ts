/** Team designs: logos and uniforms managers make for their own teams (match/README.md, stage 9.6). */
import { DESIGN_LIMITS, designErrors, FRANCHISES, type Contract, type Team } from '@hockey-gm/sim-core';
import { DESIGN_PARTS } from '@hockey-gm/sim-core/src/design-library';
import { z } from 'zod';
import { mutateLeague } from '../advance';
import { dropPictures, missingPictures, PICTURE_LIMITS, pictureId, picturesIn, readPicture } from '../pictures';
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

  /** Which of a design's pictures the league hasn't got yet: they're sent (`addPicture`) before it's saved. */
  missing: memberProcedure.input(z.object({ ids: z.array(z.string()).max(100) })).query(async ({ ctx, input }) => ({ ids: await missingPictures(ctx.db, input.leagueId, input.ids) })),

  /** A picture for your own team's design: a PNG in base64. Its id comes from what's in it. */
  addPicture: memberProcedure.input(z.object({ png: z.string().max(Math.ceil(PICTURE_LIMITS.bytes / 3) * 4) })).mutation(async ({ ctx, input }) => {
    if (!ctx.membership.teamId) throw badRequest('You do not manage a team');
    const png = Buffer.from(input.png, 'base64');
    const id = pictureId(png);
    if (!id) throw badRequest("One of the design's pictures can't be used");
    const [kept] = await ctx.db.query<{ n: number }>('select count(*)::int as n from design_pictures where league_id = $1', [input.leagueId]);
    if (kept.n >= PICTURE_LIMITS.league) throw badRequest('The league has no room for more pictures. Try again in an hour.');
    await ctx.db.query('insert into design_pictures (league_id, id, png) values ($1, $2, $3) on conflict (league_id, id) do update set created_at = now()', [input.leagueId, id, png]);
    return { id };
  }),

  /** One picture in base64, for the game. (Browsers have an address for them: see app.ts.) */
  picture: memberProcedure.input(z.object({ id: z.string() })).query(async ({ ctx, input }) => ({ png: (await readPicture(ctx.db, ctx.user.id, input.id))?.toString('base64') ?? null })),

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
      const pictures = picturesIn(design);
      if (pictures.length > PICTURE_LIMITS.design) throw badRequest(`This design has ${pictures.length} pictures, and the most is ${PICTURE_LIMITS.design}`);
      if ((await missingPictures(ctx.db, input.leagueId, pictures)).length) throw badRequest("This design has a picture the league hasn't got. Save it from the Windows game that has it.");
    }
    let designs: Contract.TeamDesign[] | undefined;
    await mutateLeague(ctx.db, input.leagueId, (L) => {
      const team = L.teams[teamId];
      const { [teamId]: before, ...others } = L.designs ?? {};
      if (!design && !before) return;
      L.designs = design ? { ...others, [teamId]: design } : others;
      L.designsRev = (L.designsRev ?? 0) + 1;
      // The team's colours everywhere else follow its design.
      const [a, b] = design ? design.palette.map((c) => c.toLowerCase()) : firstColors(team);
      team.colors = [a, b];
      designs = Object.values(L.designs);
    });
    if (designs) await dropPictures(ctx.db, input.leagueId, designs);
    return { ok: true };
  }),
});
