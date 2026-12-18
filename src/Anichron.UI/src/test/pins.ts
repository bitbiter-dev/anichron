import type { Pin } from '../shared/ui/pinned';
import { advance, user } from './time';

const emulatedMouseMilliseconds = 500;

async function forgetTouch() {
  await user().pointer({ keys: '[TouchA]', target: document.body });
  await advance(emulatedMouseMilliseconds);
}

export async function drive(pin: Pin, part: HTMLElement, keys = '{Tab}') {
  const input = user();
  if (pin === 'focus') {
    await input.keyboard(keys);
    return;
  }
  await forgetTouch();
  if (pin === 'hover') await input.hover(part);
  if (pin === 'press')
    await input.pointer([{ target: part }, { keys: '[MouseLeft>]', target: part }]);
}
