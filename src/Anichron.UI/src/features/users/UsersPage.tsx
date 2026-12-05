import { Link } from '@tanstack/react-router';
import { useTranslation } from 'react-i18next';
import { ActionBar } from '../../shared/ui/ActionBar';
import { buttonStyles } from '../../shared/ui/Button';
import { Card } from '../../shared/ui/Card';
import { Failed } from '../../shared/ui/Failed';
import { RowChevron } from '../../shared/ui/Row';
import { Skeleton } from '../../shared/ui/Skeleton';
import { useUsers } from './use-users';
import { UserBadge } from './UserBadge';
import type { UserRow } from './users';

export function UsersPage() {
  const screen = useUsers();
  return (
    <main aria-busy={screen.loading} className="flex flex-col gap-4 p-4">
      {screen.loading && <UsersSkeleton />}
      <UserList rows={screen.rows} />
      {screen.failure && <Failed message={screen.failure} onRetry={screen.retry} />}
      <CreateUser />
    </main>
  );
}

function CreateUser() {
  const { t } = useTranslation();
  return (
    <ActionBar>
      <Link
        to="/admin/users/new"
        className={buttonStyles({ class: 'outline-none focus-visible:focus-ring' })}
      >
        {t('users.create')}
      </Link>
    </ActionBar>
  );
}

function UsersSkeleton() {
  return (
    <Card aria-hidden padded={false}>
      {[0, 1, 2].map((row) => (
        <div key={row} className="flex flex-col gap-2 border-border px-4 py-3 not-first:border-t">
          <Skeleton className="h-4 w-28 rounded-full" />
          <Skeleton className="h-3 w-44 rounded-full" />
        </div>
      ))}
    </Card>
  );
}

function UserList({ rows }: { rows: UserRow[] }) {
  const { t } = useTranslation();
  if (rows.length === 0) return null;
  return (
    <Card padded={false}>
      <ul aria-label={t('users.title')}>
        {rows.map((row) => (
          <Row key={row.id} row={row} />
        ))}
      </ul>
    </Card>
  );
}

function Row({ row }: { row: UserRow }) {
  const { t } = useTranslation();
  return (
    <li className="border-border not-first:border-t">
      <Link
        to="/admin/users/$id"
        params={{ id: row.id }}
        className="flex min-h-11 items-center justify-between gap-3 px-4 py-3 outline-none focus-visible:focus-ring-inset"
      >
        <div className="flex min-w-0 flex-col">
          <div className="flex flex-wrap items-center gap-x-2 gap-y-1">
            <span className="truncate font-semibold">{row.username}</span>
            {row.badges.map((badge) => (
              <UserBadge key={badge}>{t(badge)}</UserBadge>
            ))}
          </div>
          <span className="truncate text-small text-fg-muted">{row.email}</span>
        </div>
        <span className="flex shrink-0 items-center gap-1 text-small text-fg-muted">
          {t('users.storageConfigs', { count: row.storageConfigCount })}
          <RowChevron />
        </span>
      </Link>
    </li>
  );
}
