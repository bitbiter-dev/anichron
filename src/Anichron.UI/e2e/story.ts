import type { Page } from '@playwright/test';
import { mediaDay } from './accounts';

export const today = new Date(`${mediaDay}T09:00:00Z`);

export const story = (page: Page, day = 'June 15') =>
  page.getByRole('dialog', { name: `Flashback from ${day}` });
export const memory = (page: Page, name: string) =>
  story(page).getByRole('img', { name, exact: true });
export const button = (page: Page, name: string) =>
  story(page).getByRole('button', { name, exact: true });

export async function freezeClock(page: Page) {
  await page.clock.pauseAt((await page.evaluate(() => Date.now())) + 500);
}
