import { Eye } from 'lucide-react';
import { Button } from 'react-aria-components';
import { useTranslation } from 'react-i18next';
import { BrowsingViewer } from '../../shared/ui/BrowsingViewer';
import { PlayerDialog } from '../../shared/ui/PlayerDialog';
import type { HiddenScreen } from './use-hidden';
import { useViewer } from './use-viewer';

interface HiddenViewerProps {
  screen: HiddenScreen;
}

export function HiddenViewer({ screen }: HiddenViewerProps) {
  const { t } = useTranslation();
  return (
    screen.opened !== null && (
      <PlayerDialog label={t('hidden.title')} layer="browsing" close={screen.close}>
        <Viewer screen={screen} start={screen.opened} />
      </PlayerDialog>
    )
  );
}

function Viewer({ screen, start }: HiddenViewerProps & { start: number }) {
  const { t } = useTranslation();
  const { browsing, caption, unhide } = useViewer(screen, start);
  return (
    <BrowsingViewer
      browsing={browsing}
      close={screen.close}
      title={
        <p className="flex min-h-11 items-center text-small font-semibold">
          {t(caption.key, caption.params)}
        </p>
      }
      pill={
        <Button
          onPress={unhide}
          className="flex min-h-11 items-center gap-2 rounded-full px-4 font-semibold outline-none focus-visible:focus-ring"
        >
          <Eye aria-hidden className="size-6" />
          {t('hidden.unhide')}
        </Button>
      }
    />
  );
}
