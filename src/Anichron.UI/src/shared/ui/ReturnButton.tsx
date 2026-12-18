import { Undo2 } from 'lucide-react';
import { Button } from 'react-aria-components';
import { glassButton, roundButton } from './CloseButton';
import { barIcon } from './Pill';
import { tv } from './tv';

const slotShape = `${roundButton} size-(--pill-height)`;
const onPlayer = 'text-on-player player-glass';

export const playerSlotButton = `${slotShape} ${onPlayer}`;

export const slotButton = tv({
  base: `${slotShape} starting:scale-75 starting:opacity-0`,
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
    <Button aria-label={label} onPress={onPress} onFocus={onFocus} className={slotButton({ on })}>
      <Undo2 aria-hidden className={barIcon} />
    </Button>
  );
}
