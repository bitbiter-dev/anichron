import { useState, useSyncExternalStore } from 'react';
import type { Flag } from '../api/assets';
import { cardRadius, contained, placedOf, sizeOf } from './pop';
import { motionTiming } from './ui/motion-timing';

export type Reaction = Exclude<Flag, 'hidden'>;

export type Flourish = (start: () => () => void) => void;

interface Played {
  reaction: Reaction;
  colour: string;
}

const particleCount = 6;

function at(x: number, y: number, scale: number) {
  return `translate(${String(x)}px, ${String(y)}px) scale(${String(scale)})`;
}

function starPath(index: number): Keyframe[] {
  const angle = ((-90 + index * 60) * Math.PI) / 180;
  const x = Math.round(Math.cos(angle) * 24);
  const y = Math.round(Math.sin(angle) * 24);
  const spun = (turn: number) => ` rotate(${String(turn)}deg)`;
  return [
    { transform: at(0, 0, 0.3) + spun(0), opacity: 1 },
    { transform: at((x * 7) / 10, (y * 7) / 10, 1) + spun(120), opacity: 1, offset: 0.5 },
    { transform: at(x, y, 0) + spun(240), opacity: 1 },
  ];
}

function copyOf(drawn: SVGElement) {
  const copy = drawn.cloneNode(true) as SVGElement;
  const ids = [...copy.querySelectorAll('[id]')].map((element) => element.id);
  for (const element of copy.querySelectorAll('[id]')) element.id = `${element.id}-copy`;
  for (const element of copy.querySelectorAll('[fill], [clip-path]'))
    for (const name of ['fill', 'clip-path']) {
      const value = element.getAttribute(name);
      const id = ids.find((known) => value === `url(#${known})`);
      if (id) element.setAttribute(name, `url(#${id}-copy)`);
    }
  return copy;
}

function spin(icon: HTMLElement, { reaction }: Played): number {
  const motion = motionTiming();
  const drawn = icon.firstElementChild as SVGElement;
  drawn.animate(
    [
      { transform: 'rotate(-540deg) scale(0.2)', easing: motion.easing('ease-rise') },
      { transform: 'rotate(15deg) scale(1.3)', offset: 0.6, easing: motion.easing('ease-swing') },
      { transform: 'rotate(-8deg) scale(0.88)', offset: 0.8, easing: motion.easing('ease-swing') },
      { transform: 'rotate(0deg) scale(1)' },
    ],
    { duration: motion.milliseconds('duration-reaction-spin') },
  );
  const throwing = {
    duration: motion.milliseconds('duration-reaction-throw'),
    easing: motion.easing('ease-reaction-burst'),
  };
  for (let index = 0; index < particleCount; index++) {
    const particle = document.createElement('span');
    particle.className = 'reaction-particle';
    particle.dataset.particle = reaction;
    particle.append(copyOf(drawn));
    icon.append(particle);
    particle.animate(starPath(index), {
      ...throwing,
      delay: index * motion.milliseconds('delay-reaction-throw'),
      fill: 'backwards',
    }).onfinish = () => {
      particle.remove();
    };
  }
  return motion.milliseconds('duration-reaction-spin');
}

function beat(icon: HTMLElement, { colour }: Played): number {
  const motion = motionTiming();
  const drawn = icon.firstElementChild as SVGElement;
  const white = 'var(--color-on-player)';
  const timing = { duration: motion.milliseconds('duration-reaction-beat') };
  drawn.animate(
    [
      {
        transform: 'scale(1)',
        color: white,
        fill: 'transparent',
        easing: motion.easing('ease-shrink'),
      },
      { transform: 'scale(0.15)', color: white, fill: 'transparent', offset: 0.35 },
      {
        transform: 'scale(0.15)',
        color: colour,
        fill: colour,
        offset: 0.36,
        easing: motion.easing('ease-rise'),
      },
      {
        transform: 'scale(1.2)',
        color: colour,
        fill: colour,
        offset: 0.7,
        easing: motion.easing('ease-swing'),
      },
      { transform: 'scale(1)', color: colour, fill: colour },
    ],
    timing,
  );
  (drawn.querySelector('.reaction-shade') as SVGGElement).animate(
    [{ opacity: 0 }, { opacity: 0, offset: 0.35 }, { opacity: 1, offset: 0.36 }, { opacity: 1 }],
    timing,
  );
  return timing.duration;
}

