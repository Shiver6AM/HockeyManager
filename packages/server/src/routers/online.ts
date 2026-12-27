/** Setting up a match between people on different computers: see ../rooms.ts. */
import { isIPv4 } from 'node:net';
import { z } from 'zod';
import { publish } from '../events';
import { onlineGame, PlayError, setRoom } from '../play';
import { RoomError, Rooms, type SeatWanted } from '../rooms';
import { authedProcedure, badRequest, router } from '../trpc';

const rooms = new Rooms();

/** "203.0.113.7:40000" */
const address = z.string().max(21).refine((a) => {
  const [ip, port, more] = a.split(':');
  return isIPv4(ip) && more === undefined && /^\d{1,5}$/.test(port ?? '') && +port > 1023 && +port < 65536;
}, 'Not an address');
const addresses = z.array(address).max(6);
const version = z.string().min(1).max(40);
const room = z.string().min(1).max(12);
const side = z.enum(['home', 'away']);

function orRefuse<T>(work: () => T): T {
  try {
    return work();
  } catch (e) {
    throw e instanceof RoomError ? badRequest(e.message) : e;
  }
}

export const onlineRouter = router({
  open: authedProcedure
    .input(
      z.object({
        version,
        addresses,
        seats: z.array(z.object({ side, position: z.enum(['LW', 'C', 'RW', 'LD', 'RD']).optional() })).min(2).max(10),
        /** Where the host can be reached when his router lets nobody in: the code of his place on Unity Relay. */
        relay: z.string().regex(/^[0-9A-Z]{6,12}$/).optional(),
        /** The league's game it is, opened with play.open before this. */
        league: z.object({ leagueId: z.string().max(64), gameId: z.number().int() }).optional(),
      }),
    )
    .mutation(async ({ ctx, input }) => {
      const seats: SeatWanted[] = input.seats;
      let league: { leagueId: string; gameId: number; name: string } | undefined;
      if (input.league) {
        const g = await onlineGame(ctx.db, input.league.leagueId, input.league.gameId, ctx.user.id).catch((e) => {
          throw e instanceof PlayError ? badRequest(e.message) : e;
        });
        const his = seats.find((s) => s.side !== g.side);
        if (!!his !== !!g.rival) throw badRequest("Those aren't the people this game was opened for");
        if (his && g.rival) his.kept = g.rival;
        league = { ...input.league, name: g.league };
      }
      const room = orRefuse(() => rooms.open(ctx.user.id, ctx.user.displayName, input.version, seats, input.addresses, league, input.relay));
      if (input.league) {
        await setRoom(ctx.db, input.league.leagueId, input.league.gameId, ctx.user.id, room.room);
        publish(input.league.leagueId, { type: 'changed' }); // (so the other manager sees he's wanted)
      }
      return room;
    }),
  join: authedProcedure
    .input(z.object({ version, room, addresses, side: side.optional() }))
    .mutation(({ ctx, input }) => orRefuse(() => rooms.join(ctx.user.id, ctx.user.displayName, input.version, input.room, input.addresses, input.side))),
  /** Asked every second or so by everyone in it until the game starts. (It says you're still there, so it isn't a query.) */
  look: authedProcedure.input(z.object({ room, addresses: addresses.optional() })).mutation(({ ctx, input }) => orRefuse(() => rooms.look(ctx.user.id, input.room, input.addresses))),
  sit: authedProcedure.input(z.object({ room, seat: z.number().int().min(0).max(9) })).mutation(({ ctx, input }) => orRefuse(() => rooms.sit(ctx.user.id, input.room, input.seat))),
  leave: authedProcedure.input(z.object({ room })).mutation(({ ctx, input }) => rooms.leave(ctx.user.id, input.room)),
});
