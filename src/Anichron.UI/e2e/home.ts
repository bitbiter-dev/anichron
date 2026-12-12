import type { Page } from '@playwright/test';
import { todaysHeadline } from '../src/test/home';

export const homeHeading = async (page: Page) =>
  ({
    level: 1,
    name: todaysHeadline(new Date(await page.evaluate(() => Date.now()))),
    exact: true,
  }) as const;
