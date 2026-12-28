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
  const radius = await control.evaluate((element) =>
    parseFloat(getComputedStyle(element).borderRadius),
  );
  expect(radius).toBeGreaterThanOrEqual(width / 2);
}
