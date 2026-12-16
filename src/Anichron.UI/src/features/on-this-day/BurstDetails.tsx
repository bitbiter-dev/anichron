import type { CSSProperties } from 'react';
import { m } from 'motion/react';
import { useTranslation } from 'react-i18next';
import type { Memory } from '../../api/memories';
import { BrowsingViewer } from '../../shared/ui/BrowsingViewer';
import { Failed } from '../../shared/ui/Failed';
import { ViewerCaption } from '../../shared/ui/ListViewer';
import { motionTiming } from '../../shared/ui/motion-timing';
import { PlayerDialog } from '../../shared/ui/PlayerDialog';
import { ReturnButton } from '../../shared/ui/ReturnButton';
import { tv } from '../../shared/ui/tv';
import { useDotWindow } from './burst-dots';
import { useMemoryActions } from './MemoryActions';
import { useBurstDetails } from './use-burst-details';
import type { useInteractions } from './use-interactions';

interface BurstDetailsProps {
  open: boolean;
  cover: Memory;
  close: () => void;
  interactions: Pick<ReturnType<typeof useInteractions>, 'toggleFrame' | 'hideFrame'>;
}

export function BurstDetails({ open, ...props }: BurstDetailsProps) {
  const { t } = useTranslation();
  return (
    open && (
      <PlayerDialog label={t('story.frames')} layer="frames" close={props.close}>
        <Details {...props} />
      </PlayerDialog>
    )
  );
}

function Details({ cover, close, interactions }: Omit<BurstDetailsProps, 'open'>) {
  const { t } = useTranslation();
  const { browsing, place, count, frame, ...details } = useBurstDetails(cover, close);
  const actions = useMemoryActions({
    interaction: frame.interaction,
    onToggle: interactions.toggleFrame(frame),
    onHide: () => {
      interactions.hideFrame(frame);
    },
  });
  return (
    <BrowsingViewer
      browsing={browsing}
      label={t('story.frame', { place, count })}
      closeFocused={false}
      close={close}
      title={
        <ViewerCaption>{details.loaded && t('story.framePlace', { place, count })}</ViewerCaption>
      }
      fixed={<BurstDots place={place} count={count} />}
      slot={<ReturnButton label={t('story.returnFromBurst')} onPress={close} on="player" />}
      pill={actions}
    >
      {details.failed && (
        <div className="absolute inset-x-4 top-1/2 -translate-y-1/2">
          <Failed message="story.framesFailed" onRetry={details.retry} />
        </div>
      )}
    </BrowsingViewer>
  );
}

function BurstDots({ place, count }: { place: number; count: number }) {
  const { shown, offset, dots } = useDotWindow(place, count);
  return (
    <div
      aria-hidden
      data-testid="burst-dots"
      className="pointer-events-none absolute inset-x-0 bottom-[calc(var(--player-pill-bottom)+var(--pill-height)+1.5rem)] flex justify-center [--dot:calc(var(--spacing)*1.5)]"
    >
      <div
        style={{ '--shown': shown } as CSSProperties}
        className="w-[calc(var(--shown)*var(--dot)*2)] overflow-hidden"
      >
        <m.div
          initial={false}
          animate={{ x: offset }}
          transition={{ duration: motionTiming().seconds('duration-base') }}
          className="flex w-fit"
        >
          {dots.map(({ frame, size, lit }) => (
            <span
              key={frame}
              data-frame={frame}
              data-size={size}
              data-lit={lit || undefined}
              className="flex w-[calc(var(--dot)*2)] shrink-0 justify-center"
            >
              <span className={dotStyles({ size, lit })} />
            </span>
          ))}
        </m.div>
      </div>
    </div>
  );
}

const dotStyles = tv({
  base: 'size-(--dot) rounded-full transition-[scale] duration-(--duration-base)',
  variants: {
    size: { full: 'scale-100', 'three-quarters': 'scale-75', half: 'scale-50', none: 'scale-0' },
    lit: { true: 'bg-on-player', false: 'bg-on-player/40' },
  },
});
