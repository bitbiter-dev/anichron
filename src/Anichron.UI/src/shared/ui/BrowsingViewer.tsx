import type { ComponentProps, ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import type { BrowsingView } from '../use-browsing';
import { PauseButton } from './PlayerControls';
import { neighbourOf, Viewer, ViewerControls, type ViewerSlot, ViewerTop } from './Viewer';

interface BrowsingViewerProps extends Pick<ComponentProps<typeof Viewer>, 'overlay' | 'children'> {
  browsing: BrowsingView;
  title: ReactNode;
  pill: ReactNode;
  fixed?: ReactNode;
  slot?: ViewerSlot;
  close: () => void;
  label?: string;
  closeFocused?: boolean;
}

export function BrowsingViewer({
  browsing,
  label,
  title,
  pill,
  fixed,
  slot,
  close,
  closeFocused = true,
  ...props
}: BrowsingViewerProps) {
  const { t } = useTranslation();
  const { viewer, pause, name } = browsing;
  const { live, sound, controls, circle, neighbours, ...shown } = viewer;
  return (
    <Viewer
      {...shown}
      {...props}
      current={{ ...viewer.current, label: label ?? t(name) }}
      neighbours={{
        previous: neighbourOf(neighbours.previous),
        next: neighbourOf(neighbours.next),
      }}
      chrome={() => (
        <>
          <ViewerTop
            title={title}
            live={live}
            controls={controls}
            extra={pause && <PauseButton {...pause} />}
            close={close}
            closeFocused={closeFocused}
          />
          <ViewerControls
            controls={controls}
            circle={circle}
            pill={pill}
            fixed={fixed}
            slot={slot}
            sound={sound}
          />
        </>
      )}
    />
  );
}
