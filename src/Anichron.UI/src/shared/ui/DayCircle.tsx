import { ChevronRight } from 'lucide-react';
import type { ReactNode } from 'react';
import { Button } from 'react-aria-components';
import { thumbnailOf } from '../pop';
import { glassButton } from './CloseButton';
import { Ring } from './Ring';
import { focusVariant, pressVariant, tv } from './tv';

export const dayCircle = 'relative flex size-16 shrink-0 items-center justify-center rounded-full';

const pictureStyles = tv({
  base: 'absolute inset-0 press-inner overflow-hidden rounded-full bg-surface-raised',
  variants: pressVariant,
});

export const dayItem = tv({
  base: 'group flex min-w-18 flex-col items-center gap-1 rounded-card text-center text-small whitespace-nowrap',
  variants: { ...focusVariant, isDisabled: { true: 'text-fg-muted' } },
});

interface DayCircleProps {
  picture: ReactNode;
  unseen: boolean;
  pressed?: boolean;
  away?: boolean;
  landing?: boolean;
  children?: ReactNode;
}

export function DayCircle({
  picture,
  unseen,
  pressed,
  away = false,
  landing = false,
  children,
}: DayCircleProps) {
  return (
    <span className={dayCircle}>
      <span
        data-thumbnail
        {...thumbnailOf(away, landing)}
        className={pictureStyles({ isPressed: pressed })}
      >
        {picture}
      </span>
      {unseen && (
        <span
          aria-hidden
          data-testid="unseen-badge"
          className="absolute top-px right-px size-3 rounded-full badge"
        />
      )}
      {children}
    </span>
  );
}

export function DayRing() {
  return <Ring className="-inset-1 hidden group-aria-busy:block group-data-pending:block" />;
}

interface EarlierButtonProps {
  label: string;
  disabled: boolean;
  loading: boolean;
  onPress: () => void;
}

export function EarlierButton({ label, disabled, loading, onPress }: EarlierButtonProps) {
  return (
    <Button
      onPress={onPress}
      isDisabled={disabled}
      isPending={loading}
      className={(state) => dayItem(state)}
    >
      <span className={`${dayCircle} ${glassButton}`}>
        <ChevronRight aria-hidden className="size-6" />
        <DayRing />
      </span>
      <span aria-live="polite">{label}</span>
    </Button>
  );
}
