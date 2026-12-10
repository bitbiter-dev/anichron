import { expect, test, type Locator, type Page } from '@playwright/test';
import { expectAccessible } from './accessibility';
import { mediaUser, signInPage } from './accounts';

const today = new Date('2026-06-15T09:00:00Z');
const memoryMilliseconds = 5000;
const holdMilliseconds = 600;

test.use({ timezoneId: 'UTC' });

const story = (page: Page, day = 'June 15') =>
  page.getByRole('dialog', { name: `Flashback from ${day}` });
const memory = (page: Page, name: string) => story(page).getByRole('img', { name, exact: true });
const button = (page: Page, name: string) => story(page).getByRole('button', { name, exact: true });

async function signIn(page: Page) {
  await page.clock.install({ time: today });
  await signInPage(page, mediaUser);
}

const todayCard = (page: Page) => page.getByRole('link', { name: '15 Jun' });

async function open(page: Page) {
  await signIn(page);
  await todayCard(page).click();
  await expect(story(page).locator('[data-entrance]')).toHaveCSS('transform', 'none');
  await freezeClock(page);
}

async function openAt(page: Page, year: number) {
  await signIn(page);
  await page.goto(`/day/2026-06-15?year=${String(year)}`);
  await expect(story(page).getByRole('img').first()).toBeVisible();
  await freezeClock(page);
}

async function expectShown(shown: Locator) {
  await expect(shown).toBeVisible();
  await expect
    .poll(() =>
      shown
        .locator('img')
        .evaluateAll(
          (images: HTMLImageElement[]) =>
            images.length > 0 && images.every((image) => image.complete && image.naturalWidth > 0),
        ),
    )
    .toBe(true);
}

async function freezeClock(page: Page) {
  await expect(async () => {
    await page.clock.pauseAt((await page.evaluate(() => Date.now())) + 500);
  }).toPass();
}

async function swipe(page: Page, dx: number, dy: number) {
  const { width, height } = page.viewportSize() ?? { width: 0, height: 0 };
  await page.mouse.move(width / 2, height / 2);
  await page.mouse.down();
  await page.mouse.move(width / 2 + dx, height / 2 + dy, { steps: 12 });
  await page.mouse.up();
}

const touch = { pointerType: 'touch', pointerId: 7, isPrimary: true, button: 0, buttons: 1 };

test("the landing screen offers today's card and a recent day, which grows into its story and back", async ({
  page,
}) => {
  await signIn(page);

  await expect(todayCard(page)).toBeVisible();
  const recent = page.getByRole('list', { name: 'Recent days' });
  await expect(recent.getByRole('link', { name: '13 Jun' })).toBeVisible();
  await expectAccessible(page);

  await recent.getByRole('link', { name: '13 Jun' }).click();

  const opened = story(page, 'June 13');
  await expectShown(opened.getByRole('img', { name: 'Photo, 2025, 1 of 1' }));
  await expect(opened.locator('[data-entrance]')).toHaveCSS('transform', 'none');

  await opened.getByRole('button', { name: 'Close', exact: true }).click();

  await expect(opened).toBeHidden();
  await expect(page.locator('[data-closing]')).toHaveCount(0);
  await expect(recent.getByRole('link', { name: '13 Jun' })).toBeVisible();
});

test('the story advances on its own, a burst shows as its cover, and taps skip', async ({
  page,
}) => {
  await open(page);

  await expect(story(page).getByRole('status')).toHaveText('1 year ago, today');
  await expect(button(page, 'Pause')).toBeFocused();
  await expectShown(memory(page, 'Photo, 2025, 1 of 2'));
  await page.clock.runFor(memoryMilliseconds);

  await expectShown(memory(page, 'Burst, 2025, 2 of 2'));
  await expect(story(page).getByRole('button', { name: 'Open burst frames' })).toBeVisible();

  await button(page, 'Previous').click();
  await expectShown(memory(page, 'Photo, 2025, 1 of 2'));

  await button(page, 'Next').click();
  await expectShown(memory(page, 'Burst, 2025, 2 of 2'));

  await button(page, 'Next').click();
  await expect(story(page).getByRole('status')).toHaveText('2 years ago, today');
  await expectShown(memory(page, 'Live Photo, 2024, 1 of 2'));
});

test('a hold pauses the story without the system menu', async ({ page }) => {
  await open(page);
  await expectShown(memory(page, 'Photo, 2025, 1 of 2'));
  const zone = button(page, 'Next');

  await zone.dispatchEvent('pointerdown', touch);
  await page.clock.runFor(holdMilliseconds);

  await expect(button(page, 'Pause')).toBeHidden();
  const menuPrevented = await zone.evaluate(
    (element) =>
      !element.dispatchEvent(new MouseEvent('contextmenu', { bubbles: true, cancelable: true })),
  );
  expect(menuPrevented).toBe(true);
  await page.clock.runFor(memoryMilliseconds * 2);
  await expect(memory(page, 'Photo, 2025, 1 of 2')).toBeVisible();

  await page.evaluate((init) => window.dispatchEvent(new PointerEvent('pointerup', init)), touch);

  await expect(button(page, 'Pause')).toBeVisible();
});

test('a Live Photo plays its video and a video starts muted until the speaker is tapped', async ({
  page,
}) => {
  await openAt(page, 2024);
  await expectShown(memory(page, 'Live Photo, 2024, 1 of 2'));
  const live = button(page, 'Play Live Photo');

  await live.click();

  await expect(live).toHaveAttribute('data-live', 'playing');
  await expect(live).toHaveAttribute('data-live', 'still');

  await button(page, 'Next').click();
  await expect(story(page).getByRole('img', { name: 'Video, 2024, 2 of 2' })).toBeAttached();
  const video = story(page).locator('video').first();
  await expect(video).toHaveJSProperty('paused', false);
  await expect(video).toHaveJSProperty('muted', true);

  await button(page, 'Turn sound on').click();

  await expect(button(page, 'Turn sound off')).toBeVisible();
  await expect(video).toHaveJSProperty('muted', false);
});

test('a swipe moves one memory, across a year group, and a swipe down closes the story', async ({
  page,
}) => {
  await open(page);
  await expectShown(memory(page, 'Photo, 2025, 1 of 2'));
  await button(page, 'Pause').click();
  await page.clock.resume();
  await expectAccessible(page, { waitForAnimations: false });

  await swipe(page, -150, 0);
  await expectShown(memory(page, 'Burst, 2025, 2 of 2'));

  await swipe(page, -150, 0);
  await expectShown(memory(page, 'Live Photo, 2024, 1 of 2'));

  await swipe(page, 150, 0);
  await expectShown(memory(page, 'Burst, 2025, 2 of 2'));

  const { height } = page.viewportSize() ?? { height: 0 };
  await swipe(page, 0, height / 2);

  await expect(story(page)).toBeHidden();
  await expect(todayCard(page)).toBeVisible();
});
