import { describe, expect, it } from 'vitest';
import {
  contrastRatio,
  declarations,
  shownColour,
  themeColours,
  type Theme,
} from '../shared/ui/contrast';
import { glassDefault, opacityRange } from '../shared/glass';
import { linkStyles } from '../shared/ui/Row';
import tokens from '../shared/ui/tokens.css?raw';

const colours = (theme: Theme) => themeColours(tokens)[theme];
const share = (name: string) => {
  const value = Number(declarations(tokens).get(name));
  if (Number.isNaN(value)) throw new Error(`--${name} is not a number in tokens.css`);
  return value;
};
const colour = (theme: Theme, name: string) => colours(theme)[name] ?? '';
const glassBarOpacity = () => share('glass-bar-opacity');
const colourVar = (name: string) => `var(--color-${name})`;
const shown = (theme: Theme, layers: string[], opacity = glassDefault().opacity) =>
  shownColour(tokens, theme, layers, {
    'glass-default-opacity': String(glassDefault().opacity),
    'glass-opacity': String(opacity),
  });

const page = () => colourVar('surface');
const glows = () =>
  ['accent', 'cool', 'warm'].map((name) => [`the ${name} glow`, `var(--glow-${name})`] as const);
const surfaces = ['surface', 'surface-raised'];

const text = [
  ...surfaces.flatMap((surface) => [
    ['fg', surface],
    ['fg-muted', surface],
    ['accent', surface],
    ['danger', surface],
    ['success', surface],
  ]),
  ['danger', 'danger-tint'],
  ['surface', 'fg-muted'],
  ['surface', 'danger'],
  ['on-accent', 'accent'],
  ['on-accent', 'accent-hover'],
  ['on-accent', 'accent-pressed'],
  ['on-player', 'player'],
];
const nonText = surfaces.flatMap((surface) => [
  ['focus', surface],
  ['border', surface],
]);

it('makes a panel see-through, more what lies under it than glass', () => {
  expect(share('panel-opacity')).toBeGreaterThan(0);
  expect(share('panel-opacity')).toBeLessThan(0.5);
});

it('makes the top bar nearly solid glass, so text scrolling under it never competes with its title', () => {
  expect(glassBarOpacity()).toBeGreaterThanOrEqual(0.9);
  expect(glassBarOpacity()).toBeLessThan(1);
});

