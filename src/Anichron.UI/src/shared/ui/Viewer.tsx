import { Pause, Play } from 'lucide-react';
import {
  AnimatePresence,
  domMax,
  LazyMotion,
  m,
  MotionConfig,
  type MotionStyle,
} from 'motion/react';
import { type ComponentProps, type ReactNode, type Ref, useState } from 'react';
import { useTranslation } from 'react-i18next';
import type { MemoryKind } from '../memory-kinds';
import type { LiveState } from '../playback';
import type { Toasts as ToastQueue } from '../toasts';
import { type Pull, useSwipe } from '../use-swipe';
import { useZonePress } from '../use-zone-press';
import {
  chromeOf,
  type Circle,
  createGestures,
  type Gestures,
  type Sequence,
  type Tap,
} from '../viewer';
import { CloseButton } from './CloseButton';
import { MemoryImage } from './MemoryImage';
import { motionTiming } from './motion-timing';
import { LiveButton, Sound } from './PlayerControls';
import { Toasts } from './Toast';

interface CurrentSlot extends Omit<ComponentProps<typeof MemoryImage>, 'className'> {
  key: number | string;
  image: 'picture' | 'poster' | null;
}

export interface Still {
  key: string;
  name: ReturnType<MemoryKind['name']>;
  blurhash: ComponentProps<typeof MemoryImage>['blurhash'];
  src: string | null;
}

interface VideoEvents {
  ref: Ref<HTMLVideoElement>;
  onCanPlay: () => void;
  onPlaying: () => void;
  onWaiting: () => void;
  onEnded: () => void;
  onError: () => void;
}

interface ViewerProps {
  sequence: Sequence;
  current: CurrentSlot;
  neighbours: { previous: Still | null; next: Still | null };
  neighbourTops?: { previous: ReactNode; next: ReactNode };
  video: { events: VideoEvents; shown: boolean; next: string | null };
  failed: boolean;
  live: { shown: boolean; state: LiveState; play: () => void };
  sound: ComponentProps<typeof Sound>;
  controls: 'visible' | 'hidden';
  circle: Circle | null;
  segments?: ReactNode;
  title: ReactNode;
  extra?: ReactNode;
  pill: ReactNode;
  overlay?: ReactNode;
  toasts?: ToastQueue;
  close: () => void;
  closeFocused?: boolean;
  growing?: boolean;
  onCard?: (card: HTMLDivElement | null) => void;
  pull?: Pull;
  sliding?: boolean;
  children?: ReactNode;
}

type TopProps = Pick<
  ViewerProps,
  'segments' | 'title' | 'live' | 'controls' | 'extra' | 'close' | 'closeFocused' | 'growing'
> & { top?: ReturnType<typeof useSwipe>['top'] };

type ChromeProps = TopProps &
  Pick<ViewerProps, 'circle' | 'pill' | 'sound'> & { bar?: ReturnType<typeof useSwipe>['bar'] };

export function Viewer({ onCard, ...props }: ViewerProps) {
  const [gestures] = useState(() => createGestures(props.sequence));
  const swipe = useSwipe(gestures, props.pull);
  return (
    <LazyMotion features={domMax} strict>
      <MotionConfig reducedMotion="user">
        <m.div style={swipe.backdrop} className="absolute inset-0 bg-player" />
        <m.div
          ref={onCard}
          onPanStart={swipe.onPanStart}
          onPan={swipe.onPan}
          onPanEnd={swipe.onPanEnd}
          style={swipe.card}
          data-sliding={props.sliding}
          className="absolute inset-0 overflow-hidden select-none [-webkit-touch-callout:none] data-[sliding=true]:pointer-events-none"
        >
          <m.div style={swipe.fill} className="absolute inset-0 bg-player" />
          <m.div style={swipe.track} className="absolute inset-0">
            <Track {...props} />
            {props.overlay}
          </m.div>
          <Zones gestures={gestures} />
          <ViewerChrome {...props} bar={swipe.bar} top={swipe.top} />
        </m.div>
        {props.children}
        {props.toasts && <Toasts toasts={props.toasts} inPlayer />}
      </MotionConfig>
    </LazyMotion>
  );
}

function ViewerChrome(props: ChromeProps) {
  return (
    <>
      <ViewerTop {...props} />
      <div
        style={{ visibility: props.controls, ...chromeOf(props.growing) }}
        className="transition-opacity"
      >
        <ViewerCircle circle={props.circle} />
        <ViewerBar style={props.bar}>{props.pill}</ViewerBar>
        <Sound {...props.sound} />
      </div>
    </>
  );
}

interface BarProps {
  style?: ChromeProps['bar'];
  children: ReactNode;
}

