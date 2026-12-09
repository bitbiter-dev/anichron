import indexHtml from '../../index.html?raw';
import { themeColours, type Theme } from '../design/contrast';
import { withSurfaceColours } from '../design/surface-colours';
import tokens from '../shared/ui/tokens.css?raw';
import { themeColour } from '../shared/theme';

export function surfaceColour(theme: Theme) {
  return themeColours(tokens)[theme].surface ?? '';
}

export function addThemeColourTags() {
  const index = new DOMParser().parseFromString(withSurfaceColours(indexHtml, tokens), 'text/html');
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
