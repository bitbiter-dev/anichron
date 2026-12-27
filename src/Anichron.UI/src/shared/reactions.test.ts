import { describe, expect, it, vi } from 'vitest';
import { advance } from '../test/time';
import { createReactions, createSample, funnel, sparkle, unreact } from './reactions';

const svg = 'http://www.w3.org/2000/svg';
const blink = 'cubic-bezier(0.42, 0, 0.58, 1)';
const burst = 'cubic-bezier(0.16, 1, 0.3, 1)';
const rise = 'cubic-bezier(0, 0, 0.2, 1)';
const shrink = 'cubic-bezier(0.4, 0, 1, 1)';

function iconHost() {
  const host = document.createElement('span');
  const drawn = document.createElementNS(svg, 'svg');
  const shade = document.createElementNS(svg, 'g');
  shade.classList.add('reaction-shade');
  const gradient = document.createElementNS(svg, 'radialGradient');
  gradient.id = 'shade';
  const path = document.createElementNS(svg, 'path');
  path.setAttribute('d', 'M1 1h2');
  path.setAttribute('fill', 'url(#shade)');
  const glint = document.createElementNS(svg, 'g');
  glint.setAttribute('clip-path', 'url(#shade)');
  const plain = document.createElementNS(svg, 'path');
  plain.setAttribute('fill', 'white');
  shade.append(gradient, path, glint, plain);
  drawn.append(shade);
  host.append(drawn);
  document.body.append(host);
  return host;
}

const at = (x: string, y: string, scale: string) => `translate(${x}px, ${y}px) scale(${scale})`;

function animated() {
  return {
    html: vi.spyOn(HTMLElement.prototype, 'animate'),
    svg: vi.spyOn(SVGElement.prototype, 'animate'),
  };
}

describe('sparkle', () => {
  it('spins the star in from small, past its size, and lands it', () => {
    const spies = animated();
    const host = iconHost();

    sparkle(host, 'starred');

    expect(spies.svg.mock.calls[0]).toEqual([
      [
        { transform: 'rotate(-540deg) scale(0.2)', easing: rise },
        { transform: 'rotate(15deg) scale(1.3)', offset: 0.6, easing: blink },
        { transform: 'rotate(-8deg) scale(0.88)', offset: 0.8, easing: blink },
        { transform: 'rotate(0deg) scale(1)' },
      ],
      { duration: 1100 },
    ]);
    expect(spies.svg.mock.contexts[0]).toBe(host.firstElementChild);
    host.remove();
  });

  it('throws six spinning stars out one after another, clockwise from the top', async () => {
    const spies = animated();
    const host = iconHost();

    sparkle(host, 'starred');

    const particles = [...host.querySelectorAll('.reaction-particle')];
    expect(particles).toHaveLength(6);
    for (const particle of particles) expect(particle).toHaveAttribute('data-particle', 'starred');
    expect(spies.html.mock.calls.map(([, options]) => options)).toEqual(
      [0, 75, 150, 225, 300, 375].map((delay) => ({
        duration: 400,
        easing: burst,
        delay,
        fill: 'backwards',
      })),
    );
    expect(spies.html.mock.calls.slice(0, 3).map(([frames]) => frames)).toEqual([
      [
        { transform: `${at('0', '0', '0.3')} rotate(0deg)`, opacity: 1 },
        { transform: `${at('0', '-16.8', '1')} rotate(120deg)`, opacity: 1, offset: 0.5 },
        { transform: `${at('0', '-24', '0')} rotate(240deg)`, opacity: 1 },
      ],
      [
        { transform: `${at('0', '0', '0.3')} rotate(0deg)`, opacity: 1 },
        { transform: `${at('14.7', '-8.4', '1')} rotate(120deg)`, opacity: 1, offset: 0.5 },
        { transform: `${at('21', '-12', '0')} rotate(240deg)`, opacity: 1 },
      ],
      [
        { transform: `${at('0', '0', '0.3')} rotate(0deg)`, opacity: 1 },
        { transform: `${at('14.7', '8.4', '1')} rotate(120deg)`, opacity: 1, offset: 0.5 },
        { transform: `${at('21', '12', '0')} rotate(240deg)`, opacity: 1 },
      ],
    ]);
    await advance(400 + 16);
    expect(host.querySelectorAll('.reaction-particle')).toHaveLength(5);
    await advance(375);
    expect(host.querySelectorAll('.reaction-particle')).toHaveLength(0);
    host.remove();
  });

  it('gives each copy of the icon its own shading, so a copy never shades in the icon’s colour', () => {
    const host = iconHost();

    sparkle(host, 'starred');

    const copy = host.querySelector('.reaction-particle svg') as SVGElement;
    expect(copy.querySelector('radialGradient')).toHaveAttribute('id', 'shade-copy');
    expect(copy.querySelector('path[d]')).toHaveAttribute('fill', 'url(#shade-copy)');
    expect(copy.querySelector('g[clip-path]')).toHaveAttribute('clip-path', 'url(#shade-copy)');
    expect(copy.querySelector('path:not([d])')).toHaveAttribute('fill', 'white');
    expect(host.querySelector('svg > g > radialGradient')).toHaveAttribute('id', 'shade');
    host.remove();
  });

  it('beats the heart: the outline shrinks to a dot, grows back red past its size, then settles', () => {
    const spies = animated();
    const host = iconHost();
    const white = 'var(--color-on-player)';
    const red = 'var(--color-player-like)';

    sparkle(host, 'liked');

    expect(spies.svg.mock.calls).toEqual([
      [
        [
          { transform: 'scale(1)', color: white, fill: 'transparent', easing: shrink },
          { transform: 'scale(0.15)', color: white, fill: 'transparent', offset: 0.35 },
          { transform: 'scale(0.15)', color: red, fill: red, offset: 0.36, easing: rise },
          { transform: 'scale(1.2)', color: red, fill: red, offset: 0.7, easing: blink },
          { transform: 'scale(1)', color: red, fill: red },
        ],
        { duration: 500 },
      ],
      [
        [
          { opacity: 0 },
          { opacity: 0, offset: 0.35 },
          { opacity: 1, offset: 0.36 },
          { opacity: 1 },
        ],
        { duration: 500 },
      ],
    ]);
    expect(spies.svg.mock.contexts).toEqual([
      host.firstElementChild,
      host.querySelector('.reaction-shade'),
    ]);
    expect(spies.html).not.toHaveBeenCalled();
    host.remove();
  });
});

