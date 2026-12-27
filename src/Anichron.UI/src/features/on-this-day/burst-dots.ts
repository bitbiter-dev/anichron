const span = 9;
const middle = Math.floor(span / 2);

export type DotSize = 'full' | 'three-quarters' | 'half' | 'none';

function windowStart(litFrame: number, count: number) {
  return Math.max(Math.min(litFrame - middle, count - span), 0);
}

function edgeSize(fromEdge: number): DotSize | undefined {
  return (['half', 'three-quarters'] as const)[fromEdge];
}

function dotSize(frame: number, start: number, count: number): DotSize {
  const at = frame - start;
  const end = Math.min(count, span) - 1;
  if (at < 0 || at > end) return 'none';
  const fromStart = start > 0 ? edgeSize(at) : undefined;
  const fromEnd = start + span < count ? edgeSize(end - at) : undefined;
  return fromStart ?? fromEnd ?? 'full';
}

export function dotWindow(place: number, count: number) {
  const litFrame = place - 1;
  const start = windowStart(litFrame, count);
  return {
    shown: Math.min(count, span),
    offset: `${String((-100 * start) / count)}%`,
    dots: Array.from({ length: count }, (_, frame) => ({
      frame,
      size: dotSize(frame, start, count),
      lit: frame === litFrame,
    })),
  };
}
