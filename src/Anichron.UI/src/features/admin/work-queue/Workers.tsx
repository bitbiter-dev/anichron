import { useTranslation } from 'react-i18next';
import { Card } from '../../../shared/ui/Card';
import { Stack } from '../../../shared/ui/Stack';
import { tv } from '../../../shared/ui/tv';
import { InlineFailure, ItemLink, Shown } from './parts';
import type { Sections } from './use-sections';
import { useWorkers, type WorkerRow, type WorkersScreen } from './use-workers';

const rowStyles = tv({
  slots: { title: 'font-medium break-all', badge: 'flex items-center gap-1.5 text-small' },
});

export function Workers({ sections }: { sections: Sections }) {
  const { t } = useTranslation();
  const screen = useWorkers(sections.show);
  const [top] = screen.rows;
  return (
    <section aria-label={t('workItems.workers.title')} className="flex flex-col gap-3">
      <Stack
        heading={<h2 className="font-semibold">{screen.heading}</h2>}
        size={screen.rows.length}
        top={top && <WorkerCard row={top} />}
        showAll={t('workItems.workers.showAll', { count: screen.rows.length })}
        {...sections.stackOf('Workers')}
      >
        <WorkerList screen={screen} />
      </Stack>
      <InlineFailure failure={screen.failure} />
    </section>
  );
}

function WorkerList({ screen }: { screen: WorkersScreen }) {
  const { t } = useTranslation();
  if (screen.empty) return <p className="text-fg-muted">{t('workItems.workers.none')}</p>;
  return (
    <ul aria-label={t('workItems.workers.title')} className="flex flex-col gap-2 empty:hidden">
      {screen.rows.map((row) => (
        <Row key={row.name} row={row} open={screen.open} />
      ))}
    </ul>
  );
}

function Row({ row, open }: { row: WorkerRow; open: (id: string) => void }) {
  return (
    <li>
      <WorkerCard row={row} open={open} />
    </li>
  );
}

function WorkerCard({ row, open }: { row: WorkerRow; open?: (id: string) => void }) {
  const { t } = useTranslation();
  const { Icon, sleeping, title, badge } = row.look;
  const styles = rowStyles();
  return (
    <Card className="gap-1">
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
    </Card>
  );
}

function Current({ row: { current }, open }: { row: WorkerRow; open?: (id: string) => void }) {
  const { t } = useTranslation();
  if (!current) return null;
  return (
    <>
      <dt className="text-fg-muted">{t('workItems.workers.runs')}</dt>
      <dd>
        {open ? <ItemLink id={current.id} text={current.label} open={open} /> : current.label}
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