describe('the reaction colour', () => {
  const plays = { sparkle, unreact };

  it.each([
    ['sparkle', 'starred', 'var(--color-player-star)'],
    ['sparkle', 'liked', 'var(--color-player-like)'],
    ['unreact', 'starred', 'var(--color-player-star)'],
    ['unreact', 'liked', 'var(--color-player-like)'],
  ] as const)('%s on %s lends the icon its colour for what it throws', (name, reaction, colour) => {
    const host = iconHost();

    plays[name](host, reaction);

    expect(host.style.getPropertyValue('--reaction-colour')).toBe(colour);
    host.remove();
  });
});

describe('unreact', () => {
  it('twists the heart, then breaks it in two halves that part a little, hold, and fade', async () => {
    const spies = animated();
    const host = iconHost();
    const red = 'var(--color-player-like)';
    const whole = { color: red, fill: red, opacity: 1 };

    unreact(host, 'liked');

    expect(spies.svg.mock.calls).toEqual([
      [
        [
          { ...whole, transform: 'rotate(0deg)', easing: blink },
          { ...whole, transform: 'rotate(-12deg)', offset: 0.1, easing: blink },
          { ...whole, transform: 'rotate(10deg)', offset: 0.2, easing: blink },
          { ...whole, transform: 'rotate(0deg)', offset: 0.3 },
          { transform: 'rotate(0deg)', opacity: 0, offset: 0.3 },
          { transform: 'rotate(0deg)', opacity: 0, offset: 0.88 },
          { transform: 'rotate(0deg)', opacity: 1 },
        ],
        { duration: 1000 },
      ],
      [
        [{ opacity: 1 }, { opacity: 1, offset: 0.3 }, { opacity: 0, offset: 0.3 }, { opacity: 0 }],
        { duration: 1000 },
      ],
    ]);
    expect(spies.svg.mock.contexts).toEqual([
      host.firstElementChild,
      host.querySelector('.reaction-shade'),
    ]);
    const shards = [...host.querySelectorAll('.reaction-shard')];
    expect(shards.map((shard) => shard.getAttribute('data-shard'))).toEqual(['left', 'right']);
    for (const shard of shards)
      expect(shard.querySelector('svg path[d]')).toHaveAttribute('fill', 'url(#shade-copy)');
    const still = 'translate(0, 0) rotate(0deg)';
    expect(spies.html.mock.calls).toEqual(
      ['translate(-1.5px, 3px) rotate(-10deg)', 'translate(1.5px, 3px) rotate(10deg)'].map(
        (apart) => [
          [
            { transform: still, opacity: 0 },
            { transform: still, opacity: 0, offset: 0.3 },
            { transform: still, opacity: 1, offset: 0.3, easing: burst },
            { transform: apart, opacity: 1, offset: 0.55 },
            { transform: apart, opacity: 1, offset: 0.7, easing: shrink },
            { transform: apart, opacity: 0 },
          ],
          { duration: 1000 },
        ],
      ),
    );
    await advance(1016);
    expect(host.querySelectorAll('.reaction-shard')).toHaveLength(0);
    host.remove();
  });

  it('swells the star, then bursts it with a flash into twelve fragments flying every way', async () => {
    const spies = animated();
    const host = iconHost();
    const gold = 'var(--color-player-star)';

    unreact(host, 'starred');

    expect(spies.svg.mock.calls).toEqual([
      [
        [
          { transform: 'scale(1)', color: gold, fill: gold, opacity: 1, easing: blink },
          {
            transform: 'scale(1.2) rotate(-6deg)',
            color: gold,
            fill: gold,
            opacity: 1,
            offset: 0.15,
          },
          {
            transform: 'scale(1.25) rotate(6deg)',
            color: gold,
            fill: gold,
            opacity: 1,
            offset: 0.25,
          },
          { transform: 'scale(0.4)', color: gold, fill: gold, opacity: 0, offset: 0.3 },
          { transform: 'scale(0.6)', opacity: 0, offset: 0.85, easing: rise },
          { transform: 'scale(1)', opacity: 1 },
        ],
        { duration: 1000 },
      ],
    ]);
    expect(spies.html.mock.contexts[0]).toBe(host.querySelector('.reaction-nova'));
    expect(spies.html.mock.calls[0]).toEqual([
      [
        { transform: 'scale(0)', opacity: 0 },
        { transform: 'scale(0.6)', opacity: 1, offset: 0.08 },
        { transform: 'scale(2.6)', opacity: 0 },
      ],
      { duration: 400, delay: 250, fill: 'backwards' },
    ]);
    const fragments = [...host.querySelectorAll('.reaction-particle')];
    expect(fragments).toHaveLength(12);
    for (const fragment of fragments) {
      expect(fragment).toHaveAttribute('data-particle', 'starred');
      expect(fragment.querySelector('svg path[d]')).toHaveAttribute('fill', 'url(#shade-copy)');
    }
    const falling = { duration: 950, delay: 250, easing: burst, fill: 'backwards' };
    expect(spies.html.mock.calls.slice(1).map(([, options]) => options)).toEqual(
      fragments.map(() => falling),
    );
    expect(spies.html.mock.calls.slice(1, 4).map(([frames]) => frames)).toEqual([
      [
        { transform: `${at('0', '0', '0')} rotate(0deg)`, opacity: 0 },
        { transform: `${at('0', '0', '1.1')} rotate(0deg)`, opacity: 1, offset: 0.01 },
        { transform: `${at('17.6', '0', '0.9')} rotate(140deg)`, opacity: 1, offset: 0.45 },
        { transform: `${at('22', '0', '0')} rotate(260deg)`, opacity: 0 },
      ],
      [
        { transform: `${at('0', '0', '0')} rotate(0deg)`, opacity: 0 },
        { transform: `${at('0', '0', '1.1')} rotate(0deg)`, opacity: 1, offset: 0.01 },
        { transform: `${at('18.4', '15.2', '0.9')} rotate(140deg)`, opacity: 1, offset: 0.45 },
        { transform: `${at('23', '19', '0')} rotate(260deg)`, opacity: 0 },
      ],
      [
        { transform: `${at('0', '0', '0')} rotate(0deg)`, opacity: 0 },
        { transform: `${at('0', '0', '1.1')} rotate(0deg)`, opacity: 1, offset: 0.01 },
        { transform: `${at('15.2', '26.4', '0.9')} rotate(140deg)`, opacity: 1, offset: 0.45 },
        { transform: `${at('19', '33', '0')} rotate(260deg)`, opacity: 0 },
      ],
    ]);
    await advance(250 + 400 + 16);
    expect(host.querySelector('.reaction-nova')).toBeNull();
    expect(host.querySelectorAll('.reaction-particle')).toHaveLength(12);
    await advance(950 - 400);
    expect(host.querySelectorAll('.reaction-particle')).toHaveLength(0);
    host.remove();
  });
});

