import { useTranslation } from 'react-i18next';
import { tv } from '../../../shared/ui/tv';
import type { HubScreen } from './use-hub';

const stateStyles = tv({
  slots: { text: 'flex items-center gap-1.5 tabular-nums', dot: 'size-2 shrink-0 rounded-full' },
  variants: {
    state: {
      working: { dot: 'bg-accent' },
      idle: { dot: 'bg-fg-muted' },
      offline: { text: 'text-danger', dot: 'bg-danger' },
    },
  },
});

export function WorkerStates({ workers }: { workers: HubScreen['workers'] }) {
  const { t } = useTranslation();
  if (workers.failure) return <span className="text-fg-muted">{t(workers.failure)}</span>;
  if (workers.counts.length === 0)
    return <span className="text-fg-muted">{t('workItems.workers.none')}</span>;
  return (
    <span className="flex flex-wrap items-center gap-x-4 gap-y-1">
      {workers.counts.map(({ state, count }) => {
        const styles = stateStyles({ state });
        return (
          <span key={state} className={styles.text()}>
            <span aria-hidden className={styles.dot()} />
            {t(`workItems.workers.counts.${state}`, { count })}
          </span>
        );
      })}
    </span>
  );
}
