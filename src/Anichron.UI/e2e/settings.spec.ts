import type { Locator, Page } from '@playwright/test';
import { expectAccessible } from './accessibility';
import { createAccount, fillInSignIn, inAnotherBrowser, mediaUser, signInPage } from './accounts';
import { germanText, startingWith, text } from './locale';
import { boxOf } from './layout';
import { expect, test } from './test';

async function save(page: Page, setting: string, change: () => Promise<unknown>) {
  const saved = page.waitForResponse(
    (response) =>
      response.request().method() === 'PUT' &&
      new URL(response.url()).pathname === `/api/v1/users/me/${setting}`,
  );
  await change();
  expect((await saved).ok()).toBe(true);
}

test('language, animations and Glass set in one browser show in another, signed in as the same user', async ({
  page,
  request,
  browser,
}) => {
  const account = await createAccount(request);
  await signInPage(page, account);
  await page.goto('/settings/animations');
  const yearChange = page.getByRole('switch', { name: text('settings.animations.yearChange') });
  await expect(yearChange).toBeChecked();
  await save(page, 'year-change', () =>
    page.locator('label', { hasText: text('settings.animations.yearChange') }).click(),
  );
  await page.goto('/settings');
  const blur = page.getByRole('slider', { name: text('settings.glass.blur') });
  const chosen = String(Number(await blur.inputValue()) + 1);
  await blur.focus();
  await save(page, 'glass', () => page.keyboard.press('ArrowRight'));
  await expect(blur).toHaveValue(chosen);
  await save(page, 'language', () =>
    page.getByRole('combobox', { name: text('settings.language') }).selectOption('de'),
  );
  await expect(
    page.getByRole('heading', { level: 1, name: germanText('settings.title') }),
  ).toBeAttached();

  await inAnotherBrowser(browser, async (other) => {
    await other.goto('/login?redirect=%2Fsettings');
    await fillInSignIn(other, account);

    await expect(
      other.getByRole('heading', { level: 1, name: germanText('settings.title') }),
    ).toBeAttached();
    await expect(
      other.getByRole('combobox', { name: germanText('settings.language') }),
    ).toHaveValue('de');
    await expect(
      other.getByRole('slider', { name: germanText('settings.glass.blur') }),
    ).toHaveValue(chosen);
    const animations = other.getByRole('link', { name: germanText('settings.animations.title') });
    await expect(animations).toHaveAccessibleDescription(germanText('settings.animations.some'));
    await animations.click();
    const switchOf = (effect: 'opening' | 'yearChange' | 'reactions') =>
      other.getByRole('switch', { name: germanText(`settings.animations.${effect}`) });
    await expect(switchOf('yearChange')).not.toBeChecked();
    await expect(switchOf('opening')).toBeChecked();
    await expect(switchOf('reactions')).toBeChecked();
  });
});

test('Blur moves by its thumb, never by its track', async ({ page, request }) => {
  await signInPage(page, await createAccount(request));
  await page.goto('/settings');
  const blur = page.getByRole('slider', { name: text('settings.glass.blur') });
  const before = await blur.inputValue();
  const thumb = page.locator('[data-rac]').filter({ has: blur }).last();
  const track = thumb.locator('..');
  await track.scrollIntoViewIfNeeded();
  expect(await thumb.evaluate((element) => getComputedStyle(element).touchAction)).toBe('pan-y');
  expect(await track.evaluate((element) => getComputedStyle(element).touchAction)).toBe('auto');

  const { x, y, width, height } = await boxOf(track);
  const middle = y + height / 2;
  await page.mouse.move(x + width - 4, middle);
  await page.mouse.down();
  await page.mouse.move(x + width - 60, middle, { steps: 4 });
  await page.mouse.up();
  await expect(blur).toHaveValue(before);

  const grip = await boxOf(thumb);
  await page.mouse.move(grip.x + grip.width / 2, middle);
  await page.mouse.down();
  await page.mouse.move(x + width + 40, middle, { steps: 8 });
  await expect(blur).toHaveValue((await blur.getAttribute('max')) ?? '');
  await save(page, 'glass', () => page.mouse.up());
});

test('the library stacks lead in a row, each with its name and count below its photos', async ({
  page,
}) => {
  await signInPage(page, mediaUser);
  await page.goto('/settings');
  const placeOf = async (shelf: 'hidden' | 'removed' | 'undated') => {
    const name = text(`library.${shelf}`);
    const stack = page.getByRole('link', { name: startingWith(`${name}, `) });
    await expect(stack).toBeVisible();
    const box = await boxOf(stack);
    const label = await boxOf(stack.getByText(name, { exact: true }));
    const total = Number(/\d+/.exec((await stack.getAttribute('aria-label')) ?? '')?.[0]);
    const count = await boxOf(stack.getByText(text('library.total', { total }), { exact: true }));
    expect(label.y).toBeGreaterThanOrEqual(box.y + box.width);
    expect(count.y).toBeGreaterThanOrEqual(label.y + label.height - 1);
    return box;
  };

  const hidden = await placeOf('hidden');
  const removed = await placeOf('removed');
  const undated = await placeOf('undated');
  expect([removed.y, undated.y]).toEqual([hidden.y, hidden.y]);
  expect(removed.x).toBeGreaterThanOrEqual(hidden.x + hidden.width);
  expect(undated.x).toBeGreaterThanOrEqual(removed.x + removed.width);
  const appearance = await boxOf(page.getByRole('region', { name: text('settings.appearance') }));
  expect(appearance.y).toBeGreaterThanOrEqual(hidden.y + hidden.height);
});

test('the account opens at the bottom, its two actions pills of one shape', async ({
  page,
  request,
}) => {
  await signInPage(page, await createAccount(request));
  await page.goto('/settings');
  await page.getByRole('button', { name: text('settings.account') }).click();
  const account = page.getByRole('dialog', { name: text('settings.account') });
  await expect(account).toBeVisible();
  await expectAccessible(page);

  const { height: screen } = page.viewportSize() ?? { height: 0 };
  const dialog = await boxOf(account);
  expect(dialog.y).toBeGreaterThan(screen / 2);
  expect(screen - (dialog.y + dialog.height)).toBeLessThan(48);

  const shapeOf = async (action: Locator) => {
    const { x, width, height } = await boxOf(action);
    const radius = await action.evaluate((element) =>
      Number.parseFloat(getComputedStyle(element).borderTopLeftRadius),
    );
    expect(radius).toBeGreaterThanOrEqual(height / 2);
    return { x, width, height };
  };
  expect(
    await shapeOf(account.getByRole('link', { name: text('settings.changePassword') })),
  ).toEqual(await shapeOf(account.getByRole('button', { name: text('signOut') })));
});