function viewer() {
  const card = document.createElement('div');
  card.dataset.viewer = '';
  const picture = document.createElement('div');
  picture.dataset.hides = '';
  const eye = document.createElement('span');
  card.append(picture, eye);
  document.body.append(card);
  vi.spyOn(picture, 'getBoundingClientRect').mockReturnValue(
    DOMRect.fromRect({ x: 10, y: 20, width: 120, height: 240 }),
  );
  vi.spyOn(eye, 'getBoundingClientRect').mockReturnValue(
    DOMRect.fromRect({ x: 80, y: 220, width: 20, height: 20 }),
  );
  return { card, picture, eye };
}

const pointsOf = (shape: unknown) =>
  String(shape)
    .replace(/^polygon\(|\)$/g, '')
    .split(', ')
    .map((point) => point.split(' ').map(parseFloat) as [number, number]);

const near = (points: [number, number][]) =>
  points.map((point) => point.map((value): unknown => expect.closeTo(value, 0)));

function pick(points: [number, number][], ...indices: number[]) {
  return indices.map((index) => points[index]);
}

function shapesOf(spies: ReturnType<typeof animated>) {
  const [frames] = spies.html.mock.calls[0] as [Keyframe[]];
  return frames.map((frame) => pointsOf(frame.clipPath));
}

