import { useState } from 'react';

const span = 9;

export type DotSize = 'full' | 'three-quarters' | 'half' | 'none';

export function windowStart(previous: number, place: number, count: number) {
  if (count <= span) return 0;
  const kept = Math.min(Math.max(previous, place - (span - 2)), place - 1);
  return Math.min(Math.max(kept, 0), count - span);
}

function edgeSize(fromEdge: number): DotSize | undefined {
  return (['half', 'three-quarters'] as const)[fromEdge];
}

function dotSize(frame: number, start: number, place: number, count: number): DotSize {
  const slot = frame - start;
  const end = Math.min(count, span) - 1;
  if (slot < 0 || slot > end) return 'none';
  if (frame === place) return 'full';
  const fromStart = start > 0 ? edgeSize(slot) : undefined;
  const fromEnd = start + span < count ? edgeSize(end - slot) : undefined;
  return fromStart ?? fromEnd ?? 'full';
}

export function useDotWindow(place: number, count: number) {
  const [start, setStart] = useState(0);
  const next = windowStart(start, place, count);
  if (next !== start) setStart(next);
  return {
    start: next,
    shown: Math.min(count, span),
    dots: Array.from({ length: count }, (_, frame) => ({
      frame,
      size: dotSize(frame, next, place, count),
      lit: frame === place,
    })),
  };
}
