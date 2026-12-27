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
