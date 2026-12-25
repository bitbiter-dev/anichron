import type { ReactNode } from 'react';
import { photoTint } from '../blurhash';
import { thumbnailOf } from '../pop';
import type { Interaction } from './pinned';
import { pressVariant, tv } from './tv';

export const dayCircle = 'relative flex size-16 shrink-0 items-center justify-center rounded-full';

const pictureStyles = tv({
  base: 'absolute inset-0 press-inner overflow-hidden rounded-full bg-surface-raised photo-circle',
  variants: pressVariant,
});

interface DayCircleProps {
  picture: ReactNode;
  blurhash?: string | null;
  unseen: boolean;
  state?: Interaction;
  away?: boolean;
  landing?: boolean;
  children?: ReactNode;
}

export function DayCircle({
  picture,
  blurhash,
  unseen,
  state,
  away = false,
  landing = false,
  children,
}: DayCircleProps) {
  return (
    <span className={dayCircle} style={photoTint(blurhash)}>
      <span data-thumbnail {...thumbnailOf(away, landing)} className={pictureStyles(state)}>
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
