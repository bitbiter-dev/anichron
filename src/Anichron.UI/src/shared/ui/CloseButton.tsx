import { X } from 'lucide-react';
import { Button } from 'react-aria-components';
import { useTranslation } from 'react-i18next';
import { focusOnMount } from '../focus';

export const roundButton =
  'flex size-11 items-center justify-center rounded-full outline-none focus-visible:focus-ring press';

export const glassButton = 'rounded-full text-fg glass-card';

interface CloseButtonProps {
  close: () => void;
  focusOnOpen?: boolean;
}

export function CloseButton({ close, focusOnOpen = false }: CloseButtonProps) {
  const { t } = useTranslation();
  return (
    <Button
      ref={focusOnOpen ? focusOnMount : undefined}
      aria-label={t('viewer.close')}
      onPress={close}
      className={roundButton}
    >
      <X aria-hidden className="size-6" />
    </Button>
  );
}
