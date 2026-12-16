import { ListPlus } from 'lucide-react';
import { Button } from 'react-aria-components';
import { useTranslation } from 'react-i18next';
import { Backdrop } from '../../../shared/ui/Backdrop';
import { foldActionStyles } from '../../../shared/ui/Folded';
import { InfoButton } from '../../../shared/ui/InfoButton';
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
    <main className="flex flex-col gap-8 p-4">
      <Backdrop />
      <div className="flex flex-col gap-1">
        <div className="flex min-h-11 items-center gap-3">
          <h1 className="text-title font-bold">{t('workItems.title')}</h1>
          <InfoButton label={t('library.about')}>{t('workItems.about')}</InfoButton>
        </div>
        <p role="status" className="text-small text-fg-muted empty:hidden">
          {reconnecting && t('workItems.reconnecting')}
        </p>
      </div>
      <InlineFailure failure={link.failure} />
      <Workers sections={sections} />
      {gone ? (
        <NotFoundNotice />
      ) : (
        <>
          <WorkItemSection
            group="Active"
            sections={sections}
            action={
              <Button onPress={queue.start} className={foldActionStyles}>
                <ListPlus aria-hidden className="size-5" />
                {t('workItems.queue.action')}
              </Button>
            }
          />
          <Schedules sections={sections} />
          <WorkItemSection group="Finished" sections={sections} />
        </>
      )}
      {queue.open && <QueueWork queue={queue} />}
    </main>
  );
}
