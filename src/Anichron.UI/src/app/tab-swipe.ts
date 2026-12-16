import { flickPixelsPerSecond, lockPixels } from '../shared/frames';

interface Move {
  x: number;
  t: number;
}

interface TabSwipeOptions {
  count: number;
  start: number;
  width: number;
}

function speedOf(moves: readonly Move[]) {
  const last = moves.at(-1) as Move;
  const earlier = moves.findLast(({ t }) => t < last.t);
  if (!earlier) return 0;
  return ((last.x - earlier.x) / (last.t - earlier.t)) * 1000;
}

export function createTabSwipe({ count, start, width }: TabSwipeOptions) {
  const tabWidth = width / count;
  const clamp = (place: number) => Math.min(Math.max(place, 0), count - 1);
  let origin = { x: NaN, y: NaN };
  let axis: 'x' | 'y' | undefined;
  let moves: Move[] = [];
  let place = start;

  function settle() {
    const speed = speedOf(moves);
    if (Math.abs(speed) < flickPixelsPerSecond) return Math.round(place);
    return clamp(speed > 0 ? Math.floor(place) + 1 : Math.ceil(place) - 1);
  }

  return {
    press: (x: number, y: number) => {
      origin = { x, y };
      axis = undefined;
      moves = [];
      place = start;
    },
    move: (x: number, y: number, t: number) => {
      const dx = x - origin.x;
      const dy = y - origin.y;
      if (axis === undefined && start >= 0 && Math.max(Math.abs(dx), Math.abs(dy)) >= lockPixels)
        axis = Math.abs(dx) > Math.abs(dy) ? 'x' : 'y';
      if (axis !== 'x') return null;
      moves.push({ x, t });
      place = clamp(start + dx / tabWidth);
      return place;
    },
    release: () => (axis === 'x' ? settle() : null),
  };
}
