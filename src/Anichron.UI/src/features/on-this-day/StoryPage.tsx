import { useMutation, useQuery } from '@tanstack/react-query';
import { domMax, LazyMotion, m } from 'motion/react';
import type { ComponentProps, ReactNode } from 'react';
import { getRouteApi, Navigate, useRouter } from '@tanstack/react-router';
import { Layers } from 'lucide-react';
import { Button } from 'react-aria-components';
import { useTranslation } from 'react-i18next';
import type { Day, YearGroup } from '../../api/flashbacks';
import { BurstDetails } from './BurstDetails';
import { otherFrames } from './burst';
import { CloseButton, roundButton } from '../../shared/ui/CloseButton';
import { dayQuery, interactionOf, localDate, seenMutation, storyTitle, yearsAgo } from './day';
import type { DayView } from './day-view';
import { Failed } from '../../shared/ui/Failed';
import { MemoryActions } from './MemoryActions';
import { PlayerDialog } from '../../shared/ui/PlayerDialog';
import { PauseButton } from '../../shared/ui/PlayerControls';
import { MemoryImage } from '../../shared/ui/MemoryImage';
import { Push } from '../../shared/ui/Push';
import { Toasts } from '../../shared/ui/Toast';
import {
  type Still,
  Viewer,
  ViewerBar,
  ViewerControls,
  ViewerStill,
  ViewerTop,
} from '../../shared/ui/Viewer';
import type { ViewerHandle } from '../../shared/viewer';
import type { StorySequence } from './navigation';
import type { SegmentState } from './story';
import { useCover } from './use-cover';
import { tappedOpacity, useCard, useEntrance } from './use-entrance';
import { useFallbackHidden } from './use-opening';
import { useInteractions } from './use-interactions';
import { usePlayedDayView } from './use-played-day-view';
import { useStory } from './use-story';
import { useStoryChrome } from './use-story-chrome';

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
    <PlayerDialog label={storyTitle(t, date)} layer="story" close={close}>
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
  const { api, queryClient } = useRouter().options.context;
  const { mutate: markSeen } = useMutation(seenMutation(api, queryClient, date));
  const entrance = useEntrance(date, year);
  const story = useStory(
    years,
    year,
    close,
    () => {
      markSeen();
    },
    entrance.grows,
  );
  const { state, group, memory, name, pause, sound, leaving } = story;
  const cover = useCover(memory);
  const interactions = useInteractions(date, { ...story, memory: cover });
  const card = useCard(date, year, story.picture);
  return (
    <Push
      leaving={
        leaving && {
          key: leaving.still.key,
          direction: leaving.direction,
          frame: <Leaving leaving={leaving} date={date} isToday={isToday} pause={pause} />,
          bar: <LeavingBar memory={leaving.memory} day={day} />,
        }
      }
      done={story.slid}
    >
      <Growth
        entrance={entrance}
        growing={state.growing}
        sliding={leaving !== null}
        landed={story.landed}
      >
        <Viewer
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
          neighbours={{
            previous: neighbourOf(
              story.neighbours.previous,
              <NeighbourTop
                top={story.neighbourTops.previous}
                date={date}
                isToday={isToday}
                pause={pause}
              />,
            ),
            next: neighbourOf(
              story.neighbours.next,
              <NeighbourTop
                top={story.neighbourTops.next}
                date={date}
                isToday={isToday}
                pause={pause}
              />,
            ),
          }}
          video={{ events: story.videoEvents, shown: story.video, next: story.nextVideo }}
          failed={story.failed}
          overlay={<BurstEntryButton count={otherFrames(cover)} onPress={story.openDetails} />}
          chrome={(handle) => (
            <StoryChrome
              handle={handle}
              growing={state.growing}
              sequence={story.sequence}
              onCard={card}
              top={{
                title: <StoryTitle date={date} year={group.year} isToday={isToday} />,
                live: { shown: story.liveButton, state: story.live, play: story.replay },
                controls: story.controls,
                extra: <PauseButton label={pause} toggle={story.togglePause} focusOnOpen />,
                close,
                children: (
                  <Segments
                    key={state.visit}
                    states={story.segments}
                    duration={story.duration}
                    running={state.running}
                  />
                ),
              }}
              controls={{
                controls: story.controls,
                circle: story.circle,
                sound: { ...sound, toggle: story.toggleSound },
                pill: (
                  <MemoryActions
                    interaction={interactionOf(day, cover)}
                    onToggle={interactions.toggle}
                    onHide={interactions.hide}
                  />
                ),
              }}
            />
          )}
        >
          <BurstDetails
            open={state.details}
            cover={cover}
            close={story.closeDetails}
            interactions={interactions}
          />
          <Toasts toasts={interactions.toasts} inPlayer />
        </Viewer>
      </Growth>
    </Push>
  );
}

interface StoryChromeProps {
  handle: ViewerHandle;
  growing: boolean;
  sequence: StorySequence;
  onCard: Parameters<typeof useStoryChrome>[3];
  top: Omit<ComponentProps<typeof ViewerTop>, 'style' | 'ref'>;
  controls: Omit<ComponentProps<typeof ViewerControls>, 'style' | 'barStyle'>;
}

