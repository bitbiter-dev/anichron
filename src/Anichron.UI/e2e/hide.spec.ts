import type { APIRequestContext, Locator, Page } from '@playwright/test';
import type { components } from '../src/api/generated/v1';
import { expectAccessible } from './accessibility';
import { assetsOfDay, bearer, hideUser, mediaDay, signIn, signInPage } from './accounts';
import {
  boxOf,
  edgesOf,
  expectOneCentreLine,
  floatingGap,
  gapBetween,
  selectionBar,
  tabPill,
  textBounds,
} from './layout';
import { anyText, anyTodayCard, blank, hiddenName, memoryName, text } from './locale';
import { actionPill, button, freezeClock, memory, story, today } from './story';
import { expect, test } from './test';

type Asset = components['schemas']['AssetDto'];

const storyOf2025 = `/day/${mediaDay}?year=2025`;

test.use({ timezoneId: 'UTC' });
test.describe.configure({ mode: 'serial' });

const ownUser = () => hideUser(test.info().project.name);

const kiteInStory = memoryName('photo', 2025, 1, 2);

async function pauseOn(page: Page, shown: string) {
  await expect(memory(page, shown)).toBeVisible();
  await freezeClock(page);
  await button(page, text('viewer.pause')).click();
  await expect(button(page, text('viewer.play'))).toBeVisible();
  await page.clock.resume();
  await expect(memory(page, shown)).toBeVisible();
}

async function openStory(page: Page, shown: string) {
  await page.goto(storyOf2025);
  await pauseOn(page, shown);
}

const interactionSaved = (page: Page) =>
  page.waitForResponse(
    (response) =>
      response.request().method() === 'PATCH' &&
      new URL(response.url()).pathname.startsWith('/api/v1/assets/'),
  );

async function press(page: Page, scope: Locator, name: string) {
  const saved = interactionSaved(page);
  await scope.getByRole('button', { name, exact: true }).click();
  expect((await saved).ok()).toBe(true);
}

async function burstFrames(request: APIRequestContext) {
  const { username, password } = ownUser();
  const token = await signIn(request, username, password);
  const cover = (await assetsOfDay(request, token)).find((asset) => asset.burst !== null);
  if (cover?.burst == null) throw new Error(`${username} has no burst on ${mediaDay}.`);
  const members = await request.get(`/api/v1/bursts/${cover.burst.burstId}/assets`, {
    headers: bearer(token),
  });
  expect(members.status(), await members.text()).toBe(200);
  return { cover: cover.id, frames: ((await members.json()) as Asset[]).map(({ id }) => id) };
}

async function setHidden(request: APIRequestContext, assetIds: string[], hidden: boolean) {
  const { username, password } = ownUser();
  const response = await request.patch('/api/v1/assets/interactions', {
    headers: bearer(await signIn(request, username, password)),
    data: { assetIds, hidden },
  });
  expect(response.status(), await response.text()).toBe(200);
}

async function unhide(request: APIRequestContext, assetId: string) {
  const { username, password } = ownUser();
  const response = await request.patch(`/api/v1/assets/${assetId}/interaction`, {
    headers: bearer(await signIn(request, username, password)),
    data: { hidden: false },
  });
  expect(response.status(), await response.text()).toBe(200);
}

const unhideLabel = (count: number) =>
  text('hidden.unhideCount', { count }).replace(/<\/?count>/g, '');

async function withDayHidden(request: APIRequestContext, check: (count: number) => Promise<void>) {
  const { username, password } = ownUser();
  const token = await signIn(request, username, password);
  const ids = (await assetsOfDay(request, token)).map(({ id }) => id);
  await setHidden(request, ids, true);
  try {
    await check(ids.length);
  } finally {
    await setHidden(request, ids, false);
  }
}

test.beforeEach(async ({ page }) => {
  await page.clock.install({ time: today });
  await signInPage(page, ownUser());
});

