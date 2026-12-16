import type { CSSProperties, HTMLAttributes, ReactNode } from 'react';
import { tv } from './tv';

export const barIcon = 'size-6.25';

export const tabLook =
  'relative flex min-h-11 w-20 shrink-0 items-center justify-center rounded-full text-fg';

const pillStyles = tv({
  base: 'flex h-(--pill-height) w-fit rounded-full p-1 glass-card touch-pan-y',
});

const knobStyles =
  'absolute inset-y-0 left-0 rounded-full tab-knob transition-transform duration-(--duration-base) ease-out data-dragging:transition-none';

interface PillProps extends Omit<HTMLAttributes<HTMLDivElement>, 'className'> {
  knob: CSSProperties | undefined;
  dragging?: true;
  className?: string;
  children: ReactNode;
}

export function Pill({ knob, dragging, className, children, ...track }: PillProps) {
  return (
    <div className={pillStyles({ className })}>
      <div {...track} className="relative flex">
        {knob && (
          <span
            aria-hidden
            data-testid="tab-knob"
            data-dragging={dragging}
            className={knobStyles}
            style={knob}
          />
        )}
        {children}
      </div>
    </div>
  );
}
