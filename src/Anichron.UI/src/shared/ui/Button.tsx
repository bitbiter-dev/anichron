import type { Ref } from 'react';
import { Button as AriaButton, type ButtonProps as AriaButtonProps } from 'react-aria-components';
import { usePinned } from './pinned';
import { focusVariant, pressVariant, tv } from './tv';

export const buttonStyles = tv({
  base: 'inline-flex min-h-11 items-center justify-center rounded-full px-6 font-semibold press',
  variants: {
    variant: {
      primary: 'bg-accent text-on-accent lift-accent',
      secondary: 'text-accent',
      danger: 'text-danger',
    },
    isHovered: { true: '' },
    ...pressVariant,
    ...focusVariant,
    isDisabled: { true: 'opacity-50' },
  },
  compoundVariants: [
    { variant: 'primary', isHovered: true, class: 'bg-accent-hover' },
    { variant: 'primary', isPressed: true, class: 'bg-accent-pressed' },
  ],
  defaultVariants: { variant: 'primary' },
});

interface ButtonProps extends Omit<AriaButtonProps, 'className'> {
  variant?: 'primary' | 'secondary' | 'danger';
  className?: string;
  ref?: Ref<HTMLButtonElement>;
}

export function Button({ variant, className, ...props }: ButtonProps) {
  const pin = usePinned('button');
  return (
    <AriaButton
      {...props}
      className={(state) => buttonStyles({ ...pin(state), variant, class: className })}
    />
  );
}
