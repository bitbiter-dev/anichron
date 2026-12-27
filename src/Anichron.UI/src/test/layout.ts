import { vi } from 'vitest';

interface Place {
  left: number;
  width: number;
}

export function laysOut(screen: number, neighbours: Partial<Record<string, Place>>) {
  const placeOf = ({ dataset }: HTMLElement) =>
    neighbours[String(dataset.neighbour)] ?? { left: 0, width: screen };
  vi.spyOn(HTMLElement.prototype, 'offsetLeft', 'get').mockImplementation(function (
    this: HTMLElement,
  ) {
    return placeOf(this).left;
  });
  vi.spyOn(HTMLElement.prototype, 'offsetWidth', 'get').mockImplementation(function (
    this: HTMLElement,
  ) {
    return placeOf(this).width;
  });
}
