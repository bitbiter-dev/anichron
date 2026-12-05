import type { ComponentProps } from 'react';
import { useTranslation } from 'react-i18next';
import type { BrowsingView } from '../use-browsing';
import { PauseButton } from './PlayerControls';
import { Viewer } from './Viewer';

interface BrowsingViewerProps extends Pick<
  ComponentProps<typeof Viewer>,
  'title' | 'pill' | 'overlay' | 'close' | 'children'
> {
  browsing: BrowsingView;
  label?: string;
  closeFocused?: boolean;
}

export function BrowsingViewer({
  browsing,
  label,
  closeFocused = true,
  ...props
}: BrowsingViewerProps) {
  const { t } = useTranslation();
  const { viewer, pause, name } = browsing;
  return (
    <Viewer
      {...viewer}
      {...props}
      current={{ ...viewer.current, label: label ?? t(name) }}
      extra={pause && <PauseButton {...pause} />}
      closeFocused={closeFocused}
    />
  );
}
