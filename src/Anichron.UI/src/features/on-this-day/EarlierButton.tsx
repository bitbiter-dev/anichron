import { ChevronRight } from 'lucide-react';
import { Button } from 'react-aria-components';
import { glassButton } from '../../shared/ui/CloseButton';
import { dayCircle } from '../../shared/ui/DayCircle';
import { Ring } from '../../shared/ui/Ring';
import { focusVariant, tv } from '../../shared/ui/tv';

export const dayItem = tv({
  base: 'group flex min-w-18 flex-col items-center gap-1 rounded-card text-center text-small whitespace-nowrap',
  variants: { ...focusVariant, isDisabled: { true: 'text-fg-muted' } },
});

export function DayRing() {
  return <Ring className="-inset-1 hidden group-aria-busy:block group-data-pending:block" />;
}

interface EarlierButtonProps {
  label: string;
  disabled: boolean;
  loading: boolean;
  onPress: () => void;
}

export function EarlierButton({ label, disabled, loading, onPress }: EarlierButtonProps) {
  return (
    <Button
      onPress={onPress}
      isDisabled={disabled}
      isPending={loading}
      className={(state) => dayItem(state)}
    >
      <span className={`${dayCircle} ${glassButton}`}>
        <ChevronRight aria-hidden className="size-6" />
        <DayRing />
      </span>
      <span aria-live="polite">{label}</span>
    </Button>
  );
}
