/**
 * Commissioner sliders: multipliers on key simulation variables, stored in
 * `league.settings.sim`. 1 is the calibrated, NHL-like default; every slider
 * at 1 gives exactly the default simulation.
 */
import type { League } from './types';

export const SIM_SLIDERS = {
  injuryRate: { label: 'Injury frequency', group: 'Injuries', min: 0, max: 3, step: 0.1, help: 'How often players get hurt in games. 0 turns injuries off.' },
  matchInjuries: { label: 'Injuries in played games', group: 'Injuries', min: 0, max: 3, step: 0.1, help: 'The same for games you play or watch, on top of the frequency. 0 turns them off.' },
  injuryLength: { label: 'Injury length', group: 'Injuries', min: 0.25, max: 2, step: 0.05, help: 'How long injured players are out.' },
  scoring: { label: 'Scoring', group: 'Game play', min: 0.7, max: 1.3, step: 0.05, help: 'Shooting percentages: more or fewer goals on the same shots.' },
  penalties: { label: 'Penalties', group: 'Game play', min: 0.25, max: 2, step: 0.05, help: 'Minor penalties called per game (and so power plays).' },
  fights: { label: 'Fighting', group: 'Game play', min: 0, max: 3, step: 0.1, help: 'How often fights break out. 0 means none.' },
  homeIce: { label: 'Home-ice advantage', group: 'Game play', min: 0, max: 2, step: 0.1, help: 'How much playing at home helps. 0 means none.' },
  randomness: { label: 'Night-to-night randomness', group: 'Game play', min: 0.25, max: 2, step: 0.05, help: 'How much players’ form swings from game to game: higher means more upsets.' },
  pace: { label: 'Pace of play', group: 'Game play', min: 0.8, max: 1.2, step: 0.05, help: 'How fast the game is: more shots at both ends, and faster skating in played games.' },
  hitting: { label: 'Hitting', group: 'Game play', min: 0, max: 2, step: 0.1, help: 'How physical it is: more hits, and harder ones in played games.' },
  blocking: { label: 'Shot blocking', group: 'Game play', min: 0.5, max: 1.5, step: 0.05, help: 'How many shots are blocked before they get to the net.' },
  powerPlay: { label: 'Power-play strength', group: 'Game play', min: 0.5, max: 1.5, step: 0.05, help: 'How well teams score with a man advantage.' },
  faceoffs: { label: 'Faceoff skill', group: 'Game play', min: 0, max: 3, step: 0.1, help: 'How much faceoff ratings decide who wins the draw. 0 leaves it to chance.' },
  fatigue: { label: 'Fatigue', group: 'Game play', min: 0, max: 2, step: 0.1, help: 'How fast players tire on a shift. 0 means they never do.' },
  chemistry: { label: 'Line chemistry', group: 'Game play', min: 0, max: 3, step: 0.1, help: 'How much lines that suit and know each other gain, in simulated games. 0 turns it off.' },
  nets: { label: 'Nets coming off', group: 'Played games', min: 0, max: 3, step: 0.1, help: 'How easily a player knocks a net off its pegs. 0 means never.' },
  contact: { label: 'Stick and limb contact', group: 'Played games', min: 0, max: 2, step: 0.1, help: 'How much sticks, arms and legs get in each other’s way. 0 lets them pass through.' },
  shotPower: { label: 'Shot speed', group: 'Played games', min: 0.7, max: 1.3, step: 0.05, help: 'How hard shots leave the stick.' },
  bounce: { label: 'Lively boards', group: 'Played games', min: 0, max: 2, step: 0.1, help: 'How hard the puck comes off the boards and glass.' },
  glide: { label: 'Puck slide', group: 'Played games', min: 0.5, max: 2, step: 0.1, help: 'How far a loose puck slides on the ice.' },
  development: { label: 'Young player development', group: 'Players', min: 0.5, max: 2, step: 0.05, help: 'How fast young players grow toward their potential, during the season and over the summer.' },
  performance: { label: 'Season performance', group: 'Players', min: 0, max: 2, step: 0.05, help: 'How much a strong or poor season moves a player’s development that summer. 0 turns it off.' },
  aging: { label: 'Veteran decline', group: 'Players', min: 0.5, max: 2, step: 0.05, help: 'How fast players decline in their 30s.' },
  coaching: { label: 'Skills coaching effect', group: 'Players', min: 0, max: 2, step: 0.1, help: 'How much skills and goalie coaches improve players during the season.' },
  retirement: { label: 'Retirements', group: 'Players', min: 0.5, max: 2, step: 0.05, help: 'How likely veterans are to retire each summer.' },
  surprises: { label: 'Breakouts and busts', group: 'Players', min: 0, max: 3, step: 0.1, help: 'How often a young player takes off or falls away over a summer. 0 means never.' },
  draftDepth: { label: 'Draft class strength', group: 'Players', min: 0.2, max: 3, step: 0.1, help: 'How many future stars and regulars are in each draft class. Counts from the next class made.' },
  scoutErrors: { label: 'Scouting errors', group: 'Players', min: 0, max: 2, step: 0.1, help: 'How far off scouts are about a player’s ceiling. 0 means they see it exactly.' },
  trades: { label: 'AI trade activity', group: 'League', min: 0, max: 3, step: 0.1, help: 'How often AI teams trade with each other during the season. 0 means never.' },
  tradeCalls: { label: 'Trade calls to managers', group: 'League', min: 0, max: 3, step: 0.1, help: 'How often AI teams call managers with an offer, on top of trade activity. 0 means never.' },
  tradePrice: { label: 'Trade difficulty', group: 'League', min: 0.8, max: 1.5, step: 0.05, help: 'How much more than they give AI teams want back from a manager.' },
  asking: { label: 'Contract demands', group: 'League', min: 0.7, max: 1.3, step: 0.05, help: 'How much players ask for when they re-sign or hit free agency.' },
  capGrowth: { label: 'Salary-cap growth', group: 'League', min: 0, max: 4, step: 0.1, help: 'How fast the salary cap rises each summer: 1 is 2.5% a year, 0 keeps it where it is.' },
  waiverClaims: { label: 'Waiver claims', group: 'League', min: 0, max: 2, step: 0.1, help: 'How keen AI teams are to claim players off waivers. 0 means they never do.' },
} as const;

export type SimSlider = keyof typeof SIM_SLIDERS;
export type SimSliders = Partial<Record<SimSlider, number>>;

/** The current value of a slider (1 = default). */
export function slider(league: League, key: SimSlider): number {
  const v = league.settings.sim?.[key];
  return typeof v === 'number' && Number.isFinite(v) ? v : 1;
}

/** Clamp a submitted set of slider values to their ranges (unknown keys dropped). */
export function cleanSliders(input: Record<string, unknown>): SimSliders {
  const out: SimSliders = {};
  for (const [k, def] of Object.entries(SIM_SLIDERS) as Array<[SimSlider, (typeof SIM_SLIDERS)[SimSlider]]>) {
    const v = input[k];
    if (typeof v !== 'number' || !Number.isFinite(v)) continue;
    const c = Math.min(def.max, Math.max(def.min, Math.round(v / def.step) * def.step));
    const r = Math.round(c * 100) / 100;
    if (r !== 1) out[k] = r;
  }
  return out;
}
