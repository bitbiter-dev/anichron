import { EyeOff } from 'lucide-react';
import { Button } from 'react-aria-components';
import { useTranslation } from 'react-i18next';
import { BrowsingViewer } from '../../shared/ui/BrowsingViewer';
import { PlayerDialog } from '../../shared/ui/PlayerDialog';
import type { UndatedScreen } from './use-undated';
import { useViewer } from './use-viewer';

interface UndatedViewerProps {
  screen: UndatedScreen;
}

export function UndatedViewer({ screen }: UndatedViewerProps) {
  const { t } = useTranslation();
  return (
    screen.opened !== null && (
      <PlayerDialog label={t('undated.title')} layer="browsing" close={screen.close}>
        <Viewer screen={screen} start={screen.opened} />
      </PlayerDialog>
    )
  );
}

function Viewer({ screen, start }: UndatedViewerProps & { start: number }) {
  const { t } = useTranslation();
  const { browsing, caption, hide } = useViewer(screen, start);
  return (
    <BrowsingViewer
      browsing={browsing}
      close={screen.close}
      title={
        <p className="flex min-h-11 items-center text-small font-semibold">
          {t('undated.caption', caption)}
        </p>
      }
      pill={
        <Button
          onPress={hide}
          className="flex min-h-11 items-center gap-2 rounded-full px-4 font-semibold outline-none focus-visible:focus-ring"
        >
          <EyeOff aria-hidden className="size-6" />
          {t('story.hide')}
        </Button>
      }
    />
  );
}
