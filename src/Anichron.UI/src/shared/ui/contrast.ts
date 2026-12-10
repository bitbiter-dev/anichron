// WCAG 2.2 relative luminance and contrast ratio, for `#rrggbb` colours.
function linear(byte: number) {
  const value = byte / 255;
  return byte <= 10 ? value / 12.92 : ((value + 0.055) / 1.055) ** 2.4;
}

function channel(hex: string, offset: number) {
  return linear(Number.parseInt(hex.slice(offset, offset + 2), 16));
}

function luminance(hex: string) {
  return 0.2126 * channel(hex, 1) + 0.7152 * channel(hex, 3) + 0.0722 * channel(hex, 5);
}

export function contrastRatio(a: string, b: string) {
  const [lighter, darker] = [luminance(a), luminance(b)].sort((x, y) => y - x) as [number, number];
  return (lighter + 0.05) / (darker + 0.05);
}

// `top` at `opacity` composited over `bottom`.
export function blend(top: string, bottom: string, opacity: number) {
  const mixed = [1, 3, 5].map((offset) => {
    const byte = (hex: string) => Number.parseInt(hex.slice(offset, offset + 2), 16);
    return Math.round(byte(top) * opacity + byte(bottom) * (1 - opacity));
  });
  return `#${mixed.map((value) => value.toString(16).padStart(2, '0')).join('')}`;
}

export type Theme = 'light' | 'dark';
export type ThemeColours = Record<Theme, Record<string, string>>;

// The sRGB byte nearest in linear light, so a channel beyond sRGB clips to 0 or 255.
function byteOf(value: number) {
  const distances = Array.from({ length: 256 }, (_, byte) => Math.abs(linear(byte) - value));
  return distances.indexOf(Math.min(...distances));
}

// OKLCH to linear sRGB, by the OKLab matrices of CSS Color 4.
function oklch(lightness: number, chroma: number, hue: number) {
  const radians = (hue * Math.PI) / 180;
  const a = chroma * Math.cos(radians);
  const b = chroma * Math.sin(radians);
  const l = (lightness + 0.3963377774 * a + 0.2158037573 * b) ** 3;
  const m = (lightness - 0.1055613458 * a - 0.0638541728 * b) ** 3;
  const s = (lightness - 0.0894841775 * a - 1.291485548 * b) ** 3;
  const rgb = [
    4.0767416621 * l - 3.3077115913 * m + 0.2309699292 * s,
    -1.2684380046 * l + 2.6097574011 * m - 0.3413193965 * s,
    -0.0041960863 * l - 0.7034186147 * m + 1.707614701 * s,
  ];
  return `#${rgb.map((value) => byteOf(value).toString(16).padStart(2, '0')).join('')}`;
}

type RegexMatch<T extends string[]> = [string, ...T];

export function declarations(css: string) {
  const matches = css.matchAll(/--([\w-]+):\s*([^;]+);/g) as Iterable<RegexMatch<[string, string]>>;
  return new Map([...matches].map(([, name, value]) => [name, value]));
}

// Reads the semantic colours (`--color-<name>`) of a token stylesheet, through its
// `light-dark()` and `var()` references, down to their `#rrggbb` values, `oklch()` clipped to sRGB.
export function themeColours(css: string): ThemeColours {
  const declared = declarations(css);
  const resolve = (value: string, theme: Theme): string => {
    const lightDark = /^light-dark\((.+?),\s*(.+)\)$/.exec(value) as RegexMatch<
      [string, string]
    > | null;
    if (lightDark) return resolve({ light: lightDark[1], dark: lightDark[2] }[theme], theme);
    const reference = /^var\(--([\w-]+)\)$/.exec(value) as RegexMatch<[string]> | null;
    if (reference) {
      const target = declared.get(reference[1]);
      if (target === undefined) throw new Error(`--${reference[1]} is not declared`);
      return resolve(target, theme);
    }
    const lch = /^oklch\(([\d.]+) ([\d.]+) ([\d.]+)\)$/.exec(value) as RegexMatch<
      [string, string, string]
    > | null;
    if (lch) return oklch(Number(lch[1]), Number(lch[2]), Number(lch[3]));
    if (!/^#[0-9a-f]{6}$/.test(value))
      throw new Error(`${value} is not a #rrggbb or oklch() colour`);
    return value;
  };
  const forTheme = (theme: Theme) =>
    Object.fromEntries(
      [...declared]
        .filter(([name]) => name.startsWith('color-'))
        .map(([name, value]) => [name.slice('color-'.length), resolve(value, theme)]),
    );
  return { light: forTheme('light'), dark: forTheme('dark') };
}
