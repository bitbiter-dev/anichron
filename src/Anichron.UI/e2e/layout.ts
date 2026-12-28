import type { Locator, Page } from '@playwright/test';

export const floatingGap = 12;

export async function boxOf(locator: Locator) {
  const box = await locator.boundingBox();
  if (!box) throw new Error('It has no box.');
  return box;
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
