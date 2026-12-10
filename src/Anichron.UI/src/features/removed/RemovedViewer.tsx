import { Trash2 } from 'lucide-react';
import { Button } from 'react-aria-components';
import { useTranslation } from 'react-i18next';
import { BrowsingViewer } from '../../shared/ui/BrowsingViewer';
import { ConfirmDialog } from '../../shared/ui/ConfirmDialog';
import { PlayerDialog } from '../../shared/ui/PlayerDialog';
import type { RemovedScreen } from './use-removed';
import { useViewer } from './use-viewer';

interface RemovedViewerProps {
  screen: RemovedScreen;
}

export function RemovedViewer({ screen }: RemovedViewerProps) {
  const { t } = useTranslation();
  return (
    screen.opened !== null && (
      <PlayerDialog label={t('removed.title')} layer="browsing" close={screen.close}>
        <Viewer screen={screen} start={screen.opened} />
      </PlayerDialog>
    )
  );
}

function Viewer({ screen, start }: RemovedViewerProps & { start: number }) {
  const { t } = useTranslation();
  const { browsing, caption, current } = useViewer(screen, start);
  return (
    <BrowsingViewer
      browsing={browsing}
      close={screen.close}
      title={
        <p className="flex min-h-11 w-full flex-col justify-center text-small font-semibold">
          <span className="block truncate">{caption.path}</span>
          <span className="block font-normal">{t(caption.reason.key)}</span>
          <span className="block font-normal">
            {t(caption.reason.when.key, caption.reason.when)}
          </span>
        </p>
      }
      pill={
        <Button
          onPress={screen.forget.ask([current])}
          className="flex min-h-11 items-center gap-2 rounded-full px-4 font-semibold outline-none focus-visible:focus-ring"
        >
          <Trash2 aria-hidden className="size-6" />
          {t('removed.forget')}
        </Button>
      }
    >
      <ConfirmDialog confirmation={screen.forget.confirmation} />
    </BrowsingViewer>
  );
}
