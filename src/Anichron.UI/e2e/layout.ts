import type { Locator, Page } from '@playwright/test';

export async function edgesOf(locator: Locator) {
  const box = await locator.boundingBox();
  if (!box) throw new Error('It has no box.');
  const { x, y, width, height } = box;
  return { left: x, right: x + width, top: y, bottom: y + height, width, height };
}

export const tabPill = (page: Page) => page.getByTestId('tab-pill');

export const selectionBar = (page: Page) =>
  page.locator('[data-floating="page"]').getByRole('button');

export async function gapBetween(upper: Locator, lower: Locator) {
  return (await edgesOf(lower)).top - (await edgesOf(upper)).bottom;
}
