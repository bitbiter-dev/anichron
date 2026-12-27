import { useState } from 'react';
import { blurRange } from '../shared/glass';
import type { ToastMessage } from '../shared/toasts';
import { Band } from '../shared/ui/Band';
import { FlashbackCard } from '../shared/ui/FlashbackCard';
import { SelectableTile } from '../shared/ui/SelectableTile';
import { SwipeRow } from '../shared/ui/SwipeRow';
import { Toasts } from '../shared/ui/Toast';
import type { Interaction } from '../shared/ui/pinned';
import { PowerOff, Trash2 } from 'lucide-react';
import { InPlace } from './InPlace';
import { stillSelecting, tileMemory } from './tiles';
import { toastsShowing } from './toast-sample';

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
      pictures={[
        {
          key: 0,
          source: snow,
          blurhash: tileMemory.blurhash,
          label: 'On This Day (2021)',
          shown: true,
        },
      ]}
    />
  );
}

interface SwipeDemoProps {
  open?: boolean;
  busy?: boolean;
}

export function SwipeDemo(props: SwipeDemoProps) {
  return (
    <Band layout="flush">
      <SwipeDemoRow {...props} />
    </Band>
  );
}

export function SwipeRowsDemo() {
  return (
    <Band layout="flush">
      <SwipeDemoRow open />
      <SwipeDemoRow />
      <SwipeDemoRow open />
    </Band>
  );
}

function SwipeDemoRow({ open: initial = false, busy = false }: SwipeDemoProps) {
  const [open, setOpen] = useState(initial);
  return (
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
  className?: string;
}

export function ToastSample({ messages, inPlayer, className = '' }: ToastSampleProps) {
  const [toasts] = useState(() => toastsShowing(messages));
  return (
    <InPlace className={className}>
      <Toasts toasts={toasts} inPlayer={inPlayer} />
    </InPlace>
  );
}
