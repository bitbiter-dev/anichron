import type { Locator, Page } from '@playwright/test';
import { storyTitle } from '../src/features/on-this-day/day';
import { mediaDay } from './accounts';
import { text } from './locale';
import { expect } from './test';

export const today = new Date(`${mediaDay}T09:00:00Z`);

export const story = (page: Page, day = mediaDay) =>
  page.getByRole('dialog', { name: storyTitle(text, day) });
export const memory = (page: Page, name: string) =>
  story(page).getByRole('img', { name, exact: true });
export const button = (page: Page, name: string) =>
  story(page).getByRole('button', { name, exact: true });

export async function freezeClock(page: Page) {
  await page.clock.pauseAt((await page.evaluate(() => Date.now())) + 500);
}

export async function boxOf(part: Locator) {
  const box = await part.boundingBox();
  if (!box) throw new Error(`${String(part)} is not on the page.`);
  const { x, y, width, height } = box;
  return { left: x, right: x + width, top: y, bottom: y + height, width, height };
}

export async function expectOneCentreLine(title: Locator, buttons: Locator[]) {
  const centre = async (part: Locator) => {
    const { top, bottom } = await boxOf(part);
    return (top + bottom) / 2;
  };
  for (const control of buttons)
    await expect
      .poll(async () => Math.abs((await centre(control)) - (await centre(title))))
      .toBeLessThanOrEqual(1);
}

export const actionPill = (viewer: Locator) => viewer.locator('[data-floating="player"]');
