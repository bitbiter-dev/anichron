import type { Locator, Page } from '@playwright/test';
import { admin, createAccount, mediaDay, mediaUser, signInPage } from './accounts';
import { tabPill } from './layout';
import { button, story, today } from './story';
import { surface } from './surfaces';
import { homeHeadline } from '../src/test/home';
import { expect, test, type Capture } from './test';
import { anyText, blank, text } from './locale';

const ink = 'rgb(31, 28, 25)';

const controls = (page: Page) => [
  page.getByLabel(text('login.usernameOrEmail')),
  page.getByLabel(text('login.password')),
  page.getByRole('button', { name: text('login.submit') }),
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

test('the glass is solid when the user asks for less transparency', async ({
  page,
  browserName,
}) => {
  test.skip(browserName !== 'chromium', 'Only Chromium emulates prefers-reduced-transparency.');
  await page.clock.install({ time: today });
  await signInPage(page, mediaUser);
  const seesThrough = (glass: Locator) =>
    glass.evaluate((element) => {
      const { backgroundColor, backdropFilter } = getComputedStyle(element);
      const context = new OffscreenCanvas(1, 1).getContext('2d');
      if (!context) throw new Error('It has no canvas.');
      context.fillStyle = backgroundColor;
      context.fillRect(0, 0, 1, 1);
      return context.getImageData(0, 0, 1, 1).data[3] !== 255 || backdropFilter !== 'none';
    });
  const devtools = await page.context().newCDPSession(page);
  const reduce = (value: 'reduce' | '') =>
    devtools.send('Emulation.setEmulatedMedia', {
      features: [{ name: 'prefers-reduced-transparency', value }],
    });
  const expectSolidOnlyWhenAsked = async (glass: Locator[]) => {
    for (const [value, through] of [
      ['', true],
      ['reduce', false],
    ] as const) {
      await reduce(value);
      for (const one of glass) await expect.poll(() => seesThrough(one)).toBe(through);
    }
    await reduce('');
  };

  await expectSolidOnlyWhenAsked([
    tabPill(page),
    page.getByTestId('tab-knob'),
    page.getByRole('list', { name: text('onThisDay.recentDays') }),
  ]);

  await page.goto('/settings/animations');
  const card = page.getByRole('main').locator('section').first();
  await expect(card).toBeVisible();
  await expectSolidOnlyWhenAsked([
    card,
    page.getByRole('navigation').getByRole('button', { name: text('shell.back') }),
  ]);
});

test('the login screen stops its motion when the user asks for less', async ({ page }) => {
  await page.goto('/login');
  const submit = page.getByRole('button', { name: text('login.submit') });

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

test("a picture's shadow and its crossfade cut when the user asks for less motion", async ({
  page,
}) => {
  await page.goto('/login');
  const root = page.locator(':root');

  expect(await style(root, '--duration-crossfade')).not.toMatch(/^0/);
  await page.emulateMedia({ reducedMotion: 'reduce' });
  await expect.poll(() => style(root, '--duration-crossfade')).toMatch(/^0m?s$/);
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
  const submit = page.getByRole('button', { name: text('login.submit') });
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

const ringShows = (control: Locator) =>
  control.evaluate((element) =>
    [element, ...element.querySelectorAll('*')].some((part) => {
      const { outlineStyle, outlineWidth } = getComputedStyle(part);
      const photoRing = getComputedStyle(part, '::after').boxShadow;
      return `${outlineStyle} ${outlineWidth}` === 'solid 2px' || photoRing.includes('2px inset');
    }),
  );

const label = (control: Locator) => control.locator('xpath=ancestor::label[1]');

const corner = (locator: Locator) => style(locator, 'border-top-left-radius');

const corners = async (locator: Locator) =>
  [await corner(locator), await style(locator, 'border-bottom-left-radius')].join(' ');

test("a band's switch rows draw the ring inside, square to the band, and a press shows none", async ({
  page,
  request,
}) => {
  const { id } = await createAccount(request);
  await signInPage(page, admin);
  await page.goto(`/admin/users/${id}`);
  const first = page.getByRole('switch', { name: text('users.disabled') });
  const last = page.getByRole('switch', { name: text('users.admin') });

  await tabTo(page, first);
  expect(await ring(label(first))).toBe(`solid 2px -2px ${ink}`);
  expect(await corners(label(first))).toBe('0px 0px');
  await page.keyboard.press('Tab');
  await expect(last).toBeFocused();
  expect(await ring(label(last))).toBe(`solid 2px -2px ${ink}`);
  const resetPassword = page.getByRole('button', { name: text('users.resetPassword') });
  await tabTo(page, resetPassword);
  expect(await ring(resetPassword)).toBe(`solid 2px 2px ${ink}`);

  await page.getByRole('heading', { level: 1 }).click();
  await label(last).hover();
  await page.mouse.down();
  expect(await ring(label(last))).toMatch(/^none /);
  await page.mouse.up();
});

test('the Language row draws the ring inside itself under the keyboard, and none under a press', async ({
  page,
  request,
}) => {
  await signInPage(page, await createAccount(request));
  await page.goto('/settings');
  const select = page.getByRole('combobox', { name: text('settings.language') });

  await tabTo(page, select);
  expect(await ring(select.locator('xpath=..'))).toBe(`solid 2px -2px ${ink}`);

  await page.getByRole('heading', { name: text('settings.appearance') }).click();
  await select.hover();
  await page.mouse.down();
  expect(await ring(select.locator('xpath=..'))).toMatch(/^none /);
  await page.mouse.up();
});

test("a band's fold action draws the ring around itself", async ({ page }) => {
  await signInPage(page, admin);
  await page.goto('/admin');
  const add = page.getByRole('link', { name: text('admin.people.add') });

  await tabTo(page, add);
  expect(await ring(add)).toBe(`solid 2px 2px ${ink}`);
});

test('a tile draws the ring inside the photo, over a line in the page colour', async ({ page }) => {
  await signInPage(page, mediaUser);
  await page.goto('/undated');
  const tile = page.getByRole('button', {
    name: anyText('undated.memory', { kind: text('story.photo'), modified: blank }),
  });

  await tabTo(page, tile);
  expect(await ring(tile)).toMatch(/^none /);
  const shadow = await tile.evaluate((element) => getComputedStyle(element, '::after').boxShadow);
  expect(shadow).toContain(`${ink} 0px 0px 0px 2px inset`);
  expect(shadow).toMatch(/ 0px 0px 0px 4px inset$/);
});

for (const { path, title, credentials, links } of [
  { path: '/', title: homeHeadline, credentials: mediaUser, links: 'card and days' },
  {
    path: '/settings',
    title: text('settings.title'),
    credentials: mediaUser,
    links: 'stacks and rows',
  },
  { path: '/admin', title: text('admin.title'), credentials: admin, links: 'rows and links' },
]) {
  test(`${path} rings its ${links} under the keyboard, and none of them under a press`, async ({
    page,
  }) => {
    await page.clock.install({ time: today });
    await signInPage(page, credentials);
    await page.goto(path);
    const main = page.getByRole('main');
    await expect(page.getByRole('heading', { level: 1, name: title })).toBeAttached();
    await expect(page.locator('[aria-busy="true"]')).toHaveCount(0);
    await expect(main.getByRole('link').nth(1)).toBeVisible();
    const controls = await main.getByRole('link').all();

    await page.keyboard.press('Tab');
    for (const control of controls) {
      await control.focus();
      expect(await ringShows(control), await control.innerText()).toBe(true);
    }

    for (const control of controls) {
      await control.hover();
      await page.mouse.down();
      expect(await ringShows(main), await control.innerText()).toBe(false);
      await page.mouse.move(0, 0);
      await page.mouse.up();
    }
    await expect(page).toHaveURL(path);
  });
}

test('a story opened by its address draws a ring only after a key press', async ({ page }) => {
  await page.clock.install({ time: today });
  await signInPage(page, mediaUser);
  await page.goto(`/day/${mediaDay}`);
  await expect(button(page, text('viewer.pause'))).toBeFocused();
  expect(await ringShows(story(page))).toBe(false);

  await tabTo(page, button(page, text('viewer.pause')));
  expect(await ringShows(button(page, text('viewer.pause')))).toBe(true);

  await page.keyboard.press('Space');
  expect(await ringShows(button(page, text('viewer.play')))).toBe(true);
  await page.keyboard.press('Enter');
  expect(await ringShows(button(page, text('viewer.pause')))).toBe(true);
});

test('focus with no key press draws a ring on a text field alone', async ({ page }) => {
  await page.goto('/login');
  const [field, , submit] = controls(page) as [Locator, Locator, Locator];

  await field.focus();
  expect(await ring(field)).toBe(`solid 2px 2px ${ink}`);
  await submit.focus();
  expect(await ring(submit)).toMatch(/^none /);
});

for (const { path, shape, control } of [
  {
    path: '/settings',
    shape: 'a row',
    control: (page: Page) => page.getByRole('combobox', { name: text('settings.language') }),
  },
  {
    path: '/undated',
    shape: 'a tile',
    control: (page: Page) =>
      page.getByRole('button', {
        name: anyText('undated.memory', { kind: text('story.photo'), modified: blank }),
      }),
  },
]) {
  test(`the ring of ${shape} goes at a press without a key`, async ({ page }) => {
    await signInPage(page, mediaUser);
    await page.goto(path);
    const main = page.getByRole('main');
    await tabTo(page, control(page));
    expect(await ringShows(main)).toBe(true);

    await main.dispatchEvent('click');

    await expect(control(page)).toBeFocused();
    expect(await ringShows(main)).toBe(false);
  });
}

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
