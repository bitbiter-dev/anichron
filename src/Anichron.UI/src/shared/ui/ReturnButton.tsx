import { Undo2 } from 'lucide-react';
import { Button } from 'react-aria-components';
import { glassButton, roundButton } from './CloseButton';
import { barIcon } from './Pill';
import { tv } from './tv';

const onPlayer = 'text-on-player player-glass';

const slotShape = tv({ extend: roundButton, base: 'size-(--pill-height)' });

export const playerSlotButton = tv({ extend: slotShape, base: onPlayer });

export const slotButton = tv({
  extend: slotShape,
  base: 'starting:scale-75 starting:opacity-0',
  variants: { on: { page: glassButton, player: onPlayer } },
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
