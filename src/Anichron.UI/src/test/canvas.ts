import { vi } from 'vitest';

export interface Painted {
  width: number;
  height: number;
  data: Uint8ClampedArray;
}

export function paintsBlurhashes(
  put: (image: Painted, x: number, y: number) => void = () => undefined,
) {
  vi.spyOn(HTMLCanvasElement.prototype, 'getContext').mockReturnValue({
    createImageData: (width: number, height: number) => ({
      width,
      height,
      data: new Uint8ClampedArray(width * height * 4),
    }),
    putImageData: put,
  } as unknown as CanvasRenderingContext2D);
}
