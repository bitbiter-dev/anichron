import { Link } from '@tanstack/react-router';
import { useTranslation } from 'react-i18next';
import type { WorkItem } from '../../api/work-items';
import { Button as TextButton } from '../../shared/ui/Button';
import { Card } from '../../shared/ui/Card';
import { Failed } from '../../shared/ui/Failed';
import { Skeleton } from '../../shared/ui/Skeleton';
import { Cancel, Progress } from './parts';
import { type ListScreen, useList } from './use-list';
import { at, cancellable, statusOf } from './view';

export function WorkItemListPage() {
  const screen = useList();
  return (
    <div aria-busy={screen.loading} className="flex flex-col gap-4">
      {screen.loading && <ItemsSkeleton rows={3} />}
      <Items screen={screen} />
      {screen.loadingMore && <ItemsSkeleton rows={1} />}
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
    <ul className="flex flex-col gap-3">
      {screen.items.map((item) => (
        <Row key={item.id} item={item} />
      ))}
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

function Row({ item }: { item: WorkItem }) {
  const { t } = useTranslation();
  return (
    <Card as="li" className="gap-2">
      <div className="flex items-baseline justify-between gap-3">
        <Link
          to="/admin/work-items/$id"
          params={{ id: item.id }}
          className="font-semibold text-accent outline-none focus-visible:focus-ring"
        >
          {t(`workItems.kinds.${item.kind}`)}
        </Link>
        <span className="text-small">{t(statusOf(item))}</span>
      </div>
      <Progress item={item} />
      <p className="text-small text-fg-muted">{t('workItems.requested', at(item.requestedAt))}</p>
      {cancellable(item) && <Cancel item={item} />}
    </Card>
  );
}