test('a memory hidden from the story leaves it, is listed in Hidden memories, and comes back when unhidden there', async ({
  page,
}) => {
  test.slow();
  await openStory(page, kiteInStory);

  await press(page, story(page), text('story.hide'));
  const toast = page.getByRole('alertdialog');
  await expect.poll(() => gapBetween(toast, actionPill(story(page)))).toBeGreaterThan(0);

  await openStory(page, memoryName('burst', 2025, 1, 1));
  await expect(memory(page, kiteInStory)).toHaveCount(0);

  await page.clock.setSystemTime(new Date());
  await page.goto('/hidden');
  const kite = page.getByRole('button', { name: hiddenName('photo', '2025-06-15'), exact: true });
  await expect(kite).toBeVisible();
  await expectAccessible(page);

  await page.getByRole('button', { name: text('select.select'), exact: true }).click();
  await page.getByRole('checkbox', { name: hiddenName('photo', '2025-06-15') }).click();
  await expect.poll(() => selectionBar(page).innerText()).toBe(unhideLabel(1));
  await page.getByRole('button', { name: text('cancel'), exact: true }).click();

  await kite.click();
  const viewer = page.getByRole('dialog', { name: text('hidden.title') });
  await expectOneCentreLine(
    viewer.getByText(anyText('hidden.caption', { taken: blank, hidden: blank })),
    [viewer.getByRole('button', { name: text('viewer.close'), exact: true })],
  );
  await press(page, viewer, text('hidden.unhide'));
  await page.reload();
  const empty = page.getByText(text('library.empty'));
  await expect(empty).toBeVisible();
  const { left, right, top, bottom } = await textBounds(empty);
  const screen = await page.evaluate(() => ({ width: innerWidth, height: innerHeight }));
  expect((left + right) / screen.width).toBeCloseTo(1, 1);
  expect((top + bottom) / screen.height).toBeCloseTo(1, 1);

  await page.clock.setSystemTime(today);
  await openStory(page, kiteInStory);
});

test('a star and a like are still there when the story is opened again', async ({ page }) => {
  await openStory(page, kiteInStory);
  const reactions = ['story.star', 'story.like'] as const;
  const expectPressed = async (pressed: boolean) => {
    for (const reaction of reactions)
      await expect(button(page, text(reaction))).toHaveAttribute('aria-pressed', String(pressed));
  };
  await expectPressed(false);

  for (const reaction of reactions) await press(page, story(page), text(reaction));
  await button(page, text('viewer.close')).click();
  await expect(story(page)).toBeHidden();
  await page.getByRole('link', { name: anyTodayCard('15 Jun') }).click();
  await pauseOn(page, kiteInStory);
  await expectPressed(true);

  await openStory(page, kiteInStory);
  await expectPressed(true);

  for (const reaction of reactions) await press(page, story(page), text(reaction));
  await expectPressed(false);
});

test("hiding a burst's cover makes its earliest unhidden frame the cover", async ({
  page,
  request,
}) => {
  const before = await burstFrames(request);
  expect(before.frames).toHaveLength(3);
  expect(before.cover).toBe(before.frames[0]);
  await openStory(page, kiteInStory);
  await button(page, text('viewer.next')).click();
  await expect(memory(page, memoryName('burst', 2025, 2, 2))).toBeVisible();

  await press(page, story(page), text('story.hide'));

  await openStory(page, kiteInStory);
  await button(page, text('viewer.next')).click();
  await expect(memory(page, memoryName('burst', 2025, 2, 2))).toBeVisible();
  await expect(
    story(page).getByRole('button', { name: text('story.openBurst', { count: 2 }) }),
  ).toBeVisible();
  expect((await burstFrames(request)).cover).toBe(before.frames[1]);

  await unhide(request, before.cover);
  expect((await burstFrames(request)).cover).toBe(before.cover);
});

