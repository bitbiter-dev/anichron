import { Check } from 'lucide-react';
import { tv } from './tv';

const mark = tv({
  base: 'relative flex size-6 shrink-0 rounded-full border-2 border-fg-muted',
  variants: {
    overImage: { true: 'border-on-player bg-scrim/30' },
  },
});

const tick = tv({
  base: 'absolute -inset-0.5 flex items-center justify-center rounded-full bg-accent transition-[opacity,scale]',
  variants: {
    selected: {
      true: 'duration-(--duration-pop) ease-(--ease-pop)',
      false: 'scale-60 opacity-0 duration-(--duration-shrink) ease-(--ease-shrink)',
    },
    afterShrink: { true: '' },
  },
  compoundVariants: [{ selected: true, afterShrink: true, class: 'delay-(--duration-shrink)' }],
});

interface TickMarkProps {
  selected: boolean;
  overImage?: boolean;
  afterShrink?: boolean;
  className?: string;
}

export function TickMark({ selected, overImage, afterShrink, className }: TickMarkProps) {
  return (
    <span aria-hidden className={mark({ overImage, className })}>
      <span className={tick({ selected, afterShrink })}>
        <Check className="size-4 text-on-accent" />
      </span>
    </span>
  );
}
