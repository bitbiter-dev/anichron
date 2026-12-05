import { Button } from 'react-aria-components';
import { useTranslation } from 'react-i18next';
import type { WorkItem } from '../../api/work-items';
import { Button as TextButton } from '../../shared/ui/Button';
import { Card } from '../../shared/ui/Card';
import { Failed } from '../../shared/ui/Failed';
import { Sentinel } from '../../shared/ui/Sentinel';
import { Skeleton } from '../../shared/ui/Skeleton';
import { Cancel, Opened, Progress, StatusIcon, Summary, When } from './parts';
import { useCard } from './use-card';
import type { ShownItem } from './use-shown';
import { type ListScreen, useList } from './use-list';
import { cancellable, kindOf } from './view';

export function WorkItemList({ shown }: { shown: ShownItem | null }) {
  const screen = useList(shown);
  return (
    <div aria-busy={screen.loading} className="flex flex-col gap-4">
      {screen.loading && <ItemsSkeleton rows={3} />}
      <Items screen={screen} />
      {screen.loadingMore && <ItemsSkeleton rows={1} />}
      <Sentinel key={screen.items.length} attach={screen.attach} />
      <MoreFailed screen={screen} />
      {screen.failure && <Failed message={screen.failure} onRetry={screen.retry} />}
    </div>
  );
}

function ItemsSkeleton({ rows }: { rows: number }) {
  return (
    <div aria-hidden className="flex flex-col gap-3">
      {Array.from({ length: rows }, (_, row) => (
        <Card key={row} className="gap-2">
          <div className="flex h-6 items-center justify-between gap-3">
            <Skeleton className="h-4 w-28 rounded-full" />
            <Skeleton className="h-3 w-16 rounded-full" />
          </div>
          <Skeleton className="h-1.5 w-full rounded-full" />
          <div className="flex h-5 items-center">
            <Skeleton className="h-3 w-44 rounded-full" />
          </div>
        </Card>
      ))}
    </div>
  );
}

function Items({ screen }: { screen: ListScreen }) {
  const { t } = useTranslation();
  if (screen.empty) return <p className="text-fg-muted">{t('workItems.empty')}</p>;
  if (screen.items.length === 0) return null;
  return (
    <ul aria-label={t('workItems.title')} className="flex flex-col gap-3">
      {screen.items.map((item) => {
        const { key, ...row } = screen.rowOf(item);
        return <Row key={key} item={item} {...row} />;
      })}
    </ul>
  );
}

function MoreFailed({ screen }: { screen: ListScreen }) {
  const { t } = useTranslation();
  if (!screen.moreFailed) return null;
  return (
    <div className="flex items-center justify-between gap-3">
      <p className="text-small text-fg-muted">{t('workItems.failedMore')}</p>
      <TextButton onPress={screen.retryMore}>{t('failure.retry')}</TextButton>
    </div>
  );
}

interface RowProps {
  item: WorkItem;
  shown: boolean;
  focus?: (element: HTMLElement | null) => void;
}

function Row({ item, shown, focus }: RowProps) {
  const { t } = useTranslation();
  const { card, open, toggle, close } = useCard(shown);
  return (
    <Card as="li" ref={card} className="cursor-default gap-2">
      <div className="flex items-center justify-between gap-3">
        <h2 className="font-semibold">
          <Button
            aria-expanded={open}
            ref={focus}
            onPress={toggle}
            className="rounded text-left outline-none focus-visible:focus-ring"
          >
            {kindOf(t, item)}
          </Button>
        </h2>
        <StatusIcon item={item} />
      </div>
      <Progress item={item} />
      <Summary item={item} open={open} />
      <div className="flex min-h-11 items-center justify-between gap-3">
        <When item={item} />
        {cancellable(item) && <Cancel item={item} />}
      </div>
      {open && <Opened item={item} close={close} />}
    </Card>
  );
}
