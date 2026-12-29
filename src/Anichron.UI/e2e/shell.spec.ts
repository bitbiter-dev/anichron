import { expectAccessible } from './accessibility';
import { admin, createAccount, signInPage, webSignIn } from './accounts';
import { edgesOf, floatingGap, tabPill } from './layout';
import { surface, surfaceHex } from './surfaces';
import { homeHeading } from '../src/test/home';
import { expect, test } from './test';
import { startingWith, text } from './locale';

test('the start-up theme script is served unhashed and never cached stale', async ({ request }) => {
  const response = await request.get('/theme-init.js');

  expect(response.status()).toBe(200);
  expect(response.headers()['content-type']).toContain('javascript');
  expect(response.headers()['cache-control']).toBe('no-cache');
});

test('a stored Dark choice paints dark from the first frame on a light device', async ({
  page,
  request,
}) => {
  await signInPage(page, await createAccount(request));
  await page.emulateMedia({ colorScheme: 'light' });
  await page.addInitScript(() => {
    localStorage.setItem('anichron.theme', 'dark');
    requestAnimationFrame(() => {
      Object.defineProperty(window, 'firstFrame', {
        value: {
          theme: document.documentElement.dataset.theme,
          background: getComputedStyle(document.body).backgroundColor,
        },
      });
    });
  });

  await page.reload();

  await expect(page.getByRole('heading', homeHeading)).toBeVisible();
  await page.waitForFunction(() => 'firstFrame' in window);
  expect(await page.evaluate(() => Reflect.get(window, 'firstFrame') as unknown)).toEqual({
    theme: 'dark',
    background: surface.dark,
  });
  await expect(page.locator('meta[name="theme-color"]').first()).toHaveAttribute(
    'content',
    surfaceHex.dark,
  );
});

test('the bottom bar floats inside the screen, its centred pill fitting equal 80 px items at least 44 px tall, its knob one of them wide', async ({
  page,
  request,
}) => {
  await signInPage(page, await createAccount(request));
  const viewport = page.viewportSize() ?? { width: 0, height: 0 };

  const bar = await page.getByRole('navigation').boundingBox();

  expect(bar).not.toBeNull();
  expect(bar?.y ?? 0).toBeGreaterThan(viewport.height / 2);
  expect((bar?.y ?? 0) + (bar?.height ?? 0)).toBeLessThan(viewport.height);
  expect(bar?.x ?? 0).toBeGreaterThan(0);
  expect((bar?.x ?? 0) + (bar?.width ?? 0)).toBeLessThan(viewport.width);
  expect((bar?.x ?? 0) * 2 + (bar?.width ?? 0)).toBeCloseTo(viewport.width, 0);
  const items = await page.getByRole('navigation').getByRole('link').all();
  for (const item of items) {
    expect((await item.boundingBox())?.height).toBeGreaterThanOrEqual(44);
    expect((await item.boundingBox())?.width).toBe(80);
  }
  expect((await page.getByTestId('tab-knob').boundingBox())?.width).toBe(80);
  const pill = await page.getByTestId('tab-pill').boundingBox();
  expect((pill?.x ?? 0) * 2 + (pill?.width ?? 0)).toBeCloseTo(viewport.width, 0);
  const around = (pill?.width ?? 0) - 80 * items.length;
  expect(around).toBeGreaterThanOrEqual(0);
  expect(around).toBeLessThanOrEqual(12);
});

test('the bottom bar keeps its pill centred, with the return button at its right end', async ({
  page,
  request,
}) => {
  await signInPage(page, await createAccount(request));
  const viewport = page.viewportSize() ?? { width: 0, height: 0 };
  await page.getByRole('link', { name: text('shell.settings') }).click();
  await page.getByRole('link', { name: startingWith(text('library.hidden')) }).click();
  const back = page.getByRole('navigation').getByRole('button', { name: text('shell.back') });
  await expect(back).toBeVisible();

  await expect
    .poll(async () => {
      const bar = (await page.getByRole('navigation').boundingBox()) ?? { x: 0, width: 0 };
      const button = (await back.boundingBox()) ?? { x: 0, width: 0 };
      const pill = (await page.getByTestId('tab-pill').boundingBox()) ?? { x: 0, width: 0 };
      return {
        centred: Math.abs(bar.x * 2 + bar.width - viewport.width) < 1,
        pillCentred: Math.abs(pill.x * 2 + pill.width - viewport.width) < 1,
        atScreenEdge: viewport.width - (button.x + button.width) <= 16,
        buttonAtEnd: Math.abs(button.x + button.width - (bar.x + bar.width)) < 1,
      };
    })
    .toEqual({ centred: true, pillCentred: true, atScreenEdge: true, buttonAtEnd: true });
});

