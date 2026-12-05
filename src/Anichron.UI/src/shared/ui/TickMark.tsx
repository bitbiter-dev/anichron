import { Check } from 'lucide-react';
import { tv } from './tv';

const mark = tv({
  base: 'flex size-6 shrink-0 items-center justify-center rounded-full border-2',
  variants: {
    selected: {
      true: 'border-accent bg-accent',
      false: 'border-fg-muted',
    },
  },
});

export function TickMark({ selected, className }: { selected: boolean; className?: string }) {
  return (
    <span aria-hidden className={mark({ selected, className })}>
      {selected && <Check className="size-4 text-on-accent" />}
    </span>
  );
}