function sized<E extends Element>(element: E, size: Record<string, number>) {
  for (const [name, value] of Object.entries(size)) Object.defineProperty(element, name, { value });
  return element;
}

const image = (naturalWidth: number, naturalHeight: number) =>
  sized(document.createElement('img'), { naturalWidth, naturalHeight });

function clip(videoWidth: number, videoHeight: number, hidden = false) {
  const element = sized(document.createElement('video'), { videoWidth, videoHeight });
  element.hidden = hidden;
  return element;
}

const blurhash = (width: number, height: number) =>
  sized(document.createElement('canvas'), { width, height });

describe('funnel', () => {
  it('pulls the picture down a curved funnel into the eye', () => {
    const spies = animated();
    const { card, picture, eye } = viewer();

    funnel(eye, () => undefined);

    expect(spies.html.mock.contexts[0]).toBe(picture);
    const [frames, options] = spies.html.mock.calls[0] as [Keyframe[], KeyframeAnimationOptions];
    expect(options).toEqual({ duration: 500, fill: 'forwards' });
    expect(
      frames.map((frame) =>
        Object.fromEntries(Object.entries(frame).filter(([key]) => key !== 'clipPath')),
      ),
    ).toEqual([
      {
        transform: 'translateY(0px) scale(1, 1)',
        transformOrigin: '80.0px 210.0px',
        easing: 'cubic-bezier(0.2, 0.6, 0.4, 1)',
      },
      {
        transform: 'translateY(0.0px) scale(1, 0.920)',
        transformOrigin: '80.0px 210.0px',
        offset: 0.25,
        easing: 'cubic-bezier(0.5, 0, 0.9, 0.5)',
      },
      {
        transform: 'translateY(0.0px) scale(0.8, 0.550)',
        transformOrigin: '80.0px 210.0px',
        offset: 0.7,
      },
      {
        transform: 'translateY(0.0px) scale(0.2, 0.000)',
        transformOrigin: '80.0px 210.0px',
        offset: 0.875,
      },
      { transform: 'translateY(0.0px) scale(0.2, 0.000)', transformOrigin: '80.0px 210.0px' },
    ]);
    card.remove();
  });

  it('cuts the picture along the funnel, every corner of it rounded', () => {
    const spies = animated();
    const { card, eye } = viewer();

    funnel(eye, () => undefined);

    const [full, pinched, narrow, gone, end] = shapesOf(spies) as [
      [number, number][],
      [number, number][],
      [number, number][],
      [number, number][],
      [number, number][],
    ];
    for (const shape of [full, pinched, narrow, gone]) expect(shape).toHaveLength(50);
    expect(pick(full, 0, 3, 6, 12, 18, 21, 24, 25, 28, 31, 37, 43, 46, 49)).toEqual(
      near([
        [96, 0],
        [113, 7],
        [120, 24],
        [120, 120],
        [120, 216],
        [113, 233],
        [96, 240],
        [24, 240],
        [7, 233],
        [0, 216],
        [0, 120],
        [0, 24],
        [7, 7],
        [24, 0],
      ]),
    );
    expect(pick(pinched, 0, 6, 12, 18, 24, 25, 31, 37, 43, 49)).toEqual(
      near([
        [96, 0],
        [119.2, 24],
        [106, 110],
        [94.3, 196],
        [80, 210],
        [80, 210],
        [65.3, 196],
        [35.5, 110],
        [2.1, 24],
        [24, 0],
      ]),
    );
    expect(pick(narrow, 0, 6, 12, 18, 24, 25, 31, 37, 43, 49)).toEqual(
      near([
        [70, 120],
        [92.6, 144],
        [88.5, 174],
        [86, 204],
        [80, 210],
        [80, 210],
        [73.7, 204],
        [64.3, 174],
        [50.5, 144],
        [70, 120],
      ]),
    );
    expect(pick(gone, 0, 6, 24, 25, 43, 49)).toEqual(
      near([
        [80, 208],
        [81, 209],
        [80, 210],
        [80, 210],
        [79, 209],
        [80, 208],
      ]),
    );
    expect(end).toEqual(gone);
    card.remove();
  });

  it.each([
    ['a landscape picture', [image(400, 200)], [0, 90, 120, 60], 24],
    ['a square picture', [image(300, 300)], [0, 60, 120, 120], 24],
    ['a picture narrower than the screen', [image(100, 400)], [30, 0, 60, 240], 24],
    ['a picture left of the eye', [image(20, 240)], [50, 0, 20, 240], 10],
    ['a panorama flatter than two corners', [image(1200, 200)], [0, 110, 120, 20], 10],
    ['a video over its poster', [image(300, 300), clip(400, 200)], [0, 90, 120, 60], 24],
    ['a video with no size yet', [image(300, 300), clip(0, 0)], [0, 60, 120, 120], 24],
    [
      'a picture under a hidden video',
      [image(300, 300), clip(400, 200, true)],
      [0, 60, 120, 120],
      24,
    ],
    ['a stand-in while its picture loads', [image(400, 200), image(0, 0)], [0, 90, 120, 60], 24],
    ['a picture whose stand-in failed', [image(0, 0), image(400, 200)], [0, 90, 120, 60], 24],
    ['a blurhash', [blurhash(400, 200)], [0, 90, 120, 60], 24],
  ] as const)(
    'cuts %s, not the screen around it',
    (_, shown, [left, top, width, height], radius) => {
      const spies = animated();
      const { card, picture, eye } = viewer();
      picture.append(...shown);

      funnel(eye, () => undefined);

      const shapes = shapesOf(spies);
      const [xs, ys] = [0, 1].map((side) => shapes[0]?.map((point) => point[side])) as [
        number[],
        number[],
      ];
      expect([Math.min(...xs), Math.min(...ys), Math.max(...xs), Math.max(...ys)]).toEqual([
        left,
        top,
        left + width,
        top + height,
      ]);
      expect(shapes[0]?.[0]).toEqual([left + width - radius, top]);
      for (const [x, y] of shapes.flat()) {
        expect(x).toBeGreaterThanOrEqual(left);
        expect(x).toBeLessThanOrEqual(left + width);
        expect(y).toBeGreaterThanOrEqual(top);
        expect(y).toBeLessThanOrEqual(top + height);
      }
      card.remove();
    },
  );

  it.each([
    ['right', 110, 69],
    ['left', 0, 51],
  ])("ends the funnel at the picture's %s edge when the eye lies beyond it", (_, x, inward) => {
    const spies = animated();
    const { card, picture, eye } = viewer();
    picture.append(image(20, 240));
    vi.spyOn(eye, 'getBoundingClientRect').mockReturnValue(
      DOMRect.fromRect({ x, y: 220, width: 20, height: 20 }),
    );

    funnel(eye, () => undefined);

    const gone = shapesOf(spies)[3] as [number, number][];
    expect(pick(gone, 0, 24)).toEqual([
      [inward, 208],
      [inward, 210],
    ]);
    card.remove();
  });

  it('stretches a picture that ends above the eye down into it, its corners staying round', () => {
    const spies = animated();
    const { card, picture, eye } = viewer();
    picture.append(image(400, 200));

    funnel(eye, () => undefined);

    const [frames] = spies.html.mock.calls[0] as [Keyframe[]];
    expect(frames.map(({ transform }) => transform)).toEqual([
      'translateY(0px) scale(1, 1)',
      'translateY(60.0px) scale(1, 1.840)',
      'translateY(60.0px) scale(0.8, 1.100)',
      'translateY(60.0px) scale(0.2, 0.000)',
      'translateY(60.0px) scale(0.2, 0.000)',
    ]);
    for (const { transformOrigin } of frames) expect(transformOrigin).toBe('80.0px 150.0px');
    const [full, pinched] = shapesOf(spies) as [[number, number][], [number, number][]];
    expect([full[6]?.[1], full[18]?.[1]]).toEqual([114, 126]);
    expect(pinched[0]).toEqual([96, 90]);
    expect([6, 12, 18, 24].map((index) => pinched[index]?.[1])).toEqual([102, 122.5, 143, 150]);
    card.remove();
  });

  it("rounds a stretched panorama's corners by its height once stretched", () => {
    const spies = animated();
    const { card, picture, eye } = viewer();
    picture.append(image(1200, 200));

    funnel(eye, () => undefined);

    const pinched = shapesOf(spies)[1] as [number, number][];
    expect(pinched[0]).toEqual([96, 110]);
    expect(pinched[6]?.[1]).toBe(114.8);
    card.remove();
  });

  it('swells the eye to take the picture in and blinks it shut as it arrives', () => {
    const spies = animated();
    const { card, eye } = viewer();

    funnel(eye, () => undefined);

    expect(spies.html.mock.contexts[1]).toBe(eye);
    expect(spies.html.mock.calls[1]).toEqual([
      [
        { transform: 'scale(1, 1)' },
        { transform: 'scale(1.15, 1.15)', offset: 0.6 },
        { transform: 'scale(1.15, 1.15)', offset: 0.8 },
        { transform: 'scale(1.2, 0.1)', offset: 0.88 },
        { transform: 'scale(1, 1)' },
      ],
      { duration: 500, easing: blink },
    ]);
    card.remove();
  });

  it('hides once the eye finished, and lets the picture go only after that', async () => {
    const spies = animated();
    const { card, eye } = viewer();
    const done = vi.fn();

    funnel(eye, done);
    const pulled = spies.html.mock.results[0]?.value as Animation;
    const cancel = vi.spyOn(pulled, 'cancel');
    await advance(515);
    expect(done).not.toHaveBeenCalled();
    await advance(1);

    expect(done).toHaveBeenCalledOnce();
    expect(cancel).not.toHaveBeenCalled();
    await advance(1);
    expect(cancel).toHaveBeenCalledOnce();
    card.remove();
  });

  it('only blinks the eye where there is no picture to pull', async () => {
    const spies = animated();
    const eye = document.createElement('span');
    document.body.append(eye);
    const done = vi.fn();

    funnel(eye, done);
    await advance(516);

    expect(spies.html.mock.contexts).toEqual([eye]);
    expect(done).toHaveBeenCalledOnce();
    eye.remove();
  });
});

