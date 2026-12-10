export type Direction = 'forward' | 'back';

export function shoveEasing() {
  return 'linear(0, 0.0031, 0.0126, 0.0283, 0.0504, 0.0787, 0.1133, 0.1506, 0.187, 0.2225, 0.2571, 0.2909, 0.3237, 0.3557, 0.3868, 0.417, 0.4464, 0.4749, 0.5026, 0.5294, 0.5554, 0.5805, 0.6048, 0.6283, 0.651, 0.6729, 0.694, 0.7143, 0.7339, 0.7526, 0.7706, 0.7878, 0.8042, 0.8199, 0.8349, 0.8492, 0.8627, 0.8755, 0.8876, 0.899, 0.9097, 0.9198, 0.9291, 0.9379, 0.946, 0.9534, 0.9602, 0.9665, 0.9721, 0.9772, 0.9817, 0.9856, 0.989, 0.9919, 0.9943, 0.9963, 0.9978, 0.9989, 0.9995, 0.9999, 1)';
}

const pushMilliseconds = 300;

export function pushOf(direction: Direction) {
  const from = direction === 'forward' ? '100%' : '-100%';
  return {
    frames: [
      { transform: `translateX(${from})` },
      // Stryker disable next-line ObjectLiteral,StringLiteral
      { transform: 'translateX(0)' },
    ],
    options: { duration: pushMilliseconds, easing: shoveEasing() },
  };
}

export function createPush(done: () => void) {
  return (leaving: HTMLDivElement) => {
    const { frames, options } = pushOf(leaving.dataset.direction as Direction);
    const animation = (leaving.parentElement as HTMLElement).animate(frames, options);
    animation.onfinish = done;
    return () => {
      animation.cancel();
    };
  };
}
