import { describe, expect, it, onTestFinished } from 'vitest';
import { clipOf, closingFrames, placedOf, placementOf, transformOf } from './placement';

const viewport = { width: 400, height: 800 };

it('places the full screen where it is, square-cornered', () => {
  const placement = placementOf({ x: 0, y: 0, width: 400, height: 800, radius: 0 }, viewport);

  expect(placement).toEqual({ x: 0, y: 0, scale: 1, insetX: 0, insetY: 0, radius: 0 });
});

it('covers a square thumbnail with the middle of the screen, scaled to its width', () => {
  const placement = placementOf({ x: 16, y: 100, width: 100, height: 100, radius: 8 }, viewport);

  expect(placement).toEqual({ x: 16, y: 50, scale: 0.25, insetX: 0, insetY: 200, radius: 32 });
});

it('scales to the height when the box is taller than the screen is', () => {
  const placement = placementOf({ x: 10, y: 20, width: 100, height: 400, radius: 0 }, viewport);

  expect(placement).toEqual({ x: -40, y: 20, scale: 0.5, insetX: 100, insetY: 0, radius: 0 });
});

it("rounds a circle's corners to half its side, however large the radius it reports", () => {
  const placement = placementOf({ x: 0, y: 0, width: 100, height: 100, radius: 1e9 }, viewport);

  expect(placement?.radius).toBe(200);
});

it('rounds a wide box to half its height', () => {
  const placement = placementOf({ x: 0, y: 0, width: 200, height: 40, radius: 99 }, viewport);

  expect(placement?.radius).toBe(40);
});

it('places nothing for a box with no area', () => {
  expect(placementOf({ x: 5, y: 5, width: 0, height: 64, radius: 0 }, viewport)).toBeNull();
  expect(placementOf({ x: 5, y: 5, width: 64, height: 0, radius: 0 }, viewport)).toBeNull();
});

it('writes a placement as a transform from the top left corner and a rounded inset', () => {
  const placement = { x: 16, y: 68, scale: 0.16, insetX: 0, insetY: 200, radius: 50 };

  expect(transformOf(placement)).toBe('translate(16px, 68px) scale(0.16)');
  expect(clipOf(placement)).toBe('inset(200px 0px round 50px)');
});

describe('closing frames', () => {
  const screen = { x: 0, y: 0, width: 400, height: 800, radius: 0 };
  const thumbnail = { x: 16, y: 100, width: 100, height: 100, radius: 8 };

  it('shrink from where the story is to the thumbnail, fading into it once mostly there', () => {
    expect(closingFrames(screen, thumbnail, viewport, false)).toEqual([
      {
        transform: 'translate(0px, 0px) scale(1)',
        clipPath: 'inset(0px 0px round 0px)',
        opacity: 1,
      },
      { offset: 0.6, opacity: 1 },
      {
        transform: 'translate(16px, 50px) scale(0.25)',
        clipPath: 'inset(200px 0px round 32px)',
        opacity: 0,
      },
    ]);
  });

  it('only fade without a thumbnail, under reduced motion, or from nowhere', () => {
    const fade = [{ opacity: 1 }, { opacity: 0 }];

    expect(closingFrames(screen, undefined, viewport, false)).toEqual(fade);
    expect(closingFrames(screen, thumbnail, viewport, true)).toEqual(fade);
    expect(closingFrames({ ...screen, width: 0 }, thumbnail, viewport, false)).toEqual(fade);
    expect(closingFrames(screen, { ...thumbnail, height: 0 }, viewport, false)).toEqual(fade);
  });
});

it('rounds a narrow box to half its width', () => {
  const placement = placementOf({ x: 0, y: 0, width: 40, height: 400, radius: 99 }, viewport);

  expect(placement?.radius).toBe(40);
});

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
