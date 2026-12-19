import { Fragment } from 'react';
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
      <div className="flex h-10 flex-col items-center justify-around">
        <Skeleton className="h-3 w-12 rounded-full" />
        <Skeleton className="h-3 w-8 rounded-full" />
      </div>
    </li>
  ));
}

function DayLink({ date, name, seen, lines, newestYear, thumbnail }: DayWithMemories) {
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
            unseen={!seen}
            pressed={state.isPressed}
            away={shown.away}
            landing={shown.landing}
          >
            <DayRing />
          </DayCircle>
          <DayLines lines={lines} />
        </>
      )}
    />
  );
}

function DayLines({ lines }: { lines: DayWithMemories['lines'] }) {
  return (
    <span>
      {lines.map((line, index) => (
        <Fragment key={line}>
          {index > 0 && ' '}
          <span className="block">{line}</span>
        </Fragment>
      ))}
    </span>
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
