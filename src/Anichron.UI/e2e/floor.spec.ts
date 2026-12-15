import { floorChromeMajor } from './browser-floor';
import { expect, test } from './test';

test('the floor run drives the lowest Chrome the supported browsers include', ({ browser }) => {
  expect(Number(browser.version().split('.')[0])).toBe(floorChromeMajor());
});
