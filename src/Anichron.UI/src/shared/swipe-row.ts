import { flickPixelsPerSecond } from './frames';

export function swipeReveal() {
  return 176;
}

export function offsetOf(base: number, dx: number) {
  return Math.min(0, Math.max(-swipeReveal(), base + dx));
}

export function settles(offset: number, speed: number) {
  return speed <= -flickPixelsPerSecond || offset < -swipeReveal() / 2;
}
