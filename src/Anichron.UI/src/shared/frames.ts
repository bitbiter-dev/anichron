const swipePixels = 60;
const flickPixelsPerSecond = 800;

export interface Point {
  x: number;
  y: number;
}

export type Swipe = 'left' | 'right' | 'down';

export function swipeOf({ x, y }: Point, velocity: Point, height: number): Swipe | undefined {
  if (Math.abs(x) > Math.abs(y)) {
    if (x <= -swipePixels) return 'left';
    return x >= swipePixels ? 'right' : undefined;
  }
  const flicked = y >= swipePixels && velocity.y >= flickPixelsPerSecond;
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
