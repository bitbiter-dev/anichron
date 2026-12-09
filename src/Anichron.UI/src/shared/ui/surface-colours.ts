import { themeColours, type Theme } from './contrast';

export function surfaceColours(tokens: string): Record<Theme, string> {
  const colours = themeColours(tokens);
  const surface = (theme: Theme) => {
    const colour = colours[theme].surface;
    if (!colour) throw new Error('the tokens declare no --color-surface');
    return colour;
  };
  return { light: surface('light'), dark: surface('dark') };
}

export function withSurfaceColours(text: string, tokens: string) {
  const { light, dark } = surfaceColours(tokens);
  return text.replaceAll('%SURFACE_LIGHT%', light).replaceAll('%SURFACE_DARK%', dark);
}
