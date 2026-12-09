import { themeColours } from './contrast';

function surface(colours: Record<string, string>) {
  const colour = colours.surface;
  if (!colour) throw new Error('the tokens declare no --color-surface');
  return colour;
}

export function withSurfaceColours(text: string, tokens: string) {
  const { light, dark } = themeColours(tokens);
  return text
    .replaceAll('%SURFACE_LIGHT%', surface(light))
    .replaceAll('%SURFACE_DARK%', surface(dark));
}
