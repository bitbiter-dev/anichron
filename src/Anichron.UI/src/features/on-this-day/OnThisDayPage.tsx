import { Outlet } from '@tanstack/react-router';
import { useTranslation } from 'react-i18next';
import type { YearGroup } from '../../api/flashbacks';
import { cardKey, type DayView } from './day-view';
import { useClosing, useShrinking } from './use-closing';
import type { Closing as ClosingRecord } from './transitions';
import { useDayView } from './use-day-view';
import { dayTitleFormat, utcDay } from './day';
import { Failed } from '../../shared/ui/Failed';
import { Skeleton } from '../../shared/ui/Skeleton';
import { placeOf } from '../../shared/pop';
import { FlashbackCard } from '../../shared/ui/FlashbackCard';
import { PopFrame } from '../../shared/ui/PopFrame';
import { RecentDays } from './RecentDays';
import { ThumbnailLink } from '../../shared/ui/ThumbnailLink';
import { useOnThisDay } from './use-on-this-day';
import { useRecentDays } from './use-recent-days';
import { useTodayCard } from './use-today-card';
import { useToday } from './use-today';

export function OnThisDayPage() {
  const { t } = useTranslation();
  const page = useOnThisDay();
  const today = useToday();
  return (
    <>
      <main className="flex flex-col gap-4 p-4 pt-[calc(env(safe-area-inset-top)+1.5rem)]">
        <h1 className="text-display font-bold tracking-tight">
          {t('onThisDay.headline', {
            date: utcDay(today),
            formatParams: dayTitleFormat(),
          })}
        </h1>
        {page.shows === 'day' ? (
          <DayScreen key={page.today} today={page.today} />
        ) : (
          <NoPhotos hint={page.hint} />
        )}
      </main>
      <Outlet />
      <Closing />
    </>
  );
}

function Closing() {
  const closing = useClosing();
  return closing && <Shrinking closing={closing} />;
}

function Shrinking({ closing }: { closing: ClosingRecord }) {
  const { pops, play } = useShrinking(closing);
  if (pops)
    return (
      <div aria-hidden data-closing="pop" className="pointer-events-none fixed inset-0 z-20">
        <PopFrame play={play} src={closing.image} />
      </div>
    );
  return (
    <div
      ref={play}
      aria-hidden
      data-closing="fade"
      className="pointer-events-none fixed inset-0 z-20"
    >
      <div style={{ opacity: closing.dims.backdrop }} className="absolute inset-0 bg-player" />
      <div data-card style={placeOf(closing.from)} className="absolute overflow-hidden">
        <div style={{ opacity: closing.dims.fill }} className="absolute inset-0 bg-player" />
        {closing.image && (
          <img src={closing.image} alt="" className="absolute inset-0 size-full object-contain" />
        )}
      </div>
    </div>
  );
}

function NoPhotos({ hint }: { hint: boolean }) {
  const { t } = useTranslation();
  return (
    <div className="flex flex-col gap-1">
      <p className="font-semibold">{t('onThisDay.noPhotos')}</p>
      {hint && <p className="text-small text-fg-muted">{t('onThisDay.noPhotosHint')}</p>}
    </div>
  );
}

function DayScreen({ today }: { today: string }) {
  const tray = useRecentDays(today);
  return (
    <>
      <ul className="-mx-4 -mb-8 no-scrollbar flex snap-x scroll-px-4 gap-3 overflow-x-auto px-4 pt-1 pb-9">
        <Today date={today} firstScreenShown={!tray.loading} />
      </ul>
      <RecentDays tray={tray} />
    </>
  );
}

interface TodayProps {
  date: string;
  firstScreenShown: boolean;
}

function Today({ date, firstScreenShown }: TodayProps) {
  const { view, loading, retry } = useDayView(date);
  return (
    <li aria-busy={loading} className={cardPlace}>
      {loading && <CardSkeleton />}
      <Day date={date} view={view} retry={retry} firstScreenShown={firstScreenShown && !loading} />
    </li>
  );
}

interface DayProps extends TodayProps {
  view: DayView;
  retry: () => void;
}

function Day({ date, view, retry, firstScreenShown }: DayProps) {
  const { t } = useTranslation();
  return (
    <>
      {view.years && (
        <TodayCard
          key={cardKey(view.years)}
          date={date}
          years={view.years}
          seen={view.seen === true}
          firstScreenShown={firstScreenShown}
        />
      )}
      {view.empty && <p className="text-fg-muted">{t('onThisDay.nothing')}</p>}
      {view.failure && <Failed message={view.failure} onRetry={retry} />}
    </>
  );
}

const cardPlace = 'flex w-3/4 max-w-78 shrink-0 snap-start flex-col justify-center';

function CardSkeleton() {
  return (
    <div aria-hidden className="flex flex-col gap-2">
      <Skeleton className="aspect-[4/5] w-full rounded-card" />
      <Skeleton className="h-4 w-24 rounded-full" />
    </div>
  );
}

interface TodayCardProps extends TodayProps {
  years: YearGroup[];
  seen: boolean;
}

function TodayCard({ date, years, seen, firstScreenShown }: TodayCardProps) {
  const { t } = useTranslation();
  const card = useTodayCard(date, years, seen, firstScreenShown);
  return (
    <ThumbnailLink
      to="/day/$date"
      params={{ date }}
      search={{ year: card.newestYear }}
      resetScroll={false}
      aria-busy={card.opening}
      onClick={card.tap}
      {...card.focusProps}
      look={() => 'rounded-card outline-none'}
      face={(state) => (
        <FlashbackCard
          name={t('onThisDay.title')}
          spoken={card.spoken}
          pictures={card.pictures}
          busy={card.opening}
          state={state}
          away={card.away}
          landing={card.landing}
        />
      )}
    />
  );
}
