import { createChanges, listen } from './listen';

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

function frameStep(key: string) {
  const steps: Partial<Record<string, number>> = { ArrowLeft: -1, ArrowRight: 1 };
  return steps[key];
}

export function clampFrame(index: number, count: number) {
  return Math.max(0, Math.min(index, count - 1));
}

export function createFrames(start: number, onMove?: (index: number) => void) {
  const changes = createChanges();
  let list: HTMLElement | null = null;
  let chosen = start;

  function choose(index: number) {
    if (index === chosen) return;
    chosen = index;
    onMove?.(index);
    changes.notify();
  }

  function moveBy(step: number, count: number) {
    const to = clampFrame(clampFrame(chosen, count) + step, count);
    const element = list as HTMLElement;
    element.scrollLeft = to * element.clientWidth;
    choose(to);
  }

  return {
    ...createTapGuard(),
    chosen: () => chosen,
    attach: (element: HTMLElement | null) => {
      list = element;
      if (element) element.scrollLeft = start * element.clientWidth;
    },
    moveBy,
    scrolled: ({ scrollLeft, clientWidth }: HTMLElement) => {
      if (clientWidth > 0) choose(Math.round(scrollLeft / clientWidth));
    },
    subscribe: (count: number, listener: () => void) => {
      const stopChanges = changes.subscribe(listener);
      const stopKeys = listen(document, 'keydown', (event) => {
        const step = frameStep((event as KeyboardEvent).key);
        if (step) moveBy(step, count);
      });
      return () => {
        stopKeys();
        stopChanges();
      };
    },
  };
}
