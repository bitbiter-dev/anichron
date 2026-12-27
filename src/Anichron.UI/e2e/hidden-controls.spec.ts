import type { APIRequestContext, Locator, Page } from '@playwright/test';
import type { components } from '../src/api/generated/v1';
import { bearer, mediaDay, mediaUser, signIn } from './accounts';
import { germanText } from './locale';
import { today } from './story';
import { type Capture, expect, test } from './test';

type Schemas = components['schemas'];

test.use({ locale: 'de-DE', timezoneId: 'UTC', serviceWorkers: 'block' });

async function listHiddenInSeptember(page: Page, request: APIRequestContext) {
  const token = await signIn(request, mediaUser.username, mediaUser.password);
  const day = await request.get('/api/v1/flashbacks/on-this-day', {
    headers: bearer(token),
    params: { date: mediaDay },
  });
  expect(day.status(), await day.text()).toBe(200);
  const { years } = (await day.json()) as Schemas['OnThisDayDto'];
  const items = years
    .flatMap(({ assets }) => assets)
    .map((asset) => ({ asset, taken: null, hiddenAt: '2025-09-15T09:00:00Z' }));
  const hidden: Schemas['HiddenAssetsPageDto'] = { items, next: null, total: items.length };
  await page.route('**/api/v1/assets/hidden*', (route) => route.fulfill({ json: hidden }));
}

async function openHidden(page: Page) {
  const { username, password } = mediaUser;
  const login = await page.request.post('/api/v1/auth/login', {
    data: { usernameOrEmail: username, password },
  });
  expect(login.status(), await login.text()).toBe(200);
  await page.goto('/hidden');
}

const wordsOf = (locator: Locator) =>
  locator.evaluate((element) => {
    const range = document.createRange();
    range.selectNodeContents(element);
    const { left, right, top, bottom } = range.getBoundingClientRect();
    return { left, right, top, bottom };
  });

async function wordsMeet(one: Locator, other: Locator) {
  const [a, b] = [await wordsOf(one), await wordsOf(other)];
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
  await listHiddenInSeptember(page, request);
  await openHidden(page);
  const heading = page.getByRole('heading', { level: 2 });
  const control = (name: string) => page.getByRole('button', { name, exact: true });
  const printsOver = async (name: string) =>
    (await wordsMeet(heading, control(name))) && (await isPainted(page, capture, heading));

  const select = control(germanText('select.select'));
  await expect(select).toBeVisible();
  expect(await isPainted(page, capture, heading)).toBe(true);
  expect(await wordsMeet(heading, select)).toBe(false);
  const place = await heading.boundingBox();

  await select.click();
  for (const label of ['select.selectAll', 'select.deselectAll'] as const) {
    const name = germanText(label);
    await expect(control(name)).toBeVisible();
    expect(await printsOver(name), name).toBe(false);
    expect(await heading.boundingBox()).toEqual(place);
    await control(name).click();
  }

  await control(germanText('cancel')).click();
  await expect(select).toBeVisible();
  expect(await heading.boundingBox()).toEqual(place);
  expect(await isPainted(page, capture, heading)).toBe(true);
});
