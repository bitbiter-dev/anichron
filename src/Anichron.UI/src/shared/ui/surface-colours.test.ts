import { expect, it } from 'vitest';
import { surfaceColours, withSurfaceColours } from './surface-colours';

const tokens = `
  --grey-1: #eeeeee;
  --grey-9: #111111;
  --color-surface: light-dark(var(--grey-1), var(--grey-9));
`;

it('reads each scheme’s surface colour', () => {
  expect(surfaceColours(tokens)).toEqual({ light: '#eeeeee', dark: '#111111' });
});

it('fills every placeholder with its scheme’s surface colour', () => {
  expect(
    withSurfaceColours('%SURFACE_LIGHT% %SURFACE_DARK% %SURFACE_LIGHT% %SURFACE_DARK%', tokens),
  ).toBe('#eeeeee #111111 #eeeeee #111111');
});

it('leaves text without placeholders as it is', () => {
  expect(withSurfaceColours('{ "name": "x" }', tokens)).toBe('{ "name": "x" }');
});

it('fails when the tokens declare no surface', () => {
  expect(() => surfaceColours('--color-fg: #000000;')).toThrow(
    'the tokens declare no --color-surface',
  );
});
