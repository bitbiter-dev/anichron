import { useState, useSyncExternalStore } from 'react';
import { motionTiming } from './ui/motion-timing';

export type Reaction = 'starred' | 'liked';

export type Flourish = (start: () => () => void) => void;

const particleCount = 6;

function timing(duration: string, easing: string) {
  const motion = motionTiming();
  return { duration: motion.milliseconds(duration), easing: motion.easing(easing) };
}

function at(x: number, y: number, scale: number) {
  return `translate(${String(x)}px, ${String(y)}px) scale(${String(scale)})`;
}

function starPath(index: number): Keyframe[] {
  const angle = ((index / particleCount) * 2 - 0.5) * Math.PI;
  const x = Math.round(Math.cos(angle) * 22);
  const y = Math.round(Math.sin(angle) * 22);
  return [
    { transform: at(0, 0, 0.4), opacity: 1 },
    { transform: at((x * 8) / 10, (y * 8) / 10, 1), opacity: 1, offset: 0.6 },
    { transform: at(x, y, 0.6), opacity: 0 },
  ];
}

function burst(icon: HTMLElement) {
  const drawn = icon.firstElementChild as SVGElement;
  drawn.animate(
    [
      { transform: 'scale(1)' },
      { transform: 'scale(1.3)', offset: 0.4 },
      { transform: 'scale(1)' },
    ],
    timing('duration-reaction', 'ease-reaction-burst'),
  );
  const flight = timing('duration-reaction-burst', 'ease-reaction-burst');
  for (let index = 0; index < particleCount; index++) {
    const particle = document.createElement('span');
    particle.className = 'reaction-particle';
    particle.dataset.particle = 'starred';
    particle.append(drawn.cloneNode(true));
    icon.append(particle);
    particle.animate(starPath(index), flight).onfinish = () => {
      particle.remove();
    };
  }
}

function beat(icon: HTMLElement) {
  const motion = motionTiming();
  const drawn = icon.firstElementChild as SVGElement;
  const white = 'var(--color-on-player)';
  const red = 'var(--color-player-like)';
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
        color: red,
        fill: red,
        offset: 0.36,
        easing: motion.easing('ease-rise'),
      },
      {
        transform: 'scale(1.2)',
        color: red,
        fill: red,
        offset: 0.7,
        easing: motion.easing('ease-blink'),
      },
      { transform: 'scale(1)', color: red, fill: red },
    ],
    timing,
  );
  (drawn.querySelector('.reaction-shade') as SVGGElement).animate(
    [{ opacity: 0 }, { opacity: 0, offset: 0.35 }, { opacity: 1, offset: 0.36 }, { opacity: 1 }],
    timing,
  );
}

export function sparkle(icon: HTMLElement, reaction: Reaction) {
  if (reaction === 'starred') burst(icon);
  else beat(icon);
}

function shatter(icon: HTMLElement) {
  const motion = motionTiming();
  const drawn = icon.firstElementChild as SVGElement;
  const timing = {
    duration: motion.milliseconds('duration-reaction-break'),
    easing: motion.easing('ease-shrink'),
  };
  drawn.animate([{ opacity: 0 }, { opacity: 0, offset: 0.6 }, { opacity: 1 }], timing);
  for (const side of [-1, 1]) {
    const shard = document.createElement('span');
    shard.className = 'reaction-shard';
    shard.dataset.shard = side < 0 ? 'left' : 'right';
    shard.append(drawn.cloneNode(true));
    icon.append(shard);
    const apart = `translate(${String(side * 4)}px, 6px) rotate(${String(side * 24)}deg)`;
    shard.animate(
      [
        { transform: 'translate(0, 0) rotate(0deg)', opacity: 1 },
        { transform: apart, opacity: 0 },
      ],
      timing,
    ).onfinish = () => {
      shard.remove();
    };
  }
}

export function unreact(icon: HTMLElement, reaction: Reaction) {
  if (reaction === 'liked') shatter(icon);
}

export function strike(eye: HTMLElement, done: () => void) {
  const blink = timing('duration-hide-blink', 'ease-blink');
  const shown = {
    duration: blink.duration + timing('duration-hide-strike', 'ease-strike').duration,
  };
  (eye.querySelector('[data-rest]') as SVGElement).animate([{ opacity: 0 }, { opacity: 0 }], shown);
  (eye.querySelector('[data-drawn]') as SVGElement).animate(
    [{ opacity: 1 }, { opacity: 1 }],
    shown,
  );
  (eye.querySelector('[data-eye]') as SVGGElement).animate(
    [{ transform: 'scaleY(1)' }, { transform: 'scaleY(0.1)' }, { transform: 'scaleY(1)' }],
    blink,
  );
  const draw: KeyframeAnimationOptions = {
    ...timing('duration-hide-strike', 'ease-strike'),
    delay: blink.duration,
    fill: 'backwards',
  };
  const drawn = [...eye.querySelectorAll<SVGPathElement>('[data-strike]')].map((path) =>
    path.animate([{ strokeDashoffset: 1 }, { strokeDashoffset: 0 }], draw),
  );
  (drawn[0] as Animation).onfinish = done;
}

export function createReactions() {
  const icons: Partial<Record<Reaction, HTMLElement | null>> = {};
  let eye: HTMLElement | null = null;
  let hiding = false;
  return {
    attachIcon: {
      starred: (node: HTMLElement | null) => {
        icons.starred = node;
      },
      liked: (node: HTMLElement | null) => {
        icons.liked = node;
      },
    },
    attachEye: (node: HTMLElement | null) => {
      eye = node;
    },
    toggled(reaction: Reaction, on: boolean, plays: boolean) {
      const icon = icons[reaction];
      if (plays && icon) (on ? sparkle : unreact)(icon, reaction);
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
      strike(shown, () => {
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
    toggled: (reaction: Reaction, on: boolean) => {
      reactions.toggled(reaction, on, plays);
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
      const timers = [
        setTimeout(turnOn('starred'), 0),
        setTimeout(turnOn('liked'), step),
        setTimeout(() => {
          reactions.hide(() => () => undefined, plays);
        }, step * 2),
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
