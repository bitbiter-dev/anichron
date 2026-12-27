import { describe, expect, it } from 'vitest';
import { contrastRatio, declarations, shownColour, themeColours } from './contrast';

describe('contrastRatio', () => {
  it('is 21 for black on white, in either order', () => {
    expect(contrastRatio('#000000', '#ffffff')).toBeCloseTo(21, 2);
    expect(contrastRatio('#ffffff', '#000000')).toBeCloseTo(21, 2);
  });

  it.each([
    ['#ff0000', 5.25],
    ['#00ff00', 15.3],
    ['#0000ff', 2.44],
  ])('weighs %s against black as WebAIM does', (colour, ratio) => {
    expect(contrastRatio(colour, '#000000')).toBeCloseTo(ratio, 1);
  });

  it('matches WebAIM for a mid grey on white', () => {
    expect(contrastRatio('#777777', '#ffffff')).toBeCloseTo(4.48, 2);
  });

  it('takes a channel of 10 or less as linear', () => {
    expect(contrastRatio('#0a0a0a', '#000000')).toBeCloseTo(1.060705, 5);
  });
});

describe('themeColours', () => {
  const css = `
    :root {
      --grey-1:#111111;
      --grey-9: #999999;
    }
    @theme {
      --color-*: initial;
      --color-ink: light-dark(var(--grey-1),var(--grey-9));
      --color-ring: var(--color-ink);
      --color-night: #000000;
      --radius-card: 1rem;
    }
  `;

  it('resolves each semantic colour for each theme', () => {
    expect(themeColours(css)).toEqual({
      light: { ink: '#111111', ring: '#111111', night: '#000000' },
      dark: { ink: '#999999', ring: '#999999', night: '#000000' },
    });
  });

  it('fails on a variable the stylesheet does not declare', () => {
    expect(() => themeColours('@theme { --color-ink: var(--missing); }')).toThrow(
      '--missing is not declared',
    );
  });

  it.each([
    ['oklch(0.627955 0.257683 29.2339)', '#ff0000'],
    ['oklch(0.86644 0.294827 142.4953)', '#00ff00'],
    ['oklch(0.452014 0.313214 264.052)', '#0000ff'],
    ['oklch(1 0 0)', '#ffffff'],
    ['oklch(0 0 0)', '#000000'],
  ])('reads %s, the CSS reference for %s', (value, hex) => {
    expect(themeColours(`@theme { --color-ink: ${value}; }`).light).toEqual({ ink: hex });
  });

  it.each([
    ['oklch(0.9 0.4 145)', '#00ff00'],
    ['oklch(0.3 0.4 300)', '#5f00d2'],
  ])('clips %s, beyond sRGB, to %s', (value, hex) => {
    expect(themeColours(`@theme { --color-ink: ${value}; }`).dark).toEqual({ ink: hex });
  });

  it.each([
    'oklch(0.5 0.1)',
    'x oklch(0.5 0.1 40)',
    'oklch(0.5 0.1 40) x',
    'oklch(0.5 0.1 40 / 0.5)',
    'x light-dark(#000000, #ffffff)',
    'light-dark(#000000, #ffffff) x',
    'x#111111',
    '#1111111',
    'red',
  ])('fails on %s, a colour it cannot read', (value) => {
    expect(() => themeColours(`@theme { --color-ink: ${value}; }`)).toThrow('cannot read ');
  });

  it('fails on a see-through colour', () => {
    expect(() => themeColours('@theme { --color-ink: rgb(0 0 0 / 0.5); }')).toThrow(
      'var(--color-ink) is see-through',
    );
  });
});

