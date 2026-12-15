import type { ParseKeys } from 'i18next';
import { useTranslation } from 'react-i18next';
import { Alert } from './Alert';

interface FormStatusProps {
  error?: ParseKeys | undefined;
  count?: number | undefined;
  retryIn: number;
}

export function FormStatus({ error, count, retryIn }: FormStatusProps) {
  const { t } = useTranslation();
  return (
    <>
      <Alert message={error} count={count} />
      {retryIn > 0 && (
        <p className="animate-rise text-small text-fg-muted">{t('retryIn', { count: retryIn })}</p>
      )}
    </>
  );
}
