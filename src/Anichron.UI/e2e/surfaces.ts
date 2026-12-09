import { readFileSync } from 'node:fs';
import { themeColours, type Theme } from '../src/design/contrast';

const colours = themeColours(
  readFileSync(new URL('../src/shared/ui/tokens.css', import.meta.url), 'utf8'),
);

export function rgb(hex: string) {
  const channels = [1, 3, 5].map((offset) => Number.parseInt(hex.slice(offset, offset + 2), 16));
  return `rgb(${channels.join(', ')})`;
}

export const surfaceHex: Record<Theme, string> = {
  light: colours.light.surface ?? '',
  dark: colours.dark.surface ?? '',
};

export const surface: Record<Theme, string> = {
  light: rgb(surfaceHex.light),
  dark: rgb(surfaceHex.dark),
};
