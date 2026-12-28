import type { Locator, Page } from '@playwright/test';
import { expect } from './test';

export const floatingGap = 12;

export async function boxOf(part: Locator) {
  const box = await part.boundingBox();
  if (!box) throw new Error(`${String(part)} has no box.`);
  return { ...box, right: box.x + box.width, bottom: box.y + box.height };
}

export const textBounds = (locator: Locator) =>
  locator.evaluate((element) => {
    const range = document.createRange();
    range.selectNodeContents(element);
    const { left, right, top, bottom } = range.getBoundingClientRect();
    return { left, right, top, bottom };
  });

export async function edgesOf(locator: Locator) {
  const { x, y, width, height } = await boxOf(locator);
  return { left: x, right: x + width, top: y, bottom: y + height, width, height };
}

export const tabPill = (page: Page) => page.getByTestId('tab-pill');

export const selectionBar = (page: Page) =>
  page.locator('[data-floating="page"]').getByRole('button');

export async function gapBetween(upper: Locator, lower: Locator) {
  return (await edgesOf(lower)).top - (await edgesOf(upper)).bottom;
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
