import { describe, expect, it } from 'vitest';
import { reduceMotion } from '../../test/reduced-motion';
import { motionTiming, tokenTiming } from './motion-timing';

const css = `@theme {
  --duration-before: 1ms;
}

:root {
  --duration-quick: 150ms;
  --duration-slow: 1.5s;
  --duration-kept: 300ms;
  --ease-curve: linear(
    0,
    0.5,
    1
  );
  --ease-spaced: cubic-bezier(0.42,  0, 0.58,
    1);
  --ease-named: ease-in-out;
  --duration-wrong: 300px;
  --duration-negative: -20ms;
  --duration-list: 20ms 30ms;
  --ease-prefixed: steps(2) cubic-bezier(0, 0, 1, 1);
  --ease-suffixed: cubic-bezier(0, 0, 1, 1) steps(2);
  --delay-later: 20ms;
}

@media (prefers-reduced-motion: reduce) {
  :root {
    --duration-quick: 0ms;
  }
}

@theme {
  --duration-after: 2ms;
}
`;

describe('tokenTiming', () => {
  const full = () => tokenTiming(css, false);
  const reduced = () => tokenTiming(css, true);

  it('reads a duration in milliseconds and in seconds', () => {
    expect(full().milliseconds('duration-quick')).toBe(150);
    expect(full().milliseconds('duration-slow')).toBe(1500);
    expect(full().milliseconds('delay-later')).toBe(20);
    expect(full().seconds('duration-quick')).toBe(0.15);
    expect(full().seconds('duration-slow')).toBe(1.5);
  });

  it('reads the reduced-motion value where the token declares one, else the full one', () => {
    expect(reduced().milliseconds('duration-quick')).toBe(0);
    expect(reduced().seconds('duration-quick')).toBe(0);
    expect(reduced().milliseconds('duration-kept')).toBe(300);
  });

  it('reads an easing as one line of CSS', () => {
    expect(full().easing('ease-curve')).toBe('linear(0, 0.5, 1)');
    expect(full().easing('ease-spaced')).toBe('cubic-bezier(0.42, 0, 0.58, 1)');
    expect(full().easing('ease-named')).toBe('ease-in-out');
  });

  it('reads a cubic-bezier() easing as its four numbers', () => {
    expect(full().bezier('ease-spaced')).toEqual([0.42, 0, 0.58, 1]);
  });

  it('rejects an easing motion cannot read as a bezier', () => {
    expect(() => full().bezier('ease-curve')).toThrow(
      '--ease-curve is linear(0, 0.5, 1), not a cubic-bezier()',
    );
    expect(() => full().bezier('ease-named')).toThrow(
      '--ease-named is ease-in-out, not a cubic-bezier()',
    );
    expect(() => full().bezier('ease-prefixed')).toThrow(
      '--ease-prefixed is steps(2) cubic-bezier(0, 0, 1, 1), not a cubic-bezier()',
    );
    expect(() => full().bezier('ease-suffixed')).toThrow(
      '--ease-suffixed is cubic-bezier(0, 0, 1, 1) steps(2), not a cubic-bezier()',
    );
  });

  it('rejects a duration in another unit', () => {
    expect(() => full().milliseconds('duration-wrong')).toThrow(
      '--duration-wrong is 300px, not a duration',
    );
    expect(() => full().milliseconds('duration-negative')).toThrow(
      '--duration-negative is -20ms, not a duration',
    );
    expect(() => full().milliseconds('duration-list')).toThrow(
      '--duration-list is 20ms 30ms, not a duration',
    );
    expect(() => full().milliseconds('ease-named')).toThrow(
      '--ease-named is ease-in-out, not a duration',
    );
  });

  it('reads only the root blocks', () => {
    expect(() => full().milliseconds('duration-before')).toThrow(
      '--duration-before is not declared in tokens.css',
    );
    expect(() => full().milliseconds('duration-after')).toThrow(
      '--duration-after is not declared in tokens.css',
    );
    expect(() => reduced().easing('ease-missing')).toThrow(
      '--ease-missing is not declared in tokens.css',
    );
  });
});

describe('motionTiming', () => {
  it('reads the design tokens', () => {
    expect(motionTiming().milliseconds('duration-fast')).toBe(150);
    expect(motionTiming().bezier('ease-story-pop')).toEqual([0.22, 1, 0.36, 1]);
    expect(motionTiming().number('scale-pressed')).toBe(0.94);
  });

  it('reads their reduced-motion values while the user asks for less motion', () => {
    reduceMotion();

    expect(motionTiming().milliseconds('duration-fast')).toBe(0);
    expect(motionTiming().milliseconds('duration-shove')).toBe(300);
  });
});
