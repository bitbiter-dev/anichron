import { describe, expect, it } from 'vitest';
import {
  blend,
  contrastRatio,
  declarations,
  themeColours,
  type Theme,
} from '../shared/ui/contrast';
import { glassDefault } from '../shared/glass';
import tokens from '../shared/ui/tokens.css?raw';

const colours = (theme: Theme) => themeColours(tokens)[theme];
const glassOpacity = () => glassDefault().opacity;
const glassBarOpacity = () => Number(declarations(tokens).get('glass-bar-opacity'));
const bandStripeOpacity = () => Number(declarations(tokens).get('band-stripe-opacity'));
const playerGlassOpacity = () => Number(declarations(tokens).get('player-glass-opacity'));
const surfaces = ['surface', 'surface-raised'];

const knobOpacity = () => Number(declarations(tokens).get('knob-opacity'));
const knobShade = () => Number(declarations(tokens).get('knob-shade'));
const knobTint = () => Number(declarations(tokens).get('knob-tint'));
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

  describe.each(['surface', 'backdrop-accent', 'backdrop-cool', 'backdrop-warm'])(
    'on the glass card over %s',
    (backdrop) => {
      const glass = () =>
        blend(colours(theme).glass ?? '', colours(theme)[backdrop] ?? '', glassOpacity());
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
    },
  );

  it.each(['fg', 'fg-muted', 'accent', 'accent-on-backdrop', 'danger', 'success'])(
    'reads %s on the band over the surface',
    (foreground) => {
      const band = blend(colours(theme).glass ?? '', colours(theme).surface ?? '', glassOpacity());
      expect(contrastRatio(colours(theme)[foreground] ?? '', band)).toBeGreaterThanOrEqual(4.5);
    },
  );

  describe.each([
    ['backdrop-accent', 0.55],
    ['backdrop-cool', 0.5],
    ['backdrop-warm', 0.45],
  ])('on Settings over the %s tint', (backdrop, share) => {
    const tint = () => blend(colours(theme)[backdrop] ?? '', colours(theme).surface ?? '', share);

    const band = () => blend(colours(theme).glass ?? '', tint(), glassOpacity());

    it.each(['fg', 'fg-muted', 'danger', 'success', 'accent-on-backdrop'])(
      'reads %s on the band',
      (foreground) => {
        expect(contrastRatio(colours(theme)[foreground] ?? '', band())).toBeGreaterThanOrEqual(4.5);
      },
    );

    it.each(['fg', 'fg-muted', 'danger', 'success', 'accent-on-backdrop'])(
      'reads %s on a striped row of the band',
      (foreground) => {
        const stripe = blend(colours(theme).fg ?? '', band(), bandStripeOpacity());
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
      const glass = blend(colours(theme).glass ?? '', under, glassOpacity());
      expect(contrastRatio(knobOver(theme, glass), glass)).toBeGreaterThanOrEqual(1.1);
    },
  );

  it('reads fg on the solid tab knob, on the opaque pill', () => {
    const pill = colours(theme)['surface-raised'] ?? '';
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
