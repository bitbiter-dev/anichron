import { Link } from '@tanstack/react-router';
import { useTranslation } from 'react-i18next';
import type { AdminUserDetail } from '../../../api/users';
import { Card } from '../../../shared/ui/Card';
import { RowChevron, rowLinkStyles } from '../../../shared/ui/Row';
import { Failed } from '../../../shared/ui/Failed';
import { NotFoundNotice } from '../../../shared/ui/NotFoundNotice';
import { Skeleton } from '../../../shared/ui/Skeleton';
import { TopBarSlot } from '../../../shared/ui/TopBarSlot';
import { UserChanges } from './UserChanges';
import { useUserDetail, type UserDetailScreen } from './use-user-detail';

const detailRow =
  'flex items-baseline justify-between gap-3 border-border px-4 py-3 not-first:border-t';

export function UserPage() {
  const screen = useUserDetail();
  return (
    <main aria-busy={screen.loading} className="flex flex-col gap-4 p-4">
      <Title name={screen.name} />
      {screen.loading && <DetailsSkeleton />}
      <Body screen={screen} />
    </main>
  );
}

function Body({ screen }: { screen: UserDetailScreen }) {
  if (screen.unknown)
    return (
      <NotFoundNotice body="notFound.user" back={{ to: '/admin/users', label: 'users.allUsers' }} />
    );
  return (
    <>
      {screen.user && <Loaded user={screen.user} own={screen.own} />}
      {screen.failure && <Failed message={screen.failure} onRetry={screen.retry} />}
    </>
  );
}

function Title({ name }: { name: string | undefined }) {
  return name && <TopBarSlot side="title">{name}</TopBarSlot>;
}

function DetailsSkeleton() {
  return (
    <Card aria-hidden padded={false}>
      {[0, 1, 2, 3].map((row) => (
        <div key={row} className={detailRow}>
          <Skeleton className="h-4 w-24 rounded-full" />
          <Skeleton className="h-4 w-36 rounded-full" />
        </div>
      ))}
    </Card>
  );
}

function Loaded({ user, own }: { user: AdminUserDetail; own: boolean }) {
  return (
    <>
      <Details user={user} />
      <StorageLink id={user.id} />
      {!own && <UserChanges user={user} />}
    </>
  );
}

function StorageLink({ id }: { id: string }) {
  const { t } = useTranslation();
  return (
    <Card padded={false}>
      <Link to="/admin/storage" search={{ user: id }} className={rowLinkStyles}>
        {t('users.storageButton')}
        <RowChevron />
      </Link>
    </Card>
  );
}

function Details({ user }: { user: AdminUserDetail }) {
  const { t } = useTranslation();
  return (
    <Card padded={false}>
      <dl>
        <Detail term={t('users.username')}>{user.username}</Detail>
        <Detail term={t('users.email')}>{user.email}</Detail>
        <Detail term={t('users.storage')}>
          {t('users.storageConfigs', { count: user.storageConfigCount })}
        </Detail>
        <Detail term={t('users.assets')}>
          {t('users.assetCount', { count: user.assetCount })}
        </Detail>
      </dl>
    </Card>
  );
}

function Detail({ term, children }: { term: string; children: string }) {
  return (
    <div className={detailRow}>
      <dt className="shrink-0 text-fg-muted">{term}</dt>
      <dd className="min-w-0 truncate">{children}</dd>
    </div>
  );
}
