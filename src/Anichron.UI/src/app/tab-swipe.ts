import { flickPixelsPerSecond, lockPixels, type Sample, sampled, speedOf } from '../shared/frames';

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
  let sideways: boolean | undefined;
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
      const dy = y - originY;
      if (
        sideways === undefined &&
        start >= 0 &&
        Math.max(Math.abs(dx), Math.abs(dy)) >= lockPixels
      )
        sideways = Math.abs(dx) > Math.abs(dy);
      if (!sideways) return null;
      ({ last, earlier } = sampled(last, earlier, { x, at: t }));
      place = clamp(start + dx / tabWidth);
      return place;
    },
    release: (t: number) => (sideways ? settle(t) : null),
  };
}
