import { Activity, type LucideIcon, Pause, Unplug } from 'lucide-react';
import { Button } from 'react-aria-components';
import { useTranslation } from 'react-i18next';
import { Card } from '../../shared/ui/Card';
import { Stack } from '../../shared/ui/Stack';
import { tv } from '../../shared/ui/tv';
import { Shown } from './parts';
import type { Sections } from './use-sections';
import { useWorkers, type WorkerRow, type WorkersScreen, type WorkerState } from './use-workers';

const icons: Record<WorkerState, LucideIcon> = { working: Activity, idle: Pause, offline: Unplug };

const rowStyles = tv({
  slots: { title: 'font-medium break-all', badge: 'flex items-center gap-1.5 text-small' },
  variants: {
    state: {
      working: { title: 'motion-safe:animate-pulse motion-reduce:text-accent' },
      idle: {},
      offline: { badge: 'text-fg-muted' },
    },
  },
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
        hasTop={top !== undefined}
        top={top && <WorkerCard row={top} />}
        showAll={t('workItems.workers.showAll', { count: screen.rows.length })}
        expanded={sections.expanded('Workers')}
        onExpand={() => {
          sections.expand('Workers');
        }}
        onCollapse={() => {
          sections.collapse('Workers');
        }}
      >
        <WorkerList screen={screen} />
      </Stack>
      {screen.failure && <p className="text-small text-fg-muted">{t(screen.failure)}</p>}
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
  const Icon = icons[row.state];
  const styles = rowStyles({ state: row.state });
  return (
    <Card className="gap-1">
      <div className="flex items-center justify-between gap-3">
        <span className={styles.title()}>{row.name}</span>
        <span className={styles.badge()}>
          <Icon aria-hidden className="size-4" />
          {row.label}
          {row.sleeping && <span aria-hidden>{t('workItems.workers.idleEmoji')}</span>}
        </span>
      </div>
      <dl className="grid grid-cols-[auto_1fr] gap-x-3 text-small">
        <Current row={row} open={open} />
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
      <dd>{open ? <ItemLink current={current} open={open} /> : current.label}</dd>
    </>
  );
}

interface ItemLinkProps {
  current: NonNullable<WorkerRow['current']>;
  open: (id: string) => void;
}

function ItemLink({ current, open }: ItemLinkProps) {
  return (
    <Button
      onPress={() => {
        open(current.id);
      }}
      className="rounded text-left text-accent underline outline-none focus-visible:focus-ring"
    >
      {current.label}
    </Button>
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
