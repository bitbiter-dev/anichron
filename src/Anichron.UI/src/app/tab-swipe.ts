import { flickPixelsPerSecond, lockPixels } from '../shared/frames';

interface Move {
  x: number;
  t: number;
}

interface TabSwipeOptions {
  count: number;
  start: number;
  width: number;
  x: number;
  y: number;
}

const flickMilliseconds = 100;

function speedOf(last: Move, earlier: Move | undefined, released: number) {
  if (released - last.t > flickMilliseconds) return 0;
  if (!earlier) return 0;
  return ((last.x - earlier.x) / (last.t - earlier.t)) * 1000;
}

export function createTabSwipe({ count, start, width, x: originX, y: originY }: TabSwipeOptions) {
  const tabWidth = width / count;
  const clamp = (place: number) => Math.min(Math.max(place, 0), count - 1);
  let sideways: boolean | undefined;
  let last: Move | undefined;
  let earlier: Move | undefined;
  let place = start;

  function settle(released: number) {
    const speed = speedOf(last as Move, earlier, released);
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
      if (last !== undefined && last.t < t) earlier = last;
      last = { x, t };
      place = clamp(start + dx / tabWidth);
      return place;
    },
    release: (t: number) => (sideways ? settle(t) : null),
  };
}
