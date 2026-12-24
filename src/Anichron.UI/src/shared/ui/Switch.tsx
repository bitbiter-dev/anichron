import { SwitchButton, SwitchField } from 'react-aria-components';
import { rowLayout } from './Row';
import { usePinned } from './pinned';
import { focusVariantOf, tv } from './tv';

const switchStyles = tv({
  base: `${rowLayout} cursor-default justify-between gap-3`,
  variants: {
    isDisabled: { true: 'opacity-50' },
    ...focusVariantOf('focus-ring-row'),
  },
});

export const trackStyles = tv({
  base: 'flex h-7 w-12 shrink-0 items-center rounded-full bg-border p-0.5 transition-colors',
  variants: {
    isSelected: { true: 'bg-accent' },
  },
});

export const thumbStyles = tv({
  base: 'size-6 rounded-full bg-surface-raised shadow-(--elevation-resting) transition-transform duration-(--duration-pop) ease-(--ease-pop)',
  variants: {
    isSelected: { true: 'translate-x-5' },
  },
});

interface SwitchProps {
  isSelected: boolean;
  isDisabled?: boolean;
  onChange: (isSelected: boolean) => void;
  children: string;
}

export function Switch({ children, ...props }: SwitchProps) {
  const pin = usePinned('switch');
  return (
    <SwitchField {...props}>
      <SwitchButton className={(state) => switchStyles(pin(state))}>
        {({ isSelected }) => (
          <>
            {children}
            <span aria-hidden className={trackStyles({ isSelected })}>
              <span className={thumbStyles({ isSelected })} />
            </span>
          </>
        )}
      </SwitchButton>
    </SwitchField>
  );
}
