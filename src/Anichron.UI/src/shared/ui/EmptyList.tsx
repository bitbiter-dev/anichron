import { useTranslation } from 'react-i18next';
import { loadedMotion } from './motion-classes';

export function EmptyList() {
  const { t } = useTranslation();
  return (
    <p
      className={`pointer-events-none fixed inset-0 flex items-center justify-center p-4 text-fg-muted ${loadedMotion}`}
    >
      {t('library.empty')}
    </p>
  );
}
