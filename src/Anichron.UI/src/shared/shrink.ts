import { motionTiming } from './ui/motion-timing';

export function shrinkFrames() {
  return [
    { opacity: 1, scale: 1 },
    { opacity: 0, scale: motionTiming().number('scale-shrunk') },
  ] as const;
}
