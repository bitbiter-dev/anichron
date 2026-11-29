import { useTranslation } from 'react-i18next';
import type { Memory } from '../../api/memories';
import { BrowsingViewer } from '../../shared/ui/BrowsingViewer';
import { Failed } from '../../shared/ui/Failed';
import { PlayerDialog } from '../../shared/ui/PlayerDialog';
import { MemoryActions } from './MemoryActions';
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
  return (
    <BrowsingViewer
      browsing={browsing}
      label={t('story.frame', { place, count })}
      closeFocused={false}
      close={close}
      title={
        <p className="flex min-h-11 items-center text-small font-semibold">
          {details.loaded && t('story.framePlace', { place, count })}
        </p>
      }
      pill={
        <MemoryActions
          interaction={frame.interaction}
          onToggle={interactions.toggleFrame(frame)}
          onHide={() => {
            interactions.hideFrame(frame);
          }}
        />
      }
    >
      {details.failed && (
        <div className="absolute inset-x-4 top-1/2 -translate-y-1/2">
          <Failed message="story.framesFailed" onRetry={details.retry} />
        </div>
      )}
    </BrowsingViewer>
  );
}
