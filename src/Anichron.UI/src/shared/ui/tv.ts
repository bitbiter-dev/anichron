import { extendTailwindMerge } from 'tailwind-merge';
import { createTV } from 'tailwind-variants/lite';
import tokens from './tokens.css?raw';

function scale(namespace: string) {
  // Stryker disable next-line ArrayDeclaration
  return tokens.match(new RegExp(`(?<=--${namespace}-)[a-z]+(?=:)`, 'g')) ?? [];
}

export const tv = createTV({
  twMerge: extendTailwindMerge({
    extend: {
      theme: {
        text: scale('text'),
        radius: scale('radius'),
      },
    },
  }),
});

type FocusRing = 'focus-ring' | 'focus-ring-row' | 'focus-ring-inset' | 'focus-ring-photo';

export const focusVariantOf = (ring: FocusRing, also?: string) => ({
  isFocusVisible: { true: [ring, also], false: 'outline-none' },
});

export const focusVariant = focusVariantOf('focus-ring');

export const pressVariant = {
  isPressed: {
    true: 'duration-(--duration-press-in) motion-safe:scale-(--scale-pressed)',
    false: 'duration-(--duration-press-out)',
  },
};