describe('createReactions', () => {
  it('hides nothing when the eye left the page while it played', async () => {
    const reactions = createReactions();
    const { card, eye } = viewer();
    reactions.attachEye(eye);
    const done = vi.fn();

    reactions.hide(() => done, true);
    card.remove();
    await advance(516);

    expect(done).not.toHaveBeenCalled();
  });

  it('takes every press when nothing plays', () => {
    const spies = animated();
    const reactions = createReactions();
    reactions.attachIcon.starred(iconHost());

    expect(reactions.toggled('starred', true, false)).toBe(true);
    expect(reactions.toggled('starred', false, false)).toBe(true);
    expect(reactions.toggled('liked', true, true)).toBe(true);
    expect(reactions.toggled('liked', false, true)).toBe(true);
    expect(spies.svg).not.toHaveBeenCalled();
    document.body.replaceChildren();
  });
});

describe('createSample', () => {
  it('starts with nothing on, and plays nothing once unsubscribed', async () => {
    const reactions = createReactions();
    const toggled = vi.spyOn(reactions, 'toggled');
    const sample = createSample(reactions, true);
    const listener = vi.fn();

    expect(sample.shown()).toEqual({});
    sample.subscribe(listener)();
    await advance(2000);

    expect(listener).not.toHaveBeenCalled();
    expect(toggled).not.toHaveBeenCalled();
  });
});
