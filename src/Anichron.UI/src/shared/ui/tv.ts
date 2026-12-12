import { extendTailwindMerge } from 'tailwind-merge';
import { createTV } from 'tailwind-variants/lite';
import tokens from './tokens.css?raw';

function scale(namespace: string) {
  return Array.from(
    tokens.matchAll(new RegExp(`(?<=--${namespace}-)[a-z]+(?=:)`, 'g')),
    ([name]) => name,
  );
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

type FocusRing = 'focus-ring' | 'focus-ring-card-row' | 'focus-ring-field-row' | 'focus-ring-photo';

export const focusVariantOf = (ring: FocusRing) => ({
  isFocusVisible: { true: ring, false: 'outline-none' },
});

export const focusVariant = focusVariantOf('focus-ring');
