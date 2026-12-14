import type { Locator, Page } from '@playwright/test';
import { admin, createAccount, mediaUser, signInPage } from './accounts';
import { surface } from './surfaces';
import { expect, test, type Capture } from './test';

const ink = 'rgb(31, 28, 25)';

const controls = (page: Page) => [
  page.getByLabel('Username or email'),
  page.getByLabel('Password'),
  page.getByRole('button', { name: 'Sign in' }),
];

const style = (locator: Locator, property: string) =>
  locator.evaluate((element, name) => getComputedStyle(element).getPropertyValue(name), property);

const topRowColours = async (page: Page, capture: Capture) => {
  const width = page.viewportSize()?.width ?? 0;
  const png = await capture(page, { clip: { x: 0, y: 0, width, height: 1 } });
  return page.evaluate(async (base64) => {
    const bytes = Uint8Array.from(atob(base64), (character) => character.charCodeAt(0));
    const bitmap = await createImageBitmap(new Blob([bytes], { type: 'image/png' }));
    const canvas = new OffscreenCanvas(bitmap.width, bitmap.height);
    const context = canvas.getContext('2d');
    context?.drawImage(bitmap, 0, 0);
    const pixels = context?.getImageData(0, 0, bitmap.width, bitmap.height).data ?? [];
    const colours = new Set<string>();
    for (let index = 0; index < pixels.length; index += 4)
      colours.add(`rgb(${Array.from(pixels.slice(index, index + 3)).join(', ')})`);
    return [...colours];
  }, png.toString('base64'));
};

const ring = (locator: Locator) =>
  locator.evaluate((element) => {
    const { outlineStyle, outlineWidth, outlineOffset, outlineColor } = getComputedStyle(element);
    return [outlineStyle, outlineWidth, outlineOffset, outlineColor].join(' ');
  });

test('the login screen follows the system colour scheme at once', async ({ page }) => {
  await page.emulateMedia({ colorScheme: 'light' });
  await page.goto('/login');
  const body = page.locator('body');

  await expect.poll(() => style(body, 'background-color')).toBe(surface.light);
  await page.emulateMedia({ colorScheme: 'dark' });
  await expect.poll(() => style(body, 'background-color')).toBe(surface.dark);
});

test('the login screen stops its motion when the user asks for less', async ({ page }) => {
  await page.goto('/login');
  const submit = page.getByRole('button', { name: 'Sign in' });

  expect(await style(submit, 'transition-duration')).not.toBe('0s');
  await page.emulateMedia({ reducedMotion: 'reduce' });
  await expect.poll(() => style(submit, 'transition-duration')).toBe('0s');
});

test('a skeleton stops pulsing when the user asks for less motion', async ({ page }) => {
  await page.goto('/login');
  const root = page.locator(':root');

  expect(await style(root, '--animate-skeleton')).toMatch(/^skeleton-pulse .* infinite/);
  await page.emulateMedia({ reducedMotion: 'reduce' });
  await expect.poll(() => style(root, '--animate-skeleton')).toBe('none');
});

test('keyboard focus shows the ink ring, and a press shows none', async ({ page }) => {
  await page.goto('/login');
  await expect(page.getByRole('heading', { level: 1 })).toBeVisible();

  for (const control of controls(page)) {
    await page.keyboard.press('Tab');
    await expect(control).toBeFocused();
    expect(await ring(control)).toBe(`solid 2px 2px ${ink}`);
  }

  await page.getByRole('heading', { level: 1 }).click();
  const submit = page.getByRole('button', { name: 'Sign in' });
  await submit.hover();
  await page.mouse.down();
  expect(await ring(submit)).toMatch(/^none /);
  await page.mouse.up();
});

const tabTo = async (page: Page, target: Locator) => {
  for (let step = 0; step < 60; step++) {
    await page.keyboard.press('Tab');
    if (await target.evaluate((element) => element === document.activeElement)) return;
  }
  throw new Error('Tab never reached the control');
};

const label = (control: Locator) => control.locator('xpath=ancestor::label[1]');

const corner = (locator: Locator) => style(locator, 'border-top-left-radius');

