import type { LucideIcon } from 'lucide-react';
import { Button } from 'react-aria-components';
import { focusVariant, pressVariant, tv } from './tv';

export const pillActionStyles = tv({
  base: 'flex min-h-13 w-full press items-center rounded-full px-5 font-semibold disabled:opacity-50',
  variants: {
    tone: { neutral: '', danger: 'text-danger' },
    on: { bubble: '', page: 'justify-center gap-2 px-3 whitespace-nowrap shadow-(--shadow-glass)' },
    ...focusVariant,
    ...pressVariant,
  },
  compoundVariants: [
    { tone: 'neutral', on: 'bubble', class: 'bg-fg/7' },
    { tone: 'danger', on: 'bubble', class: 'bg-danger/6' },
    { tone: 'neutral', on: 'page', class: 'bg-surface-raised' },
    { tone: 'danger', on: 'page', class: 'bg-danger-tint' },
  ],
  defaultVariants: { tone: 'neutral', on: 'page' },
});

interface PillActionProps {
  icon: LucideIcon;
  tone?: 'neutral' | 'danger';
  isDisabled?: boolean;
  onPress: () => void;
  children: string;
}

export function PillAction({ icon: Icon, tone, isDisabled, onPress, children }: PillActionProps) {
  return (
    <Button
      isDisabled={isDisabled}
      onPress={onPress}
      className={(state) => pillActionStyles({ ...state, tone })}
    >
      <Icon aria-hidden className="size-5 shrink-0" />
      {children}
    </Button>
  );
}
