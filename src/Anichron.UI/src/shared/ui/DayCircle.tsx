import type { ReactNode } from 'react';
import { thumbnailOf } from '../pop';

export const dayCircle = 'relative flex size-16 shrink-0 items-center justify-center rounded-full';

interface DayCircleProps {
  picture: ReactNode;
  unseen: boolean;
  away?: boolean;
  landing?: boolean;
  children?: ReactNode;
}

export function DayCircle({
  picture,
  unseen,
  away = false,
  landing = false,
  children,
}: DayCircleProps) {
  return (
    <span className={dayCircle}>
      <span
        data-thumbnail
        {...thumbnailOf(away, landing)}
        className="absolute inset-0 press-inner overflow-hidden rounded-full bg-surface-raised"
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
