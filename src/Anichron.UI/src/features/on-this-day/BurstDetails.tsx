import type { CSSProperties } from 'react';
import { useTranslation } from 'react-i18next';
import { BrowsingViewer } from '../../shared/ui/BrowsingViewer';
import { Failed } from '../../shared/ui/Failed';
import { ViewerCaption } from '../../shared/ui/ListViewer';
import { PlayerDialog } from '../../shared/ui/PlayerDialog';
import { ReturnButton } from '../../shared/ui/ReturnButton';
import { tv } from '../../shared/ui/tv';
import { dotWindow } from './burst-dots';
import type { ShownMemory } from './shown-memory';
import { useMemoryActions } from './use-memory-actions';
import { useBurstDetails } from './use-burst-details';
import type { useInteractions } from './use-interactions';

interface BurstDetailsProps {
  open: boolean;
  shown: ShownMemory;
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

function Details({ shown, close, interactions }: Omit<BurstDetailsProps, 'open'>) {
  const { t } = useTranslation();
  const { browsing, place, count, frame, ...details } = useBurstDetails(shown, close);
  const actions = useMemoryActions({
    interaction: frame.interaction,
    onToggle: interactions.toggleFrame(frame),
    onHide: interactions.hideFrame(frame),
  });
  return (
    <BrowsingViewer
      browsing={browsing}
      label={t('story.frame', { place, count })}
      closeFocused={false}
      edges
      close={close}
      title={
        <ViewerCaption>{details.loaded && t('story.framePlace', { place, count })}</ViewerCaption>
      }
      fixed={<BurstDots place={place} count={count} />}
      slot={<ReturnButton label={t('story.returnFromBurst')} onPress={close} on="player" />}
      pill={actions}
    >
      {details.failure && (
        <div className="absolute inset-x-4 top-1/2 -translate-y-1/2">
          <Failed message={details.failure} onRetry={details.retry} />
        </div>
      )}
    </BrowsingViewer>
  );
}

function BurstDots({ place, count }: { place: number; count: number }) {
  const { shown, start, lit, dots } = dotWindow(place, count);
  return (
    <div
      aria-hidden
      data-testid="burst-dots"
      className="pointer-events-none absolute inset-x-0 bottom-[calc(var(--player-pill-bottom)+var(--pill-height)+1.5rem)] flex justify-center [--dot:calc(var(--spacing)*1.5)]"
    >
      <div
        style={{ '--shown': shown, '--start': start, '--lit': lit } as CSSProperties}
        className="relative w-[calc(var(--shown)*var(--dot)*2)] overflow-hidden"
      >
        <div className="flex w-fit translate-x-[calc(var(--start)*var(--dot)*-2)] transition-[translate] duration-(--duration-base)">
          {dots.map(({ frame, size }) => (
            <span
              key={frame}
              data-frame={frame}
              data-size={size}
              className="flex w-[calc(var(--dot)*2)] shrink-0 justify-center"
            >
              <span className={dotStyles({ size })} />
            </span>
          ))}
        </div>
        <span
          data-testid="burst-lit-dot"
          className="absolute top-0 left-[calc(var(--dot)/2)] size-(--dot) translate-x-[calc(var(--lit)*var(--dot)*2)] rounded-full bg-on-player transition-[translate] duration-(--duration-base)"
        />
      </div>
    </div>
  );
}

const dotStyles = tv({
  base: 'size-(--dot) rounded-full bg-on-player/40 transition-[scale] duration-(--duration-base)',
  variants: {
    size: { full: 'scale-100', 'three-quarters': 'scale-75', half: 'scale-50', none: 'scale-0' },
  },
});