const corners = async (locator: Locator) =>
  [await corner(locator), await style(locator, 'border-bottom-left-radius')].join(' ');

test('switch and button rows draw the ring inside, rounded only where they meet the card, and a press shows none', async ({
  page,
  request,
}) => {
  const { id } = await createAccount(request);
  await signInPage(page, admin);
  await page.goto(`/admin/users/${id}`);
  const first = page.getByRole('switch', { name: 'Admin' });
  const last = page.getByRole('switch', { name: 'Disabled' });

  await tabTo(page, first);
  expect(await ring(label(first))).toBe(`solid 2px -2px ${ink}`);
  expect(await corners(label(first))).toBe('15px 0px');
  await page.keyboard.press('Tab');
  await expect(last).toBeFocused();
  expect(await corners(label(last))).toBe('0px 15px');
  const resetPassword = page.getByRole('button', { name: 'Reset password' });
  await tabTo(page, resetPassword);
  expect(await ring(resetPassword)).toBe(`solid 2px -2px ${ink}`);
  expect(await corners(resetPassword)).toBe('15px 0px');

  await page.getByRole('heading', { level: 1 }).click();
  await label(last).hover();
  await page.mouse.down();
  expect(await ring(label(last))).toMatch(/^none /);
  await page.mouse.up();
});

test('a radio row draws the ring inside the list’s border, the first row rounded only on top', async ({
  page,
  request,
}) => {
  await signInPage(page, await createAccount(request));
  await page.goto('/settings');
  await tabTo(page, page.getByRole('button', { name: /^Language / }));
  await page.keyboard.press('Enter');
  const chosen = page.getByRole('radiogroup', { name: 'Language' }).getByRole('radio', {
    checked: true,
  });

  await tabTo(page, chosen);
  expect(await ring(label(chosen))).toBe(`solid 2px -2px ${ink}`);
  expect(await corners(label(chosen))).toBe('11px 0px');
});

test('a stack draws the ring around its top card only', async ({ page }) => {
  await signInPage(page, admin);
  await page.goto('/admin/work-items');
  const stack = page.getByRole('button', { name: /^Show all .* finished items$/ });

  await tabTo(page, stack);
  expect(await ring(stack)).toMatch(/^none /);
  expect(await ring(stack.locator('xpath=../div[1]/div[1]'))).toBe(`solid 2px 2px ${ink}`);
});

test('a tile draws the ring inside the photo, over a line in the page colour', async ({ page }) => {
  await signInPage(page, mediaUser);
  await page.goto('/undated');
  const tile = page.getByRole('button', { name: /^Photo, modified / });

  await tabTo(page, tile);
  expect(await ring(tile)).toMatch(/^none /);
  const shadow = await tile.evaluate((element) => getComputedStyle(element, '::after').boxShadow);
  expect(shadow).toContain(`${ink} 0px 0px 0px 2px inset`);
  expect(shadow).toMatch(/ 0px 0px 0px 4px inset$/);
});

test('every login control is at least 44 px tall', async ({ page }) => {
  await page.goto('/login');

  for (const control of controls(page)) {
    expect((await control.boundingBox())?.height).toBeGreaterThanOrEqual(44);
  }
});

for (const colorScheme of ['light', 'dark'] as const) {
  test(`the login screen's top edge is the ${colorScheme} surface, so it meets the status bar without a line`, async ({
    page,
    capture,
  }) => {
    await page.emulateMedia({ colorScheme });
    await page.goto('/login');
    await expect(page.getByRole('heading', { level: 1 })).toBeVisible();

    expect(await topRowColours(page, capture)).toEqual([surface[colorScheme]]);
  });

  test(`the login screen is captured in ${colorScheme}`, async ({ page, capture }, testInfo) => {
    await page.emulateMedia({ colorScheme });
    await page.goto('/login');
    await expect(page.getByRole('heading', { level: 1 })).toBeVisible();

    await capture(page, {
      path: testInfo.outputPath(`capture-login-${colorScheme}.png`),
      animations: 'disabled',
    });
  });
}