describe('shownColour', () => {
  const css = `
    :root {
      --share: 0.25;
      --shade: 10 20 30;
      --veil: light-dark(rgb(255 255 255 / 0.5), rgb(var(--shade) / var(--share)));
      --tone: color-mix(
        in srgb,
        #ff0000 calc(min(1, 0.2 / var(--share)) * 100%),
        #0000ff
      );
    }
  `;
  const shown = (layers: string[], set?: Record<string, string>) =>
    shownColour(css, 'light', layers, set);

  it.each([
    ['rgb(10 20 30)', '#0a141e'],
    ['white', '#ffffff'],
    ['color-mix(in srgb, #ff0000 25%, #0000ff)', '#4000bf'],
    ['color-mix(in srgb, #ff0000 calc(0.5 * 50%), #0000ff)', '#4000bf'],
    ['color-mix(in srgb, #ff0000 calc(50 / 2%), #0000ff)', '#4000bf'],
    ['color-mix(in srgb, color-mix(in srgb, #ff0000 50%, #0000ff) 50%, #000000)', '#400040'],
    ['var(--tone)', '#cc0033'],
  ])('reads %s as %s', (layer, hex) => {
    expect(shown([layer])).toBe(hex);
  });

  it('lays each colour over those after it, as sRGB compositing does', () => {
    expect(shown(['rgb(255 255 255 / 0.5)', '#000000'])).toBe('#808080');
    expect(shown(['rgb(255 0 0 / 0.5)', 'rgb(0 255 0 / 0.5)', '#0000ff'])).toBe('#804040');
    expect(shown(['transparent', '#0a0a0a'])).toBe('#0a0a0a');
  });

  it('mixes a colour with transparent into the colour at that opacity', () => {
    expect(shown(['color-mix(in srgb, #ff0000 25%, transparent)', '#0000ff'])).toBe('#4000bf');
  });

  it('reads the chosen theme', () => {
    expect(shownColour(css, 'light', ['var(--veil)', '#000000'])).toBe('#808080');
    expect(shownColour(css, 'dark', ['var(--veil)', '#000000'])).toBe('#030508');
  });

  it('takes a token a script sets over the declared one', () => {
    expect(shown(['var(--tone)'], { share: '0.4' })).toBe('#800080');
    expect(shown(['var(--tone)'], { share: '0.1' })).toBe('#ff0000');
  });

  it('fails when the lowest layer lets something through', () => {
    expect(() => shown(['white', 'transparent'])).not.toThrow();
    expect(() => shown(['rgb(0 0 0 / 0.5)', 'transparent'])).toThrow(
      'rgb(0 0 0 / 0.5) over transparent is see-through',
    );
  });

  it.each([
    ['hsl(0 0 0)', 'hsl()'],
    ['rgb(1 2)', '1 2'],
    ['oklch(x0.5 0.1 40)', 'x0.5 0.1 40'],
    ['color-mix(in srgb, #ff0000 25%)', 'undefined'],
    ['rgb(x1 2 3)', 'x1 2 3'],
    ['rgb(1 2 3 / 1 x)', '1 2 3 / 1 x'],
    ['color-mix(in oklab, #ff0000 25%, #0000ff)', 'in oklab'],
    ['color-mix(x in srgb, #ff0000 25%, #0000ff)', 'x in srgb'],
    ['color-mix(in srgb x, #ff0000 25%, #0000ff)', 'in srgb x'],
    ['color-mix(in srgb, #ff0000, #0000ff)', '#ff0000'],
    ['color-mix(in srgb, #ff0000 25% x, #0000ff)', '#ff0000 25% x'],
    ['color-mix(in srgb, #ff0000 calc(0.5 + 50%), #0000ff)', '0.5 + 50%'],
    ['color-mix(in srgb, #ff0000 calc(x0.5 * 50%), #0000ff)', 'x0.5 * 50%'],
    ['color-mix(in srgb, #ff0000 calc(0.5 * 50% x), #0000ff)', '0.5 * 50% x'],
  ])('fails on %s', (layer, unreadable) => {
    expect(() => shown([layer])).toThrow(new Error(`cannot read ${unreadable}`));
  });
});

describe('declarations', () => {
  it('reads every custom property with its value', () => {
    expect(declarations(':root { --glass-opacity:0.7; --grey-1: #111111; }')).toEqual(
      new Map([
        ['glass-opacity', '0.7'],
        ['grey-1', '#111111'],
      ]),
    );
  });
});