function shatter(icon: HTMLElement, { colour }: Played): number {
  const motion = motionTiming();
  const drawn = icon.firstElementChild as SVGElement;
  const timing = { duration: motion.milliseconds('duration-reaction-break') };
  const whole = { color: colour, fill: colour, opacity: 1 };
  drawn.animate(
    [
      { ...whole, transform: 'rotate(0deg)', easing: motion.easing('ease-swing') },
      { ...whole, transform: 'rotate(-12deg)', offset: 0.1, easing: motion.easing('ease-swing') },
      { ...whole, transform: 'rotate(10deg)', offset: 0.2, easing: motion.easing('ease-swing') },
      { ...whole, transform: 'rotate(0deg)', offset: 0.3 },
      { transform: 'rotate(0deg)', opacity: 0, offset: 0.3 },
      { transform: 'rotate(0deg)', opacity: 0, offset: 0.88 },
      { transform: 'rotate(0deg)', opacity: 1 },
    ],
    timing,
  );
  (drawn.querySelector('.reaction-shade') as SVGGElement).animate(
    [{ opacity: 1 }, { opacity: 1, offset: 0.3 }, { opacity: 0, offset: 0.3 }, { opacity: 0 }],
    timing,
  );
  for (const [name, side] of [
    ['left', -1],
    ['right', 1],
  ] as const) {
    const shard = document.createElement('span');
    shard.className = 'reaction-shard';
    shard.dataset.shard = name;
    shard.append(copyOf(drawn));
    icon.append(shard);
    const apart = `translate(${String(side * 1.5)}px, 3px) rotate(${String(side * 10)}deg)`;
    shard.animate(
      [
        { transform: 'translate(0, 0) rotate(0deg)', opacity: 0 },
        { transform: 'translate(0, 0) rotate(0deg)', opacity: 0, offset: 0.3 },
        {
          transform: 'translate(0, 0) rotate(0deg)',
          opacity: 1,
          offset: 0.3,
          easing: motion.easing('ease-reaction-burst'),
        },
        { transform: apart, opacity: 1, offset: 0.55 },
        { transform: apart, opacity: 1, offset: 0.7, easing: motion.easing('ease-shrink') },
        { transform: apart, opacity: 0 },
      ],
      timing,
    ).onfinish = () => {
      shard.remove();
    };
  }
  return timing.duration;
}

const fragmentCount = 12;

function fragmentPath(index: number): Keyframe[] {
  const angle = ((index * 360) / fragmentCount + (index % 2) * 10) * (Math.PI / 180);
  const reach = 22 + (index % 3) * 8;
  const x = Math.round(Math.cos(angle) * reach);
  const y = Math.round(Math.sin(angle) * reach);
  return [
    { transform: at(0, 0, 0) + ' rotate(0deg)', opacity: 0 },
    { transform: at(0, 0, 1.1) + ' rotate(0deg)', opacity: 1, offset: 0.01 },
    {
      transform: at((x * 8) / 10, (y * 8) / 10, 0.9) + ' rotate(140deg)',
      opacity: 1,
      offset: 0.45,
    },
    { transform: at(x, y, 0) + ' rotate(260deg)', opacity: 0 },
  ];
}

function flash(icon: HTMLElement, delay: number, duration: number) {
  const glow = document.createElement('span');
  glow.className = 'reaction-nova';
  icon.append(glow);
  glow.animate(
    [
      { transform: 'scale(0)', opacity: 0 },
      { transform: 'scale(0.6)', opacity: 1, offset: 0.08 },
      { transform: 'scale(2.6)', opacity: 0 },
    ],
    { duration, delay, fill: 'backwards' },
  ).onfinish = () => {
    glow.remove();
  };
}

