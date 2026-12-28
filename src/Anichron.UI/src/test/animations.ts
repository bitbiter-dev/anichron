const frameMilliseconds = 16;

type Animated = HTMLElement | SVGElement;

type Frame = Record<string, string | number | null | undefined>;

function offsetsOf(frames: readonly Frame[]) {
  const last = frames.length - 1;
  return frames.map((frame, index) => {
    if (typeof frame.offset === 'number') return frame.offset;
    return last === 0 ? 1 : index / last;
  });
}

function cssName(property: string) {
  return property.replace(/[A-Z]/g, (letter) => `-${letter.toLowerCase()}`);
}

function propertiesOf(frames: readonly Frame[]) {
  const names = frames.flatMap((frame) =>
    Object.keys(frame).filter((property) => property !== 'offset' && property !== 'easing'),
  );
  return [...new Set(names)].map(cssName);
}

function apply(element: Animated, frame: Frame) {
  for (const [property, value] of Object.entries(frame))
    if (property !== 'offset' && property !== 'easing')
      element.style.setProperty(cssName(property), String(value));
}

function restore(element: Animated, before: ReadonlyMap<string, string>) {
  for (const [property, value] of before)
    if (value) element.style.setProperty(property, value);
    else element.style.removeProperty(property);
  if (!element.getAttribute('style')) element.removeAttribute('style');
}

function fakeAnimate(this: Animated, keyframes: Keyframe[], options: KeyframeAnimationOptions) {
  const frames = keyframes as Frame[];
  const delay = options.delay ?? 0;
  const duration = Number(options.duration);
  const fill = options.fill ?? 'none';
  const timers: ReturnType<typeof setTimeout>[] = [];
  const animation = { onfinish: null as (() => void) | null, cancel: () => undefined };
  const touched = options.easing
    ? [...propertiesOf(frames), 'animation-timing-function']
    : propertiesOf(frames);
  const before = new Map(
    touched.map((property) => [property, this.style.getPropertyValue(property)]),
  );
  let inEffect = true;
  const drop = () => {
    if (inEffect) restore(this, before);
    inEffect = false;
  };
  animation.cancel = () => {
    for (const timer of timers) clearTimeout(timer);
    drop();
  };
  if (options.easing) this.style.setProperty('animation-timing-function', options.easing);
  const backwards = fill === 'backwards' || fill === 'both';
  offsetsOf(frames).forEach((offset, index) => {
    const show = () => {
      apply(this, frames[index] as Frame);
    };
    const at = delay + offset * duration;
    if (at === 0 || (offset === 0 && backwards)) show();
    else timers.push(setTimeout(show, at));
  });
  timers.push(
    setTimeout(() => {
      if (fill !== 'forwards' && fill !== 'both') drop();
    }, delay + duration),
    setTimeout(
      () => {
        animation.onfinish?.();
      },
      delay + duration + frameMilliseconds,
    ),
  );
  return animation as unknown as Animation;
}

export function installAnimations() {
  for (const prototype of [HTMLElement.prototype, SVGElement.prototype])
    Object.defineProperty(prototype, 'animate', {
      value: fakeAnimate,
      configurable: true,
      writable: true,
    });
}
