import { describe, expect, it, onTestFinished } from 'vitest';
import { placedOf } from './pop';

describe('measuring an element', () => {
  function element(radius: string, drawnWidth: number) {
    const measured = document.createElement('div');
    measured.style.borderTopLeftRadius = radius;
    Object.defineProperty(measured, 'offsetWidth', { value: drawnWidth });
    measured.getBoundingClientRect = () => DOMRect.fromRect({ x: 4, y: 8, width: 50, height: 60 });
    document.body.append(measured);
    onTestFinished(() => {
      measured.remove();
    });
    return measured;
  }

  it('reads its box and its corner as drawn, scaled as it is on screen', () => {
    expect(placedOf(element('24px', 100))).toEqual({
      x: 4,
      y: 8,
      width: 50,
      height: 60,
      radius: 12,
    });
  });

  it('keeps the corner as styled when nothing is drawn yet', () => {
    expect(placedOf(element('24px', 0)).radius).toBe(24);
  });

  it('reads square corners when none is styled', () => {
    expect(placedOf(element('', 100)).radius).toBe(0);
  });
});
