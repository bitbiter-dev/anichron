import type { CSSProperties, ReactNode } from 'react';
import { tv } from './tv';

export const barIcon = 'size-6.25';

export const tabWidth = 'w-20 shrink-0';

const pillStyles = tv({
  base: 'flex h-(--pill-height) w-fit rounded-full p-1 glass-card',
});

const knobStyles =
  'absolute inset-y-0 left-0 rounded-full tab-knob transition-transform duration-(--duration-base) ease-out';

interface PillProps {
  knob: CSSProperties | undefined;
  className?: string;
  children: ReactNode;
}

export function Pill({ knob, className, children }: PillProps) {
  return (
    <div className={pillStyles({ className })}>
      <div className="relative flex">
        {knob && <span aria-hidden data-testid="tab-knob" className={knobStyles} style={knob} />}
        {children}
      </div>
    </div>
  );
}
