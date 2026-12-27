import { expect, it, vi } from 'vitest';
import { browserHistoryAt, browserTraversal } from '../test/browser-history';
import { createBack } from './back';

it('goes back once when asked to leave again before it landed', async () => {
  const history = browserHistoryAt('/first');
  history.push('/second');
  history.flush();
  history.push('/third');
  history.flush();
  const back = createBack(history);
  const go = vi.spyOn(window.history, 'go');

  const left = Promise.all([back.leave(), back.leave()]);
  await browserTraversal();
  await left;

  expect(go).toHaveBeenCalledExactlyOnceWith(-1);
  expect(history.location.pathname).toBe('/second');
});

it('keeps the entry it lands on when the target is the screen it is on', async () => {
  const history = browserHistoryAt('/story?year=1');
  const back = createBack(history);
  history.push('/story?year=1&burst=2');
  history.flush();

  back.to('/story', '/story');
  await browserTraversal();

  expect(history.location.href).toBe('/story?year=1');
});
