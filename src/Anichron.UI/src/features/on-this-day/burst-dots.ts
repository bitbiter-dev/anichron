import { useState } from 'react';

const span = 9;

export type DotSize = 'full' | 'three-quarters' | 'half' | 'none';

export function windowStart(previous: number, place: number, count: number) {
  const kept = Math.min(Math.max(previous, place - (span - 2)), place - 1);
  return Math.max(Math.min(kept, count - span), 0);
}

function edgeSize(fromEdge: number): DotSize | undefined {
  return (['half', 'three-quarters'] as const)[fromEdge];
}

function dotSize(frame: number, start: number, place: number, count: number): DotSize {
  const at = frame - start;
  const end = Math.min(count, span) - 1;
  if (at < 0 || at > end) return 'none';
  if (frame === place) return 'full';
  const fromStart = start > 0 ? edgeSize(at) : undefined;
  const fromEnd = start + span < count ? edgeSize(end - at) : undefined;
  return fromStart ?? fromEnd ?? 'full';
}

export function useDotWindow(shownPlace: number, count: number) {
  const place = shownPlace - 1;
  const [start, setStart] = useState(0);
  const next = windowStart(start, place, count);
  if (next !== start) setStart(next);
  return {
    shown: Math.min(count, span),
    offset: `${String((-100 * next) / count)}%`,
    dots: Array.from({ length: count }, (_, frame) => ({
      frame,
      size: dotSize(frame, next, place, count),
      lit: frame === place,
    })),
  };
}
