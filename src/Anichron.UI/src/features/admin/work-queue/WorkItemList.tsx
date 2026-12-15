import type { ReactNode } from 'react';
import { Button } from 'react-aria-components';
import { useTranslation } from 'react-i18next';
import type { WorkItem } from '../../../api/work-items';
import { Band } from '../../../shared/ui/Band';
import { Failed, MoreFailed } from '../../../shared/ui/Failed';
import { Sentinel } from '../../../shared/ui/Sentinel';
import { Skeleton } from '../../../shared/ui/Skeleton';
import { Folded } from '../../../shared/ui/Folded';
import type { WorkItemGroup } from '../../../api/work-items';
import { Cancel, Opened, Progress, StatusIcon, Summary, When } from './parts';
import { useCard } from './use-card';
import { type WorkItemListScreen, useList } from './use-list';
import type { Sections } from './use-sections';
import { cancellable, kindOf, sectionLabels } from './view';

interface SectionProps {
  group: WorkItemGroup;
  sections: Sections;
  action?: ReactNode;
}

export function WorkItemSection({ group, sections, action }: SectionProps) {
  const { t } = useTranslation();
  const screen = useList(group, sections.shown);
  const labels = sectionLabels(group);
  return (
    <Band title={t(labels.title)} end={t('admin.count', { count: screen.size })}>
      <div aria-busy={screen.loading} className="contents">
        {screen.loading && <ItemsSkeleton rows={3} />}
        <Folded
          label={t(labels.title)}
          size={screen.size}
          empty={screen.empty}
          items={screen.items}
          keyOf={(item) => screen.rowOf(item).key}
          render={(item) => <Row item={item} rows={screen} />}
          action={action}
          after={<More screen={screen} />}
          {...sections.foldOf(group)}
        />
        {screen.failure && <Failed message={screen.failure} onRetry={screen.retry} />}
      </div>
    </Band>
  );
}

function More({ screen }: { screen: WorkItemListScreen }) {
  return (
    <>
      {screen.loadingMore && <ItemsSkeleton rows={1} />}
      <Sentinel key={screen.items.length} attach={screen.attach} />
      <MoreFailed paged={screen} message="workItems.failedMore" />
    </>
  );
}

function ItemsSkeleton({ rows }: { rows: number }) {
  return (
    <div aria-hidden className="flex flex-col">
      {Array.from({ length: rows }, (_, row) => (
        <div key={row} className="flex flex-col gap-2 px-4 py-3">
          <div className="flex h-6 items-center justify-between gap-3">
            <Skeleton className="h-4 w-28 rounded-full" />
            <Skeleton className="h-3 w-16 rounded-full" />
          </div>
          <Skeleton className="h-1.5 w-full rounded-full" />
          <div className="flex h-5 items-center">
            <Skeleton className="h-3 w-44 rounded-full" />
          </div>
        </div>
      ))}
    </div>
  );
}

interface RowProps {
  item: WorkItem;
  rows: WorkItemListScreen;
}

function Row({ item, rows }: RowProps) {
  const { t } = useTranslation();
  const { shown, focus } = rows.rowOf(item);
  const { card, open, toggle, close } = useCard(shown);
  return (
    <div ref={card} className="flex cursor-default flex-col gap-2 px-4 py-3">
      <div className="flex items-center justify-between gap-3">
        <h3 className="font-semibold">
          <Button
            aria-expanded={open}
            ref={focus}
            onPress={toggle}
            className="rounded text-left outline-none focus-visible:focus-ring"
          >
            {kindOf(t, item)}
          </Button>
        </h3>
        <StatusIcon item={item} />
      </div>
      <Progress item={item} />
      <Summary item={item} open={open} />
      <div className="flex min-h-11 items-center justify-between gap-3">
        <When item={item} />
        {cancellable(item) && <Cancel item={item} />}
      </div>
      {open && <Opened item={item} close={close} />}
    </div>
  );
}
