// PROTOTYPE, throwaway. See prototype.ts for the question and the variants.
import { CalendarHeart, ChevronLeft, ChevronRight, Settings } from 'lucide-react';
import { useSyncExternalStore } from 'react';
import { pillStyles, TabKnob, tabRowStyles, tabStyles } from '../../app/BottomBar';
import { knobPlace } from '../../app/tab-knob';
import { DayCircle, seenPicture } from '../../shared/ui/DayCircle';
import {
  cardCounts,
  cards,
  digit,
  type Flashback,
  layout,
  type RecentDay,
  recentDays,
  seenModes,
  type State,
  store,
  subscribe,
  getState,
  variants,
} from './prototype';

export function PrototypeHome() {
  const state = useSyncExternalStore(subscribe, getState);
  return (
    <div className="min-h-dvh p-6 pb-48 [background:#d9d6d2]">
      <Panel state={state} />
      <div className="flex flex-wrap justify-center gap-8">
        <Phone theme="light" state={state} />
        <Phone theme="dark" state={state} />
      </div>
    </div>
  );
}

function Phone({ theme, state }: { theme: 'light' | 'dark'; state: State }) {
  return (
    <div
      style={{ colorScheme: theme }}
      className="relative h-[844px] w-[390px] overflow-hidden rounded-[2.5rem] bg-surface text-fg shadow-2xl"
    >
      <div className="h-full overflow-y-auto pb-28">
        <main className="flex flex-col gap-5 p-4 pt-12">
          <h1 className="text-display font-bold tracking-tight">11 December</h1>
          <Row state={state} />
          <Recent state={state} />
        </main>
      </div>
      <Bar />
    </div>
  );
}

function Row({ state }: { state: State }) {
  return (
    <ul className="-mx-4 flex snap-x scroll-px-4 gap-3 overflow-x-auto px-4 pb-1">
      {cards(state).map((card) => (
        <li key={card.name} className="w-[72%] shrink-0 snap-start">
          <Card variant={state.variant} card={card} />
        </li>
      ))}
    </ul>
  );
}

function Card({ variant, card }: { variant: State['variant']; card: Flashback }) {
  const Shape = { A: OnPhoto, B: Window, C: Today }[variant];
  return (
    <a
      href="#card"
      aria-label={card.label}
      className="group flex flex-col gap-2"
      data-seen={card.seen || undefined}
    >
      <Shape card={card} />
    </a>
  );
}

function Picture({ card, className = '' }: { card: Flashback; className?: string }) {
  return (
    <div className="relative aspect-[4/5] overflow-hidden rounded-card bg-surface-raised">
      <img src={card.photo} alt="" className={`size-full object-cover ${className}`} />
    </div>
  );
}

function OnPhoto({ card }: { card: Flashback }) {
  return (
    <>
      <div className="relative">
        <Picture card={card} />
        <div className="absolute right-4 bottom-4">
          <Stamp text={card.stamp} height={15} seen={card.seen} onPhoto />
        </div>
      </div>
      <span className="font-semibold">{card.name}</span>
    </>
  );
}

function Window({ card }: { card: Flashback }) {
  return (
    <>
      <Picture card={card} />
      <span className="flex items-center justify-between gap-2">
        <span className="font-semibold">{card.name}</span>
        <Lcd text={card.stamp} height={12} seen={card.seen} />
      </span>
    </>
  );
}

function Today({ card }: { card: Flashback }) {
  return (
    <>
      <Picture card={card} className={seenPicture} />
      <span className="font-semibold">{card.name}</span>
    </>
  );
}

function Lcd({ text, height, seen }: { text: string; height: number; seen: boolean }) {
  return (
    <span className="lcd rounded-md inline-flex px-2 py-1.5">
      <Stamp text={text} height={height} seen={seen} />
    </span>
  );
}

