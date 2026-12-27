import { m, type MotionStyle } from 'motion/react';
import type { ComponentProps, ReactNode, Ref } from 'react';
import { useTranslation } from 'react-i18next';
import type { MemoryKind } from '../memory-kinds';
import type { Step } from '../viewer';
import { MemoryImage } from './MemoryImage';
import { tv } from './tv';

interface CurrentSlot extends Omit<ComponentProps<typeof MemoryImage>, 'className'> {
  key: number | string;
  image: 'picture' | 'poster' | null;
}

interface Still {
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

interface TrackProps {
  ref: Ref<HTMLDivElement>;
  style: MotionStyle;
  current: CurrentSlot;
  neighbours: Neighbours;
  beyond?: Neighbours;
  video: { events: VideoEvents; shown: boolean; next: string | null };
  failed: boolean;
}

const boxStyles = tv({
  base: 'absolute inset-0',
  variants: { edges: { true: 'mx-auto max-w-(--frame)' } },
});

export function ViewerTrack({
  ref,
  style,
  current: { key, ...current },
  neighbours,
  beyond,
  video,
  failed,
}: TrackProps) {
  const { t } = useTranslation();
  return (
    <m.div
      ref={ref}
      style={style}
      className="@container absolute inset-0 [--frame:calc(80cqw-1rem)]"
    >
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
        {failed && (
          <p className="absolute inset-x-4 top-1/2 -translate-y-1/2 text-center font-semibold">
            {t('viewer.failed')}
          </p>
        )}
      </div>
      {video.next && (
        <video key={video.next} src={video.next} preload="auto" hidden aria-hidden muted />
      )}
      <Beside step="previous" neighbours={neighbours} beyond={beyond} />
      <Beside step="next" neighbours={neighbours} beyond={beyond} />
    </m.div>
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

interface BesideProps extends Pick<TrackProps, 'neighbours' | 'beyond'> {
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
