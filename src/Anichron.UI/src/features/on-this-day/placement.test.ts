import { expect, it } from 'vitest';
import { clipOf, placementOf, transformOf } from './placement';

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
