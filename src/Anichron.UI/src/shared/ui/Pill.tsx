import { Children, type ComponentProps, type CSSProperties, type ReactNode } from 'react';
import { tv } from './tv';

export const barIcon = 'size-6.25';

export const tabLook =
  'relative flex min-h-11 w-(--tab-width) shrink-0 items-center justify-center rounded-full text-fg';

const pillStyles = tv({
  base: 'flex h-(--pill-height) w-(--pill-width) rounded-full p-(--pill-padding) glass-float touch-pan-y [--pill-width:calc(var(--tabs)*var(--tab-width)+2*var(--pill-padding))]',
});

const knobStyles =
  'absolute inset-y-0 left-0 rounded-full tab-knob transition-transform duration-(--duration-base) ease-(--ease-knob) data-dragging:transition-none';

interface PillProps extends Omit<ComponentProps<'div'>, 'className'> {
  knob: CSSProperties | undefined;
  dragging?: true;
  hidden?: boolean;
  className?: string;
  children: ReactNode;
}

export function Pill({ knob, dragging, hidden, className, children, ...gesture }: PillProps) {
  return (
    <div
      data-testid="tab-pill"
      data-hidden={hidden || undefined}
      className={pillStyles({ className })}
      style={{ '--tabs': Children.count(children) } as CSSProperties}
    >
      <div {...gesture} className="relative flex">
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
