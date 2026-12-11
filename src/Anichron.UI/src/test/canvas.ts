import { vi } from 'vitest';

export function paintsBlurhashes() {
  vi.spyOn(HTMLCanvasElement.prototype, 'getContext').mockReturnValue({
    createImageData: (width: number, height: number) => ({
      width,
      height,
      data: new Uint8ClampedArray(width * height * 4),
    }),
    putImageData: () => undefined,
  } as unknown as CanvasRenderingContext2D);
}
