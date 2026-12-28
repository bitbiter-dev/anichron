import { expectAccessible } from './accessibility';
import { mediaUser, signInPage } from './accounts';
import { edgesOf, gapBetween } from './layout';
import { anyText, blank, startingWith, text } from './locale';
import { expect, test } from './test';

test('Undated lists a photo without a date in its grid, and opens it captioned with when it was modified', async ({
  page,
}) => {
  await signInPage(page, mediaUser);
  await page.goto('/settings');
  await page.getByRole('link', { name: startingWith(text('library.undated')) }).click();
  const tile = page.getByRole('main').getByRole('button', {
    name: anyText('undated.memory', { kind: text('story.photo'), modified: blank }),
  });
  await expect(tile).toHaveCount(1);
  const main = await edgesOf(page.getByRole('main'));
  expect((await edgesOf(tile)).width * 3).toBeLessThan(main.width);
  await expectAccessible(page);

  await tile.click();

  const viewer = page.getByRole('dialog', { name: text('undated.title') });
  await expect(viewer.getByText(anyText('undated.caption', { modified: blank }))).toBeVisible();
  await expect(viewer.getByRole('button', { name: text('story.hide') })).toHaveCount(0);
});

test("a list's info button follows its title, its count ends the line, and its bubble points at the button", async ({
  page,
}) => {
  await page.emulateMedia({ reducedMotion: 'reduce' });
  await signInPage(page, mediaUser);
  await page.goto('/undated');
  const title = page.getByRole('heading', { level: 1, name: text('undated.title') });
  const info = page.getByRole('button', { name: text('library.about') });
  const count = page.getByText(text('library.total', { total: 1 }), { exact: true });
  await expect(count).toBeVisible();

  const icon = await edgesOf(info.locator('svg'));
  const afterTitle = icon.left - (await edgesOf(title)).right;
  expect(afterTitle).toBeGreaterThan(0);
  expect(afterTitle).toBeLessThan(24);
  const line = await edgesOf(title.locator('xpath=..'));
  expect((await edgesOf(count)).right).toBeCloseTo(line.right, 0);
  expect((await edgesOf(count)).left).toBeGreaterThan(icon.right);

  await info.click();
  const words = page.getByRole('dialog', { name: text('library.about') });
  await expect(words).toHaveText(text('undated.about'));
  const arrow = words.locator('xpath=..').locator('svg');
  const middle = async () => {
    const { left, right } = await edgesOf(arrow);
    return (left + right) / 2;
  };
  await expect.poll(middle).toBeCloseTo((icon.left + icon.right) / 2, 0);
  expect(await gapBetween(info.locator('svg'), arrow)).toBeGreaterThan(0);
  expect(await gapBetween(arrow, words)).toBeGreaterThan(0);
});
