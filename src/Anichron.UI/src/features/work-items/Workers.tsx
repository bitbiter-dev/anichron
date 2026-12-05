import { Activity, type LucideIcon, Pause, Unplug } from 'lucide-react';
import { Button } from 'react-aria-components';
import { useTranslation } from 'react-i18next';
import { Card } from '../../shared/ui/Card';
import { tv } from '../../shared/ui/tv';
import { Shown } from './parts';
import { useWorkers, type WorkerRow, type WorkersScreen, type WorkerState } from './use-workers';

const icons: Record<WorkerState, LucideIcon> = { working: Activity, idle: Pause, offline: Unplug };

const titleStyles = tv({
  base: 'font-medium break-all',
  variants: {
    state: {
      working: 'motion-safe:animate-pulse motion-reduce:text-accent',
      idle: '',
      offline: '',
    },
  },
});

const badgeStyles = tv({
  base: 'flex items-center gap-1.5 text-small',
  variants: { state: { working: '', idle: '', offline: 'text-fg-muted' } },
});

export function Workers({ show }: { show: (id: string) => void }) {
  const { t } = useTranslation();
  const screen = useWorkers(show);
  return (
    <section aria-label={t('workItems.workers.title')} className="flex flex-col gap-3">
      <h2 className="font-semibold">{screen.heading}</h2>
      <WorkerList screen={screen} />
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
  const { t } = useTranslation();
  const Icon = icons[row.state];
  return (
    <li>
      <Card className="gap-1">
        <div className="flex items-center justify-between gap-3">
          <span className={titleStyles({ state: row.state })}>{row.name}</span>
          <span className={badgeStyles({ state: row.state })}>
            <Icon aria-hidden className="size-4" />
            {row.label}
            {row.state === 'idle' && <span aria-hidden>{t('workItems.workers.idleEmoji')}</span>}
          </span>
        </div>
        <dl className="grid grid-cols-[auto_1fr] gap-x-3 text-small">
          <Current row={row} open={open} />
          <dt className="text-fg-muted">{t('workItems.workers.serves')}</dt>
          <dd>{row.serves}</dd>
          <LastSeen row={row} />
        </dl>
      </Card>
    </li>
  );
}

function Current({ row: { current }, open }: { row: WorkerRow; open: (id: string) => void }) {
  const { t } = useTranslation();
  if (!current) return null;
  return (
    <>
      <dt className="text-fg-muted">{t('workItems.workers.runs')}</dt>
      <dd>
        <Button
          onPress={() => {
            open(current.id);
          }}
          className="rounded text-left text-accent underline outline-none focus-visible:focus-ring"
        >
          {current.label}
        </Button>
      </dd>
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
