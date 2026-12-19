import type { Pin } from '../shared/ui/pinned';
import { advance, user } from './time';

const emulatedMouseMilliseconds = 500;

async function forgetTouch() {
  await user().pointer({ keys: '[TouchA]', target: document.body });
  await advance(emulatedMouseMilliseconds);
}

const drivers: Record<Pin, (part: HTMLElement, keys: string) => Promise<void>> = {
  focus: async (_, keys) => {
    await user().keyboard(keys);
  },
  hover: async (part) => {
    await forgetTouch();
    await user().hover(part);
  },
  press: async (part) => {
    await forgetTouch();
    await user().pointer([{ target: part }, { keys: '[MouseLeft>]', target: part }]);
  },
};

export async function drive(pin: Pin, part: HTMLElement, keys = '{Tab}') {
  await drivers[pin](part, keys);
}
