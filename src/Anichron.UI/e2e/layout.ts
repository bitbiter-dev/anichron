import type { Locator } from '@playwright/test';
import { expect } from './test';

export async function boxOf(part: Locator) {
  const box = await part.boundingBox();
  if (!box) throw new Error(`${String(part)} has no box.`);
  return { ...box, right: box.x + box.width, bottom: box.y + box.height };
}

export async function expectOneCentreLine(title: Locator, buttons: Locator[]) {
  const centre = async (part: Locator) => {
    const { y, height } = await boxOf(part);
    return y + height / 2;
  };
  for (const control of buttons)
    await expect
      .poll(async () => Math.abs((await centre(control)) - (await centre(title))))
      .toBeLessThanOrEqual(1);
}

export async function expectRound(control: Locator) {
  const { width, height } = await boxOf(control);
  expect(width).toBeCloseTo(height, 0);
  const cornersInside = await control.evaluate((element) => {
    const { left, right, top, bottom } = element.getBoundingClientRect();
    const inset = 3;
    return [left + inset, right - inset]
      .flatMap((x) => [top + inset, bottom - inset].map((y) => document.elementFromPoint(x, y)))
      .filter((hit) => element.contains(hit)).length;
  });
  expect(cornersInside).toBe(0);
}