describe.each<Theme>(['light', 'dark'])('the %s theme', (theme) => {
  const ratio = (foreground: string, background: string) =>
    contrastRatio(colours(theme)[foreground] ?? '', colours(theme)[background] ?? '');

  it('has exactly the semantic colours', () => {
    expect(Object.keys(colours(theme)).sort()).toEqual([
      'accent',
      'accent-hover',
      'accent-on-backdrop',
      'accent-pressed',
      'backdrop-accent',
      'backdrop-cool',
      'backdrop-warm',
      'border',
      'bubble',
      'danger',
      'danger-tint',
      'fg',
      'fg-muted',
      'float',
      'focus',
      'glass',
      'knob',
      'on-accent',
      'on-player',
      'player',
      'player-accent',
      'player-glass',
      'player-like',
      'player-star',
      'scrim',
      'segment',
      'skeleton',
      'success',
      'surface',
      'surface-raised',
    ]);
  });

  it.each(text)('reads %s on %s at 4.5:1 or more', (foreground, background) => {
    expect(ratio(foreground, background)).toBeGreaterThanOrEqual(4.5);
  });

  it.each(nonText)('shows %s against %s at 3:1 or more', (foreground, background) => {
    expect(ratio(foreground, background)).toBeGreaterThanOrEqual(3);
  });

  const on = (foreground: string, layers: string[], opacity?: number) =>
    contrastRatio(colour(theme, foreground), shown(theme, layers, opacity));

  describe.each([['the surface', page()], ...glows()] as const)(
    'on the glass card over %s',
    (_, backdrop) => {
      const glass = ['var(--panel-fill)', backdrop];
      const onGlass = (foreground: string) => on(foreground, glass);

      it.each(['fg', 'fg-muted', 'danger'])('reads %s at 4.5:1 or more', (foreground) => {
        expect(onGlass(foreground)).toBeGreaterThanOrEqual(4.5);
      });

      it.each(['focus', 'border'])('shows %s at 3:1 or more', (foreground) => {
        expect(onGlass(foreground)).toBeGreaterThanOrEqual(3);
      });

      it('reads fg on the tab knob of the floating glass', () => {
        expect(on('fg', ['var(--knob)', 'var(--float-fill)', backdrop])).toBeGreaterThanOrEqual(
          4.5,
        );
      });
    },
  );

  it.each(['fg', 'fg-muted', 'accent', 'accent-on-backdrop', 'danger', 'success'])(
    'reads %s on the band over the surface',
    (foreground) => {
      expect(on(foreground, ['var(--panel-fill)', page()])).toBeGreaterThanOrEqual(4.5);
    },
  );

  it.each([
    ['the page', [page()]],
    ['the band', ['var(--panel-fill)', page()]],
  ] as const)('sets a skeleton apart from %s', (_, under) => {
    expect(on('skeleton', [...under])).toBeGreaterThanOrEqual(1.2);
  });

  it.each([
    ['the surface', page()],
    ['the accent tint', 'var(--tint-accent)'],
    ['the cool tint', 'var(--tint-cool)'],
    ['the warm tint', 'var(--tint-warm)'],
  ])('reads fg on the floating glass over %s at every opacity a user can choose', (_, under) => {
    const { minValue, maxValue, step } = opacityRange();
    const steps = Math.round((maxValue - minValue) / step);
    const unreadable = Array.from({ length: steps + 1 }, (_, at) => minValue + at * step).filter(
      (opacity) => on('fg', ['var(--float-fill)', under], opacity) < 4.5,
    );
    expect(unreadable).toEqual([]);
  });

  it.each(['fg', 'fg-muted', 'danger'])('reads %s on the opaque glass', (text) => {
    expect(on(text, ['var(--glass-solid)'])).toBeGreaterThanOrEqual(4.5);
  });

  it.each([
    ['frosted', ['var(--panel-fill)', page()]],
    ['floating', ['var(--float-fill)', page()]],
    ['opaque', ['var(--glass-solid)']],
  ] as const)('keeps the %s raised glass lighter than the page', (_, raised) => {
    const light = (layers: readonly string[]) =>
      contrastRatio(shown(theme, [...layers]), '#000000');
    expect(light(raised)).toBeGreaterThan(light([page()]));
  });

  it('reads the chosen segment on its knob', () => {
    expect(ratio('fg', 'segment')).toBeGreaterThanOrEqual(4.5);
  });

  it('reads text in a field, and shows its outline and focus ring against it', () => {
    for (const text of ['fg', 'fg-muted'])
      expect(on(text, ['var(--field)'])).toBeGreaterThanOrEqual(4.5);
    for (const line of ['border', 'danger', 'focus'])
      expect(on(line, ['var(--field)'])).toBeGreaterThanOrEqual(3);
  });

  it.each(['accent', 'accent-hover', 'accent-pressed'])(
    'reads on-accent where the text starts on the dome of a primary button in %s',
    (fill) => {
      const textStarts = 0.3;
      const light = share('dome-light') * (1 - textStarts / share('dome-reach'));
      expect(
        on('on-accent', [`rgb(255 255 255 / ${String(light)})`, colourVar(fill)]),
      ).toBeGreaterThanOrEqual(4.5);
    },
  );

  describe.each(['accent', 'cool', 'warm'])('on Settings over the %s tint', (name) => {
    const tint = [`var(--tint-${name})`];
    const band = ['var(--panel-fill)', ...tint];

    it.each(['fg', 'fg-muted'])('reads %s on the segmented track', (foreground) => {
      expect(on(foreground, ['var(--track)', ...band])).toBeGreaterThanOrEqual(4.5);
    });

    it('sinks the segmented track into the band', () => {
      const light = (layers: string[]) => contrastRatio(shown(theme, layers), '#000000');
      expect(light(['var(--track)', ...band])).toBeLessThan(light(band));
    });

    it('sets a skeleton apart from the band', () => {
      expect(on('skeleton', band)).toBeGreaterThanOrEqual(1.1);
    });

    it.each(['fg', 'fg-muted'])('reads %s under a shelf, on the tint itself', (foreground) => {
      expect(on(foreground, tint)).toBeGreaterThanOrEqual(4.5);
    });

    it.each(['fg', 'fg-muted', 'danger', 'success', 'accent-on-backdrop'])(
      'reads %s on the band',
      (foreground) => {
        expect(on(foreground, band)).toBeGreaterThanOrEqual(4.5);
      },
    );

    it.each(['fg', 'fg-muted', 'danger', 'success', 'accent-on-backdrop'])(
      'reads %s on a striped row of the band',
      (foreground) => {
        expect(on(foreground, ['var(--band-stripe)', ...band])).toBeGreaterThanOrEqual(4.5);
      },
    );

    it('reads a link on the band and on its striped rows', () => {
      const link = /text-([\w-]+)/.exec(linkStyles())?.[1] ?? '';
      for (const layers of [band, ['var(--band-stripe)', ...band]])
        expect(on(link, layers)).toBeGreaterThanOrEqual(4.5);
    });

    it('reads accent-on-backdrop on the tint itself', () => {
      expect(on('accent-on-backdrop', tint)).toBeGreaterThanOrEqual(4.5);
    });
  });

  it('reads fg on the bubble', () => {
    expect(ratio('fg', 'bubble')).toBeGreaterThanOrEqual(4.5);
  });

  it('reads danger on the Sign out pill, danger mixed into the bubble', () => {
    const pill = `color-mix(in srgb, ${colourVar('danger')} 6%, ${colourVar('bubble')})`;
    expect(on('danger', [pill])).toBeGreaterThanOrEqual(4.5);
  });

  it.each(['#000000', '#ffffff'])(
    'sets the tab knob apart from the floating glass over %s',
    (under) => {
      const glass = ['var(--float-fill)', under];
      expect(
        contrastRatio(shown(theme, ['var(--knob)', ...glass]), shown(theme, glass)),
      ).toBeGreaterThanOrEqual(1.09);
    },
  );

  it('reads fg on the solid tab knob, on the opaque pill', () => {
    expect(on('fg', ['var(--knob-solid)'])).toBeGreaterThanOrEqual(4.5);
  });

  it.each(['player', 'on-player'])('reads on-player on the player glass over %s', (backdrop) => {
    expect(on('on-player', ['var(--player-fill)', colourVar(backdrop)])).toBeGreaterThanOrEqual(
      4.5,
    );
  });

  it.each([
    ["the player's glass", ['var(--player-fill)', colourVar('on-player')]],
    ["a panel's glass", ['var(--panel-fill)', page()]],
  ])("keeps %s whatever the user's opacity", (_, glass) => {
    const { minValue, maxValue } = opacityRange();
    expect(shown(theme, glass, minValue)).toBe(shown(theme, glass));
    expect(shown(theme, glass, maxValue)).toBe(shown(theme, glass));
  });

  it('shows player-like on the player glass over the player', () => {
    expect(on('player-like', ['var(--player-fill)', colourVar('player')])).toBeGreaterThanOrEqual(
      3,
    );
  });

  describe.each(['player-accent', 'player-star'])('%s', (foreground) => {
    it.each(['player', 'on-player'])('shows on the player glass over %s', (backdrop) => {
      expect(on(foreground, ['var(--player-fill)', colourVar(backdrop)])).toBeGreaterThanOrEqual(3);
    });
  });

  it('keeps the player black', () => {
    expect(colours(theme).player).toBe('#000000');
  });
});
