import type { Locator, Page } from '@playwright/test';
import { storyTitle } from '../src/features/on-this-day/day';
import { mediaDay } from './accounts';
import { text } from './locale';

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

export const actionPill = (viewer: Locator) => viewer.locator('[data-floating="player"]');
