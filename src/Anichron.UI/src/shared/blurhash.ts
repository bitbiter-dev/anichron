import { decode } from 'blurhash';
import type { CSSProperties } from 'react';
import type { MemoryMedia } from '../api/memories';

const longSide = 32;

function blurhashSize(width: number | null, height: number | null) {
  const [across, down] = [width ?? 1, height ?? 1];
  const scale = longSide / Math.max(across, down);
  return { width: Math.ceil(across * scale), height: Math.ceil(down * scale) };
}

export function blurhashOf({
  blurhash,
  width,
  height,
}: Pick<MemoryMedia, 'blurhash' | 'width' | 'height'>) {
  return blurhash ? { hash: blurhash, ...blurhashSize(width, height) } : null;
}

export function paintBlurhash(canvas: HTMLCanvasElement | null, hash: string) {
  if (!canvas) return;
  const context = canvas.getContext('2d') as CanvasRenderingContext2D;
  const image = context.createImageData(canvas.width, canvas.height);
  image.data.set(decode(hash, canvas.width, canvas.height));
  context.putImageData(image, 0, 0);
}

const tintSide = 8;
const tintDim = 0.6;

export function photoTint(hash: string | null | undefined) {
  if (!hash) return undefined;
  const lowerHalf = decode(hash, tintSide, tintSide).slice((tintSide * tintSide * 4) / 2);
  const channel = (offset: number) => {
    const values = lowerHalf.filter((_, at) => at % 4 === offset);
    return Math.round((values.reduce((sum, value) => sum + value, 0) / values.length) * tintDim);
  };
  return {
    '--photo-tint': `rgb(${[0, 1, 2].map(channel).join(' ')})`,
  } as CSSProperties;
}

export type BlurhashPicture = NonNullable<ReturnType<typeof blurhashOf>>;
