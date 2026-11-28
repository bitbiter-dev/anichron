import { useTranslation } from 'react-i18next';
import { useStream } from './use-stream';
import { WorkItemList } from './WorkItemList';

export function WorkItemsPage() {
  const { t } = useTranslation();
  const { reconnecting, gone } = useStream();
  return (
    <main className="flex flex-col gap-4 p-4">
      <p role="status" className="text-small text-fg-muted empty:hidden">
        {reconnecting && t('workItems.reconnecting')}
      </p>
      {gone ? <Gone /> : <WorkItemList />}
    </main>
  );
}

function Gone() {
  const { t } = useTranslation();
  return (
    <section className="flex flex-col gap-2">
      <h2 className="font-semibold">{t('notFound.title')}</h2>
      <p className="text-fg-muted">{t('notFound.body')}</p>
    </section>
  );
}
