import { Undo2 } from 'lucide-react';
import { Button } from 'react-aria-components';
import { glassButton, roundButton } from './CloseButton';
import { barIcon } from './Pill';
import { tv } from './tv';

export const slotButton = tv({
  base: `${roundButton} ${glassButton} size-(--pill-height) starting:scale-75 starting:opacity-0`,
});

interface ReturnButtonProps {
  label: string;
  onPress: () => void;
  onFocus?: () => void;
}

export function ReturnButton({ label, onPress, onFocus }: ReturnButtonProps) {
  return (
    <Button aria-label={label} onPress={onPress} onFocus={onFocus} className={slotButton()}>
      <Undo2 aria-hidden className={barIcon} />
    </Button>
  );
}
