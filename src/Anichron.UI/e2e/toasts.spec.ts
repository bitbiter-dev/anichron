import { createAccount, webSignIn } from './accounts';
import { germanText } from './locale';
import { expect, test } from './test';

test.use({ locale: 'de-DE' });

test('a long toast wraps, wider than the tab pill and nearly as wide as a phone', async ({
  page,
  request,
}) => {
  await webSignIn(page.request, await createAccount(request));
  await page.route('**/api/v1/users/me/reactions', (route) =>
    route.fulfill({
      status: 500,
      contentType: 'application/problem+json',
      body: JSON.stringify({ status: 500, code: 'internal' }),
    }),
  );
  await page.goto('/settings/animations');

  await page.locator('label', { hasText: germanText('settings.animations.reactions') }).click();

  const message = page.getByText(germanText('settings.animations.reactionsNotSaved'));
  await expect(message).toBeVisible();
  const pill = (await page.getByTestId('tab-pill').boundingBox())?.width ?? Infinity;
  const screen = page.viewportSize()?.width ?? Infinity;
  await expect
    .poll(() =>
      message.evaluate(
        (element, { pill, screen }) => {
          const card = element.closest('[role="alertdialog"]') as HTMLElement;
          const { left, right, top, bottom, width } = card.getBoundingClientRect();
          const range = document.createRange();
          range.selectNodeContents(element);
          const words = range.getBoundingClientRect();
          return {
            widerThanPill: width > pill,
            nearlyTheScreen: width > screen * 0.75 && width < screen,
            wraps:
              new Set([...range.getClientRects()].map((line) => Math.round(line.top))).size > 1,
            wordsInside:
              words.left >= left &&
              words.right <= right &&
              words.top >= top &&
              words.bottom <= bottom,
          };
        },
        { pill, screen },
      ),
    )
    .toEqual({ widerThanPill: true, nearlyTheScreen: true, wraps: true, wordsInside: true });
});
