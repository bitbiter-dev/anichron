import { describe, expect, it, vi } from 'vitest';
import { advance } from '../test/time';
import { createReactions, createSample, sparkle, strike, unreact } from './reactions';

const svg = 'http://www.w3.org/2000/svg';
const burstEasing = 'cubic-bezier(0.16, 1, 0.3, 1)';

function iconHost() {
  const host = document.createElement('span');
  const drawn = document.createElementNS(svg, 'svg');
  const path = document.createElementNS(svg, 'path');
  path.setAttribute('d', 'M1 1h2');
  drawn.append(path);
  host.append(drawn);
  document.body.append(host);
  return host;
}

function eyeHost() {
  const host = document.createElement('span');
  host.innerHTML = `<svg data-rest></svg><svg data-drawn><g data-eye></g><path data-strike></path><path data-strike></path></svg>`;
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
  it('bumps the icon and sends six copies of it out', () => {
    const spies = animated();
    const host = iconHost();

    sparkle(host, 'starred');

    expect(spies.svg.mock.calls[0]).toEqual([
      [
        { transform: 'scale(1)' },
        { transform: 'scale(1.3)', offset: 0.4 },
        { transform: 'scale(1)' },
      ],
      { duration: 400, easing: burstEasing },
    ]);
    const particles = [...host.querySelectorAll('.reaction-particle')];
    expect(particles).toHaveLength(6);
    for (const particle of particles) {
      expect(particle).toHaveAttribute('data-particle', 'starred');
      expect(particle.querySelector('svg > path')).toHaveAttribute('d', 'M1 1h2');
    }
    host.remove();
  });

  it('flies the stars out around the icon', () => {
    const spies = animated();
    const host = iconHost();

    sparkle(host, 'starred');

    expect(spies.html.mock.calls.slice(0, 2)).toEqual([
      [
        [
          { transform: at('0', '0', '0.4'), opacity: 1 },
          { transform: at('0', '-17.6', '1'), opacity: 1, offset: 0.6 },
          { transform: at('0', '-22', '0.6'), opacity: 0 },
        ],
        { duration: 550, easing: burstEasing },
      ],
      [
        [
          { transform: at('0', '0', '0.4'), opacity: 1 },
          { transform: at('15.2', '-8.8', '1'), opacity: 1, offset: 0.6 },
          { transform: at('19', '-11', '0.6'), opacity: 0 },
        ],
        { duration: 550, easing: burstEasing },
      ],
    ]);
    host.remove();
  });

  it('beats the heart: the outline shrinks to a dot, grows back red past its size, then settles', () => {
    const spies = animated();
    const host = iconHost();
    const shade = document.createElementNS(svg, 'g');
    shade.classList.add('reaction-shade');
    host.firstElementChild?.append(shade);
    const white = 'var(--color-on-player)';
    const red = 'var(--color-player-like)';

    sparkle(host, 'liked');

    expect(spies.svg.mock.calls).toEqual([
      [
        [
          {
            transform: 'scale(1)',
            color: white,
            fill: 'transparent',
            easing: 'cubic-bezier(0.4, 0, 1, 1)',
          },
          { transform: 'scale(0.15)', color: white, fill: 'transparent', offset: 0.35 },
          {
            transform: 'scale(0.15)',
            color: red,
            fill: red,
            offset: 0.36,
            easing: 'cubic-bezier(0, 0, 0.2, 1)',
          },
          {
            transform: 'scale(1.2)',
            color: red,
            fill: red,
            offset: 0.7,
            easing: 'cubic-bezier(0.42, 0, 0.58, 1)',
          },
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
    expect(spies.svg.mock.contexts).toEqual([host.firstElementChild, shade]);
    expect(host.querySelectorAll('.reaction-particle')).toHaveLength(0);
    host.remove();
  });
});

describe('unreact', () => {
  it('breaks the heart in two halves that tilt apart and fall away', async () => {
    const spies = animated();
    const host = iconHost();
    const timing = { duration: 450, easing: 'cubic-bezier(0.4, 0, 1, 1)' };

    unreact(host, 'liked');

    expect(spies.svg.mock.calls).toEqual([
      [[{ opacity: 0 }, { opacity: 0, offset: 0.6 }, { opacity: 1 }], timing],
    ]);
    expect(spies.svg.mock.contexts).toEqual([host.firstElementChild]);
    const shards = [...host.querySelectorAll('.reaction-shard')];
    expect(shards.map((shard) => shard.getAttribute('data-shard'))).toEqual(['left', 'right']);
    for (const shard of shards)
      expect(shard.querySelector('svg > path')).toHaveAttribute('d', 'M1 1h2');
    expect(spies.html.mock.calls).toEqual([
      [
        [
          { transform: 'translate(0, 0) rotate(0deg)', opacity: 1 },
          { transform: 'translate(-4px, 6px) rotate(-24deg)', opacity: 0 },
        ],
        timing,
      ],
      [
        [
          { transform: 'translate(0, 0) rotate(0deg)', opacity: 1 },
          { transform: 'translate(4px, 6px) rotate(24deg)', opacity: 0 },
        ],
        timing,
      ],
    ]);
    await advance(466);
    expect(host.querySelectorAll('.reaction-shard')).toHaveLength(0);
    host.remove();
  });

  it('only fades a star', () => {
    const spies = animated();
    const host = iconHost();

    unreact(host, 'starred');

    expect(spies.svg).not.toHaveBeenCalled();
    expect(spies.html).not.toHaveBeenCalled();
    host.remove();
  });
});

describe('strike', () => {
  it('swaps to the drawn eye, blinks it, then draws both strokes of the strike', async () => {
    const spies = animated();
    const host = eyeHost();
    const done = vi.fn();

    strike(host, done);

    expect(spies.svg.mock.calls).toEqual([
      [[{ opacity: 0 }, { opacity: 0 }], { duration: 500 }],
      [[{ opacity: 1 }, { opacity: 1 }], { duration: 500 }],
      [
        [{ transform: 'scaleY(1)' }, { transform: 'scaleY(0.1)' }, { transform: 'scaleY(1)' }],
        { duration: 220, easing: 'cubic-bezier(0.42, 0, 0.58, 1)' },
      ],
      ...[0, 1].map(() => [
        [{ strokeDashoffset: 1 }, { strokeDashoffset: 0 }],
        { duration: 280, easing: 'cubic-bezier(0.4, 0, 0.2, 1)', delay: 220, fill: 'backwards' },
      ]),
    ]);
    expect(spies.svg.mock.contexts.slice(0, 3)).toEqual([
      host.querySelector('[data-rest]'),
      host.querySelector('[data-drawn]'),
      host.querySelector('[data-eye]'),
    ]);
    await advance(515);
    expect(done).not.toHaveBeenCalled();
    await advance(1);
    expect(done).toHaveBeenCalledOnce();
    host.remove();
  });
});

describe('createReactions', () => {
  it('hides nothing when the eye left the page while it played', async () => {
    const reactions = createReactions();
    const host = eyeHost();
    reactions.attachEye(host);
    const done = vi.fn();

    reactions.hide(() => done, true);
    host.remove();
    await advance(516);

    expect(done).not.toHaveBeenCalled();
  });

  it('plays again once a hide finished', async () => {
    const reactions = createReactions();
    const host = eyeHost();
    reactions.attachEye(host);
    const start = vi.fn(() => () => undefined);

    reactions.hide(start, true);
    reactions.hide(start, true);
    await advance(516);
    reactions.hide(start, true);

    expect(start).toHaveBeenCalledTimes(2);
    host.remove();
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
