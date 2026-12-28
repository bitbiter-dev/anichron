import type { APIRequestContext, Locator, Page } from '@playwright/test';
import type { components } from '../src/api/generated/v1';
import { assetsOfDay, mediaUser, signIn, webSignIn } from './accounts';
import { edgesOf } from './layout';
import { germanText } from './locale';
import { today } from './story';
import { type Capture, expect, test } from './test';

type HiddenAssetsPage = components['schemas']['HiddenAssetsPageDto'];

test.use({ locale: 'de-DE', timezoneId: 'UTC', serviceWorkers: 'block' });

async function stubHiddenInSeptember(page: Page, request: APIRequestContext) {
  const token = await signIn(request, mediaUser.username, mediaUser.password);
  const items = (await assetsOfDay(request, token)).map((asset) => ({
    asset,
    taken: null,
    hiddenAt: '2025-09-15T09:00:00Z',
  }));
  const hidden: HiddenAssetsPage = { items, next: null, total: items.length };
  await page.route('**/api/v1/assets/hidden*', (route) => route.fulfill({ json: hidden }));
}

const textBounds = (locator: Locator) =>
  locator.evaluate((element) => {
    const range = document.createRange();
    range.selectNodeContents(element);
    const { left, right, top, bottom } = range.getBoundingClientRect();
    return { left, right, top, bottom };
  });

async function textsOverlap(one: Locator, other: Locator) {
  const [a, b] = [await textBounds(one), await textBounds(other)];
  return a.left < b.right && b.left < a.right && a.top < b.bottom && b.top < a.bottom;
}

async function isPainted(page: Page, capture: Capture, heading: Locator) {
  const clip = await heading.boundingBox();
  if (!clip) return false;
  const shot = () => capture(page, { clip, animations: 'disabled' });
  const colour = (value: string) =>
    heading.evaluate((element, color) => {
      element.style.color = color;
    }, value);
  const before = await shot();
  await colour('transparent');
  const without = await shot();
  await colour('');
  return !before.equals(without);
}

test("a section's heading never prints over the selection controls on a narrow phone in German", async ({
  page,
  request,
  capture,
}) => {
  await page.clock.install({ time: today });
  await page.setViewportSize({ width: 320, height: 640 });
  await stubHiddenInSeptember(page, request);
  await webSignIn(page.request, mediaUser);
  await page.goto('/hidden');
  const heading = page.getByRole('heading', { level: 2 });
  const control = (name: string) => page.getByRole('button', { name, exact: true });
  const printsOver = async (name: string) =>
    (await textsOverlap(heading, control(name))) && (await isPainted(page, capture, heading));

  const select = control(germanText('select.select'));
  await expect(select).toBeVisible();
  expect(await isPainted(page, capture, heading)).toBe(true);
  expect(await textsOverlap(heading, select)).toBe(false);
  const place = await edgesOf(heading);
  const tiles = page.locator('[data-index]');
  const tilePlaces = () => Promise.all([0, 1, 2].map((index) => edgesOf(tiles.nth(index))));
  const tilesAtRest = await tilePlaces();
  const { right: rowEnd } = await edgesOf(select);

  await select.click();
  for (const label of ['select.selectAll', 'select.deselectAll'] as const) {
    const name = germanText(label);
    await expect(control(name)).toBeVisible();
    expect(await printsOver(name), name).toBe(false);
    expect(await edgesOf(heading)).toEqual(place);
    const { top, bottom } = await edgesOf(control(name));
    expect(Math.abs((top + bottom - place.top - place.bottom) / 2)).toBeLessThan(1);
    expect((await edgesOf(control(germanText('cancel')))).right).toBeCloseTo(rowEnd, 0);
    expect(await tilePlaces()).toEqual(tilesAtRest);
    await control(name).click();
  }

  await control(germanText('cancel')).click();
  await expect(select).toBeVisible();
  expect(await edgesOf(heading)).toEqual(place);
  expect(await tilePlaces()).toEqual(tilesAtRest);
  expect(await isPainted(page, capture, heading)).toBe(true);
});
