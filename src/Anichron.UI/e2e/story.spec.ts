import type { Locator, Page } from '@playwright/test';
import { expectAccessible } from './accessibility';
import { mediaDay, mediaUser, signInPage } from './accounts';
import { anyDay, anyTodayCard, memoryName, seenDay, text } from './locale';
import { expect, test } from './test';

const today = new Date(`${mediaDay}T09:00:00Z`);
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

const todayCard = (page: Page) => page.getByRole('link', { name: anyTodayCard('15 Jun') });

async function open(page: Page) {
  await signIn(page);
  await todayCard(page).click();
  await expect(story(page).locator('[data-entrance]')).toHaveCSS('opacity', '1');
}

async function openAt(page: Page, year: number) {
  await signIn(page);
  await page.goto(`/day/${mediaDay}?year=${String(year)}`);
  await expect(story(page)).toBeVisible();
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
  await page.clock.pauseAt((await page.evaluate(() => Date.now())) + 500);
}

async function swipe(page: Page, dx: number, dy: number) {
  const { width, height } = page.viewportSize() ?? { width: 0, height: 0 };
  await page.mouse.move(width / 2, height / 2);
  await page.mouse.down();
  await page.mouse.move(width / 2 + dx, height / 2 + dy, { steps: 12 });
  await page.mouse.up();
}

const touch = { pointerType: 'touch', pointerId: 7, isPrimary: true, button: 0, buttons: 1 };

test("the landing screen offers today's card and a recent day, which pops into its story, is seen, and back", async ({
  page,
}) => {
  await signIn(page);

  await expect(todayCard(page)).toBeVisible();
  const recent = page.getByRole('list', { name: text('onThisDay.recentDays') });
  await expect(recent.getByRole('link', { name: anyDay('13 Jun') })).toBeVisible();
  await expectAccessible(page);

  await recent.getByRole('link', { name: anyDay('13 Jun') }).click();

  const opened = story(page, 'June 13');
  await expectShown(opened.getByRole('img', { name: memoryName('photo', 2025, 1, 1) }));
  await expect(opened.locator('[data-entrance]')).toHaveCSS('opacity', '1');

  await opened.getByRole('button', { name: text('viewer.close'), exact: true }).click();

  await expect(opened).toBeHidden();
  await expect(page.locator('[data-closing]')).toHaveCount(0);
  const seen = recent.getByRole('link', { name: seenDay('13 Jun'), exact: true });
  await expect(seen).toBeVisible();
  await expect(seen.locator('[data-thumbnail]')).toBeVisible();
});

test('the story advances on its own, a burst shows as its cover, and taps skip', async ({
  page,
}) => {
  await open(page);

  await expect(story(page).getByRole('status')).toHaveText(
    text('onThisDay.yearsAgoToday', { count: 1 }),
  );
  await expect(button(page, 'Pause')).toBeFocused();
  await expectShown(memory(page, memoryName('photo', 2025, 1, 2)));
  await freezeClock(page);
  await page.clock.runFor(memoryMilliseconds);

  await expectShown(memory(page, memoryName('burst', 2025, 2, 2)));
  await expect(
    story(page).getByRole('button', { name: text('story.openBurst', { count: 3 }) }),
  ).toHaveText(text('story.burstPill', { count: 3 }));

  await button(page, 'Previous').click();
  await expectShown(memory(page, memoryName('photo', 2025, 1, 2)));

  await button(page, 'Next').click();
  await expectShown(memory(page, memoryName('burst', 2025, 2, 2)));

  await button(page, 'Next').click();
  await expect(story(page).getByRole('status')).toHaveText(
    text('onThisDay.yearsAgoToday', { count: 2 }),
  );
  await expectShown(memory(page, memoryName('livePhoto', 2024, 1, 2)));
});

test('a burst opened from its badge is browsed frame by frame and closes back to the paused story', async ({
  page,
}) => {
  await open(page);
  await expectShown(memory(page, memoryName('photo', 2025, 1, 2)));
  await button(page, 'Pause').click();
  await button(page, 'Next').click();
  await expectShown(memory(page, memoryName('burst', 2025, 2, 2)));

  await story(page)
    .getByRole('button', { name: text('story.openBurst', { count: 3 }) })
    .click();

  const frames = page.getByRole('dialog', { name: text('story.frames') });
  const frame = (place: number) =>
    frames.getByRole('img', { name: text('story.frame', { place, count: 3 }), exact: true });
  await expectShown(frame(1));

  await swipe(page, -150, 0);
  await expectShown(frame(2));

  await frames.getByRole('button', { name: text('story.returnFromBurst'), exact: true }).click();

  await expect(frames).toBeHidden();
  await expectShown(memory(page, memoryName('burst', 2025, 2, 2)));
  await expect(button(page, 'Play')).toBeVisible();
});

test('a hold pauses the story without the system menu', async ({ page }) => {
  await open(page);
  await expectShown(memory(page, memoryName('photo', 2025, 1, 2)));
  await freezeClock(page);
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
  await expect(memory(page, memoryName('photo', 2025, 1, 2))).toBeVisible();

  await page.evaluate((init) => window.dispatchEvent(new PointerEvent('pointerup', init)), touch);

  await expect(button(page, 'Pause')).toBeVisible();
});

test('a Live Photo plays its video and a video starts muted until the speaker is tapped', async ({
  page,
}) => {
  await openAt(page, 2024);
  await expectShown(memory(page, memoryName('livePhoto', 2024, 1, 2)));
  await freezeClock(page);
  const live = button(page, 'Play Live Photo');

  await live.click();

  await expect(live).toHaveAttribute('data-live', 'playing');
  await expect(live).toHaveAttribute('data-live', 'still');

  await button(page, 'Next').click();
  await expect(
    story(page).getByRole('img', { name: memoryName('video', 2024, 2, 2) }),
  ).toBeAttached();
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
  await expectShown(memory(page, memoryName('photo', 2025, 1, 2)));
  await button(page, 'Pause').click();
  await expectAccessible(page, { waitForAnimations: false });

  await swipe(page, -150, 0);
  await expectShown(memory(page, memoryName('burst', 2025, 2, 2)));

  await swipe(page, -150, 0);
  await expectShown(memory(page, memoryName('livePhoto', 2024, 1, 2)));

  await swipe(page, 150, 0);
  await expectShown(memory(page, memoryName('burst', 2025, 2, 2)));

  const { height } = page.viewportSize() ?? { height: 0 };
  await swipe(page, 0, height / 2);

  await expect(story(page)).toBeHidden();
  await expect(todayCard(page)).toBeVisible();
});
