import { useTranslation } from 'react-i18next';
import type { AdminUserDetail } from '../../../api/admin/users';
import { Backdrop } from '../../../shared/ui/Backdrop';
import { Failed } from '../../../shared/ui/Failed';
import { NotFoundNotice } from '../../../shared/ui/NotFoundNotice';
import { Skeleton } from '../../../shared/ui/Skeleton';
import { ShareBar } from '../ShareBar';
import { initialOf } from './owned';
import { Folders } from './Folders';
import { UserChanges } from './UserChanges';
import { type Holding, type UserDetailScreen, useUserDetail } from './use-user-detail';
import { loadedMotion } from '../../../shared/ui/motion-classes';

export function UserPage() {
  const screen = useUserDetail();
  return (
    <main aria-busy={screen.loading} className="flex flex-col gap-8 p-4 pt-8">
      <Backdrop />
      {screen.loading && <HeaderSkeleton />}
      <Body screen={screen} />
    </main>
  );
}

function Body({ screen }: { screen: UserDetailScreen }) {
  if (screen.unknown)
    return <NotFoundNotice body="notFound.user" back={{ to: '/admin', label: 'admin.back' }} />;
  return (
    <>
      {screen.user && <Loaded user={screen.user} screen={screen} />}
      {screen.failure && <Failed message={screen.failure} onRetry={screen.retry} />}
    </>
  );
}

function Loaded({ user, screen }: { user: AdminUserDetail; screen: UserDetailScreen }) {
  return (
    <>
      <Header user={user} holding={screen.holding} />
      <Folders owner={user.id} storage={screen.storage} />
      {!screen.own && <UserChanges user={user} />}
    </>
  );
}

function Header({ user, holding }: { user: AdminUserDetail; holding: Holding | undefined }) {
  return (
    <div className={`flex flex-col gap-4 ${loadedMotion}`}>
      <div className="flex items-center gap-4">
        <span
          aria-hidden
          className="flex size-16 shrink-0 items-center justify-center rounded-full bg-accent/15 text-title font-bold text-accent-on-backdrop"
        >
          {initialOf(user.username)}
        </span>
        <div className="flex min-w-0 flex-col">
          <h1 className="truncate text-title font-bold">{user.username}</h1>
          <span className="truncate text-fg-muted">{user.email}</span>
        </div>
      </div>
      {holding && <HoldingLine holding={holding} resting={user.isDisabled} />}
    </div>
  );
}

function HoldingLine({ holding, resting }: { holding: Holding; resting: boolean }) {
  const { t } = useTranslation();
  const { shareLine } = holding;
  return (
    <div className="flex flex-col gap-1.5">
      <p className="flex items-baseline justify-between gap-3">
        <span className="font-semibold tabular-nums">
          {t('storage.assetCount', { count: holding.count })}
        </span>
        {shareLine && (
          <span className="text-small text-fg-muted">{t(shareLine.key, shareLine)}</span>
        )}
      </p>
      <ShareBar share={holding.share} resting={resting} />
    </div>
  );
}

function HeaderSkeleton() {
  return (
    <div aria-hidden className="flex flex-col gap-4">
      <div className="flex items-center gap-4">
        <Skeleton className="size-16 rounded-full" />
        <div className="flex flex-col gap-2">
          <Skeleton className="h-6 w-32 rounded-full" />
          <Skeleton className="h-4 w-44 rounded-full" />
        </div>
      </div>
      <Skeleton className="h-2 w-full rounded-full" />
    </div>
  );
}
