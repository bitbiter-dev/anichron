import { useTranslation } from 'react-i18next';
import { Card } from '../../shared/ui/Card';
import { Failed } from '../../shared/ui/Failed';
import { Skeleton } from '../../shared/ui/Skeleton';
import { useUsers } from './use-users';
import type { UserRow } from './users';

export function UsersPage() {
  const screen = useUsers();
  return (
    <main aria-busy={screen.loading} className="flex flex-col gap-4 p-4">
      {screen.loading && <UsersSkeleton />}
      <UserList rows={screen.rows} />
      {screen.failure && <Failed message={screen.failure} onRetry={screen.retry} />}
    </main>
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
    <li className="flex items-center justify-between gap-3 border-border px-4 py-3 not-first:border-t">
      <div className="flex min-w-0 flex-col">
        <div className="flex flex-wrap items-center gap-x-2 gap-y-1">
          <span className="truncate font-semibold">{row.username}</span>
          {row.badges.map((badge) => (
            <span
              key={badge}
              className="rounded-full border border-border px-2 text-small text-fg-muted"
            >
              {t(badge)}
            </span>
          ))}
        </div>
        <span className="truncate text-small text-fg-muted">{row.email}</span>
      </div>
      <span className="shrink-0 text-small text-fg-muted">
        {t('users.storageConfigs', { count: row.storageConfigCount })}
      </span>
    </li>
  );
}
