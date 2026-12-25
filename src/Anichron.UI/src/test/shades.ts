import { encode } from 'blurhash';

type Rgb = [number, number, number];

const side = 8;

export function splitHash(upper: Rgb, lower: Rgb) {
  const pixels = Array.from({ length: side * side }, (_, at) => [
    ...(at < (side * side) / 2 ? upper : lower),
    255,
  ]);
  return encode(new Uint8ClampedArray(pixels.flat()), side, side, 1, 4);
}

export function solidHash(colour: Rgb) {
  const pixels = Array.from({ length: side * side }, () => [...colour, 255]);
  return encode(new Uint8ClampedArray(pixels.flat()), side, side, 1, 1);
}

export function shadeOf(element: Element, within = '') {
  const shaded = element.querySelector<HTMLElement>(`${within}[style*="--photo-tint"]`);
  return shaded ? shaded.style.getPropertyValue('--photo-tint') : null;
}