export function ViewerBar({ style, children }: BarProps) {
  return (
    <m.div
      style={style as MotionStyle}
      data-floating="player"
      className="absolute inset-x-0 bottom-(--player-pill-bottom) mx-auto flex w-fit gap-2 rounded-full p-1 opacity-(--bar-opacity) player-glass"
    >
      {children}
    </m.div>
  );
}

function Track({
  current: { key, ...current },
  neighbours,
  neighbourTops,
  video,
  failed,
}: ViewerProps) {
  const { t } = useTranslation();
  return (
    <>
      <Picture key={key} {...current} />
      <video
        {...video.events}
        hidden={!video.shown}
        aria-hidden
        muted
        playsInline
        className="absolute inset-0 size-full object-contain"
      />
      {video.next && (
        <video key={video.next} src={video.next} preload="auto" hidden aria-hidden muted />
      )}
      {failed && (
        <p className="absolute inset-x-4 top-1/2 -translate-y-1/2 text-center font-semibold">
          {t('viewer.failed')}
        </p>
      )}
      <Neighbours neighbours={neighbours} tops={neighbourTops} />
    </>
  );
}

function Picture({ image, src, onDecoded, onFailed, ...memory }: Omit<CurrentSlot, 'key'>) {
  const className = 'absolute inset-0';
  if (image === 'poster') return <MemoryImage {...memory} src={src} className={className} />;
  return (
    <MemoryImage
      {...memory}
      src={image && src}
      onDecoded={onDecoded}
      onFailed={onFailed}
      className={className}
    />
  );
}

function Neighbours({
  neighbours,
  tops,
}: Pick<ViewerProps, 'neighbours'> & { tops?: ViewerProps['neighbourTops'] }) {
  return (
    <>
      <Neighbour still={neighbours.previous} top={tops?.previous} className="-translate-x-full" />
      <Neighbour still={neighbours.next} top={tops?.next} className="translate-x-full" />
    </>
  );
}

interface NeighbourProps {
  still: Still | null;
  top: ReactNode;
  className: string;
}

function Neighbour({ still, top, className }: NeighbourProps) {
  const { t } = useTranslation();
  if (!still) return null;
  return (
    <div key={still.key} inert aria-hidden className={`absolute inset-0 ${className}`}>
      <MemoryImage
        label={t(still.name)}
        blurhash={still.blurhash}
        src={still.src}
        className="absolute inset-0"
      />
      {top}
    </div>
  );
}

function Zones({ gestures }: { gestures: Gestures }) {
  const { t } = useTranslation();
  return (
    <div className="absolute inset-0 flex">
      <Zone label={t('viewer.previous')} gestures={gestures} move="previous" />
      <Middle gestures={gestures} move="middle" />
      <Zone label={t('viewer.next')} gestures={gestures} move="next" />
    </div>
  );
}

interface PressZoneProps {
  gestures: Gestures;
  move: Tap;
}

function Zone({ label, gestures, move }: PressZoneProps & { label: string }) {
  return (
    <button
      type="button"
      aria-label={label}
      {...useZonePress(gestures, move)}
      tabIndex={-1}
      className="h-full flex-1 outline-none focus-visible:focus-ring-inset"
    />
  );
}

function Middle({ gestures, move }: PressZoneProps) {
  return <div {...useZonePress(gestures, move)} aria-hidden className="h-full flex-1" />;
}

export function ViewerTop({
  segments,
  title,
  live,
  controls,
  extra,
  close,
  closeFocused,
  growing,
  top,
}: TopProps) {
  return (
    <m.div
      style={{ ...chromeOf(growing), ...top }}
      className="pointer-events-none absolute inset-x-0 top-0 flex flex-col gap-1 bg-linear-to-b from-player/60 px-2 pt-[calc(env(safe-area-inset-top)+0.5rem)] pb-6 transition-opacity"
    >
      {segments}
      <div className="flex items-start">
        <div className="flex min-w-0 flex-1 flex-col items-start">
          {title}
          <LiveButton shown={live.shown} live={live.state} play={live.play} />
        </div>
        <div style={{ visibility: controls }} className="pointer-events-auto flex">
          {extra}
          <CloseButton close={close} focusOnOpen={closeFocused} />
        </div>
      </div>
    </m.div>
  );
}

const circleIcons = { loading: Pause, paused: Pause, resumed: Play };

function ViewerCircle({ circle }: { circle: Circle | null }) {
  const Icon = circle && circleIcons[circle];
  return (
    <AnimatePresence>
      {Icon && (
        <m.div
          key="circle"
          exit={{ opacity: 0, transition: { duration: motionTiming().seconds('duration-fast') } }}
          aria-hidden
          data-circle={circle}
          className="group pointer-events-none absolute inset-0 m-auto flex size-20 items-center justify-center rounded-full bg-player/40"
        >
          <span className="absolute -inset-px hidden live-ring rounded-full group-data-[circle=loading]:block" />
          <Icon className="size-1/2" />
        </m.div>
      )}
    </AnimatePresence>
  );
}
