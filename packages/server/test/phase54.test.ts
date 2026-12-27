/** Phase 54: team against team online (stage S14): more seats than people, and moving between them before the game. */
import { describe, expect, it } from 'vitest';
import { Rooms, type SeatWanted } from '../src/rooms';

const three = (side: 'home' | 'away'): SeatWanted[] => ['C', 'LW', 'RW'].map((position) => ({ side, position }));

describe('phase 54: seats', () => {
  it('lets a guest move to a free seat, and tells the host who is where', () => {
    const rooms = new Rooms();
    const { room } = rooms.open('h', 'Host', '1', [...three('home'), ...three('away')], ['1.1.1.1:4000']);
    const was = rooms.join('a', 'Ann', '1', room, ['2.2.2.2:4000']);
    rooms.join('b', 'Bo', '1', room, []);
    expect(was.seat).toBe(1);
    const now = rooms.sit('a', room, 4);
    expect(now.seat).toBe(4);
    expect(now.seats[4]).toMatchObject({ name: 'Ann', side: 'away', position: 'LW', here: true });
    expect(now.seats[4].code).not.toBe(was.seats[1].code);
    expect(now.seats[0]).toMatchObject({ addresses: ['1.1.1.1:4000'], code: null });
    const all = rooms.look('h', room).seats;
    expect(all[4]).toMatchObject({ addresses: ['2.2.2.2:4000'], code: now.seats[4].code });
    expect(all[1]).toMatchObject({ name: null, side: 'home', position: 'LW', addresses: [] });
    // The code he had is nobody's now.
    expect(all.map((s) => s.code)).not.toContain(was.seats[1].code);
    // The place he left is free for the next, and coming back finds him where he moved to.
    expect(rooms.join('c', 'Cy', '1', room, []).seat).toBe(1);
    expect(rooms.join('a', 'Ann', '1', room, []).seat).toBe(4);
  });

  it('refuses a taken seat, one that is not there, the host, and strangers', () => {
    const rooms = new Rooms();
    const { room } = rooms.open('h', 'Host', '1', [...three('home'), ...three('away')], []);
    rooms.join('a', 'Ann', '1', room, []);
    rooms.join('b', 'Bo', '1', room, []);
    expect(() => rooms.sit('a', room, 2)).toThrow('already');
    expect(() => rooms.sit('a', room, 0)).toThrow('already');
    expect(() => rooms.sit('a', room, 9)).toThrow('no such place');
    expect(() => rooms.sit('h', room, 5)).toThrow("host's place");
    expect(() => rooms.sit('x', room, 5)).toThrow('any more');
    expect(rooms.sit('a', room, 1).seat).toBe(1);
  });
});
