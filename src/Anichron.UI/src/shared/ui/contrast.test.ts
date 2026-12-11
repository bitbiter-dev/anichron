import { describe, expect, it } from 'vitest';
import { blend, contrastRatio, declarations, themeColours } from './contrast';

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
    'x var(--color-ink)',
    'var(--color-ink) x',
    'x#111111',
    '#1111111',
  ])('fails on %s, a colour it cannot read', (value) => {
    expect(() => themeColours(`@theme { --color-ink: ${value}; }`)).toThrow(
      `${value} is not a #rrggbb or oklch() colour`,
    );
  });
});

describe('blend', () => {
  it('lays a colour over another at an opacity, as sRGB compositing does', () => {
    expect(blend('#ffffff', '#000000', 0.5)).toBe('#808080');
    expect(blend('#ff0000', '#0000ff', 0.25)).toBe('#4000bf');
  });

  it('pads each channel to two digits', () => {
    expect(blend('#0a0a0a', '#000000', 1)).toBe('#0a0a0a');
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
