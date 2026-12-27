/**
 * Where people about to play a match against each other online find each other (stage S13 of docs/unity-standalone-plan.md). The game runs
 * on one of their computers and they connect directly: this only tells each of them who's there and at what addresses. Rooms are kept in
 * memory: they matter for a minute, and if the server restarts a new one is opened.
 */
import { randomBytes, randomInt } from 'node:crypto';

export class RoomError extends Error {}

export interface SeatWanted {
  side: 'home' | 'away';
  /** The position he keeps all game; without one he switches. */
  position?: string;
  /** Whose it is, in a league's game: the other team's manager. Nobody else can take it. */
  kept?: { id: string; name: string };
}

interface Seat extends SeatWanted {
  /** What his packets begin with: only he and the host are told. */
  code: string;
  userId?: string;
  name?: string;
  addresses: string[];
  seen: number;
}

interface Room {
  id: string;
  version: string;
  seats: Seat[];
  touched: number;
  /** The league's game it is. Only the managers whose game it is are told: the result comes from their computers. */
  league?: { leagueId: string; gameId: number; name: string };
  /** The code of a Unity Relay place the host can be reached by, for two who can't reach each other directly. */
  relay?: string;
}

/** No letters or digits that look alike. */
const LETTERS = 'ABCDEFGHJKMNPQRSTUVWXYZ23456789';
const LASTS = 3 * 3600_000;
const MOST = 500;
/** Wrong room names one person can try in ten minutes. */
const TRIES = 30;
/** Somebody who joined and hasn't asked for this long has given up, until he asks again. */
const GONE = 30_000;

export class Rooms {
  private readonly rooms = new Map<string, Room>();
  private readonly wrong = new Map<string, { n: number; since: number }>();
  constructor(private readonly now: () => number = Date.now) {}

  /** The host opens one: seat 0 is his. Opening another closes the one before. */
  open(userId: string, name: string, version: string, seats: SeatWanted[], addresses: string[], league?: Room['league'], relay?: string) {
    this.sweep();
    for (const r of this.rooms.values()) if (r.seats[0].userId === userId) this.rooms.delete(r.id);
    if (this.rooms.size >= MOST) throw new RoomError('Too many games are being set up right now. Try again in a few minutes.');
    let id: string;
    do id = Array.from({ length: 6 }, () => LETTERS[randomInt(LETTERS.length)]).join('');
    while (this.rooms.has(id));
    const now = this.now();
    const room: Room = { id, version, touched: now, league, relay, seats: seats.map((s) => ({ ...s, code: randomBytes(8).toString('hex'), addresses: [], seen: 0 })) };
    Object.assign(room.seats[0], { userId, name, addresses, seen: now });
    this.rooms.set(id, room);
    return this.look(userId, id);
  }

  /** Take a seat, on the side asked for if there's one free. Joining again gives the same seat back. */
  join(userId: string, name: string, version: string, id: string, addresses: string[], side?: 'home' | 'away') {
    this.sweep();
    const tries = this.wrong.get(userId);
    if (tries && tries.n >= TRIES) throw new RoomError('Too many wrong codes. Wait ten minutes.');
    const room = this.rooms.get(id.trim().toUpperCase());
    if (!room) {
      this.wrong.set(userId, { n: (tries?.n ?? 0) + 1, since: tries?.since ?? this.now() });
      throw new RoomError("There's no game with that code. It may have ended.");
    }
    if (room.version !== version) throw new RoomError(`The host plays version ${room.version} and you have ${version}. Everyone needs the same one.`);
    const free = room.seats.filter((s) => !s.userId && !s.kept);
    const seat = room.seats.find((s) => s.userId === userId) ?? room.seats.find((s) => s.kept?.id === userId) ?? (side ? free.find((s) => s.side === side) : free[0]);
    if (!seat) throw new RoomError(side && free.length ? 'That side is full' : 'The game is full');
    Object.assign(seat, { userId, name, addresses, seen: this.now() });
    room.touched = this.now();
    return this.look(userId, room.id);
  }

  /** Move to another free seat before the game (stage S14). He gets that one's code: to the host he's whoever sits there. The host stays where he is. */
  sit(userId: string, id: string, to: number) {
    const room = this.rooms.get(id);
    const from = room?.seats.findIndex((s) => s.userId === userId) ?? -1;
    if (!room || from < 0) throw new RoomError("You're not in that game any more");
    if (from === 0) throw new RoomError("The host's place is part of the game. Open another room to change it.");
    const seat = room.seats[to];
    if (!seat) throw new RoomError("There's no such place");
    if (to === from) return this.look(userId, id);
    if (seat.userId) throw new RoomError('Somebody has that place already');
    if (seat.kept && seat.kept.id !== userId) throw new RoomError(`That place is ${seat.kept.name}'s`);
    const { name, addresses } = room.seats[from];
    Object.assign(seat, { userId, name, addresses, seen: this.now() });
    this.empty(room, from);
    return this.look(userId, id);
  }

  /** (With a new code, so whoever sits there next isn't taken for him.) */
  private empty(room: Room, i: number): void {
    const { side, position, kept } = room.seats[i];
    room.seats[i] = { side, position, kept, code: randomBytes(8).toString('hex'), addresses: [], seen: 0 };
  }

  /** Who's there, for somebody in it. The host gets everybody's addresses and codes; the others get his, and their own code. */
  look(userId: string, id: string, addresses?: string[]) {
    const room = this.rooms.get(id);
    const me = room?.seats.findIndex((s) => s.userId === userId) ?? -1;
    if (!room || me < 0) throw new RoomError("You're not in that game any more");
    const now = this.now();
    const mine = room.seats[me];
    mine.seen = room.touched = now;
    if (addresses) mine.addresses = addresses;
    return {
      room: room.id,
      seat: me,
      relay: room.relay ?? null,
      league: room.league && (me === 0 || mine.kept?.id === userId) ? room.league : null,
      seats: room.seats.map((s, i) => ({
        side: s.side,
        position: s.position ?? null,
        name: s.name ?? null,
        keptFor: s.kept?.name ?? null,
        here: !!s.userId && now - s.seen < GONE,
        code: me === 0 || i === me ? s.code : null,
        addresses: me === 0 || i === 0 ? s.addresses : [],
      })),
    };
  }

  /** Leave it. When the host does, it's gone. */
  leave(userId: string, id: string): void {
    const room = this.rooms.get(id);
    const i = room?.seats.findIndex((s) => s.userId === userId) ?? -1;
    if (!room || i < 0) return;
    if (i === 0) this.rooms.delete(id);
    else this.empty(room, i);
  }

  private sweep(): void {
    const now = this.now();
    for (const r of this.rooms.values()) if (now - r.touched > LASTS) this.rooms.delete(r.id);
    for (const [u, w] of this.wrong) if (now - w.since > 600_000) this.wrong.delete(u);
  }
}
