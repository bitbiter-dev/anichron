import { Button } from 'react-aria-components';
import { useTranslation } from 'react-i18next';
import { DayCircle, dayCircle } from '../../shared/ui/DayCircle';
import { dayItem, DayRing, EarlierButton } from './EarlierButton';
import { Skeleton } from '../../shared/ui/Skeleton';
import { ProxyImage } from '../../shared/ui/ProxyImage';
import { type DayWithMemories, type FailedPage, hasMemories, type Tray } from './use-recent-days';
import { ThumbnailLink } from '../../shared/ui/ThumbnailLink';
import { useTap, useThumbnail } from './use-opening';

export function RecentDays({ tray: { loading, ...tray } }: { tray: Tray }) {
  const { t } = useTranslation();
  return (
    <ul
      aria-label={t('onThisDay.recentDays')}
      aria-busy={loading}
      className="-mx-4 no-scrollbar flex snap-x scroll-px-4 gap-4 overflow-x-auto px-4 py-3 glass-band"
    >
      {loading ? <DaysSkeleton /> : <Days {...tray} />}
    </ul>
  );
}

type DaysProps = Omit<Tray, 'loading'>;

function Days({ days, empty, earlierLabel, exhausted, loadingEarlier, showEarlier }: DaysProps) {
  const { t } = useTranslation();
  return (
    <>
      {days.map((day) => (
        <li
          key={hasMemories(day) ? day.date : `failed-${String(day.page)}`}
          className="shrink-0 snap-start"
        >
          {hasMemories(day) ? <DayLink {...day} /> : <Retry {...day} />}
        </li>
      ))}
      {empty && (
        <li className="flex shrink-0 items-center text-small text-fg-muted">
          {t('onThisDay.nothingRecent')}
        </li>
      )}
      <li className="shrink-0 snap-start">
        <EarlierButton
          label={t(earlierLabel)}
          disabled={exhausted}
          loading={loadingEarlier}
          onPress={showEarlier}
        />
      </li>
    </>
  );
}

function DaysSkeleton() {
  return [0, 1, 2, 3, 4, 5].map((day) => (
    <li key={day} aria-hidden className="flex min-w-18 shrink-0 flex-col items-center gap-1">
      <Skeleton className="size-16 rounded-full" />
      <div className="flex h-5 items-center">
        <Skeleton className="h-3 w-12 rounded-full" />
      </div>
    </li>
  ));
}

function DayLink({ date, name, seen, label, newestYear, thumbnail, blurhash }: DayWithMemories) {
  const shown = useThumbnail(date, newestYear);
  const tap = useTap(date, newestYear, thumbnail);
  return (
    <ThumbnailLink
      to="/day/$date"
      params={{ date }}
      search={{ year: newestYear }}
      resetScroll={false}
      aria-busy={shown.opening}
      onClick={tap}
      aria-label={name}
      look={(state) => dayItem(state)}
      face={(state) => (
        <>
          <DayCircle
            picture={
              <ProxyImage src={thumbnail} className="size-full thumbnail-crop object-cover" />
            }
            blurhash={blurhash}
            unseen={!seen}
            state={state}
            away={shown.away}
            landing={shown.landing}
          >
            <DayRing />
          </DayCircle>
          <span className="relative">{label}</span>
        </>
      )}
    />
  );
}

function Retry({ retry }: FailedPage) {
  const { t } = useTranslation();
  return (
    <Button
      onPress={retry}
      aria-label={t('onThisDay.retryDays')}
      className={(state) => dayItem(state)}
    >
      <span className={`${dayCircle} bg-accent px-1 font-semibold text-on-accent`}>
        {t('failure.retry')}
      </span>
      {t('onThisDay.daysFailed')}
    </Button>
  );
}
