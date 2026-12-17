import { UserPlus } from 'lucide-react';
import { useTranslation } from 'react-i18next';
import { Backdrop } from '../../../shared/ui/Backdrop';
import { Band } from '../../../shared/ui/Band';
import { Failed } from '../../../shared/ui/Failed';
import { Folded, foldAction } from '../../../shared/ui/Folded';
import { RowChevron } from '../../../shared/ui/Row';
import { RouteLink } from '../../../shared/ui/RouteLink';
import { focusVariantOf, tv } from '../../../shared/ui/tv';
import { Skeleton } from '../../../shared/ui/Skeleton';
import { ShareBar } from '../ShareBar';
import { Marks } from '../user/UserBadge';
import type { HubPerson, HubScreen } from './use-hub';
import { useHub } from './use-hub';
import { WorkerStates } from './WorkerStates';
import { loadedMotion } from '../../../shared/ui/motion-classes';

export function AdminPage() {
  const { t } = useTranslation();
  const screen = useHub();
  return (
    <main
      aria-busy={screen.loading}
      className="flex min-h-[calc(100dvh-6rem)] flex-col gap-8 px-4 pt-[calc(env(safe-area-inset-top)+3.5rem)]"
    >
      <Backdrop />
      <h1 className="sr-only">{t('admin.title')}</h1>
      {screen.loading && <HubSkeleton />}
      <Library count={screen.library} />
      <Workers workers={screen.workers} />
      <People screen={screen} />
    </main>
  );
}

function Library({ count }: { count: number | undefined }) {
  const { t } = useTranslation();
  if (count === undefined) return null;
  return (
    <p className={`text-headline font-bold tracking-tight wrap-anywhere ${loadedMotion}`}>
      {t('admin.library', { count })}
    </p>
  );
}

const hubRow = tv({
  base: 'flex min-h-12 items-center gap-3 px-4 py-3',
  variants: focusVariantOf('focus-ring-row'),
});

function Workers({ workers }: { workers: HubScreen['workers'] }) {
  const { t } = useTranslation();
  return (
    <Band
      title={t('workItems.workers.title')}
      end={workers.total !== undefined && t('admin.workers', { count: workers.total })}
    >
      <RouteLink
        to="/admin/work-items"
        aria-label={workers.label}
        look={(state) => hubRow({ ...state, class: 'justify-between' })}
      >
        <WorkerStates workers={workers} />
        <RowChevron />
      </RouteLink>
    </Band>
  );
}

function People({ screen }: { screen: HubScreen }) {
  const { t } = useTranslation();
  if (screen.failure) return <Failed message={screen.failure} onRetry={screen.retry} />;
  if (screen.loading) return null;
  return (
    <Band
      title={t('admin.people.title')}
      end={t('admin.people.total', { count: screen.people.length })}
    >
      <Folded
        label={t('admin.people.title')}
        first={6}
        size={screen.people.length}
        items={screen.people}
        keyOf={(person) => person.id}
        render={(person) => <PersonRow person={person} />}
        empty={false}
        action={
          <RouteLink to="/admin/users/new" look={(state) => foldAction(state)}>
            <UserPlus aria-hidden className="size-5" />
            {t('admin.people.add')}
          </RouteLink>
        }
      />
    </Band>
  );
}

function PersonRow({ person }: { person: HubPerson }) {
  return (
    <RouteLink
      to="/admin/users/$id"
      params={{ id: person.id }}
      aria-label={person.label}
      look={(state) => hubRow(state)}
    >
      <span className="flex min-w-0 flex-1 flex-col gap-1.5">
        <span className="flex items-baseline justify-between gap-3">
          <span className="flex min-w-0 items-baseline gap-2 font-semibold">
            <span className="truncate">{person.username}</span>
            <Marks badges={person.badges} />
          </span>
          <PersonCount person={person} />
        </span>
        <ShareBar share={person.share} resting={person.resting} />
      </span>
      <RowChevron />
    </RouteLink>
  );
}

function PersonCount({ person }: { person: HubPerson }) {
  const { t } = useTranslation();
  if (person.notCrawled > 0)
    return (
      <span className="shrink-0 text-small text-danger">
        {t('admin.people.notCrawled', { count: person.notCrawled })}
      </span>
    );
  return (
    <span className="shrink-0 text-small text-fg-muted tabular-nums">
      {t('admin.count', { count: person.count })}
    </span>
  );
}

function HubSkeleton() {
  return (
    <div aria-hidden className="flex flex-col gap-8">
      <Skeleton className="h-9 w-56 rounded-full" />
      {[1, 3].map((rows) => (
        <div key={rows} className="-mx-4 flex flex-col py-1 glass-band">
          {Array.from({ length: rows }, (_, row) => (
            <div key={row} className="flex flex-col gap-2 px-4 py-3">
              <Skeleton className="h-4 w-28 rounded-full" />
              <Skeleton className="h-2 w-full rounded-full" />
            </div>
          ))}
        </div>
      ))}
    </div>
  );
}
