import { motionTiming } from './motion-timing';

export type Direction = 'forward' | 'back';

export function pushOf(direction: Direction) {
  const forward = direction === 'forward';
  const timing = motionTiming();
  return {
    rail: [{ transform: `translateX(${forward ? '100%' : '-100%'})`, offset: 0 }],
    stays: [{ transform: `translateX(${forward ? '-100cqw' : '100cqw'})`, offset: 0 }],
    options: {
      duration: timing.milliseconds('duration-shove'),
      easing: timing.easing('ease-shove'),
    },
  };
}

export function fadeOut(leaving: HTMLDivElement) {
  const bar = leaving.querySelector('[data-floating]') as HTMLElement;
  bar.animate([{ opacity: 1 }, { opacity: 0 }], {
    duration: motionTiming().milliseconds('duration-fast'),
    fill: 'forwards',
  });
  return () => undefined;
}

export function createPush(done: () => void) {
  return (leaving: HTMLDivElement) => {
    const { rail, stays, options } = pushOf(leaving.dataset.direction as Direction);
    const moving = leaving.parentElement as HTMLElement;
    const bar = moving.querySelector('[data-floating]') as HTMLElement;
    const fade = motionTiming().milliseconds('duration-fast');
    const animations = [
      moving.animate(rail, options),
      bar.animate(stays, options),
      bar.animate([{ opacity: 0, offset: 0 }], {
        duration: fade,
        delay: fade,
        fill: 'backwards',
      }),
    ];
    (animations[0] as Animation).onfinish = done;
    return () => {
      for (const animation of animations) animation.cancel();
    };
  };
}