function StoryChrome({ handle, growing, sequence, onCard, top, controls }: StoryChromeProps) {
  const { registers, ...styles } = useStoryChrome(handle, growing, sequence, onCard);
  return (
    <>
      <ViewerTop {...top} ref={registers} style={styles.top} />
      <ViewerControls {...controls} style={styles.controls} barStyle={styles.bar} />
    </>
  );
}

function neighbourOf(still: Still | null, top: ReactNode) {
  return (
    still && (
      <ViewerStill key={still.key} still={still}>
        {top}
      </ViewerStill>
    )
  );
}

interface StoryTitleProps {
  date: string;
  year: number;
  isToday: boolean;
}

function StoryTitle({ date, year, isToday }: StoryTitleProps) {
  const { t } = useTranslation();
  return (
    <div className="flex flex-col text-small font-semibold">
      <p>{storyTitle(t, date)}</p>
      <p role="status">
        {isToday
          ? t('onThisDay.yearsAgoToday', yearsAgo(date, year))
          : t('onThisDay.yearsAgo', yearsAgo(date, year))}
      </p>
    </div>
  );
}

function inactive() {
  return undefined;
}

type FrozenTopValue = NonNullable<ReturnType<typeof useStory>['neighbourTops']['next']>;

interface FrozenTopProps extends Omit<StoryTitleProps, 'year'> {
  top: FrozenTopValue;
  pause: ReturnType<typeof useStory>['pause'];
}

function FrozenTop({ top, date, isToday, pause }: FrozenTopProps) {
  return (
    <ViewerTop
      title={<StoryTitle date={date} year={top.year} isToday={isToday} />}
      live={{ shown: top.live, state: 'still', play: inactive }}
      controls="visible"
      extra={<PauseButton label={pause} toggle={inactive} />}
      close={inactive}
    >
      <Segments states={top.segments} duration={0} running={false} />
    </ViewerTop>
  );
}

function NeighbourTop({
  top,
  ...props
}: Omit<FrozenTopProps, 'top'> & { top: FrozenTopValue | null }) {
  if (!top) return null;
  return <FrozenTop top={top} {...props} />;
}

interface LeavingProps extends Omit<FrozenTopProps, 'top'> {
  leaving: NonNullable<ReturnType<typeof useStory>['leaving']>;
}

function Leaving({ leaving, ...props }: LeavingProps) {
  const { t } = useTranslation();
  return (
    <div className="absolute inset-0 bg-player">
      <MemoryImage
        label={t(leaving.still.name)}
        blurhash={leaving.still.blurhash}
        src={leaving.still.src}
        className="absolute inset-0"
      />
      <FrozenTop top={leaving} {...props} />
    </div>
  );
}

function LeavingBar({ memory, day }: { memory: LeavingProps['leaving']['memory']; day: Day }) {
  const cover = useCover(memory);
  return (
    <ViewerBar>
      <MemoryActions
        interaction={interactionOf(day, cover)}
        onToggle={() => inactive}
        onHide={inactive}
      />
    </ViewerBar>
  );
}

interface GrowthProps {
  entrance: ReturnType<typeof useEntrance>;
  growing: boolean;
  sliding: boolean;
  landed: () => void;
  children: ReactNode;
}

function Growth({ entrance, growing, sliding, landed, children }: GrowthProps) {
  return (
    <LazyMotion features={domMax} strict>
      <m.div
        {...entrance.motion}
        onAnimationComplete={landed}
        data-entrance={entrance.entrance}
        data-sliding={sliding}
        className="absolute inset-0 data-[entrance=fade]:transition-opacity data-[entrance=fade]:duration-(--duration-story-fade) data-[entrance=grow]:origin-top-left data-[sliding=true]:pointer-events-none data-[entrance=fade]:starting:opacity-0"
      >
        {children}
        {entrance.tapped && (
          <img
            src={entrance.tapped}
            alt=""
            aria-hidden
            style={{ opacity: tappedOpacity(growing) }}
            className="pointer-events-none absolute inset-0 size-full object-cover transition-opacity duration-(--duration-picture-crossfade)"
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

interface SegmentsProps {
  states: readonly SegmentState[];
  duration: number;
  running: boolean;
}

function Segments({ states, duration, running }: SegmentsProps) {
  return (
    <ol aria-hidden className="flex gap-1">
      {states.map((state, index) => (
        <li key={index} className="h-0.5 flex-1 overflow-hidden rounded-full bg-on-player/40">
          <span
            style={{
              animationDuration: `${String(duration)}ms`,
              animationPlayState: running ? 'running' : 'paused',
            }}
            data-state={state}
            className="block h-full origin-left bg-on-player data-[state=next]:scale-x-0 data-[state=playing]:animate-story-fill data-[state=seen]:scale-x-100"
          />
        </li>
      ))}
    </ol>
  );
}
