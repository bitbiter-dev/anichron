import indexHtml from '../../index.html?raw';
import type { Theme } from '../shared/ui/contrast';
import { surfaceColours } from '../shared/ui/surface-colours';
import tokens from '../shared/ui/tokens.css?raw';
import { themeColour } from '../shared/theme';

export function surfaceColour(theme: Theme) {
  return surfaceColours(tokens)[theme];
}

export function addThemeColourTags() {
  const index = new DOMParser().parseFromString(indexHtml, 'text/html');
  document.head.append(...index.querySelectorAll(themeColour()));
}

export function removeThemeColourTags() {
  for (const tag of document.querySelectorAll(themeColour())) tag.remove();
}

export function themeColourTags() {
  return [...document.querySelectorAll<HTMLMetaElement>(themeColour())].map(
    (tag) => `${tag.getAttribute('media') ?? 'any scheme'}: ${tag.content}`,
  );
}

export function perSchemeThemeColourTags() {
  return (['light', 'dark'] as const).map(
    (theme) => `(prefers-color-scheme: ${theme}): ${surfaceColour(theme)}`,
  );
}
