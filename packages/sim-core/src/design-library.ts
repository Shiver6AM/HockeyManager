/** The library of shapes, marks, fonts, patterns and kits (300 KB: the web app loads it only when a team has a design). */
import type { DesignParts } from './design';
import parts from './design-parts.json';

export const DESIGN_PARTS = parts as unknown as DesignParts;
