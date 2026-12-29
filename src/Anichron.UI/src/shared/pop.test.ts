import { describe, expect, it, onTestFinished } from 'vitest';
import { advance } from '../test/time';
import { placedOf, pop, pressed, sizeOf } from './pop';

describe('measuring an element', () => {
  function element(radius: string, drawnWidth: number) {
    const measured = document.createElement('div');
    measured.style.borderTopLeftRadius = radius;
    Object.defineProperty(measured, 'offsetWidth', { value: drawnWidth });
    measured.getBoundingClientRect = () => DOMRect.fromRect({ x: 4, y: 8, width: 50, height: 60 });
    document.body.append(measured);
    onTestFinished(() => {
      measured.remove();
    });
    return measured;
  }

  it('reads its box and its corner as drawn, scaled as it is on screen', () => {
    expect(placedOf(element('24px', 100))).toEqual({
      x: 4,
      y: 8,
      width: 50,
      height: 60,
      radius: 12,
    });
  });

  it('keeps the corner as styled when nothing is drawn yet', () => {
    expect(placedOf(element('24px', 0)).radius).toBe(24);
  });

  it('reads square corners when none is styled', () => {
    expect(placedOf(element('', 100)).radius).toBe(0);
  });
});

it('knows no size while either side is missing', () => {
  expect(sizeOf(4, 3)).toEqual({ width: 4, height: 3 });
  expect(sizeOf(4, 0)).toBeNull();
  expect(sizeOf(0, 3)).toBeNull();
  expect(sizeOf(null, 3)).toBeNull();
});

it('presses a box to 0.94 around its centre, its corners too', () => {
  expect(pressed({ x: 0, y: 0, width: 100, height: 50, radius: 10 })).toEqual({
    x: expect.closeTo(3, 9) as unknown,
    y: expect.closeTo(1.5, 9) as unknown,
    width: expect.closeTo(94, 9) as unknown,
    height: expect.closeTo(47, 9) as unknown,
    radius: expect.closeTo(9.4, 9) as unknown,
  });
});

function poppingFrame() {
  const frame = document.createElement('div');
  frame.append(document.createElement('div'));
  return frame;
}

const picture = { width: 4, height: 3 };

function popFrom(frame: HTMLElement, from: { width: number; height: number; radius: number }) {
  return pop(
    frame,
    {
      from: { box: { x: 0, y: 0, ...from }, picture },
      to: {
        box: { x: 0, y: 0, width: 400, height: 300, radius: 8 },
        picture: { width: 400, height: 300 },
      },
    },
    { duration: 100, easing: 'linear' },
    () => undefined,
  );
}

it.each([
  [64, 48, '24px'],
  [48, 64, '24px'],
  [64, 48, '5px', 5],
])(
  "rounds a %d × %d frame's corners to half its shorter side at most",
  (width, height, radius, asked = 1e9) => {
    const frame = poppingFrame();

    const cancel = popFrom(frame, { width, height, radius: asked });

    expect(frame.style.borderRadius).toBe(radius);
    cancel();
  },
);

it('gives the frame and its picture back their own size once cancelled', async () => {
  const frame = poppingFrame();
  const framed = frame.firstElementChild as HTMLElement;
  const cancel = popFrom(frame, { width: 64, height: 48, radius: 0 });
  expect(frame.style.width).toBe('64px');
  expect(framed.style.width).toBe('4px');

  cancel();
  await advance(1000);

  expect(frame.style.width).toBe('');
  expect(framed.style.width).toBe('');
});
