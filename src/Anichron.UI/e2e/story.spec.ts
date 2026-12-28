import type { Locator, Page, ViewportSize } from '@playwright/test';
import { expectAccessible } from './accessibility';
import { mediaDay, mediaUser, signInPage } from './accounts';
import { daysBefore } from '../src/features/on-this-day/day';
import { homeHeading } from '../src/test/home';
import { anyDay, anyText, anyTodayCard, blank, memoryName, seenDay, text } from './locale';
import type { components } from '../src/api/generated/v1';
import {
  actionPill,
  boxOf,
  button,
  expectOneCentreLine,
  freezeClock,
  memory,
  story,
  today,
} from './story';
import { expect, test } from './test';

const memoryMilliseconds = 5000;
const holdMilliseconds = 600;

test.use({ timezoneId: 'UTC' });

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

async function swipe(page: Page, dx: number, dy: number) {
  const { width, height } = page.viewportSize() ?? { width: 0, height: 0 };
  await page.mouse.move(width / 2, height / 2);
  await page.mouse.down();
  await page.mouse.move(width / 2 + dx, height / 2 + dy, { steps: 12 });
  await page.mouse.up();
}

async function expectEdge(frames: Locator, step: 'previous' | 'next') {
  const picture = frames.locator(`[data-neighbour="${step}"] > [role="img"] img`);
  await expectShown(frames.locator(`[data-neighbour="${step}"] > [role="img"]`));
  const shareShown = () =>
    picture.evaluate((image: HTMLImageElement, next) => {
      const { left, right, width, height } = image.getBoundingClientRect();
      const drawn = Math.min(width, (height * image.naturalWidth) / image.naturalHeight);
      const blank = (width - drawn) / 2;
      const shown = next ? window.innerWidth - left - blank : right - blank;
      return shown / window.innerWidth;
    }, step === 'next');
  await expect.poll(shareShown).toBeCloseTo(0.1, 2);
}

async function expectOneLine(label: Locator) {
  const lines = await label.evaluate((element) => {
    const range = document.createRange();
    range.selectNodeContents(element);
    return new Set([...range.getClientRects()].map(({ top }) => Math.round(top))).size;
  });
  expect(lines).toBe(1);
}

async function openBurst(page: Page) {
  await expectShown(memory(page, memoryName('photo', 2025, 1, 2)));
  await button(page, text('viewer.pause')).click();
  await button(page, text('viewer.next')).click();
  await expectShown(memory(page, memoryName('burst', 2025, 2, 2)));
}

const burstPill = (page: Page) =>
  story(page).getByRole('button', { name: text('story.openBurst', { count: 3 }) });
const pillBorder = 1;
const framesOf = (page: Page) => page.getByRole('dialog', { name: text('story.frames') });

const touch = { pointerType: 'touch', pointerId: 7, isPrimary: true, button: 0, buttons: 1 };

test("the landing screen offers today's card and a recent day, which pops into its story, is seen, and back", async ({
  page,
}) => {
  await signIn(page);

  await expect(todayCard(page)).toBeVisible();
  const recent = page.getByRole('list', { name: text('onThisDay.recentDays') });
  await expect(recent.getByRole('link', { name: anyDay('13 Jun') })).toBeVisible();
  await expectOneLine(page.getByRole('heading', homeHeading));
  await expectOneLine(
    recent
      .getByRole('link', { name: anyDay('13 Jun') })
      .locator('span')
      .last(),
  );
  await expectAccessible(page);

  await recent.getByRole('link', { name: anyDay('13 Jun') }).click();

  const opened = story(page, daysBefore(mediaDay, 2));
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
  await expect(button(page, text('viewer.pause'))).toBeFocused();
  await expectShown(memory(page, memoryName('photo', 2025, 1, 2)));
  await freezeClock(page);
  await page.clock.runFor(memoryMilliseconds);

  await expectShown(memory(page, memoryName('burst', 2025, 2, 2)));
  await expect(
    story(page).getByRole('button', { name: text('story.openBurst', { count: 3 }) }),
  ).toHaveText(text('story.burstPill', { count: 3 }));

  await button(page, text('viewer.previous')).click();
  await expectShown(memory(page, memoryName('photo', 2025, 1, 2)));

  await button(page, text('viewer.next')).click();
  await expectShown(memory(page, memoryName('burst', 2025, 2, 2)));

  await button(page, text('viewer.next')).click();
  await expect(story(page).getByRole('status')).toHaveText(
    text('onThisDay.yearsAgoToday', { count: 2 }),
  );
  await expectShown(memory(page, memoryName('livePhoto', 2024, 1, 2)));
});

