import { vi } from 'vitest';

export function reduceMotion() {
  vi.spyOn(window, 'matchMedia').mockImplementation(
    (media) =>
      ({
        matches: media === '(prefers-reduced-motion: reduce)',
        media,
        addEventListener: () => undefined,
        removeEventListener: () => undefined,
      }) as unknown as MediaQueryList,
  );
}

export const motions = [
  ['full motion', () => undefined],
  ['reduced motion', reduceMotion],
] as const;
