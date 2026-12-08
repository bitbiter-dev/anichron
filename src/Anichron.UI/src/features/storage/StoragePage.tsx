import { Link } from '@tanstack/react-router';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Alert } from '../../shared/ui/Alert';
import { Button } from '../../shared/ui/Button';
import { Card } from '../../shared/ui/Card';
import { Failed } from '../../shared/ui/Failed';
import { Modal } from '../../shared/ui/Modal';
import { Skeleton } from '../../shared/ui/Skeleton';
import { AddConfig } from './AddConfig';
import { rowOf, type OwnerGroup, type StorageRow } from './storage';
import { useStorage, type StorageScreen } from './use-storage';

const linkStyles = 'font-semibold text-accent outline-none focus-visible:focus-ring';

export function StoragePage() {
  const screen = useStorage();
  return (
    <main aria-busy={screen.loading} className="flex flex-col gap-4 p-4">
      {screen.loading && <ListSkeleton />}
      {screen.unknownOwner ? <UnknownOwner /> : <Known screen={screen} />}
      <Confirmation confirmation={screen.confirmation} />
    </main>
  );
}

function Known({ screen }: { screen: StorageScreen }) {
  const [added, setAdded] = useState(0);
  return (
    <>
      <Configs screen={screen} />
      {screen.failure && <Failed message={screen.failure} onRetry={screen.retry} />}
      <AddConfig
        key={added}
        owner={screen.owner}
        added={() => {
          setAdded((n) => n + 1);
        }}
      />
    </>
  );
}

function ListSkeleton() {
  return (
    <Card aria-hidden padded={false}>
      {[0, 1].map((row) => (
        <div key={row} className="flex flex-col gap-2 border-border px-4 py-3 not-first:border-t">
          <Skeleton className="h-4 w-48 rounded-full" />
          <Skeleton className="h-3 w-24 rounded-full" />
        </div>
      ))}
    </Card>
  );
}

function UnknownOwner() {
  const { t } = useTranslation();
  return (
    <section className="flex flex-col gap-2">
      <h2 className="font-semibold">{t('notFound.title')}</h2>
      <p className="text-fg-muted">{t('storage.unknownOwner')}</p>
      <Link to="/admin/storage" className={linkStyles}>
        {t('storage.allConfigs')}
      </Link>
    </section>
  );
}

function Configs({ screen }: { screen: StorageScreen }) {
  const { t } = useTranslation();
  return (
    <>
      {screen.empty && <p className="text-fg-muted">{t('storage.none')}</p>}
      {screen.groups.map((group) => (
        <Group key={group.ownerId} group={group} screen={screen} />
      ))}
      <Alert message={screen.actFailure} />
    </>
  );
}

function Group({ group, screen }: { group: OwnerGroup; screen: StorageScreen }) {
  return (
    <section aria-label={group.ownerName} className="flex flex-col gap-2">
      <h2 className="px-1 text-small font-semibold text-fg-muted">{group.ownerName}</h2>
      <Card padded={false}>
        <ul aria-label={group.ownerName}>
          {group.configs.map((config) => (
            <Row key={config.id} row={rowOf(config)} screen={screen} />
          ))}
        </ul>
      </Card>
    </section>
  );
}

function Row({ row, screen }: { row: StorageRow; screen: StorageScreen }) {
  const { t } = useTranslation();
  const { config } = row;
  return (
    <li className="flex flex-col gap-2 border-border px-4 py-3 not-first:border-t">
      <div className="flex min-w-0 flex-col">
        <span className="font-semibold break-all">{config.rootPath}</span>
        <span className="text-small text-fg-muted">
          {t('storage.assetCount', { count: config.assetCount })}
        </span>
        {row.marks.map((mark) => (
          <span key={mark} className="text-small text-fg-muted">
            {t(mark)}
          </span>
        ))}
      </div>
      {row.stopping ? <Stopping item={row.stoppingItem} /> : <Actions row={row} screen={screen} />}
    </li>
  );
}

function Stopping({ item }: { item: string | undefined }) {
  const { t } = useTranslation();
  if (!item) return <span className="text-small">{t('storage.stopping')}</span>;
  return (
    <Link to="/admin/work-items" search={{ item }} className={`text-small ${linkStyles}`}>
      {t('storage.stopping')}
    </Link>
  );
}

function Actions({ row, screen }: { row: StorageRow; screen: StorageScreen }) {
  const { t } = useTranslation();
  return (
    <div className="flex gap-2">
      {row.actions.map(({ action, variant }) => (
        <Button
          key={action}
          variant={variant}
          isDisabled={screen.busy}
          onPress={() => {
            screen.press(action, row.config);
          }}
        >
          {t(`storage.actions.${action}`)}
        </Button>
      ))}
    </div>
  );
}

function Confirmation({ confirmation }: { confirmation: StorageScreen['confirmation'] }) {
  const { t } = useTranslation();
  if (!confirmation) return null;
  const { values } = confirmation;
  return (
    <Modal
      alert
      title={t(confirmation.title, values)}
      onClose={confirmation.cancel}
      buttons={{
        dismiss: t('storage.cancel'),
        action: {
          label: t(confirmation.action, values),
          onPress: confirmation.confirm,
          variant: 'danger',
        },
      }}
    >
      <p>{t(confirmation.body, values)}</p>
    </Modal>
  );
}