test('a burst opened from its badge is browsed frame by frame and closes back to the paused story', async ({
  page,
}) => {
  await open(page);
  await openBurst(page);
  const actions = ['story.star', 'story.like', 'story.hide'] as const;
  const placesIn = (viewer: Locator) =>
    Promise.all(
      actions.map((action) =>
        boxOf(viewer.getByRole('button', { name: text(action), exact: true })),
      ),
    );
  const inStory = await placesIn(story(page));

  await burstPill(page).click();

  const frames = framesOf(page);
  const frame = (place: number) =>
    frames.getByRole('img', { name: text('story.frame', { place, count: 3 }), exact: true });
  await expectShown(frame(1));
  await expectEdge(frames, 'next');
  await expect(frames.locator('[data-neighbour="previous"]')).toHaveCount(0);
  for (const [index, place] of (await placesIn(frames)).entries()) {
    expect(Math.abs(place.left - (inStory[index]?.left ?? NaN))).toBeLessThanOrEqual(pillBorder);
    expect(Math.abs(place.top - (inStory[index]?.top ?? NaN))).toBeLessThanOrEqual(pillBorder);
  }
  const pill = await boxOf(actionPill(frames));
  const dots = await boxOf(frames.getByTestId('burst-dots'));
  expect(pill.top - dots.bottom).toBeGreaterThanOrEqual(16);
  const back = await boxOf(
    frames.getByRole('button', { name: text('story.returnFromBurst'), exact: true }),
  );
  expect(back.width).toBeCloseTo(back.height, 0);
  expect(back.left).toBeGreaterThan(pill.right);
  expect((page.viewportSize() as ViewportSize).width - back.right).toBeLessThanOrEqual(16);

  await swipe(page, -150, 0);
  await expectShown(frame(2));
  await expectEdge(frames, 'previous');
  await expectEdge(frames, 'next');

  const { width, height } = page.viewportSize() as ViewportSize;
  await page.setViewportSize({ width: height, height: width });
  await expectEdge(frames, 'previous');
  await expectEdge(frames, 'next');
  await page.setViewportSize({ width, height });

  await frames.getByRole('button', { name: text('story.returnFromBurst'), exact: true }).click();

  await expect(frames).toBeHidden();
  await expectShown(memory(page, memoryName('burst', 2025, 2, 2)));
  await expect(button(page, text('viewer.play'))).toBeVisible();
});

test('the title and the buttons beside it share one centre line, a gap under the progress bar and over the pill', async ({
  page,
}) => {
  const title = story(page).getByRole('status').locator('..');
  const expectPillUnderTitle = async (pill: Locator) => {
    const above = await boxOf(title);
    const below = await boxOf(pill);
    expect(below.top).toBeGreaterThanOrEqual(above.bottom);
    expect(below.top - above.bottom).toBeLessThan(below.height);
    expect(below.left).toBeCloseTo(above.left, 0);
  };
  await open(page);

  await expectOneCentreLine(title, [
    button(page, text('viewer.pause')),
    button(page, text('viewer.close')),
  ]);
  const progress = await boxOf(story(page).locator('ol'));
  expect((await boxOf(title)).top - progress.bottom).toBeGreaterThanOrEqual(8);

  await openBurst(page);
  await expectPillUnderTitle(burstPill(page));

  await button(page, text('viewer.next')).click();
  await expectShown(memory(page, memoryName('livePhoto', 2024, 1, 2)));
  await expect(story(page).locator('[inert][data-direction]')).toHaveCount(0);
  await expectPillUnderTitle(button(page, text('story.playLivePhoto')));
});

