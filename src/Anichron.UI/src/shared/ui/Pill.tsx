import type { ReactNode } from 'react';
import { knobPlace } from './knob-place';
import { tv } from './tv';

export const barIcon = 'size-6.25';

export const tabLook =
  'relative flex min-h-11 w-20 shrink-0 items-center justify-center rounded-full text-fg';

const pillStyles = tv({
  base: 'flex h-(--pill-height) w-fit rounded-full p-1 glass-card',
});

const knobStyles =
  'absolute inset-y-0 left-0 rounded-full tab-knob transition-transform duration-(--duration-base) ease-out';

interface PillProps {
  current: readonly ('page' | undefined)[];
  className?: string;
  children: ReactNode;
}

export function Pill({ current, className, children }: PillProps) {
  const knob = knobPlace(current);
  return (
    <div className={pillStyles({ className })}>
      <div className="relative flex">
        {knob && <span aria-hidden data-testid="tab-knob" className={knobStyles} style={knob} />}
        {children}
      </div>
    </div>
  );
}
