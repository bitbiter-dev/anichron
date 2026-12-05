import { Check } from 'lucide-react';
import { tv } from './tv';

const mark = tv({
  base: 'flex size-6 shrink-0 items-center justify-center rounded-full border-2',
  variants: {
    selected: {
      true: 'border-accent bg-accent',
      false: 'border-fg-muted',
    },
    overImage: { true: '' },
  },
  compoundVariants: [{ selected: false, overImage: true, class: 'border-on-player bg-scrim/30' }],
});

interface TickMarkProps {
  selected: boolean;
  overImage?: boolean;
  className?: string;
}

export function TickMark({ selected, overImage, className }: TickMarkProps) {
  return (
    <span aria-hidden className={mark({ selected, overImage, className })}>
      {selected && <Check className="size-4 text-on-accent" />}
    </span>
  );
}
