import { axisOf, flickPixelsPerSecond, type Sample, sampled, speedOf } from '../shared/frames';

interface TabSwipeOptions {
  count: number;
  start: number;
  width: number;
  x: number;
  y: number;
}

export function createTabSwipe({ count, start, width, x: originX, y: originY }: TabSwipeOptions) {
  const tabWidth = width / count;
  const clamp = (place: number) => Math.min(Math.max(place, 0), count - 1);
  let axis: ReturnType<typeof axisOf> = null;
  let last: Sample | undefined;
  let earlier: Sample | undefined;
  let place = start;

  function settle(released: number) {
    const speed = speedOf(last as Sample, earlier, released);
    if (Math.abs(speed) < flickPixelsPerSecond) return Math.round(place);
    const way = Math.sign(speed);
    return clamp(way * Math.floor(way * place + 1));
  }

  return {
    move: (x: number, y: number, t: number) => {
      const dx = x - originX;
      if (start >= 0) axis ??= axisOf(dx, y - originY);
      if (axis !== 'x') return null;
      ({ last, earlier } = sampled(last, earlier, { x, at: t }));
      place = clamp(start + dx / tabWidth);
      return place;
    },
    release: (t: number) => (axis === 'x' ? settle(t) : null),
  };
}
