import { screen } from '@testing-library/react';
import { afterEach, beforeEach } from 'vitest';
import { user } from './time';

export const selectRow = () =>
  screen.getByRole('button', { name: /^(Select|Cancel)$/ }).parentElement as HTMLElement;

export async function startSelecting() {
  await user().click(screen.getByRole('button', { name: 'Select' }));
}

export const checkedTiles = () =>
  screen
    .queryAllByRole('checkbox')
    .filter((tile) => tile.getAttribute('aria-checked') === 'true')
    .map((tile) => tile.getAttribute('aria-label'));

export function tileGrid(columns: number, tileSize: number) {
  beforeEach(() => {
    Object.defineProperty(document, 'elementFromPoint', {
      configurable: true,
      value: (x: number, y: number) =>
        document.querySelector(
          `[data-index="${String(Math.floor(y / tileSize) * columns + Math.floor(x / tileSize))}"]`,
        ),
    });
  });

  afterEach(() => {
    Reflect.deleteProperty(document, 'elementFromPoint');
  });

  return (place: number, pointerType = 'mouse') => ({
    clientX: (place % columns) * tileSize + tileSize / 2,
    clientY: Math.floor(place / columns) * tileSize + tileSize / 2,
    pointerId: 1,
    isPrimary: true,
    button: 0,
    pointerType,
  });
}
