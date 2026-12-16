const swipePixels = 60;
export const flickPixelsPerSecond = 800;
export const lockPixels = 10;

export interface Point {
  x: number;
  y: number;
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