function explode(icon: HTMLElement, { reaction, colour }: Played): number {
  const motion = motionTiming();
  const drawn = icon.firstElementChild as SVGElement;
  const duration = motion.milliseconds('duration-reaction-explode');
  drawn.animate(
    [
      {
        transform: 'scale(1)',
        color: colour,
        fill: colour,
        opacity: 1,
        easing: motion.easing('ease-swing'),
      },
      {
        transform: 'scale(1.2) rotate(-6deg)',
        color: colour,
        fill: colour,
        opacity: 1,
        offset: 0.15,
      },
      {
        transform: 'scale(1.25) rotate(6deg)',
        color: colour,
        fill: colour,
        opacity: 1,
        offset: 0.25,
      },
      { transform: 'scale(0.4)', color: colour, fill: colour, opacity: 0, offset: 0.3 },
      { transform: 'scale(0.6)', opacity: 0, offset: 0.85, easing: motion.easing('ease-rise') },
      { transform: 'scale(1)', opacity: 1 },
    ],
    { duration },
  );
  const falling = {
    duration: (duration * 95) / 100,
    delay: (duration * 25) / 100,
    easing: motion.easing('ease-reaction-burst'),
    fill: 'backwards' as const,
  };
  flash(icon, falling.delay, (duration * 4) / 10);
  for (let index = 0; index < fragmentCount; index++) {
    const fragment = document.createElement('span');
    fragment.className = 'reaction-particle';
    fragment.dataset.particle = reaction;
    fragment.append(copyOf(drawn));
    icon.append(fragment);
    fragment.animate(fragmentPath(index), falling).onfinish = () => {
      fragment.remove();
    };
  }
  return falling.delay + falling.duration;
}

interface Look {
  colour: string;
  selected: string;
  on: (icon: HTMLElement, played: Played) => number;
  off: (icon: HTMLElement, played: Played) => number;
}

function looks(): Record<Reaction, Look> {
  return {
    starred: {
      colour: 'var(--color-player-star)',
      selected: 'text-player-star',
      on: spin,
      off: explode,
    },
    liked: {
      colour: 'var(--color-player-like)',
      selected: 'text-player-like',
      on: beat,
      off: shatter,
    },
  };
}

export function reactionsOf() {
  return Object.keys(looks()) as Reaction[];
}

export function selectedColour(reaction: Reaction) {
  return looks()[reaction].selected;
}

function play(icon: HTMLElement, reaction: Reaction, part: 'on' | 'off') {
  const look = looks()[reaction];
  icon.style.setProperty('--reaction-colour', look.colour);
  return look[part](icon, { reaction, colour: look.colour });
}

export function sparkle(icon: HTMLElement, reaction: Reaction) {
  return play(icon, reaction, 'on');
}

export function unreact(icon: HTMLElement, reaction: Reaction) {
  return play(icon, reaction, 'off');
}

interface Funnel {
  top: number;
  topX: number;
  topHalf: number;
  bottom: number;
  bottomX: number;
  bottomHalf: number;
  stretch: number;
}

const funnelSteps = 12;
const cornerSteps = 6;

function point(x: number, y: number) {
  return `${x.toFixed(1)}px ${y.toFixed(1)}px`;
}

function cornerOf(radius: number) {
  return Array.from({ length: cornerSteps + 1 }, (_, step) => {
    const angle = (step / cornerSteps) * (Math.PI / 2);
    return { along: radius * (1 - Math.cos(angle)), inset: radius * (1 - Math.sin(angle)) };
  });
}

