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

export type Theme = 'light' | 'dark';
export type ThemeColours = Record<Theme, Record<string, string>>;

// The sRGB byte nearest in linear light: beyond sRGB, 0 or 255.
function byteOf(value: number) {
  const distances = Array.from({ length: 256 }, (_, byte) => Math.abs(linear(byte) - value));
  return distances.indexOf(Math.min(...distances));
}

// The OKLab matrices of CSS Color 4, clipped to sRGB.
function bytesOfOklch(lightness: number, chroma: number, hue: number) {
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
  return rgb.map(byteOf);
}

type RegexMatch<T extends (string | undefined)[]> = [string, ...T];

export function everyDeclaration(css: string) {
  const matches = css.matchAll(/--([\w-]+):\s*([^;]+);/g) as Iterable<RegexMatch<[string, string]>>;
  return [...matches].map(([, name, value]) => [name, value] as const);
}

export function declarations(css: string) {
  return new Map(everyDeclaration(css));
}

// Red, green and blue in bytes, each multiplied by the alpha that follows them.
type Paint = readonly number[];

function paintOf(bytes: readonly number[], alpha: number): Paint {
  return [...bytes.map((byte) => byte * alpha), alpha];
}

function mixed(top: Paint, share: number, bottom: Paint, rest: number): Paint {
  return top.map((value, at) => value * share + (bottom[at] ?? 0) * rest);
}

function hexOf(paint: Paint) {
  const bytes = paint.slice(0, 3).map((value) => Math.round(value));
  return `#${bytes.map((byte) => byte.toString(16).padStart(2, '0')).join('')}`;
}

// A paint as text without brackets or commas, so that it can stand in a function's arguments.
function written(paint: Paint) {
  return `paint ${paint.join(' ')}`;
}

function parsed<T extends (string | undefined)[]>(pattern: RegExp, text: string) {
  const match = pattern.exec(text) as RegexMatch<T> | null;
  if (!match) throw new Error(`cannot read ${text}`);
  return match;
}

function paintIn(text: string): Paint {
  if (text === 'transparent') return paintOf([0, 0, 0], 0);
  if (text === 'white') return paintOf([255, 255, 255], 1);
  const paint = /^paint (\S+ \S+ \S+ \S+)$/.exec(text) as RegexMatch<[string]> | null;
  if (paint) return paint[1].split(' ').map(Number);
  const [, ...channels] = parsed<[string, string, string]>(
    /^#([\da-f]{2})([\da-f]{2})([\da-f]{2})$/,
    text,
  );
  return paintOf(
    channels.map((byte) => Number.parseInt(byte, 16)),
    1,
  );
}

function calculated(text: string) {
  const [, left, operator, right, unit] = parsed<[string, string, string, string]>(
    /^([\d.]+) ([*/]) ([\d.]+)(%?)$/,
    text,
  );
  const value = operator === '*' ? Number(left) * Number(right) : Number(left) / Number(right);
  return `${String(value)}${unit}`;
}

function called(name: string, text: string, theme: Theme, declared: Map<string, string>): string {
  const parts = text.split(',').map((part) => part.trim());
  const [first, second, third] = parts as [string, string, string];
  switch (name) {
    case 'var': {
      const value = declared.get(first.slice('--'.length));
      if (value === undefined) throw new Error(`${first} is not declared`);
      return value;
    }
    case 'light-dark':
      return { light: first, dark: second }[theme];
    case 'calc':
      return calculated(first);
    case 'min':
      return String(
        Math.min(...parts.map((part) => Number(part.includes('/') ? calculated(part) : part))),
      );
    case 'rgb': {
      const [, red, green, blue, alpha = '1'] = parsed<[string, string, string, string?]>(
        /^(\d+) (\d+) (\d+)(?: \/ ([\d.]+))?$/,
        first,
      );
      return written(paintOf([red, green, blue].map(Number), Number(alpha)));
    }
    case 'oklch': {
      const [, lightness, chroma, hue] = parsed<[string, string, string]>(
        /^([\d.]+) ([\d.]+) ([\d.]+)$/,
        first,
      );
      return written(paintOf(bytesOfOklch(Number(lightness), Number(chroma), Number(hue)), 1));
    }
    case 'color-mix': {
      parsed(/^in srgb$/, first);
      const [, top, percent] = parsed<[string, string]>(/(.+) ([\d.]+)%$/, second);
      const share = Number(percent) / 100;
      return written(mixed(paintIn(top), share, paintIn(third), 1 - share));
    }
    default:
      throw new Error(`cannot read ${name}()`);
  }
}

// The paint of a CSS colour: its innermost function call becomes its value until none is left.
function evaluated(value: string, theme: Theme, declared: Map<string, string>): Paint {
  const call = /([\w-]+)\(([^()]*)\)/.exec(value) as RegexMatch<[string, string]> | null;
  if (!call) return paintIn(value);
  const [whole, name, text] = call;
  return evaluated(value.replace(whole, called(name, text, theme, declared)), theme, declared);
}

// The `#rrggbb` that shows where the CSS colours of `layers` lie over each other, topmost first,
// read through the tokens of a stylesheet. `set` holds the tokens a script sets, without `--`.
export function shownColour(
  css: string,
  theme: Theme,
  layers: readonly string[],
  set: Record<string, string> = {},
) {
  const tokens = new Map([...everyDeclaration(css), ...Object.entries(set)]);
  const shown = layers
    .map((layer) => evaluated(layer, theme, tokens))
    .reduceRight((under, layer) => mixed(layer, 1, under, 1 - (layer[3] ?? 0)));
  if (Number(shown[3]).toFixed(3) !== '1.000')
    throw new Error(`${layers.join(' over ')} is see-through`);
  return hexOf(shown);
}

// The semantic colours (`--color-<name>`) of a token stylesheet as `#rrggbb`.
export function themeColours(css: string): ThemeColours {
  const names = [...declarations(css).keys()].filter((name) => name.startsWith('color-'));
  const forTheme = (theme: Theme) =>
    Object.fromEntries(
      names.map((name) => [
        name.slice('color-'.length),
        shownColour(css, theme, [`var(--${name})`]),
      ]),
    );
  return { light: forTheme('light'), dark: forTheme('dark') };
}
