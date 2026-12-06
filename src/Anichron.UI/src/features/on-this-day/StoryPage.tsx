import { useMutation, useQuery } from '@tanstack/react-query';
import { domMax, LazyMotion, m } from 'motion/react';
import type { ReactNode } from 'react';
import { getRouteApi, Navigate, useRouter } from '@tanstack/react-router';
import { Layers } from 'lucide-react';
import { Button } from 'react-aria-components';
import { useTranslation } from 'react-i18next';
import type { Day, YearGroup } from '../../api/flashbacks';
import { BurstDetails } from './BurstDetails';
import { otherFrames } from './burst';
import { CloseButton, roundButton } from '../../shared/ui/CloseButton';
import { dayQuery, interactionOf, localDate, seenMutation, utcDay, yearsAgo } from './day';
import type { DayView } from './day-view';
import { Failed } from '../../shared/ui/Failed';
import { MemoryActions } from './MemoryActions';
import { PlayerDialog } from '../../shared/ui/PlayerDialog';
import { PauseButton } from '../../shared/ui/PlayerControls';
import { Viewer } from '../../shared/ui/Viewer';
import { segmentState } from './story';
import { useCover } from './use-cover';
import { useCard, useEntrance } from './use-entrance';
import { useFallbackHidden } from './use-opening';
import { useInteractions } from './use-interactions';
import { usePlayedDayView } from './use-played-day-view';
import { useStory } from './use-story';
import { useYearTransitionEnabled } from './use-year-preference';

const story = getRouteApi('/signed-in/shell/on-this-day/day/$date');

export function StoryPage() {
  const { t } = useTranslation();
  const { date } = story.useParams();
  const { year } = story.useSearch();
  const { api, back, transitions } = useRouter().options.context;
  const day = useQuery({ ...dayQuery(api, date), refetchOnMount: false });
  const state = usePlayedDayView(day);
  const hidden = useFallbackHidden(date, year, Boolean(state.failure));
  const close = () => {
    back.to('/');
  };
  return (
    <PlayerDialog
      label={t('story.title', {
        date: utcDay(date),
        formatParams: { date: { month: 'long', day: 'numeric', timeZone: 'UTC' } },
      })}
      layer="story"
      close={close}
    >
      {state.years ? (
        <Player date={date} year={year} years={state.years} day={day.data as Day} close={close} />
      ) : (
        <Fallback
          state={state}
          hidden={hidden}
          failed={transitions.failed}
          close={close}
          retry={() => void day.refetch()}
        />
      )}
    </PlayerDialog>
  );
}

interface FallbackProps {
  state: DayView;
  hidden: boolean;
  failed: () => void;
  close: () => void;
  retry: () => void;
}

function Fallback({ state, hidden, ...shown }: FallbackProps) {
  return (
    <>
      {state.empty && <Navigate to="/" replace />}
      {!hidden && <ShownFallback failure={state.failure} {...shown} />}
    </>
  );
}

interface ShownFallbackProps extends Omit<FallbackProps, 'state' | 'hidden'> {
  failure: DayView['failure'];
}

function ShownFallback({ failure, failed, close, retry }: ShownFallbackProps) {
  return (
    <div className="absolute inset-0 bg-player">
      {failure && (
        <div ref={failed} className="p-4 pt-16">
          <Failed message={failure} onRetry={retry} />
        </div>
      )}
      <div className="absolute top-[calc(env(safe-area-inset-top)+0.75rem)] right-2">
        <CloseButton close={close} />
      </div>
    </div>
  );
}

interface PlayerProps {
  date: string;
  year: number;
  years: YearGroup[];
  day: Day;
  close: () => void;
}

