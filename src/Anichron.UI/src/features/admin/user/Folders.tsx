import { Link } from '@tanstack/react-router';
import { FolderPlus, Power, PowerOff, Trash2 } from 'lucide-react';
import { useState } from 'react';
import { Button } from 'react-aria-components';
import { useTranslation } from 'react-i18next';
import { Alert } from '../../../shared/ui/Alert';
import { Band } from '../../../shared/ui/Band';
import { ConfirmDialog } from '../../../shared/ui/ConfirmDialog';
import { Failed } from '../../../shared/ui/Failed';
import { Folded, foldActionStyles } from '../../../shared/ui/Folded';
import { Skeleton } from '../../../shared/ui/Skeleton';
import { linkStyles } from '../../../shared/ui/Row';
import { SwipeRow, type SwipeAction } from '../../../shared/ui/SwipeRow';
import { tv } from '../../../shared/ui/tv';
import { AddConfig } from './AddConfig';
import { actionOf, rowOf } from './storage';
import type { StorageBand } from './use-user-detail';
import { type FoldersScreen, useFolders } from './use-folders';

type Folder = StorageBand['folders'][number];

const icons = { disable: PowerOff, enable: Power, remove: Trash2 };

const markStyles = tv({
  slots: {
    text: 'flex shrink-0 items-center gap-1.5 text-small text-fg-muted',
    dot: 'size-2 rounded-full',
  },
  variants: { mark: { unserved: { dot: 'bg-danger' }, disabled: { dot: 'bg-fg-muted' } } },
});

export function Folders({ owner, storage }: { owner: string; storage: StorageBand }) {
  const { t } = useTranslation();
  const screen = useFolders();
  const [adding, setAdding] = useState(false);
  const [openings, setOpenings] = useState(0);
  if (storage.failure) return <Failed message={storage.failure} onRetry={storage.retry} />;
  return (
    <>
      <Band title={t('users.storage')} end={storage.root}>
        <Folded
          label={t('users.storage')}
          size={storage.folders.length}
          empty={storage.empty}
          items={storage.folders}
          keyOf={(folder) => folder.config.id}
          render={(folder) => <FolderRow folder={folder} screen={screen} />}
          after={storage.loading && <FoldersSkeleton />}
          action={
            <Button
              onPress={() => {
                setOpenings(openings + 1);
                setAdding(true);
              }}
              className={foldActionStyles}
            >
              <FolderPlus aria-hidden className="size-5" />
              {t('storage.add.title')}
            </Button>
          }
        />
      </Band>
      <Alert message={screen.failure} />
      <ConfirmDialog confirmation={screen.confirmation} />
      {openings > 0 && (
        <AddConfig
          key={openings}
          isOpen={adding}
          owner={owner}
          close={() => {
            setAdding(false);
          }}
        />
      )}
    </>
  );
}

function FolderRow({ folder, screen }: { folder: Folder; screen: FoldersScreen }) {
  const { t } = useTranslation();
  const row = rowOf(folder.config);
  const actions = row.actions.map((action): SwipeAction => ({
    label: t(`storage.actions.${action}`),
    icon: icons[action],
    tone: actionOf(action).tone,
    onPress: () => {
      screen.press(action, folder.config);
    },
  }));
  return (
    <SwipeRow
      {...screen.swiped(folder.config.id)}
      isDisabled={row.stopping}
      busy={screen.busy}
      actions={actions}
    >
      <div className="flex min-h-12 items-center justify-between gap-3 px-4 py-2.5">
        <span className="min-w-0 truncate">{folder.path}</span>
        <State row={row} />
      </div>
    </SwipeRow>
  );
}

function State({ row }: { row: ReturnType<typeof rowOf> }) {
  const { t } = useTranslation();
  if (row.stopping) return <Stopping item={row.stoppingItem} />;
  if (row.mark) {
    const styles = markStyles({ mark: row.mark });
    return (
      <span className={styles.text()}>
        <span aria-hidden className={styles.dot()} />
        {t(`storage.marks.${row.mark}`)}
      </span>
    );
  }
  return (
    <span className="shrink-0 text-small text-fg-muted tabular-nums">
      {t('storage.assetCount', { count: row.config.assetCount })}
    </span>
  );
}

function Stopping({ item }: { item: string | undefined }) {
  const { t } = useTranslation();
  if (!item) return <span className="shrink-0 text-small">{t('storage.stopping')}</span>;
  return (
    <Link
      to="/admin/work-items"
      search={{ item }}
      className={`shrink-0 text-small font-semibold ${linkStyles}`}
    >
      {t('storage.stopping')}
    </Link>
  );
}

function FoldersSkeleton() {
  return (
    <div aria-hidden className="flex flex-col">
      {[0, 1].map((row) => (
        <div key={row} className="flex min-h-12 items-center justify-between gap-3 px-4 py-2.5">
          <Skeleton className="h-4 w-28 rounded-full" />
          <Skeleton className="h-3 w-20 rounded-full" />
        </div>
      ))}
    </div>
  );
}
