import { useQuery, useQueryClient } from '@tanstack/react-query';
import { getRouteApi, Link, useRouter } from '@tanstack/react-router';
import { Button } from 'react-aria-components';
import { useTranslation } from 'react-i18next';
import type { WorkItem, WorkItemPage } from '../../api/work-items';
import { buttonStyles } from '../../shared/ui/Button';
import { pageQuery } from './cache';
import { Card } from '../../shared/ui/Card';
import { Failed } from '../../shared/ui/Failed';
import { Skeleton } from '../../shared/ui/Skeleton';
import { Cancel, Opened, Progress, StatusIcon, When } from './parts';
import { useCard } from './use-card';
import { cancellable, failureOf, pagesAround } from './view';

const list = getRouteApi('/signed-in/shell/admin/admin/work-items/');

export function WorkItemListPage() {
  const { page = 1 } = list.useSearch();
  return <ListPage key={page} page={page} />;
}

function ListPage({ page }: { page: number }) {
  const { api } = useRouter().options.context;
  const query = useQuery(pageQuery(api, useQueryClient(), page));
  const failure = failureOf(query);
  return (
    <div aria-busy={query.isPending} className="flex flex-col gap-4">
      {query.isPending && <ItemsSkeleton />}
      {query.data && <Items page={query.data} />}
      {failure && <Failed message={failure} onRetry={() => void query.refetch()} />}
    </div>
  );
}

function ItemsSkeleton() {
  return (
    <div aria-hidden className="flex flex-col gap-3">
      {[0, 1, 2].map((row) => (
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

function Items({ page }: { page: WorkItemPage }) {
  const { t } = useTranslation();
  if (page.items.length === 0) return <p className="text-fg-muted">{t('workItems.empty')}</p>;
  return (
    <>
      <ul aria-label={t('workItems.title')} className="flex flex-col gap-3">
        {page.items.map((item) => (
          <Row key={item.id} item={item} />
        ))}
      </ul>
      <Pages page={page} />
    </>
  );
}

function Row({ item }: { item: WorkItem }) {
  const { t } = useTranslation();
  const { card, open, toggle, close } = useCard();
  return (
    <Card as="li" ref={card} className="cursor-default gap-2">
      <div className="flex items-center justify-between gap-3">
        <h2 className="font-semibold">
          <Button
            aria-expanded={open}
            onPress={toggle}
            className="rounded text-left outline-none focus-visible:focus-ring"
          >
            {t(`workItems.kinds.${item.kind}`)}
          </Button>
        </h2>
        <StatusIcon item={item} />
      </div>
      <Progress item={item} />
      <div className="flex min-h-11 items-center justify-between gap-3">
        <When item={item} />
        {cancellable(item) && <Cancel item={item} />}
      </div>
      {open && <Opened item={item} close={close} />}
    </Card>
  );
}

function Pages({ page }: { page: WorkItemPage }) {
  const { t } = useTranslation();
  const { newer, older } = pagesAround(page);
  return (
    <nav aria-label={t('workItems.pages')} className="flex justify-between">
      {newer && (
        <Link to="/admin/work-items" search={{ page: newer }} className={buttonStyles()}>
          {t('workItems.newer')}
        </Link>
      )}
      {older && (
        <Link
          to="/admin/work-items"
          search={{ page: older }}
          className={buttonStyles({ class: 'ml-auto' })}
        >
          {t('workItems.older')}
        </Link>
      )}
    </nav>
  );
}
