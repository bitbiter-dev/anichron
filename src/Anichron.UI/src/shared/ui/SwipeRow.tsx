import type { LucideIcon } from 'lucide-react';
import { type ReactNode, useId } from 'react';
import { Button } from 'react-aria-components';
import { type SwipeRowOptions, useSwipeRow } from '../use-swipe-row';
import { focusVariantOf, tv } from './tv';

export interface SwipeAction {
  label: string;
  icon: LucideIcon;
  tone: 'neutral' | 'danger';
  onPress: () => void;
}

interface SwipeRowProps extends SwipeRowOptions {
  actions: SwipeAction[];
  busy?: boolean;
  children: ReactNode;
}

export const swipeActionStyles = tv({
  base: 'flex flex-1 flex-col items-center justify-center gap-1 text-small font-semibold text-surface',
  variants: {
    tone: { neutral: 'bg-fg-muted', danger: 'bg-danger' },
    isDisabled: { true: 'opacity-50' },
    ...focusVariantOf('focus-ring-row'),
  },
});

export function SwipeRow({ actions, busy, children, ...options }: SwipeRowProps) {
  const swipe = useSwipeRow(options);
  const id = useId();
  const ids = actions.map((_, index) => `${id}-${String(index)}`);
  return (
    <div className="overflow-clip" {...swipe.focusWithin}>
      <div
        // eslint-disable-next-line jsx-a11y/aria-props
        aria-actions={ids.join(' ') || undefined}
        data-dragging={swipe.dragging || undefined}
        style={{ transform: `translateX(${String(swipe.offset)}px)` }}
        className="flex touch-pan-y transition-transform duration-(--duration-base) data-dragging:transition-none"
        {...swipe.pointer}
      >
        <div className="w-full shrink-0 select-none">{children}</div>
        <div className="flex shrink-0" style={{ width: `${String(swipe.reveal)}px` }}>
          {actions.map(({ label, icon: Icon, tone, onPress }, index) => (
            <Button
              key={label}
              id={ids[index]}
              isDisabled={busy}
              onFocus={swipe.onActionFocus}
              onPress={onPress}
              className={(states) => swipeActionStyles({ ...states, tone })}
            >
              <Icon aria-hidden className="size-5" />
              {label}
            </Button>
          ))}
        </div>
      </div>
    </div>
  );
}
