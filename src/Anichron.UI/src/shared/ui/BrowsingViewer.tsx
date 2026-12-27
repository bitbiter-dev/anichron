import type { ComponentProps, ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import type { BrowsingView } from '../use-browsing';
import { PauseButton } from './PlayerControls';
import { neighbourOf, Viewer, ViewerControls, ViewerTop } from './Viewer';

interface BrowsingViewerProps extends Pick<ComponentProps<typeof Viewer>, 'overlay' | 'children'> {
  browsing: BrowsingView;
  title: ReactNode;
  pill?: ReactNode;
  fixed?: ReactNode;
  slot?: ReactNode;
  close: () => void;
  label?: string;
  closeFocused?: boolean;
  edges?: boolean;
}

function picturesOf({ previous, next }: BrowsingView['viewer']['neighbours']) {
  return { previous: neighbourOf(previous), next: neighbourOf(next) };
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
  edges,
  ...props
}: BrowsingViewerProps) {
  const { t } = useTranslation();
  const { viewer, pause, name } = browsing;
  const { live, sound, controls, circle, neighbours, beyond, ...shown } = viewer;
  return (
    <Viewer
      {...shown}
      {...props}
      current={{ ...viewer.current, label: label ?? t(name) }}
      neighbours={picturesOf(neighbours)}
      beyond={edges ? picturesOf(beyond) : undefined}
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
