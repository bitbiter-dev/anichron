export function swipeReveal() {
  return 176;
}

export function offsetOf(base: number, dx: number) {
  return Math.min(0, Math.max(-swipeReveal(), base + dx));
}

const flick = 0.5;
const slop = 8;

export function settles(offset: number, velocity: number) {
  return velocity < -flick || offset < -swipeReveal() / 2;
}

export function startsDrag(dx: number, dy: number) {
  const sideways = Math.abs(dx);
  return sideways > slop && sideways > Math.abs(dy);
}

export interface Sample {
  x: number;
  at: number;
}

export function velocityOf(from: Sample, to: Sample) {
  return (to.x - from.x) / Math.max(1, to.at - from.at);
}
