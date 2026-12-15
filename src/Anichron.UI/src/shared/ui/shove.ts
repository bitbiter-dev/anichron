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

function barIn(element: HTMLElement) {
  return element.querySelector<HTMLElement>('[data-floating]');
}

export function fadeOut(leaving: HTMLDivElement) {
  barIn(leaving)?.animate([{ opacity: 1 }, { opacity: 0 }], {
    duration: motionTiming().milliseconds('duration-fast'),
    fill: 'forwards',
  });
  return () => undefined;
}

function staysPut(bar: HTMLElement, stays: Keyframe[], options: KeyframeAnimationOptions) {
  const fade = motionTiming().milliseconds('duration-fast');
  return [
    bar.animate(stays, options),
    bar.animate([{ opacity: 0, offset: 0 }], {
      duration: fade,
      delay: fade,
      fill: 'backwards',
    }),
  ];
}

export function createPush(done: () => void) {
  return (leaving: HTMLDivElement) => {
    const { rail, stays, options } = pushOf(leaving.dataset.direction as Direction);
    const moving = leaving.parentElement as HTMLElement;
    const bar = barIn(moving);
    const slide = moving.animate(rail, options);
    slide.onfinish = done;
    const animations = [slide, ...(bar ? staysPut(bar, stays, options) : [])];
    return () => {
      for (const animation of animations) animation.cancel();
    };
  };
}
