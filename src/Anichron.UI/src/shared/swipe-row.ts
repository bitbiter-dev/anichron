import { flickPixelsPerSecond, lockPixels } from './frames';

export function swipeReveal() {
  return 176;
}

export function offsetOf(base: number, dx: number) {
  return Math.min(0, Math.max(-swipeReveal(), base + dx));
}

export function settles(offset: number, speed: number) {
  return speed <= -flickPixelsPerSecond || offset < -swipeReveal() / 2;
}

export function startsDrag(dx: number, dy: number) {
  const sideways = Math.abs(dx);
  return sideways >= lockPixels && sideways > Math.abs(dy);
}