test.describe('with answers of its own', () => {
  test.use({ serviceWorkers: 'block' });

  test("a frame that cannot be loaded says so within its own width, off its neighbours' edges", async ({
    page,
  }) => {
    await open(page);
    await openBurst(page);
    await page.route('**/api/v1/proxies/**', (route) => route.fulfill({ status: 404 }));
    await burstPill(page).click();
    const frames = framesOf(page);
    await expect(frames.locator('[data-neighbour="next"] > [role="img"] canvas')).toBeVisible();

    await frames.getByRole('button', { name: text('viewer.next'), exact: true }).click();

    const message = frames.getByText(text('viewer.failed'), { exact: true });
    await expect(message).toBeVisible();
    await expect
      .poll(async () => {
        const { left, right } = await boxOf(message);
        const before = await boxOf(frames.locator('[data-neighbour="previous"]'));
        const after = await boxOf(frames.locator('[data-neighbour="next"]'));
        return left >= before.right && right <= after.left;
      })
      .toBe(true);
  });

  test("a frame's, an undated and a removed memory's title shares one centre line with the buttons", async ({
    page,
  }) => {
    await open(page);
    await openBurst(page);
    await burstPill(page).click();
    const closeIn = (viewer: Locator) =>
      viewer.getByRole('button', { name: text('viewer.close'), exact: true });
    await expectOneCentreLine(
      framesOf(page).getByText(text('story.framePlace', { place: 1, count: 3 }), { exact: true }),
      [closeIn(framesOf(page))],
    );

    await page.goto('/undated');
    await page
      .getByRole('button', {
        name: anyText('undated.memory', { kind: text('story.photo'), modified: blank }),
      })
      .click();
    const undated = page.getByRole('dialog', { name: text('undated.title') });
    await expectOneCentreLine(undated.getByText(anyText('undated.caption', { modified: blank })), [
      closeIn(undated),
    ]);

    const gone: components['schemas']['SoftDeletedAssetDto'] = {
      id: '0199a1b2-c3d4-7e5f-8a9b-000000000001',
      mediaType: 'Image',
      year: 2024,
      month: 6,
      day: 15,
      width: 4032,
      height: 3024,
      durationSeconds: null,
      proxies: { thumbnail: null, preview: null, compactPreview: null, video: null },
      blurhash: null,
      livePhotoVideoUrl: null,
      path: '2024/harbour.jpg',
      lastSeenInStorage: '2026-06-01T12:00:00Z',
      reason: 'Missing',
    };
    await page.route('**/api/v1/assets/soft-deleted*', (route) =>
      route.fulfill({ json: { items: [gone], next: null, total: 1 } }),
    );
    await page.goto('/removed');
    await page.getByRole('main').getByRole('listitem').getByRole('button').click();
    const removed = page.getByRole('dialog', { name: text('removed.title') });
    await expect(removed.getByText(text('removed.reasons.Missing'))).toBeVisible();
    await expectOneCentreLine(removed.getByText(gone.path, { exact: true }), [closeIn(removed)]);
  });
});

test('a hold pauses the story without the system menu', async ({ page }) => {
  await open(page);
  await expectShown(memory(page, memoryName('photo', 2025, 1, 2)));
  await freezeClock(page);
  const zone = button(page, text('viewer.next'));

  await zone.dispatchEvent('pointerdown', touch);
  await page.clock.runFor(holdMilliseconds);

  await expect(button(page, text('viewer.pause'))).toBeHidden();
  const menuPrevented = await zone.evaluate(
    (element) =>
      !element.dispatchEvent(new MouseEvent('contextmenu', { bubbles: true, cancelable: true })),
  );
  expect(menuPrevented).toBe(true);
  await page.clock.runFor(memoryMilliseconds * 2);
  await expect(memory(page, memoryName('photo', 2025, 1, 2))).toBeVisible();

  await page.evaluate((init) => window.dispatchEvent(new PointerEvent('pointerup', init)), touch);

  await expect(button(page, text('viewer.pause'))).toBeVisible();
});

test('a Live Photo plays its video and a video starts muted until the speaker is tapped', async ({
  page,
}) => {
  await openAt(page, 2024);
  await expectShown(memory(page, memoryName('livePhoto', 2024, 1, 2)));
  await freezeClock(page);
  const live = button(page, text('story.playLivePhoto'));

  await live.click();

  await expect(live).toHaveAttribute('data-live', 'playing');
  await expect(live).toHaveAttribute('data-live', 'still');

  await button(page, text('viewer.next')).click();
  await expect(
    story(page).getByRole('img', { name: memoryName('video', 2024, 2, 2) }),
  ).toBeAttached();
  const video = story(page).locator('video').first();
  await expect(video).toHaveJSProperty('paused', false);
  await expect(video).toHaveJSProperty('muted', true);

  const speaker = await boxOf(button(page, text('story.soundOn')));
  const pill = await boxOf(actionPill(story(page)));
  expect(speaker.width).toBeCloseTo(speaker.height, 0);
  expect(Math.abs(speaker.height - pill.height)).toBeLessThanOrEqual(2 * pillBorder);
  await expectOneCentreLine(actionPill(story(page)), [button(page, text('story.soundOn'))]);

  await button(page, text('story.soundOn')).click();

  await expect(button(page, text('story.soundOff'))).toBeVisible();
  await expect(video).toHaveJSProperty('muted', false);
});

test('a swipe moves one memory, across a year group, and a swipe down closes the story', async ({
  page,
}) => {
  await open(page);
  await expectShown(memory(page, memoryName('photo', 2025, 1, 2)));
  await button(page, text('viewer.pause')).click();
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
