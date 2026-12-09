import type { ParseKeys } from 'i18next';
import { useTranslation } from 'react-i18next';
import { Button } from '../../shared/ui/Button';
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
      <LinkFailure failure={link.failure} />
      <Workers sections={sections} />
      {gone ? (
        <Gone />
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

function Gone() {
  const { t } = useTranslation();
  return (
    <section className="flex flex-col gap-2">
      <h2 className="font-semibold">{t('notFound.title')}</h2>
      <p className="text-fg-muted">{t('notFound.body')}</p>
    </section>
  );
}

function LinkFailure({ failure }: { failure: ParseKeys | undefined }) {
  const { t } = useTranslation();
  return failure && <p className="text-small text-fg-muted">{t(failure)}</p>;
}
