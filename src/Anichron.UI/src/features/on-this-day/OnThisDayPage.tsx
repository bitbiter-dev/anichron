import { Link, Outlet } from '@tanstack/react-router';
import { useTranslation } from 'react-i18next';
import type { YearGroup } from '../../api/flashbacks';
import { cardKey, type DayView } from './day-view';
import { useClosing, useShrinking } from './use-closing';
import type { Closing as ClosingRecord } from './transitions';
import { useDayView } from './use-day-view';
import { dayTitleFormat, utcDay } from './day';
import { Failed } from '../../shared/ui/Failed';
import { Skeleton } from '../../shared/ui/Skeleton';
import { seenPicture } from '../../shared/ui/DayCircle';
import { ProxyImage } from '../../shared/ui/ProxyImage';
import { RecentDays } from './RecentDays';
import { Ring } from '../../shared/ui/Ring';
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
        <h1 className="text-title font-semibold">
          {t('onThisDay.titleDate', {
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
  const play = useShrinking(closing);
  return (
    <div
      ref={play}
      aria-hidden
      data-closing
      className="pointer-events-none fixed inset-0 z-20 origin-top-left bg-player"
    >
      {closing.image && <img src={closing.image} alt="" className="size-full object-contain" />}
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
      <Today date={today} firstScreenShown={!tray.loading} />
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
    <div
      aria-busy={loading}
      className="flex min-h-[calc(var(--spacing)*40*4/3)] flex-col justify-center"
    >
      {loading && <CardSkeleton />}
      <Day date={date} view={view} retry={retry} firstScreenShown={firstScreenShown && !loading} />
    </div>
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

function CardSkeleton() {
  return (
    <div aria-hidden>
      <Skeleton className="aspect-[3/4] w-40 rounded-card" />
    </div>
  );
}

interface TodayCardProps extends TodayProps {
  years: YearGroup[];
  seen: boolean;
}

function TodayCard({ date, years, seen, firstScreenShown }: TodayCardProps) {
  const card = useTodayCard(date, years, seen, firstScreenShown);
  return (
    <Link
      to="/day/$date"
      params={{ date }}
      search={{ year: card.newestYear }}
      resetScroll={false}
      aria-busy={card.opening}
      aria-label={card.label}
      onClick={card.tap}
      data-seen={seen || undefined}
      {...card.focusProps}
      className="group self-start rounded-card outline-none [-webkit-touch-callout:none] focus-visible:focus-ring"
    >
      <div
        data-thumbnail
        className="relative aspect-[3/4] w-40 overflow-hidden rounded-card bg-surface-raised outline-accent group-aria-busy:outline-2 group-aria-busy:-outline-offset-2"
      >
        {card.pictures.map(({ key, source, shown }) => (
          <span
            key={key}
            data-shown={shown}
            className="absolute inset-0 opacity-0 transition-opacity duration-(--duration-crossfade) data-shown:opacity-100"
          >
            <ProxyImage src={source} className={`size-full object-cover ${seenPicture}`} />
          </span>
        ))}
        <Ring className="inset-0 m-auto hidden size-8 group-aria-busy:block" />
      </div>
    </Link>
  );
}