function Player({ date, year, years, day, close }: PlayerProps) {
  const { t } = useTranslation();
  const isToday = date === localDate();
  const { api, queryClient, transitions } = useRouter().options.context;
  const { mutate: markSeen } = useMutation(seenMutation(api, queryClient, date));
  const entrance = useEntrance(date, year);
  const story = useStory(
    years,
    year,
    close,
    () => {
      markSeen();
    },
    entrance.growing,
  );
  const { state, group, memory, segments, name, pause, sound, transitionYear } = story;
  const cover = useCover(memory);
  const interactions = useInteractions(date, { ...story, memory: cover });
  const card = useCard(date, year, story.picture);
  return (
    <>
      <Growth entrance={entrance} landed={story.landed}>
        <Viewer
          landing={entrance.growing}
          onCard={card}
          pull={transitions}
          sequence={story.sequence}
          current={{
            key: state.visit,
            label: t('story.memory', { ...name, kind: t(name.kind) }),
            blurhash: story.blurhash,
            image: story.image,
            src: story.source(cover.proxies.preview),
            standIn: story.standIn,
            onDecoded: story.mediaReady,
            onFailed: story.mediaFailed,
          }}
          neighbours={story.neighbours}
          video={{ events: story.videoEvents, shown: story.video, next: story.nextVideo }}
          failed={story.failed}
          live={{ shown: story.liveButton, state: story.live, play: story.replay }}
          sound={{ ...sound, toggle: story.toggleSound }}
          controls={story.controls}
          circle={story.circle}
          segments={
            <Segments
              key={state.visit}
              count={segments.count}
              current={segments.current}
              ended={state.ended}
              duration={story.duration}
              running={state.running}
            />
          }
          title={
            <div className="flex flex-col text-small font-semibold">
              <p>
                {t('story.title', {
                  date: utcDay(date),
                  formatParams: { date: { month: 'long', day: 'numeric', timeZone: 'UTC' } },
                })}
              </p>
              <p role="status">
                {isToday
                  ? t('onThisDay.yearsAgoToday', yearsAgo(date, group.year))
                  : t('onThisDay.yearsAgo', yearsAgo(date, group.year))}
              </p>
            </div>
          }
          extra={<PauseButton label={pause} toggle={story.togglePause} focusOnOpen />}
          pill={
            <MemoryActions
              interaction={interactionOf(day, cover)}
              onToggle={interactions.toggle}
              onHide={interactions.hide}
            />
          }
          overlay={<BurstEntryButton count={otherFrames(cover)} onPress={story.sequence.middle} />}
          toasts={interactions.toasts}
          close={close}
        >
          <BurstDetails
            open={state.details}
            cover={cover}
            close={story.closeDetails}
            interactions={interactions}
          />
        </Viewer>
      </Growth>
      <YearTransitionOverlay transitionYear={transitionYear} />
    </>
  );
}

interface GrowthProps {
  entrance: ReturnType<typeof useEntrance>;
  landed: () => void;
  children: ReactNode;
}

function Growth({ entrance, landed, children }: GrowthProps) {
  return (
    <LazyMotion features={domMax} strict>
      <m.div
        {...entrance.motion}
        onAnimationComplete={entrance.landing(landed)}
        data-entrance={entrance.entrance}
        className="absolute inset-0 data-[entrance=fade]:transition-opacity data-[entrance=fade]:duration-300 data-[entrance=grow]:origin-top-left data-[entrance=fade]:starting:opacity-0"
      >
        {children}
        {entrance.tapped && (
          <img
            src={entrance.tapped}
            alt=""
            aria-hidden
            style={{ opacity: entrance.tappedOpacity }}
            className="pointer-events-none absolute inset-0 size-full object-cover transition-opacity duration-200"
          />
        )}
      </m.div>
    </LazyMotion>
  );
}

function BurstEntryButton({ count, onPress }: { count: number; onPress: () => void }) {
  const { t } = useTranslation();
  if (!count) return null;
  return (
    <Button
      aria-label={t('story.openBurst')}
      onPress={onPress}
      className={`${roundButton} absolute right-2 bottom-[calc(env(safe-area-inset-bottom)+1.75rem)] player-glass`}
    >
      <Layers aria-hidden className="size-6" />
    </Button>
  );
}

function YearTransitionOverlay({ transitionYear }: { transitionYear: number | null }) {
  const enabled = useYearTransitionEnabled();
  if (!enabled || transitionYear === null) return null;
  return <YearOverlay key={transitionYear} year={transitionYear} />;
}

function YearOverlay({ year }: { year: number }) {
  return (
    <m.div
      initial={{ opacity: 1 }}
      animate={{ opacity: 0 }}
      transition={{ delay: 0.2, duration: 0.4 }}
      className="bg-black/50 pointer-events-none fixed inset-0 z-[30] flex items-center justify-center"
    >
      <p className="text-white text-[4rem] font-bold tabular-nums">{year}</p>
    </m.div>
  );
}

interface SegmentsProps {
  count: number;
  current: number;
  ended: boolean;
  duration: number;
  running: boolean;
}

function Segments({ count, current, ended, duration, running }: SegmentsProps) {
  return (
    <ol aria-hidden className="flex gap-1">
      {Array.from({ length: count }, (_, index) => (
        <li key={index} className="h-0.5 flex-1 overflow-hidden rounded-full bg-on-player/40">
          <span
            style={{
              animationDuration: `${String(duration)}ms`,
              animationPlayState: running ? 'running' : 'paused',
            }}
            data-state={segmentState(index, current, ended)}
            className="block h-full origin-left bg-on-player data-[state=next]:scale-x-0 data-[state=playing]:animate-story-fill data-[state=seen]:scale-x-100"
          />
        </li>
      ))}
    </ol>
  );
}
