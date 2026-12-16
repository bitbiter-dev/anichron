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

function heartPath(index: number): Keyframe[] {
  const x = (index - (particleCount - 1) / 2) * 6;
  const y = -26 - (index % 2) * 10;
  return [
    { transform: at(0, 0, 0.5), opacity: 1 },
    { transform: at((x * 7) / 10, (y * 6) / 10, 1.1), opacity: 1, offset: 0.5 },
    { transform: at(x, y, 1.5), opacity: 0 },
  ];
}

function pathOf(reaction: Reaction) {
  return reaction === 'starred' ? starPath : heartPath;
}

export function sparkle(icon: HTMLElement, reaction: Reaction) {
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
    particle.dataset.particle = reaction;
    particle.append(drawn.cloneNode(true));
    icon.append(particle);
    particle.animate(pathOf(reaction)(index), flight).onfinish = () => {
      particle.remove();
    };
  }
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
      if (plays && on && icon) sparkle(icon, reaction);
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
