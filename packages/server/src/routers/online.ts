/** Setting up a match between people on different computers: see ../rooms.ts. */
import { isIPv4 } from 'node:net';
import { z } from 'zod';
import { RoomError, Rooms } from '../rooms';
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
    .input(z.object({ version, addresses, seats: z.array(z.object({ side, position: z.enum(['LW', 'C', 'RW', 'LD', 'RD']).optional() })).min(2).max(10) }))
    .mutation(({ ctx, input }) => orRefuse(() => rooms.open(ctx.user.id, ctx.user.displayName, input.version, input.seats, input.addresses))),
  join: authedProcedure
    .input(z.object({ version, room, addresses, side: side.optional() }))
    .mutation(({ ctx, input }) => orRefuse(() => rooms.join(ctx.user.id, ctx.user.displayName, input.version, input.room, input.addresses, input.side))),
  /** Asked every second or so by everyone in it until the game starts. (It says you're still there, so it isn't a query.) */
  look: authedProcedure.input(z.object({ room, addresses: addresses.optional() })).mutation(({ ctx, input }) => orRefuse(() => rooms.look(ctx.user.id, input.room, input.addresses))),
  leave: authedProcedure.input(z.object({ room })).mutation(({ ctx, input }) => rooms.leave(ctx.user.id, input.room)),
});
