import type { LucideIcon } from 'lucide-react';
import type { ReactNode } from 'react';
import { Button } from 'react-aria-components';
import { type SwipeRowOptions, useSwipeRow } from '../use-swipe-row';
import { usePinned } from './pinned';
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

const swipeActionStyles = tv({
  base: 'flex flex-1 flex-col items-center justify-center gap-1 text-small font-semibold text-surface',
  variants: {
    tone: { neutral: 'bg-fg-muted', danger: 'bg-danger' },
    isDisabled: { true: 'opacity-50' },
    ...focusVariantOf('focus-ring-row'),
  },
});

export function SwipeRow({ actions, busy, children, ...options }: SwipeRowProps) {
  const { attach, ...swipe } = useSwipeRow(options, actions.length);
  return (
    <div className="overflow-clip" {...swipe.focusWithin}>
      <div
        ref={attach}
        // eslint-disable-next-line jsx-a11y/aria-props
        aria-actions={swipe.ariaActions}
        data-dragging={swipe.dragging || undefined}
        style={{ transform: `translateX(${String(swipe.offset)}px)` }}
        className="flex touch-pan-y transition-transform duration-(--duration-base) data-dragging:transition-none"
        {...swipe.pointer}
      >
        <div className="w-full shrink-0">{children}</div>
        <div className="flex shrink-0" style={{ width: `${String(swipe.reveal)}px` }}>
          {actions.map((action, index) => (
            <SwipeActionButton
              key={action.label}
              action={action}
              id={swipe.actionIds[index]}
              busy={busy}
              onFocus={swipe.onActionFocus}
            />
          ))}
        </div>
      </div>
    </div>
  );
}

interface SwipeActionButtonProps {
  action: SwipeAction;
  id: string | undefined;
  busy: boolean | undefined;
  onFocus: () => void;
}

function SwipeActionButton({ action, id, busy, onFocus }: SwipeActionButtonProps) {
  const { label, icon: Icon, tone, onPress } = action;
  const pin = usePinned('swipe-action', label);
  return (
    <Button
      id={id}
      isDisabled={busy}
      onFocus={onFocus}
      onPress={onPress}
      className={(states) => swipeActionStyles({ ...pin(states), tone })}
    >
      <Icon aria-hidden className="size-5" />
      {label}
    </Button>
  );
}
