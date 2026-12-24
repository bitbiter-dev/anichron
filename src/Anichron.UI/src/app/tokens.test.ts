import { describe, expect, it } from 'vitest';
import {
  blend,
  contrastRatio,
  declarations,
  themeColours,
  type Theme,
} from '../shared/ui/contrast';
import { glassDefault, opacityRange } from '../shared/glass';
import tokens from '../shared/ui/tokens.css?raw';

const colours = (theme: Theme) => themeColours(tokens)[theme];
const glassOpacity = () => glassDefault().opacity;
const share = (name: string) => {
  const value = Number(declarations(tokens).get(name));
  if (Number.isNaN(value)) throw new Error(`--${name} is not a number in tokens.css`);
  return value;
};
const colour = (theme: Theme, name: string) => colours(theme)[name] ?? '';
const glassBarOpacity = () => share('glass-bar-opacity');
const playerGlassOpacity = () => share('player-glass-opacity');
const shaded = (theme: Theme, name: string, under: string) =>
  theme === 'light'
    ? blend(colour(theme, 'fg'), under, share(`${name}-tint`))
    : blend('#000000', under, share(`${name}-shade`));

const glassTone = (theme: Theme, opacity: number) =>
  theme === 'light'
    ? colour(theme, 'glass')
    : blend(
        colour(theme, 'glass'),
        colour(theme, 'surface'),
        Math.min(1, share('glass-lift') / opacity),
      );
const glassSolid = (theme: Theme) =>
  theme === 'light'
    ? colour(theme, 'surface-raised')
    : blend(colour(theme, 'glass'), colour(theme, 'surface'), share('glass-lift'));
const glassOver = (theme: Theme, under: string, opacity = glassOpacity()) =>
  blend(glassTone(theme, opacity), under, opacity);
const tintOf = (theme: Theme, name: string) =>
  blend(colour(theme, `backdrop-${name}`), colour(theme, 'surface'), share(`tint-${name}-share`));
const glowOf = (theme: Theme, name: string) =>
  theme === 'light' ? colour(theme, `backdrop-${name}`) : tintOf(theme, name);
const surfaces = ['surface', 'surface-raised'];

const knobOpacity = () => share('knob-opacity');
const knobShade = () => share('knob-shade');
const knobTint = () => share('knob-tint');
const knobOver = (theme: Theme, under: string) =>
  theme === 'light'
    ? blend(blend(colours(theme).knob ?? '', '#ffffff', knobShade()), under, knobOpacity())
    : blend(colours(theme).knob ?? '', blend('#ffffff', under, knobTint()), knobTint());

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

