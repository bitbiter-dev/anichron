import { useTranslation } from 'react-i18next';
import { Button } from '../../../shared/ui/Button';
import { NotFoundNotice } from '../../../shared/ui/NotFoundNotice';
import { InlineFailure } from './parts';
import { QueueWork } from './QueueWork';
import { Schedules } from './Schedules';
import { useLink } from './use-link';
import { useQueue } from './use-queue';
import { useSections } from './use-sections';
import { useStream } from './use-stream';
import { Workers } from './Workers';
import { WorkItemSection } from './WorkItemList';

export function WorkItemsPage() {
  const { t } = useTranslation();
  const { reconnecting, gone } = useStream();
  const link = useLink();
  const sections = useSections(link.item);
  const queue = useQueue(sections.show);
  return (
    <main className="flex flex-col gap-6 p-4">
      <div className="flex items-center justify-between">
        <p role="status" className="text-small text-fg-muted empty:hidden">
          {reconnecting && t('workItems.reconnecting')}
        </p>
        <Button onPress={queue.start}>{t('workItems.queue.action')}</Button>
      </div>
      <InlineFailure failure={link.failure} />
      <Workers sections={sections} />
      {gone ? (
        <NotFoundNotice />
      ) : (
        <>
          <WorkItemSection group="Active" sections={sections} />
          <Schedules sections={sections} />
          <WorkItemSection group="Finished" sections={sections} />
        </>
      )}
      {queue.open && <QueueWork queue={queue} />}
    </main>
  );
}
