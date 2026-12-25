import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { Band } from '../../shared/ui/Band';
import { Warning } from './Warning';

export function WorkersBand({
  total,
  warning,
  children,
}: {
  total: number | undefined;
  warning: string | undefined;
  children: ReactNode;
}) {
  const { t } = useTranslation();
  return (
    <Band
      title={t('workItems.workers.title')}
      end={total !== undefined && t('admin.workers', { count: total })}
    >
      {warning && <Warning className="px-4 py-3">{warning}</Warning>}
      {children}
    </Band>
  );
}
