import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { Band } from '../../shared/ui/Band';

export function WorkersBand({
  total,
  children,
}: {
  total: number | undefined;
  children: ReactNode;
}) {
  const { t } = useTranslation();
  return (
    <Band
      title={t('workItems.workers.title')}
      end={total !== undefined && t('admin.workers', { count: total })}
    >
      {children}
    </Band>
  );
}
