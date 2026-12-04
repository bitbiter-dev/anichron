import { CirclePlay, CircleStop } from 'lucide-react';
import { useTranslation } from 'react-i18next';
import { Card } from '../../shared/ui/Card';
import { Shown } from './parts';
import { useWorkers, type WorkerRow, type WorkersScreen } from './use-workers';

export function Workers() {
  const { t } = useTranslation();
  const screen = useWorkers();
  return (
    <section aria-labelledby="workers-title" className="flex flex-col gap-3">
      <h2 id="workers-title" className="font-semibold">
        {t('workItems.workers.title')}
      </h2>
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
        <Row key={row.name} row={row} />
      ))}
    </ul>
  );
}

function Row({ row }: { row: WorkerRow }) {
  const { t } = useTranslation();
  const Icon = row.running ? CirclePlay : CircleStop;
  return (
    <li>
      <Card className="gap-1">
        <div className="flex items-center justify-between gap-3">
          <span className="font-medium break-all">{row.name}</span>
          <span className="flex items-center gap-1.5 text-small">
            <Icon aria-hidden className="size-4" />
            {row.state}
          </span>
        </div>
        <dl className="grid grid-cols-[auto_1fr] gap-x-3 text-small">
          <dt className="text-fg-muted">{t('workItems.workers.serves')}</dt>
          <dd>{row.serves}</dd>
          <dt className="text-fg-muted">{t('workItems.workers.lastSeen')}</dt>
          <dd>
            <Shown shown={row.lastSeen} />
          </dd>
          <dt className="text-fg-muted">{t('workItems.workers.started')}</dt>
          <dd>
            <Shown shown={row.started} />
          </dd>
        </dl>
      </Card>
    </li>
  );
}
