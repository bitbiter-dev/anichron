import { SwitchButton, SwitchField } from 'react-aria-components';
import { thumbStyles } from './Switch';
import { usePinned } from './pinned';
import { focusVariantOf, tv } from './tv';

const twoSidedStyles = tv({
  slots: {
    base: 'grid min-h-12 w-full cursor-default grid-cols-[1fr_auto_1fr] items-center gap-4 px-4',
    off: 'text-right text-fg-muted transition-colors',
    on: 'text-left text-fg-muted transition-colors',
    track: 'flex h-7 w-12 shrink-0 items-center rounded-full bg-border p-0.5 transition-colors',
  },
  variants: {
    isSelected: {
      true: { on: 'font-semibold text-fg' },
      false: { off: 'font-semibold text-fg' },
    },
    tone: { access: {}, role: {} },
    isDisabled: { true: 'opacity-50' },
    ...focusVariantOf('focus-ring-row'),
  },
  compoundVariants: [
    { tone: 'access', isSelected: false, class: { off: 'text-success', track: 'bg-success' } },
    { tone: 'access', isSelected: true, class: { on: 'text-danger', track: 'bg-danger' } },
    { tone: 'role', isSelected: true, class: { track: 'bg-fg-muted' } },
  ],
});

interface TwoSidedSwitchProps {
  off: string;
  on: string;
  tone: 'access' | 'role';
  isSelected: boolean;
  isDisabled?: boolean;
  onChange: (isSelected: boolean) => void;
}

export function TwoSidedSwitch({ off, on, tone, ...props }: TwoSidedSwitchProps) {
  const pin = usePinned('switch');
  return (
    <SwitchField aria-label={on} {...props}>
      <SwitchButton className={(states) => twoSidedStyles({ ...pin(states), tone }).base()}>
        {({ isSelected }) => {
          const styles = twoSidedStyles({ isSelected, tone });
          return (
            <>
              <span aria-hidden className={styles.off()}>
                {off}
              </span>
              <span aria-hidden className={styles.track()}>
                <span className={thumbStyles({ isSelected })} />
              </span>
              <span aria-hidden className={styles.on()}>
                {on}
              </span>
            </>
          );
        }}
      </SwitchButton>
    </SwitchField>
  );
}
