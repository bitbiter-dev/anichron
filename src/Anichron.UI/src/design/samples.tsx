import { useState } from 'react';
import { blurRange } from '../shared/glass';
import { createToasts, type ToastMessage } from '../shared/toasts';
import { Band } from '../shared/ui/Band';
import { FlashbackCard } from '../shared/ui/FlashbackCard';
import { SelectableTile } from '../shared/ui/SelectableTile';
import { SwipeRow } from '../shared/ui/SwipeRow';
import { Toasts } from '../shared/ui/Toast';
import type { Interaction } from '../shared/ui/ThumbnailLink';
import { PowerOff, Trash2 } from 'lucide-react';
import { InPlace } from './InPlace';
import { stillSelecting, tileMemory } from './tiles';

export const nothing = () => undefined;

export const kindItems = [
  { id: 'crawl', text: 'Crawl' },
  { id: 'bursts', text: 'Burst detection' },
  { id: 'previews', text: 'Compact previews' },
];

export function blurSlider() {
  return {
    label: 'Blur',
    ...blurRange(),
    valueLabel: (value: number) => `${String(value)} px`,
  };
}

export function SamplePicture() {
  return <span className="block size-full bg-linear-to-br from-backdrop-warm to-backdrop-cool" />;
}

const snow = `data:image/svg+xml,${encodeURIComponent(
  '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 4 5"><defs><linearGradient id="g" x2="0" y2="1"><stop offset="0" stop-color="#9cc3e6"/><stop offset=".55" stop-color="#e8eef3"/><stop offset="1" stop-color="#ffffff"/></linearGradient></defs><rect width="4" height="5" fill="url(#g)"/></svg>',
)}`;

export function SampleCard({ busy, state }: { busy?: boolean; state?: Interaction }) {
  return (
    <FlashbackCard
      busy={busy}
      state={state}
      name="On This Day"
      pictures={[{ key: 0, source: snow, date: '11 Dec 2021', shown: true }]}
    />
  );
}

export function SwipeDemo({
  open: initial = false,
  busy = false,
}: {
  open?: boolean;
  busy?: boolean;
}) {
  const [open, setOpen] = useState(initial);
  return (
    <Band>
      <SwipeRow
        open={open}
        onOpenChange={setOpen}
        isDisabled={false}
        busy={busy}
        actions={[
          { label: 'Disable', icon: PowerOff, tone: 'neutral', onPress: nothing },
          { label: 'Remove', icon: Trash2, tone: 'danger', onPress: nothing },
        ]}
      >
        <div className="flex min-h-12 items-center justify-between gap-3 px-4 py-2.5">
          <span>/holidays</span>
          <span className="text-small text-fg-muted">1,204 photos and videos</span>
        </div>
      </SwipeRow>
    </Band>
  );
}

interface TileProps {
  selecting: boolean;
  selected: boolean;
  live?: boolean;
}

export function Tile({ selecting, selected, live = false }: TileProps) {
  return (
    <div className="w-24">
      <SelectableTile
        selecting={stillSelecting(selecting, selected)}
        index={0}
        memory={tileMemory}
        label="Photo"
        live={live}
      />
    </div>
  );
}

interface ToastSampleProps {
  messages: ToastMessage[];
  inPlayer?: boolean;
  className: string;
}

export function ToastSample({ messages, inPlayer, className }: ToastSampleProps) {
  const [toasts] = useState(() => {
    const shown = createToasts();
    for (const message of messages) shown.queue.add(message);
    return shown;
  });
  return (
    <InPlace className={className}>
      <Toasts toasts={toasts} inPlayer={inPlayer} />
    </InPlace>
  );
}
