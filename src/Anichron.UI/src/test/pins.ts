import type { Pin } from '../shared/ui/pinned';
import { user } from './time';

export async function drive(pin: Pin, part: HTMLElement, keys = '{Tab}') {
  const input = user();
  if (pin === 'focus') await input.keyboard(keys);
  if (pin === 'hover') await input.hover(part);
  if (pin === 'press')
    await input.pointer([{ target: part }, { keys: '[MouseLeft>]', target: part }]);
}
