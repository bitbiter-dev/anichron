import { X } from 'lucide-react';
import { Button } from 'react-aria-components';
import { useTranslation } from 'react-i18next';
import { focusOnMount } from '../focus';
import { usePinned } from './pinned';
import { focusVariant, pressVariant, tv } from './tv';

export const roundButton = tv({
  base: 'flex size-11 press items-center justify-center rounded-full',
  variants: { ...focusVariant, ...pressVariant },
});

export const glassButton = 'rounded-full text-fg glass-float';

interface CloseButtonProps {
  close: () => void;
  focusOnOpen?: boolean;
}

export function CloseButton({ close, focusOnOpen = false }: CloseButtonProps) {
  const { t } = useTranslation();
  const pin = usePinned('close');
  return (
    <Button
      ref={focusOnOpen ? focusOnMount : undefined}
      aria-label={t('viewer.close')}
      onPress={close}
      className={(state) => roundButton(pin(state))}
    >
      <X aria-hidden className="size-6" />
    </Button>
  );
}
