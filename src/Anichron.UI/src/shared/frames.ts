const swipePixels = 60;
export const flickPixelsPerSecond = 800;
const lockPixels = 10;
const flickMilliseconds = 100;

export interface Sample {
  x: number;
  at: number;
}

export function speedOf(last: Sample, earlier: Sample | undefined, released: number) {
  if (released - last.at > flickMilliseconds) return 0;
  if (!earlier) return 0;
  return ((last.x - earlier.x) / (last.at - earlier.at)) * 1000;
}

export function sampled(last: Sample | undefined, earlier: Sample | undefined, next: Sample) {
  return { last: next, earlier: last !== undefined && last.at < next.at ? last : earlier };
}

export interface Point {
  x: number;
  y: number;
}

export function axisOf(dx: number, dy: number) {
  if (Math.max(Math.abs(dx), Math.abs(dy)) < lockPixels) return null;
  return Math.abs(dx) > Math.abs(dy) ? 'x' : 'y';
}

export type Swipe = 'left' | 'right' | 'down';

export function sideSwipeOf(x: number): Swipe | undefined {
  if (x <= -swipePixels) return 'left';
  return x >= swipePixels ? 'right' : undefined;
}

export function downSwipeOf(y: number, velocity: number, height: number): Swipe | undefined {
  const flicked = y >= swipePixels && velocity >= flickPixelsPerSecond;
  return flicked || y >= height / 3 ? 'down' : undefined;
}

export function createTapGuard() {
  let dragging: boolean | undefined;
  return {
    pressStart: () => {
      dragging = false;
    },
    dragStart: () => {
      dragging = true;
    },
    tapped: () => !dragging,
  };
}
