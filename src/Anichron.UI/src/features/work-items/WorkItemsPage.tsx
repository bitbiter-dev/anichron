import { useTranslation } from 'react-i18next';
import { Button } from '../../shared/ui/Button';
import { QueueWork } from './QueueWork';
import { useQueue } from './use-queue';
import { useShown } from './use-shown';
import { useStream } from './use-stream';
import { Workers } from './Workers';
import { WorkItemList } from './WorkItemList';

export function WorkItemsPage() {
  const { t } = useTranslation();
  const { reconnecting, gone } = useStream();
  const { shown, show } = useShown();
  const queue = useQueue(show);
  return (
    <main className="flex flex-col gap-4 p-4">
      <div className="flex items-center justify-between">
        <p role="status" className="text-small text-fg-muted empty:hidden">
          {reconnecting && t('workItems.reconnecting')}
        </p>
        <Button onPress={queue.start}>{t('workItems.queue.action')}</Button>
      </div>
      <Workers show={show} />
      {gone ? <Gone /> : <WorkItemList shown={shown} />}
      {queue.open && <QueueWork queue={queue} />}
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
