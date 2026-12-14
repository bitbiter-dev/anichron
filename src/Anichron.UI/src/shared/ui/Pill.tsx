import type { CSSProperties, ReactNode } from 'react';
import { tv } from './tv';

const pillStyles = tv({
  base: 'flex h-(--pill-height) pill-width rounded-full p-1 glass-card',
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
      <div className="relative flex flex-1">
        {knob && <span aria-hidden data-testid="tab-knob" className={knobStyles} style={knob} />}
        {children}
      </div>
    </div>
  );
}