test('a selection started by a long press and ended by going back or by the return button leaves the scroll where it is, its controls in view', async ({
  page,
  request,
}) => {
  await withDayHidden(request, async () => {
    await page.setViewportSize({ width: 320, height: 310 });
    await page.goto('/hidden');
    const control = (name: string) => page.getByRole('button', { name, exact: true });
    const select = control(text('select.select'));
    await select.click();
    await control(text('cancel')).click();
    await expect(select).toBeVisible();
    const scrollY = () => page.evaluate(() => window.scrollY);
    await page.evaluate(() => {
      window.scrollTo(0, document.documentElement.scrollHeight);
    });
    await expect(select).not.toBeInViewport();
    const scrolled = await scrollY();
    expect(scrolled).toBeGreaterThan(0);

    const last = page.locator('[data-index]').last();
    await last.hover({ scroll: 'none' });
    await page.mouse.down();
    await expect(page.getByRole('checkbox', { checked: true })).toHaveCount(1);
    await page.mouse.up();

    await expect(control(text('cancel'))).toBeInViewport({ ratio: 1 });
    await expect(control(text('select.selectAll'))).toBeInViewport({ ratio: 1 });
    await expect(page.getByRole('banner')).toHaveCount(0);
    for (const name of [text('cancel'), text('select.selectAll')])
      expect((await edgesOf(control(name))).top).toBeCloseTo(0, 0);
    await expect(page.getByRole('button', { name: text('shell.back') })).toBeInViewport({
      ratio: 1,
    });
    await expect(tabPill(page)).toBeInViewport({ ratio: 1 });
    await expect
      .poll(() =>
        gapBetween(selectionBar(page), page.getByRole('button', { name: text('shell.back') })),
      )
      .toBeCloseTo(floatingGap, 0);
    expect(await scrollY()).toBe(scrolled);
    await expectAccessible(page);

    await page.goBack();

    await expect(page.getByRole('checkbox')).toHaveCount(0);
    await expect(page).toHaveURL('/hidden');
    expect(await scrollY()).toBe(scrolled);

    await last.hover({ scroll: 'none' });
    await page.mouse.down();
    await expect(page.getByRole('checkbox', { checked: true })).toHaveCount(1);
    await page.mouse.up();
    await page.evaluate(() => {
      window.scrollBy(0, -10);
    });
    const returnButton = page
      .getByRole('navigation')
      .getByRole('button', { name: text('shell.back') });
    await expect(returnButton).toBeInViewport({ ratio: 1 });
    const scrolledUp = await scrollY();
    expect(scrolledUp).toBe(scrolled - 10);

    await returnButton.click();

    await expect(page.getByRole('checkbox')).toHaveCount(0);
    await expect(page).toHaveURL('/hidden');
    expect(await scrollY()).toBe(scrolledUp);
    await returnButton.click();
    await expect(page).toHaveURL('/settings');
  });
});

test('a toast from unhiding in the viewer sits above the bar of a selection started under it', async ({
  page,
  request,
}) => {
  await page.emulateMedia({ reducedMotion: 'reduce' });
  await withDayHidden(request, async () => {
    await page.goto('/hidden');
    await page.locator('[data-index]').first().click();
    const viewer = page.getByRole('dialog', { name: text('hidden.title') });
    await press(page, viewer, text('hidden.unhide'));
    const toast = page.getByRole('alertdialog').filter({ hasText: text('hidden.unhidden') });
    await expect(toast).toBeVisible();
    await viewer.getByRole('button', { name: text('viewer.close'), exact: true }).click();
    await expect(viewer).toHaveCount(0);
    await freezeClock(page);

    await page.getByRole('button', { name: text('select.select'), exact: true }).click();
    await page.getByRole('checkbox').first().click();

    await expect(selectionBar(page)).toBeVisible();
    await expect
      .poll(() => gapBetween(toast, selectionBar(page)))
      .toBeGreaterThanOrEqual(floatingGap);
    expect((await edgesOf(toast)).top).toBeGreaterThan(0);
  });
});

test('two memories are unhidden together, a second tap on Unhide changing nothing, with a toast above the bottom bar', async ({
  page,
  request,
}) => {
  await page.emulateMedia({ reducedMotion: 'reduce' });
  await withDayHidden(request, async (count) => {
    await page.goto('/hidden');
    await page.getByRole('button', { name: text('select.select'), exact: true }).click();
    const tiles = page.getByRole('checkbox');
    await expect(tiles).toHaveCount(count);
    await tiles.nth(0).click();
    await tiles.nth(1).click();
    await expect.poll(() => selectionBar(page).innerText()).toBe(unhideLabel(2));

    const { x, y, width, height } = await boxOf(selectionBar(page));
    await page.mouse.dblclick(x + width / 2, y + height / 2);
    const question = page.getByRole('dialog', {
      name: text('hidden.confirm.title', { count: 2 }),
    });
    await question
      .getByRole('button', { name: text('hidden.confirm.action'), exact: true })
      .click();

    const toast = page
      .getByRole('alertdialog')
      .filter({ hasText: text('hidden.unhiddenCount', { count: 2 }) });
    await expect(toast).toBeVisible();
    await expect(page.locator('[data-index]')).toHaveCount(count - 2);
    await expect.poll(() => gapBetween(toast, tabPill(page))).toBeCloseTo(floatingGap, 0);
  });
});
