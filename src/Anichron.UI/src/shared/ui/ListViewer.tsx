import type { LucideIcon } from 'lucide-react';
import type { ReactNode } from 'react';
import { Button } from 'react-aria-components';
import type { MemoryMedia } from '../../api/memories';
import { type ListScreen, useListViewer } from '../use-list-viewer';
import { BrowsingViewer } from './BrowsingViewer';
import { pillActionStyles } from './PlayerControls';
import { PlayerDialog } from './PlayerDialog';

interface ListViewerProps<Item> {
  label: string;
  screen: ListScreen<Item>;
  memoryOf: (item: Item) => MemoryMedia;
  title: (item: Item) => ReactNode;
  action: (item: Item) => { icon: LucideIcon; label: string; onPress: () => void };
  children?: ReactNode;
}

export function ListViewer<Item>({ label, screen, ...props }: ListViewerProps<Item>) {
  return (
    screen.opened !== null && (
      <PlayerDialog label={label} layer="browsing" close={screen.close}>
        <Viewer screen={screen} start={screen.opened} {...props} />
      </PlayerDialog>
    )
  );
}

type ViewerProps<Item> = Omit<ListViewerProps<Item>, 'label'> & { start: number };

function Viewer<Item>({ screen, start, memoryOf, title, action, children }: ViewerProps<Item>) {
  const { browsing, item } = useListViewer(screen, start, memoryOf);
  const { icon: Icon, label, onPress } = action(item);
  return (
    <BrowsingViewer
      browsing={browsing}
      close={screen.close}
      title={title(item)}
      pill={
        <Button onPress={onPress} className={pillActionStyles}>
          <Icon aria-hidden className="size-6" />
          {label}
        </Button>
      }
    >
      {children}
    </BrowsingViewer>
  );
}

export function ViewerCaption({ children }: { children: ReactNode }) {
  return <p className="flex min-h-11 items-center text-small font-semibold">{children}</p>;
}
