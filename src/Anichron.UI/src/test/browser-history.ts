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

const traversalTurns = 5;

export async function browserTraversal() {
  for (let turn = 0; turn < traversalTurns; turn++) await advance(10);
}

export async function browserBack() {
  window.history.back();
  await browserTraversal();
}

export async function browserForward() {
  window.history.forward();
  await browserTraversal();
}

export function askToLeave() {
  const unload = new Event('beforeunload', { cancelable: true });
  window.dispatchEvent(unload);
  return unload;
}

export function unloadIsHeld() {
  return askToLeave().defaultPrevented;
}