function rowsOf({ top, topHalf, bottom, bottomHalf, stretch }: Funnel) {
  const radiusOf = (half: number) => Math.min(cardRadius, half, ((bottom - top) * stretch) / 2);
  const upperRadius = radiusOf(topHalf);
  const lowerRadius = radiusOf(bottomHalf);
  const upper = cornerOf(upperRadius).map(({ along, inset }) => ({
    y: top + along / stretch,
    inset,
  }));
  const lower = cornerOf(lowerRadius).map(({ along, inset }) => ({
    y: bottom - along / stretch,
    inset,
  }));
  const from = top + upperRadius / stretch;
  const to = bottom - lowerRadius / stretch;
  const sides = Array.from({ length: funnelSteps - 1 }, (_, step) => ({
    y: from + ((to - from) * (step + 1)) / funnelSteps,
    inset: 0,
  }));
  return [...upper, ...sides, ...lower.toReversed()];
}

function funnelShape(funnel: Funnel) {
  const right: string[] = [];
  const left: string[] = [];
  for (const { y, inset } of rowsOf(funnel)) {
    const along = (y - funnel.top) / (funnel.bottom - funnel.top);
    const bend = (1 - Math.cos(Math.PI * along)) / 2;
    const x = funnel.topX + (funnel.bottomX - funnel.topX) * bend;
    const half = funnel.topHalf + (funnel.bottomHalf - funnel.topHalf) * bend - inset;
    right.push(point(x + half, y));
    left.unshift(point(x - half, y));
  }
  return `polygon(${[...right, ...left].join(', ')})`;
}

function pictureSizeOf(hides: HTMLElement) {
  const video = hides.querySelector<HTMLVideoElement>('video:not([hidden])');
  const images = [...hides.querySelectorAll('img')];
  const blurhash = hides.querySelector('canvas');
  return [
    sizeOf(video?.videoWidth, video?.videoHeight),
    ...images.map(({ naturalWidth, naturalHeight }) => sizeOf(naturalWidth, naturalHeight)),
    sizeOf(blurhash?.width, blurhash?.height),
  ].find((size) => size !== null);
}

function pull(picture: HTMLElement, eye: HTMLElement, duration: number) {
  const motion = motionTiming();
  const box = picture.getBoundingClientRect();
  const target = eye.getBoundingClientRect();
  const x = target.left + target.width / 2 - box.left;
  const y = target.top + target.height / 2 - box.top;
  const { width, height } = contained(placedOf(picture), pictureSizeOf(picture) ?? box).picture;
  const middle = box.width / 2;
  const top = (box.height - height) / 2;
  const bottom = Math.min(y, top + height);
  const stretch = (y - top) / (bottom - top);
  const tail = (widest: number) => {
    const bottomHalf = Math.min(widest, width / 2);
    const furthest = width / 2 - bottomHalf;
    const bottomX = Math.min(Math.max(x, middle - furthest), middle + furthest);
    return { bottom, bottomX, bottomHalf, stretch };
  };
  const full = {
    top,
    topX: middle,
    topHalf: width / 2,
    bottom: top + height,
    bottomX: middle,
    bottomHalf: width / 2,
    stretch: 1,
  };
  const thin = tail(6);
  const end = tail(1);
  const gone = funnelShape({ ...end, top: bottom - 2, topX: end.bottomX, topHalf: 1 });
  const origin = point(x, bottom);
  const pulled = (across: number, down: number) =>
    `translateY(${(y - bottom).toFixed(1)}px) scale(${String(across)}, ${(down * stretch).toFixed(3)})`;
  return picture.animate(
    [
      {
        clipPath: funnelShape(full),
        transform: 'translateY(0px) scale(1, 1)',
        transformOrigin: origin,
        easing: motion.easing('ease-funnel-pinch'),
      },
      {
        clipPath: funnelShape({ ...full, ...tail(14) }),
        transform: pulled(1, 0.92),
        transformOrigin: origin,
        offset: 0.25,
        easing: motion.easing('ease-funnel-pull'),
      },
      {
        clipPath: funnelShape({
          ...thin,
          top: box.height / 2,
          topX: (middle + thin.bottomX) / 2,
          topHalf: width / 5,
        }),
        transform: pulled(0.8, 0.55),
        transformOrigin: origin,
        offset: 0.7,
      },
      { clipPath: gone, transform: pulled(0.2, 0), transformOrigin: origin, offset: 0.875 },
      { clipPath: gone, transform: pulled(0.2, 0), transformOrigin: origin },
    ],
    { duration, fill: 'forwards' },
  );
}

