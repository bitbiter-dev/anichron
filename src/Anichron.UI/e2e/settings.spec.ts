import type { Browser, Locator, Page } from '@playwright/test';
import { expectAccessible } from './accessibility';
import { createAccount, fillInSignIn, mediaUser, signInPage } from './accounts';
import { germanText, startingWith, text } from './locale';
import { expect, test } from './test';

const boxOf = async (locator: Locator) => {
  const box = await locator.boundingBox();
  if (!box) throw new Error('It has no box.');
  return box;
};

async function save(page: Page, setting: string, change: () => Promise<unknown>) {
  const saved = page.waitForResponse(
    (response) =>
      response.request().method() === 'PUT' &&
      new URL(response.url()).pathname === `/api/v1/users/me/${setting}`,
  );
  await change();
  expect((await saved).ok()).toBe(true);
}

async function inAnotherBrowser(browser: Browser, look: (page: Page) => Promise<void>) {
  const context = await browser.newContext();
  try {
    await look(await context.newPage());
  } finally {
    await context.close();
  }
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

test('the library stacks lead in a row, each with its name and count below its photos', async ({
  page,
}) => {
  await signInPage(page, mediaUser);
  await page.goto('/settings');
  const boxes = [];
  for (const shelf of ['hidden', 'removed', 'undated'] as const) {
    const name = text(`library.${shelf}`);
    const stack = page.getByRole('link', { name: startingWith(`${name}, `) });
    await expect(stack).toBeVisible();
    const box = await boxOf(stack);
    const label = await boxOf(stack.getByText(name, { exact: true }));
    const total = Number(/\d+/.exec((await stack.getAttribute('aria-label')) ?? '')?.[0]);
    const count = await boxOf(stack.getByText(text('library.total', { total }), { exact: true }));
    expect(label.y).toBeGreaterThanOrEqual(box.y + box.width);
    expect(count.y).toBeGreaterThanOrEqual(label.y + label.height - 1);
    boxes.push(box);
  }

  const [hidden, removed, undated] = boxes as [
    (typeof boxes)[number],
    (typeof boxes)[number],
    (typeof boxes)[number],
  ];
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
