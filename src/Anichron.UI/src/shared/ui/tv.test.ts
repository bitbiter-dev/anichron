import { describe, expect, it } from 'vitest';
import { focusVariant, focusVariantOf, pressVariant, tv } from './tv';

const merge = (base: string, override: string) => tv({ base })({ class: override });

const rowWithoutTransition = focusVariantOf('focus-ring-row', 'transition-none');

describe('tv', () => {
  it('keeps a type size next to a text colour', () => {
    expect(merge('text-small', 'text-danger')).toBe('text-small text-danger');
  });

  it.each([
    ['text-small', 'text-title'],
    ['text-title', 'text-body'],
    ['text-body', 'text-small'],
    ['rounded-field', 'rounded-card'],
    ['rounded-card', 'rounded-field'],
  ])('lets a caller’s %s give way to %s', (base, override) => {
    expect(merge(base, override)).toBe(override);
  });

  it('lets a caller’s colour override the default', () => {
    expect(merge('bg-accent text-on-accent', 'bg-surface')).toBe('text-on-accent bg-surface');
  });

  it.each([
    [true, 'focus-ring'],
    [false, 'outline-none'],
  ])('draws the focus ring only on keyboard focus (%s)', (isFocusVisible, classes) => {
    expect(tv({ variants: focusVariant })({ isFocusVisible })).toBe(classes);
  });

  it.each([
    [true, 'focus-ring-row transition-none'],
    [false, 'outline-none'],
  ])('adds a class to a chosen ring only on keyboard focus (%s)', (isFocusVisible, classes) => {
    expect(tv({ variants: rowWithoutTransition })({ isFocusVisible })).toBe(classes);
  });

  it.each([
    [true, 'duration-(--duration-press-in) motion-safe:scale-(--scale-pressed)'],
    [false, 'duration-(--duration-press-out)'],
  ])('presses in quickly and lets go slowly (%s)', (isPressed, classes) => {
    expect(tv({ variants: pressVariant })({ isPressed })).toBe(classes);
  });

  it('draws no ring and lets go slowly when given no state', () => {
    expect(tv({ variants: { ...focusVariant, ...pressVariant } })()).toBe(
      'outline-none duration-(--duration-press-out)',
    );
  });
});