it('makes the glass see-through, more what lies under it than glass', () => {
  expect(glassOpacity()).toBeGreaterThan(0);
  expect(glassOpacity()).toBeLessThan(0.5);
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

  describe.each([
    ['the surface', () => colour(theme, 'surface')],
    ['the accent glow', () => glowOf(theme, 'accent')],
    ['the cool glow', () => glowOf(theme, 'cool')],
    ['the warm glow', () => glowOf(theme, 'warm')],
  ] as const)('on the glass card over %s', (_, backdrop) => {
    const glass = () => glassOver(theme, backdrop());
    const onGlass = (foreground: string) =>
      contrastRatio(colours(theme)[foreground] ?? '', glass());

    it.each(['fg', 'fg-muted', 'danger'])('reads %s at 4.5:1 or more', (foreground) => {
      expect(onGlass(foreground)).toBeGreaterThanOrEqual(4.5);
    });

    it.each(['focus', 'border'])('shows %s at 3:1 or more', (foreground) => {
      expect(onGlass(foreground)).toBeGreaterThanOrEqual(3);
    });

    it('reads fg on the tab knob', () => {
      expect(
        contrastRatio(colours(theme).fg ?? '', knobOver(theme, glass())),
      ).toBeGreaterThanOrEqual(4.5);
    });
  });

  it.each(['fg', 'fg-muted', 'accent', 'accent-on-backdrop', 'danger', 'success'])(
    'reads %s on the band over the surface',
    (foreground) => {
      const band = glassOver(theme, colour(theme, 'surface'));
      expect(contrastRatio(colours(theme)[foreground] ?? '', band)).toBeGreaterThanOrEqual(4.5);
    },
  );

  it('reads fg and fg-muted on the band at every opacity a user can choose', () => {
    const { minValue, maxValue, step } = opacityRange();
    const steps = Math.round((maxValue - minValue) / step);
    const unreadable = Array.from({ length: steps + 1 }, (_, at) => minValue + at * step).filter(
      (opacity) => {
        const band = glassOver(theme, colour(theme, 'surface'), opacity);
        return ['fg', 'fg-muted'].some((text) => contrastRatio(colour(theme, text), band) < 4.5);
      },
    );
    expect(unreadable).toEqual([]);
  });

  it.each(['fg', 'fg-muted', 'danger'])('reads %s on the opaque glass', (text) => {
    expect(contrastRatio(colour(theme, text), glassSolid(theme))).toBeGreaterThanOrEqual(4.5);
  });

  it.each([
    ['frosted', () => glassOver(theme, colour(theme, 'surface'))],
    ['opaque', () => glassSolid(theme)],
  ] as const)('keeps the %s raised glass lighter than the page', (_, raised) => {
    const page = colour(theme, 'surface');
    expect(contrastRatio(raised(), '#000000')).toBeGreaterThan(contrastRatio(page, '#000000'));
  });

  it('reads the chosen segment on its knob', () => {
    expect(ratio('fg', 'segment')).toBeGreaterThanOrEqual(4.5);
  });

  it('reads text in a field, and shows its outline and focus ring against it', () => {
    const field = blend(colour(theme, 'fg'), colour(theme, 'surface'), share('field-tint'));
    expect(contrastRatio(colour(theme, 'fg'), field)).toBeGreaterThanOrEqual(4.5);
    expect(contrastRatio(colour(theme, 'fg-muted'), field)).toBeGreaterThanOrEqual(4.5);
    for (const line of ['border', 'danger', 'focus'])
      expect(contrastRatio(colour(theme, line), field)).toBeGreaterThanOrEqual(3);
  });

  it.each(['accent', 'accent-hover', 'accent-pressed'])(
    'reads on-accent where the text starts on the dome of a primary button in %s',
    (fill) => {
      const textStarts = 0.3;
      const lit = blend(
        '#ffffff',
        colour(theme, fill),
        share('dome-light') * (1 - textStarts / share('dome-reach')),
      );
      expect(contrastRatio(colour(theme, 'on-accent'), lit)).toBeGreaterThanOrEqual(4.5);
    },
  );

  describe.each(['accent', 'cool', 'warm'])('on Settings over the %s tint', (name) => {
    const tint = () => tintOf(theme, name);

    const band = () => glassOver(theme, tint());

    it.each(['fg', 'fg-muted'])('reads %s on the segmented track', (foreground) => {
      expect(
        contrastRatio(colour(theme, foreground), shaded(theme, 'track', band())),
      ).toBeGreaterThanOrEqual(4.5);
    });

    it.each(['fg', 'fg-muted'])('reads %s under a shelf, on the tint itself', (foreground) => {
      expect(contrastRatio(colour(theme, foreground), tint())).toBeGreaterThanOrEqual(4.5);
    });

    it.each(['fg', 'fg-muted', 'danger', 'success', 'accent-on-backdrop'])(
      'reads %s on the band',
      (foreground) => {
        expect(contrastRatio(colours(theme)[foreground] ?? '', band())).toBeGreaterThanOrEqual(4.5);
      },
    );

    it.each(['fg', 'fg-muted', 'danger', 'success', 'accent-on-backdrop'])(
      'reads %s on a striped row of the band',
      (foreground) => {
        const stripe = shaded(theme, 'band-stripe', band());
        expect(contrastRatio(colours(theme)[foreground] ?? '', stripe)).toBeGreaterThanOrEqual(4.5);
      },
    );

    it('reads accent-on-backdrop on the tint itself', () => {
      expect(
        contrastRatio(colours(theme)['accent-on-backdrop'] ?? '', tint()),
      ).toBeGreaterThanOrEqual(4.5);
    });
  });

  it('reads fg on the bubble', () => {
    expect(ratio('fg', 'bubble')).toBeGreaterThanOrEqual(4.5);
  });

  it('reads danger on the Sign out pill, danger mixed into the bubble', () => {
    const pill = blend(colours(theme).danger ?? '', colours(theme).bubble ?? '', 0.06);
    expect(contrastRatio(colours(theme).danger ?? '', pill)).toBeGreaterThanOrEqual(4.5);
  });

  it.each(['#000000', '#ffffff'])(
    'sets the tab knob apart from the glass card over %s',
    (under) => {
      const glass = glassOver(theme, under);
      expect(contrastRatio(knobOver(theme, glass), glass)).toBeGreaterThanOrEqual(1.1);
    },
  );

  it('reads fg on the solid tab knob, on the opaque pill', () => {
    const pill = glassSolid(theme);
    expect(contrastRatio(colours(theme).fg ?? '', knobOver(theme, pill))).toBeGreaterThanOrEqual(
      4.5,
    );
  });

  it.each(['player', 'on-player'])('reads on-player on the player glass over %s', (backdrop) => {
    const glass = blend(
      colours(theme)['player-glass'] ?? '',
      colours(theme)[backdrop] ?? '',
      playerGlassOpacity(),
    );
    expect(contrastRatio(colours(theme)['on-player'] ?? '', glass)).toBeGreaterThanOrEqual(4.5);
  });

  it('shows player-like on the player glass over the player', () => {
    const glass = blend(
      colours(theme)['player-glass'] ?? '',
      colours(theme).player ?? '',
      playerGlassOpacity(),
    );
    expect(contrastRatio(colours(theme)['player-like'] ?? '', glass)).toBeGreaterThanOrEqual(3);
  });

  describe.each(['player-accent', 'player-star'])('%s', (foreground) => {
    it.each(['player', 'on-player'])('shows on the player glass over %s', (backdrop) => {
      const glass = blend(
        colours(theme)['player-glass'] ?? '',
        colours(theme)[backdrop] ?? '',
        playerGlassOpacity(),
      );
      expect(contrastRatio(colours(theme)[foreground] ?? '', glass)).toBeGreaterThanOrEqual(3);
    });
  });

  it('keeps the player black', () => {
    expect(colours(theme).player).toBe('#000000');
  });
});
