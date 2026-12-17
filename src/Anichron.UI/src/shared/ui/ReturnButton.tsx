import { Undo2 } from 'lucide-react';
import { Button } from 'react-aria-components';
import { glassButton, roundButton } from './CloseButton';
import { barIcon } from './Pill';
import { tv } from './tv';

export const slotButton = tv({
  extend: roundButton,
  base: 'size-(--pill-height) starting:scale-75 starting:opacity-0',
  variants: { on: { page: glassButton, player: 'text-on-player player-glass' } },
  defaultVariants: { on: 'page' },
});

interface ReturnButtonProps {
  label: string;
  onPress: () => void;
  onFocus?: () => void;
  on?: 'page' | 'player';
}

export function ReturnButton({ label, onPress, onFocus, on }: ReturnButtonProps) {
  return (
    <Button
      aria-label={label}
      onPress={onPress}
      onFocus={onFocus}
      className={(state) => slotButton({ ...state, on })}
    >
      <Undo2 aria-hidden className={barIcon} />
    </Button>
  );
}
