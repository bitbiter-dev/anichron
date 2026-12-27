import { Pause, Play } from 'lucide-react';
import {
  AnimatePresence,
  domMax,
  LazyMotion,
  m,
  MotionConfig,
  type MotionStyle,
} from 'motion/react';
import {
  Children,
  type ComponentProps,
  type CSSProperties,
  type ReactNode,
  type Ref,
  useRef,
  useState,
} from 'react';
import { useTranslation } from 'react-i18next';
import type { MemoryKind } from '../memory-kinds';
import type { LiveState } from '../playback';
import { useSwipe } from '../use-swipe';
import { useZonePress } from '../use-zone-press';
import {
  type Circle,
  createGestures,
  type Gestures,
  type Sequence,
  type Step,
  type Tap,
  type ViewerHandle,
} from '../viewer';
import { CloseButton } from './CloseButton';
import { MemoryImage } from './MemoryImage';
import { motionTiming } from './motion-timing';
import { BurstBadge, type BurstBadgeProps, LiveButton, Sound } from './PlayerControls';
import { focusVariantOf, tv } from './tv';
import { mergeProps } from 'react-aria/mergeProps';
import { useFocusRing } from 'react-aria/useFocusRing';

interface CurrentSlot extends Omit<ComponentProps<typeof MemoryImage>, 'className'> {
  key: number | string;
  image: 'picture' | 'poster' | null;
}

export interface Still {
  key: string;
  name: ReturnType<MemoryKind['name']>;
  blurhash: ComponentProps<typeof MemoryImage>['blurhash'];
  src: string | null;
  ratio: number | null;
}

interface Neighbour {
  ratio: number | null;
  picture: ReactNode;
}

type Neighbours = Record<Step, Neighbour | null>;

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
  neighbours: Neighbours;
  beyond?: Neighbours;
  video: { events: VideoEvents; shown: boolean; next: string | null };
  failed: boolean;
  overlay?: ReactNode;
  chrome: (handle: ViewerHandle) => ReactNode;
  children?: ReactNode;
}

export function Viewer({ chrome, ...props }: ViewerProps) {
  const [gestures] = useState(() => createGestures(props.sequence));
  const track = useRef<HTMLDivElement>(null);
  const swipe = useSwipe(gestures, track);
  const card = useRef<HTMLDivElement>(null);
  const [cardOf] = useState(() => () => card.current);
  return (
    <LazyMotion features={domMax} strict>
      <MotionConfig reducedMotion="user">
        <m.div style={swipe.backdrop} className="absolute inset-0 bg-player" />
        <m.div
          ref={card}
          onPanStart={swipe.onPanStart}
          onPan={swipe.onPan}
          onPanEnd={swipe.onPanEnd}
          style={swipe.card}
          data-viewer
          className="absolute inset-0 overflow-hidden"
        >
          <m.div style={swipe.fill} className="absolute inset-0 bg-player" />
          <m.div ref={track} style={swipe.track} className={trackStyles}>
            <Track {...props} />
            {props.overlay}
          </m.div>
          <Zones gestures={gestures} />
          {chrome({ track: swipe.track.x, card: cardOf, dims: swipe.dims })}
        </m.div>
        {props.children}
      </MotionConfig>
    </LazyMotion>
  );
}

interface ControlsProps {
  controls: 'visible' | 'hidden';
  circle: Circle | null;
  pill?: ReactNode;
  sound: ComponentProps<typeof Sound>;
  fixed?: ReactNode;
  slot?: ReactNode;
  style?: CSSProperties;
  barStyle?: MotionStyle;
}

export function ViewerControls({
  controls,
  circle,
  pill,
  sound,
  fixed,
  slot,
  style,
  barStyle = { '--bar-opacity': 1 } as MotionStyle,
}: ControlsProps) {
  return (
    <div style={{ visibility: controls, ...style }} className="transition-opacity">
      <ViewerCircle circle={circle} />
      {fixed}
      {slot ? (
        <SlotRow slot={slot} style={barStyle}>
          {pill}
        </SlotRow>
      ) : (
        pill && <ViewerBar style={barStyle}>{pill}</ViewerBar>
      )}
      <Sound {...sound} />
    </div>
  );
}

function SlotRow({ slot, style, children }: BarProps & { slot: ReactNode }) {
  return (
    <div
      data-slot
      className="pointer-events-none absolute slot-row bottom-(--player-pill-bottom) flex"
    >
      <ViewerBar
        style={{ ...style, '--actions': Children.count(children) } as MotionStyle}
        place="row"
      >
        {children}
      </ViewerBar>
      <div className="pointer-events-auto ml-auto shrink-0">{slot}</div>
    </div>
  );
}

const barStyles = tv({
  base: 'flex gap-(--player-action-gap) rounded-full p-(--pill-padding) opacity-(--bar-opacity) player-glass',
  variants: {
    place: {
      centre: 'absolute inset-x-0 bottom-(--player-pill-bottom) mx-auto w-fit',
      row: 'pointer-events-auto w-(--pill-width) slot-row-pill [--pill-width:calc(var(--actions)*var(--player-action)+(var(--actions)-1)*var(--player-action-gap)+2*var(--pill-padding))]',
    },
  },
});

