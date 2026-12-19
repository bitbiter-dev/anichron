import type { ReactNode } from 'react';
import { thumbnailOf } from '../pop';
import { pressVariant, tv } from './tv';

export const dayCircle = 'relative flex size-16 shrink-0 items-center justify-center rounded-full';

const pictureStyles = tv({
  base: 'absolute inset-0 press-inner overflow-hidden rounded-full bg-surface-raised',
  variants: pressVariant,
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
