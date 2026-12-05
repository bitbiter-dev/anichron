const frameMilliseconds = 16;

type Frame = Record<string, string | number | null | undefined>;

function offsetsOf(frames: readonly Frame[]) {
  return frames.map((frame, index) =>
    typeof frame.offset === 'number' ? frame.offset : index / Math.max(frames.length - 1, 1),
  );
}

function apply(element: HTMLElement, frame: Frame) {
  for (const [property, value] of Object.entries(frame))
    if (property !== 'offset' && property !== 'easing')
      element.style.setProperty(
        property.replace(/[A-Z]/g, (letter) => `-${letter.toLowerCase()}`),
        String(value),
      );
}

function fakeAnimate(this: HTMLElement, keyframes: Keyframe[], options: KeyframeAnimationOptions) {
  const frames = keyframes as Frame[];
  const duration = Number(options.duration);
  const timers: ReturnType<typeof setTimeout>[] = [];
  const animation = { onfinish: null as (() => void) | null, cancel: () => undefined };
  animation.cancel = () => {
    for (const timer of timers) clearTimeout(timer);
  };
  this.style.setProperty('animation-timing-function', String(options.easing));
  offsetsOf(frames).forEach((offset, index) => {
    const show = () => {
      apply(this, frames[index] as Frame);
      if (offset === 1 && options.fill !== 'forwards') this.removeAttribute('style');
    };
    if (offset === 0) show();
    else timers.push(setTimeout(show, offset * duration));
  });
  timers.push(
    setTimeout(() => {
      animation.onfinish?.();
    }, duration + frameMilliseconds),
  );
  return animation as unknown as Animation;
}

export function installAnimations() {
  Object.defineProperty(HTMLElement.prototype, 'animate', {
    value: fakeAnimate,
    configurable: true,
    writable: true,
  });
}
