import { readFileSync } from 'node:fs';
import type { Theme } from '../src/shared/ui/contrast';
import { surfaceColours } from '../src/shared/ui/surface-colours';

export const surfaceHex = surfaceColours(
  readFileSync(new URL('../src/shared/ui/tokens.css', import.meta.url), 'utf8'),
);

export function rgb(hex: string) {
  const channels = [1, 3, 5].map((offset) => Number.parseInt(hex.slice(offset, offset + 2), 16));
  return `rgb(${channels.join(', ')})`;
}

export const surface: Record<Theme, string> = {
  light: rgb(surfaceHex.light),
  dark: rgb(surfaceHex.dark),
};
