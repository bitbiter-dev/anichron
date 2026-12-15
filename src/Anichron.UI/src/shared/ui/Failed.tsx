import type { ParseKeys } from 'i18next';
import { useTranslation } from 'react-i18next';
import { Button } from './Button';
import { tv } from './tv';

interface FailedProps {
  message: ParseKeys;
  onRetry: () => void;
}

export function Failed({ message, onRetry }: FailedProps) {
  const { t } = useTranslation();
  return (
    <div className="flex flex-col items-start gap-3">
      <p>{t(message)}</p>
      <Button onPress={onRetry}>{t('failure.retry')}</Button>
    </div>
  );
}

interface MoreFailedProps {
  paged: { moreFailed: boolean; retryMore: () => void };
  message: ParseKeys;
  className?: string;
}

const moreFailedStyles = tv({ base: 'flex items-center justify-between gap-3' });

export function MoreFailed({ paged, message, className }: MoreFailedProps) {
  const { t } = useTranslation();
  if (!paged.moreFailed) return null;
  return (
    <div className={moreFailedStyles({ className })}>
      <p className="text-small text-fg-muted">{t(message)}</p>
      <Button onPress={paged.retryMore}>{t('failure.retry')}</Button>
    </div>
  );
}
