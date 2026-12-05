import { createBrowserHistory } from '@tanstack/react-router';
import { onTestFinished } from 'vitest';
import { advance } from './time';

export function browserHistoryAt(path: string) {
  window.history.replaceState(null, '', path);
  const history = createBrowserHistory();
  onTestFinished(() => {
    history.destroy();
    window.history.replaceState(null, '', '/');
  });
  return history;
}

export async function browserBack() {
  window.history.back();
  for (let step = 0; step < 5; step++) await advance(10);
}

export function unloadIsHeld() {
  const unload = new Event('beforeunload', { cancelable: true });
  window.dispatchEvent(unload);
  return unload.defaultPrevented;
}