for (const { screen, width, place } of [
  { screen: 'narrow', width: 393, place: 'at the left edge' },
  { screen: 'wide', width: 430, place: 'centred' },
] as const) {
  test(`three tabs beside the return button are ${place} on a ${screen} screen, and centred without it`, async ({
    page,
  }) => {
    await webSignIn(page.request, admin);
    await page.setViewportSize({ width, height: 852 });
    await page.goto('/admin');
    const bar = page.getByRole('navigation');
    const back = bar.getByRole('button', { name: text('shell.back') });
    await expect(bar.getByRole('link')).toHaveCount(3);
    const pill = () => edgesOf(tabPill(page));
    const offCentre = async () => {
      const { left, right } = await pill();
      return Math.abs(left + right - width);
    };
    const centredClears = async () => {
      const centredRight = (width + (await pill()).width) / 2;
      return (await edgesOf(back)).left - centredRight > floatingGap;
    };
    await expect(back).toHaveCount(0);
    await expect.poll(offCentre).toBeLessThan(1);

    await page.getByRole('link', { name: text('admin.people.add') }).click();
    await expect(back).toBeVisible();

    if (place === 'centred') {
      await expect.poll(centredClears).toBe(true);
      await expect.poll(offCentre).toBeLessThan(1);
    } else {
      await expect.poll(centredClears).toBe(false);
      await expect.poll(async () => (await pill()).left - (await edgesOf(bar)).left).toBe(0);
      expect((await edgesOf(back)).left - (await pill()).right).toBeGreaterThanOrEqual(floatingGap);
    }

    await back.click();
    await expect(back).toHaveCount(0);
    await expect.poll(offCentre).toBeLessThan(1);
  });
}

test('the bottom bar leaves the screen when Home scrolls down, and is back after a little up', async ({
  page,
  request,
}) => {
  await signInPage(page, await createAccount(request));
  await page.setViewportSize({ width: page.viewportSize()?.width ?? 0, height: 260 });
  const bar = page.getByRole('navigation');
  await expect(bar).toBeInViewport({ ratio: 1 });
  const scrollBy = (distance: number) =>
    page.evaluate((y) => {
      window.scrollBy(0, y);
      return window.scrollY;
    }, distance);

  const down = await scrollBy(100);
  expect(down).toBeGreaterThan(20);
  await expect(bar).not.toBeInViewport();

  expect(await scrollBy(-10)).toBe(down - 10);
  await expect(bar).toBeInViewport({ ratio: 1 });
});

test('the top bar runs flat across the full width from the top edge, in the page colour at rest', async ({
  page,
  request,
}) => {
  await signInPage(page, await createAccount(request));
  await page.getByRole('link', { name: text('shell.settings') }).click();
  await page.getByRole('link', { name: startingWith(text('library.hidden')) }).click();
  const banner = page.getByRole('banner');
  const viewport = page.viewportSize() ?? { width: 0, height: 0 };

  expect(await banner.boundingBox()).toMatchObject({ x: 0, y: 0, width: viewport.width });
  for (const scheme of ['light', 'dark'] as const) {
    await page.emulateMedia({ colorScheme: scheme });
    await expect(banner).toHaveCSS('background-color', surface[scheme]);
    await expect(banner).toHaveCSS('border-bottom-left-radius', '0px');
  }
});

test('choosing a theme in Settings applies it and sets the theme colour', async ({
  page,
  request,
}) => {
  await signInPage(page, await createAccount(request));
  await page.emulateMedia({ colorScheme: 'light' });
  await page.getByRole('link', { name: text('shell.settings') }).click();
  const body = page.locator('body');
  const background = () => body.evaluate((element) => getComputedStyle(element).backgroundColor);

  await page.locator('label', { hasText: text('settings.themes.dark') }).click();
  await expect.poll(background).toBe(surface.dark);
  await expect(page.locator('meta[name="theme-color"]').first()).toHaveAttribute(
    'content',
    surfaceHex.dark,
  );

  await page
    .locator('label', { hasText: new RegExp(`^${text('settings.themes.system')}$`) })
    .click();
  await expect.poll(background).toBe(surface.light);
  await expect(page.locator('meta[name="theme-color"]:not([media])')).toHaveCount(0);
  await expectAccessible(page);
});

for (const colorScheme of ['light', 'dark'] as const) {
  test(`Home and Settings are captured in ${colorScheme}`, async ({
    page,
    request,
    capture,
  }, testInfo) => {
    await page.emulateMedia({ colorScheme });
    await signInPage(page, await createAccount(request));
    await expectAccessible(page);
    await page.emulateMedia({ colorScheme });
    await capture(page, {
      path: testInfo.outputPath(`capture-home-${colorScheme}.png`),
      animations: 'disabled',
    });

    await page.getByRole('link', { name: text('shell.settings') }).click();
    await expect(
      page.getByRole('heading', { level: 1, name: text('settings.title') }),
    ).toBeVisible();
    await expectAccessible(page);
    await page.emulateMedia({ colorScheme });
    await capture(page, {
      path: testInfo.outputPath(`capture-settings-${colorScheme}.png`),
      animations: 'disabled',
    });
  });
}