function Stamp({ text, height, seen, onPhoto = false }: StampProps) {
  const { glyphs, width } = layout(text);
  const scale = height / digit.height;
  return (
    <svg
      aria-hidden
      data-seen={seen}
      className={`stamp ${onPhoto ? 'stamp-on-photo' : ''}`}
      width={width * scale}
      height={height}
      viewBox={`0 0 ${String(width)} ${String(digit.height)}`}
    >
      <g transform="skewX(-7) translate(2 0)">
        {glyphs.map((glyph) => (
          <g key={glyph.key} transform={`translate(${String(glyph.x)} 0)`}>
            {glyph.segments.map(({ key, rect: [x, y, w, h], lit }) => (
              <rect
                key={key}
                x={x}
                y={y}
                width={w}
                height={h}
                rx={0.8}
                className={lit ? 'lit' : 'ghost'}
              />
            ))}
          </g>
        ))}
      </g>
    </svg>
  );
}

interface StampProps {
  text: string;
  height: number;
  seen: boolean;
  onPhoto?: boolean;
}

function Recent({ state }: { state: State }) {
  const Day = state.variant === 'C' ? RingDay : StampDay;
  return (
    <ul className="-mx-4 flex gap-4 overflow-x-auto border-t border-border px-4 pt-4 pb-2">
      {recentDays(state).map((day) => (
        <li key={day.key} className="shrink-0">
          <Day day={day} />
        </li>
      ))}
    </ul>
  );
}

function StampDay({ day }: { day: RecentDay }) {
  return (
    <span className="flex min-w-18 flex-col items-center gap-1.5 text-small">
      <span className="size-16 overflow-hidden rounded-full bg-surface-raised">
        <img src={day.photo} alt="" className="size-full object-cover" />
      </span>
      <Lcd text={day.stamp} height={9} seen={day.seen} />
    </span>
  );
}

function RingDay({ day }: { day: RecentDay }) {
  return (
    <span
      data-seen={day.seen || undefined}
      className="group flex min-w-18 flex-col items-center gap-1 text-small"
    >
      <DayCircle
        picture={<img src={day.photo} alt="" className={`size-full object-cover ${seenPicture}`} />}
      />
      {day.text}
    </span>
  );
}

function Bar() {
  return (
    <div className="absolute inset-x-4 bottom-6 mx-auto flex max-w-xs">
      <div className={`flex-1 ${pillStyles}`}>
        <div className={tabRowStyles}>
          <TabKnob place={knobPlace(['page', undefined])} />
          <span className={tabStyles}>
            <CalendarHeart aria-hidden className="size-6" />
            Today
          </span>
          <span className={tabStyles}>
            <Settings aria-hidden className="size-6" />
            Settings
          </span>
        </div>
      </div>
    </div>
  );
}

function Panel({ state }: { state: State }) {
  const current = variants.find(({ key }) => key === state.variant);
  return (
    <div className="proto-panel rounded-xl text-sm fixed bottom-4 left-1/2 z-50 flex -translate-x-1/2 flex-col gap-2 p-3 shadow-xl">
      <div className="flex items-center justify-center gap-2">
        <button
          type="button"
          aria-label="Previous variant"
          onClick={() => {
            store.step(-1);
          }}
        >
          <ChevronLeft />
        </button>
        <strong>
          PROTOTYPE {current?.key} ({current?.name})
        </strong>
        <button
          type="button"
          aria-label="Next variant"
          onClick={() => {
            store.step(1);
          }}
        >
          <ChevronRight />
        </button>
      </div>
      <Choices name="seen" values={seenModes} current={state.seen} pick={store.setSeen} />
      <Choices name="cards" values={cardCounts} current={state.count} pick={store.setCount} />
      <label className="flex gap-2">
        photos: {state.own ? 'yours' : 'samples'}
        <input
          type="file"
          accept="image/*"
          multiple
          onChange={(event) => {
            store.usePhotos(event.target.files);
          }}
        />
      </label>
    </div>
  );
}

function Choices<T extends string | number>(props: {
  name: string;
  values: readonly T[];
  current: T;
  pick: (value: T) => void;
}) {
  return (
    <div className="flex items-center gap-1">
      {props.name}:
      {props.values.map((value) => (
        <button
          key={value}
          type="button"
          aria-pressed={value === props.current}
          className="rounded px-2"
          onClick={() => {
            props.pick(value);
          }}
        >
          {value}
        </button>
      ))}
    </div>
  );
}