export function funnel(eye: HTMLElement, done: () => void) {
  const motion = motionTiming();
  const duration = motion.milliseconds('duration-hide-funnel');
  const picture = eye.closest('[data-viewer]')?.querySelector<HTMLElement>('[data-hides]');
  const pulled = picture && pull(picture, eye, duration);
  eye.animate(
    [
      { transform: 'scale(1, 1)' },
      { transform: 'scale(1.15, 1.15)', offset: 0.6 },
      { transform: 'scale(1.15, 1.15)', offset: 0.8 },
      { transform: 'scale(1.2, 0.1)', offset: 0.88 },
      { transform: 'scale(1, 1)' },
    ],
    { duration, easing: motion.easing('ease-swing') },
  ).onfinish = () => {
    done();
    setTimeout(() => {
      pulled?.cancel();
    }, 0);
  };
}

export function createReactions() {
  const icons: Partial<Record<Reaction, HTMLElement | null>> = {};
  let eye: HTMLElement | null = null;
  let hiding = false;
  const playing = new Set<Reaction>();
  const attachIcon = Object.fromEntries(
    reactionsOf().map((reaction) => [
      reaction,
      (node: HTMLElement | null) => {
        icons[reaction] = node;
      },
    ]),
  ) as Record<Reaction, (node: HTMLElement | null) => void>;
  return {
    attachIcon,
    attachEye: (node: HTMLElement | null) => {
      eye = node;
    },
    toggled(reaction: Reaction, on: boolean, plays: boolean) {
      if (playing.has(reaction)) return false;
      const icon = icons[reaction];
      if (plays && icon) {
        playing.add(reaction);
        setTimeout(
          () => {
            playing.delete(reaction);
          },
          (on ? sparkle : unreact)(icon, reaction),
        );
      }
      return true;
    },
    hide(start: () => () => void, plays: boolean) {
      if (hiding) return;
      const done = start();
      const shown = eye;
      if (!plays || !shown) {
        done();
        return;
      }
      hiding = true;
      funnel(shown, () => {
        hiding = false;
        if (shown.isConnected) done();
      });
    },
  };
}

export function useReactions(plays: boolean) {
  const [reactions] = useState(createReactions);
  const hide: Flourish = (start) => {
    reactions.hide(start, plays);
  };
  return {
    plays,
    attachIcon: reactions.attachIcon,
    attachEye: reactions.attachEye,
    press: (reaction: Reaction, on: boolean, send: (on: boolean) => void) => {
      if (reactions.toggled(reaction, on, plays)) send(on);
    },
    hide,
  };
}

export function createSample(reactions: ReturnType<typeof createReactions>, plays: boolean) {
  let shown: Partial<Record<Reaction, true>> = {};
  return {
    shown: () => shown,
    subscribe: (listener: () => void) => {
      const step = motionTiming().milliseconds('duration-reaction-burst');
      const turnOn = (reaction: Reaction) => () => {
        shown = { ...shown, [reaction]: true };
        listener();
        reactions.toggled(reaction, true, plays);
      };
      const order = reactionsOf();
      const timers = [
        ...order.map((reaction, index) => setTimeout(turnOn(reaction), index * step)),
        setTimeout(() => {
          reactions.hide(() => () => undefined, plays);
        }, order.length * step),
      ];
      return () => {
        timers.forEach(clearTimeout);
      };
    },
  };
}

export function useReactionSample(plays: boolean) {
  const [{ reactions, sample }] = useState(() => {
    const reactions = createReactions();
    return { reactions, sample: createSample(reactions, plays) };
  });
  const shown = useSyncExternalStore(sample.subscribe, sample.shown);
  return { attachIcon: reactions.attachIcon, attachEye: reactions.attachEye, shown };
}
