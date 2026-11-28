import { expect, it, vi } from 'vitest';
import { createFrames } from './frames';

function list(scrollLeft: number) {
  const element = document.createElement('ul');
  Object.defineProperty(element, 'clientWidth', { value: 390 });
  Object.defineProperty(element, 'scrollLeft', { value: scrollLeft, writable: true });
  return element;
}

it('tells of each move once, whether scrolled or stepped', () => {
  const onMove = vi.fn();
  const frames = createFrames(0, onMove);
  frames.attach(list(0));

  frames.scrolled(list(390));
  frames.scrolled(list(400));
  frames.moveBy(1, 3);
  frames.moveBy(1, 3);

  expect(onMove.mock.calls).toEqual([[1], [2]]);
});
