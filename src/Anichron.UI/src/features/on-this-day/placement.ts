export interface Placed {
  x: number;
  y: number;
  width: number;
  height: number;
  radius: number;
}

export interface Viewport {
  width: number;
  height: number;
}

export interface Placement {
  x: number;
  y: number;
  scale: number;
  insetX: number;
  insetY: number;
  radius: number;
}

export function placementOf(
  { x, y, width, height, radius }: Placed,
  viewport: Viewport,
): Placement | null {
  if (width <= 0 || height <= 0) return null;
  const scale = Math.max(width / viewport.width, height / viewport.height);
  const insetX = (viewport.width - width / scale) / 2;
  const insetY = (viewport.height - height / scale) / 2;
  return {
    x: x - scale * insetX,
    y: y - scale * insetY,
    scale,
    insetX,
    insetY,
    radius: Math.min(radius, width / 2, height / 2) / scale,
  };
}

export const transitionMilliseconds = 400;

export function inPlace(): Placement {
  return { x: 0, y: 0, scale: 1, insetX: 0, insetY: 0, radius: 0 };
}

export function transformOf({ x, y, scale }: Placement) {
  return `translate(${String(x)}px, ${String(y)}px) scale(${String(scale)})`;
}

export function clipOf({ insetX, insetY, radius }: Placement) {
  return `inset(${String(insetY)}px ${String(insetX)}px round ${String(radius)}px)`;
}

export function screenOf(): Viewport {
  return { width: window.innerWidth, height: window.innerHeight };
}

export function placedOf(element: Element): Placed {
  const { x, y, width, height } = element.getBoundingClientRect();
  const drawn = (element as HTMLElement).offsetWidth;
  const radius = parseFloat(getComputedStyle(element).borderTopLeftRadius) || 0;
  return { x, y, width, height, radius: drawn ? (radius * width) / drawn : radius };
}

export function closingFrames(
  from: Placed,
  to: Placed | undefined,
  viewport: Viewport,
  reduced: boolean,
): Keyframe[] {
  const start = placementOf(from, viewport);
  const end = to && !reduced ? placementOf(to, viewport) : null;
  if (!start || !end) return [{ opacity: 1 }, { opacity: 0 }];
  return [
    { transform: transformOf(start), clipPath: clipOf(start), opacity: 1 },
    { offset: 0.6, opacity: 1 },
    { transform: transformOf(end), clipPath: clipOf(end), opacity: 0 },
  ];
}
