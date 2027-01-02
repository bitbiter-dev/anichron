import { ListPlus } from 'lucide-react';
import { useTranslation } from 'react-i18next';
import { Backdrop } from '../../../shared/ui/Backdrop';
import { FoldAction } from '../../../shared/ui/Folded';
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
    <main className="flex flex-col gap-8 p-4 pt-8">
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
              <FoldAction icon={ListPlus} onPress={queue.start}>
                {t('workItems.queue.action')}
              </FoldAction>
            }
          />
          <Schedules sections={sections} />
          <WorkItemSection group="Finished" sections={sections} />
        </>
      )}
      <QueueWork queue={queue} />
    </main>
  );
}
