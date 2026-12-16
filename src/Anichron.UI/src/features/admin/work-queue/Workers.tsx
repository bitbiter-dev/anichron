import { useTranslation } from 'react-i18next';
import { Band } from '../../../shared/ui/Band';
import { Folded } from '../../../shared/ui/Folded';
import { tv } from '../../../shared/ui/tv';
import { InlineFailure, ItemLink, Shown } from './parts';
import type { Sections } from './use-sections';
import { useWorkers, type WorkerRow } from './use-workers';

const rowStyles = tv({
  slots: { title: 'font-medium break-all', badge: 'flex items-center gap-1.5 text-small' },
});

export function Workers({ sections }: { sections: Sections }) {
  const { t } = useTranslation();
  const screen = useWorkers(sections.show);
  return (
    <Band
      title={t('workItems.workers.title')}
      end={screen.total !== undefined && t('admin.workers', { count: screen.total })}
    >
      <Folded
        label={t('workItems.workers.title')}
        size={screen.rows.length}
        empty={screen.empty}
        items={screen.rows}
        keyOf={(row) => row.name}
        render={(row) => <WorkerCard row={row} open={screen.open} />}
        {...sections.foldOf('Workers')}
      />
      <InlineFailure failure={screen.failure} />
    </Band>
  );
}

function WorkerCard({ row, open }: { row: WorkerRow; open: (id: string) => void }) {
  const { t } = useTranslation();
  const { Icon, sleeping, title, badge } = row.look;
  const styles = rowStyles();
  return (
    <div className="flex flex-col gap-1 px-4 py-3">
      <div className="flex items-center justify-between gap-3">
        <span className={styles.title({ class: title })}>{row.name}</span>
        <span className={styles.badge({ class: badge })}>
          <Icon aria-hidden className="size-4" />
          {row.label}
          {sleeping && <span aria-hidden>{t('workItems.workers.idleEmoji')}</span>}
        </span>
      </div>
      <dl className="grid grid-cols-[auto_1fr] gap-x-3 text-small">
        <Current row={row} open={open} />
        <Abandoned row={row} />
        <dt className="text-fg-muted">{t('workItems.workers.serves')}</dt>
        <dd>{row.serves}</dd>
        <LastSeen row={row} />
      </dl>
    </div>
  );
}

function Current({ row: { current }, open }: { row: WorkerRow; open: (id: string) => void }) {
  const { t } = useTranslation();
  if (!current) return null;
  return (
    <>
      <dt className="text-fg-muted">{t('workItems.workers.runs')}</dt>
      <dd>
        <ItemLink id={current.id} text={current.label} open={open} />
      </dd>
    </>
  );
}

function Abandoned({ row: { abandoned } }: { row: WorkerRow }) {
  const { t } = useTranslation();
  if (!abandoned) return null;
  return (
    <>
      <dt className="text-fg-muted">{t('workItems.workers.offlineBecause')}</dt>
      <dd>{abandoned}</dd>
    </>
  );
}

function LastSeen({ row: { lastSeen } }: { row: WorkerRow }) {
  const { t } = useTranslation();
  if (!lastSeen) return null;
  return (
    <>
      <dt className="text-fg-muted">{t('workItems.workers.lastSeen')}</dt>
      <dd>
        <Shown shown={lastSeen} />
      </dd>
    </>
  );
}