interface BarProps {
  style?: MotionStyle;
  place?: 'centre' | 'row';
  children: ReactNode;
}

export function ViewerBar({ style, place = 'centre', children }: BarProps) {
  return (
    <m.div style={style} data-floating="player" className={barStyles({ place })}>
      {children}
    </m.div>
  );
}

const trackStyles = '@container absolute inset-0 [--frame:calc(80cqw-1rem)]';

const boxStyles = tv({
  base: 'absolute inset-0',
  variants: { edges: { true: 'mx-auto max-w-(--frame)' } },
});

function Track({
  current: { key, ...current },
  neighbours,
  beyond,
  video,
  failed,
}: Omit<ViewerProps, 'chrome'>) {
  const { t } = useTranslation();
  return (
    <>
      <div data-hides className={boxStyles({ edges: beyond !== undefined })}>
        <Picture key={key} {...current} />
        <video
          {...video.events}
          hidden={!video.shown}
          aria-hidden
          muted
          playsInline
          controls={false}
          className="absolute inset-0 size-full object-contain"
        />
      </div>
      {video.next && (
        <video key={video.next} src={video.next} preload="auto" hidden aria-hidden muted />
      )}
      {failed && (
        <p className="absolute inset-x-4 top-1/2 -translate-y-1/2 text-center font-semibold">
          {t('viewer.failed')}
        </p>
      )}
      <Beside step="previous" neighbours={neighbours} beyond={beyond} />
      <Beside step="next" neighbours={neighbours} beyond={beyond} />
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

const neighbourStyles = tv({
  base: 'absolute top-0 h-full',
  variants: {
    edges: {
      true: 'w-(--frame) [--near:calc(50%+40cqw)]',
      false: 'w-full [--near:100%]',
    },
    shaped: { true: '' },
    step: { previous: 'right-(--near)', next: 'left-(--near)' },
  },
  compoundVariants: [{ edges: true, shaped: true, class: 'w-auto max-w-(--frame)' }],
});

interface BesideProps extends Pick<ViewerProps, 'neighbours' | 'beyond'> {
  step: Step;
}

function Beside({ step, neighbours, beyond }: BesideProps) {
  const neighbour = neighbours[step];
  if (!neighbour) return null;
  return (
    <div inert aria-hidden data-neighbour={step} {...boxOf(neighbour, step, beyond !== undefined)}>
      {neighbour.picture}
      {beyond?.[step] && <div {...boxOf(beyond[step], step, true)}>{beyond[step].picture}</div>}
    </div>
  );
}

function boxOf({ ratio }: Neighbour, step: Step, edges: boolean) {
  return {
    style: { aspectRatio: ratio ?? undefined },
    className: neighbourStyles({ step, edges, shaped: ratio !== null }),
  };
}

export function neighbourOf(still: Still | null, children?: ReactNode) {
  return (
    still && {
      ratio: still.ratio,
      picture: (
        <ViewerStill key={still.key} still={still}>
          {children}
        </ViewerStill>
      ),
    }
  );
}

export function ViewerStill({ still, children }: { still: Still; children?: ReactNode }) {
  const { t } = useTranslation();
  return (
    <>
      <MemoryImage
        label={t(still.name)}
        blurhash={still.blurhash}
        src={still.src}
        className="absolute inset-0"
      />
      {children}
    </>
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

const zoneStyles = tv({ base: 'h-full flex-1', variants: focusVariantOf('focus-ring-inset') });

function Zone({ label, gestures, move }: PressZoneProps & { label: string }) {
  const { focusProps, ...ring } = useFocusRing();
  return (
    <button
      type="button"
      aria-label={label}
      {...mergeProps(useZonePress(gestures, move), focusProps)}
      tabIndex={-1}
      className={zoneStyles(ring)}
    />
  );
}

function Middle({ gestures, move }: PressZoneProps) {
  return <div {...useZonePress(gestures, move)} aria-hidden className="h-full flex-1" />;
}

interface TopProps {
  title: ReactNode;
  live: { shown: boolean; state: LiveState; play: () => void };
  burst?: BurstBadgeProps;
  controls: 'visible' | 'hidden';
  extra?: ReactNode;
  close: () => void;
  closeFocused?: boolean;
  style?: MotionStyle;
  ref?: Ref<HTMLDivElement>;
  children?: ReactNode;
}

export function ViewerTop({
  title,
  live,
  burst,
  controls,
  extra,
  close,
  closeFocused,
  style,
  ref,
  children,
}: TopProps) {
  return (
    <m.div
      ref={ref}
      style={style}
      className="pointer-events-none absolute inset-x-0 top-0 flex flex-col gap-2 bg-linear-to-b from-player/60 px-2 pt-[calc(env(safe-area-inset-top)+0.5rem)] pb-6 transition-opacity"
    >
      {children}
      <div>
        <div className="flex items-start">
          <div className="flex min-h-11 min-w-0 flex-1 flex-col justify-center">{title}</div>
          <div style={{ visibility: controls }} className="pointer-events-auto flex">
            {extra}
            <CloseButton close={close} focusOnOpen={closeFocused} />
          </div>
        </div>
        <div className="flex gap-2">
          <LiveButton shown={live.shown} live={live.state} play={live.play} />
          {burst && <BurstBadge {...burst} />}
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
