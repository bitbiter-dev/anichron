import type { ReactNode } from 'react';

export const seenPicture = 'group-data-seen:opacity-60 group-data-seen:grayscale';

export const dayCircle = 'relative flex size-16 items-center justify-center rounded-full';

interface DayCircleProps {
  picture: ReactNode;
  children?: ReactNode;
}

export function DayCircle({ picture, children }: DayCircleProps) {
  return (
    <span
      className={`${dayCircle} bg-linear-to-bl from-unseen-from via-unseen-via to-unseen-to group-data-seen:bg-none`}
    >
      <span className="absolute inset-[3px] rounded-full bg-surface" />
      <span
        data-thumbnail
        className="absolute inset-[5px] overflow-hidden rounded-full bg-surface-raised"
      >
        {picture}
      </span>
      {children}
    </span>
  );
}
