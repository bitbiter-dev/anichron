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
import { coversPage } from '../covers-page';
import type { LiveState } from '../playback';
import { useSwipe } from '../use-swipe';
import { useZonePress } from '../use-zone-press';
import {
  type Circle,
  createGestures,
  type Gestures,
  type Sequence,
  type Tap,
  type ViewerHandle,
} from '../viewer';
import { CloseButton } from './CloseButton';
import { motionTiming } from './motion-timing';
import { BurstBadge, type BurstBadgeProps, LiveButton, Sound } from './PlayerControls';
import { focusVariantOf, tv } from './tv';
import { ViewerTrack } from './ViewerTrack';
import { mergeProps } from 'react-aria/mergeProps';
import { useFocusRing } from 'react-aria/useFocusRing';

interface ViewerProps extends Omit<ComponentProps<typeof ViewerTrack>, 'ref' | 'style'> {
  sequence: Sequence;
  chrome: (handle: ViewerHandle) => ReactNode;
  children?: ReactNode;
}

export function Viewer({ sequence, chrome, children, ...shown }: ViewerProps) {
  const [gestures] = useState(() => createGestures(sequence));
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
          <div ref={coversPage} className="absolute inset-0 bg-player" />
          <ViewerTrack ref={track} style={swipe.track} {...shown} />
          <Zones gestures={gestures} />
          {chrome({ track: swipe.track.x, card: cardOf, dims: swipe.dims, cuts: swipe.cuts })}
        </m.div>
        {children}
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
