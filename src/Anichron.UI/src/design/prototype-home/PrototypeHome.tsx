// PROTOTYPE, throwaway. See prototype.ts for the question and the variants.
import { CalendarHeart, ChevronLeft, ChevronRight, Settings } from 'lucide-react';
import { useSyncExternalStore } from 'react';
import { pillStyles, TabKnob, tabRowStyles, tabStyles } from '../../app/BottomBar';
import { knobPlace } from '../../app/tab-knob';
import { DayCircle } from '../../shared/ui/DayCircle';
import {
  cardCounts,
  cards,
  type Flashback,
  getState,
  type RecentDay,
  recentDays,
  legibilities,
  markBrightness,
  markColours,
  separations,
  seenModes,
  type State,
  store,
  subscribe,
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
      data-mark={state.mark}
      data-mark-colour={state.markColour}
      data-legibility={state.legibility}
      className="relative h-[844px] w-[390px] overflow-hidden rounded-[2.5rem] bg-surface text-fg shadow-2xl"
    >
      <div className="no-scrollbar h-full overflow-y-auto pb-28">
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

const shapes = { A: SoftCard, B: DatePill, C: SoftCard };
const days = { A: DotDay, B: PillDay, C: RingDay };

function Row({ state }: { state: State }) {
  const Shape = shapes[state.variant];
  return (
    <ul className="no-scrollbar -mx-4 flex snap-x scroll-px-4 gap-3 overflow-x-auto px-4 pt-1 pb-1">
      {cards(state).map((card) => (
        <li key={card.name} className="w-[72%] shrink-0 snap-start">
          <a
            href="#card"
            aria-label={card.label}
            className="group flex flex-col gap-2"
            data-seen={card.seen || undefined}
          >
            <Shape card={card} />
          </a>
        </li>
      ))}
    </ul>
  );
}

function Picture({ card, className = '' }: { card: Flashback; className?: string }) {
  return (
    <div className="relative aspect-[4/5] overflow-hidden rounded-card bg-surface-raised">
      <img
        src={card.photo}
        alt=""
        crossOrigin="anonymous"
        className={`size-full object-cover ${className}`}
        onLoad={(event) => {
          markBrightness(event.currentTarget);
        }}
      />
      <div className="scrim absolute inset-x-0 bottom-0 h-1/4 bg-linear-to-t from-scrim/45 to-transparent" />
      <div className="progressive-blur absolute inset-x-0 bottom-0 h-1/3" />
      <span className="card-date absolute right-4 bottom-3 text-body font-semibold text-on-player tabular-nums">
        {card.stamp}
      </span>
    </div>
  );
}

function DatePill({ card }: { card: Flashback }) {
  return (
    <>
      <div className="relative">
        <Picture card={card} />
        <span className="date-pill absolute bottom-3 left-3 rounded-full px-3 py-1 text-small font-semibold tabular-nums">
          {card.stamp}
        </span>
      </div>
      <span className="font-semibold">{card.name}</span>
    </>
  );
}

function SoftCard({ card }: { card: Flashback }) {
  return (
    <>
      <Picture card={card} />
      <span className="flex items-baseline justify-between gap-2">
        <span className="font-semibold">{card.name}</span>
        <span className="date-below text-small text-fg-muted tabular-nums">{card.stamp}</span>
      </span>
    </>
  );
}

function Recent({ state }: { state: State }) {
  const Day = days[state.variant];
  return (
    <section className={around[state.separation]}>
      {state.separation === 'heading' && <h2 className="text-body font-semibold">Recent days</h2>}
      <Days state={state} Day={Day} />
    </section>
  );
}

const around = {
  space: 'mt-6',
  heading: 'mt-5 flex flex-col gap-1',
  band: '-mx-4 -mt-2 bg-surface-raised py-2',
};

function Days({ state, Day }: { state: State; Day: (typeof days)[keyof typeof days] }) {
  return (
    <ul className="no-scrollbar -mx-4 flex gap-4 overflow-x-auto px-4 pt-2 pb-2 in-[.bg-surface-raised]:mx-0">
      {recentDays(state).map((day) => (
        <li key={day.key} className="shrink-0">
          <span
            data-seen={day.seen || undefined}
            className="group flex min-w-18 flex-col items-center gap-1.5 text-small"
          >
            <Day day={day} />
          </span>
        </li>
      ))}
    </ul>
  );
}

function Circle({ day }: { day: RecentDay }) {
  return (
    <span className="block size-16 overflow-hidden rounded-full bg-surface-raised">
      <img src={day.photo} alt="" className="size-full object-cover" />
    </span>
  );
}

function DotDay({ day }: { day: RecentDay }) {
  return (
    <>
      <span className="relative block">
        <Circle day={day} />
        <span className="mark mark-badge absolute top-0 right-0 size-3.5 rounded-full" />
      </span>
      <span className="day-label flex flex-col items-center">
        <span className="flex items-center gap-1.5">
          <span className="mark mark-before size-2 rounded-full" />
          {day.text}
        </span>
        <span className="mark mark-below mt-1 size-1.5 rounded-full" />
      </span>
    </>
  );
}

function PillDay({ day }: { day: RecentDay }) {
  return (
    <>
      <span className="block size-16 overflow-hidden rounded-full bg-surface-raised">
        <img src={day.photo} alt="" className="size-full object-cover" />
      </span>
      <span className="day-pill rounded-full px-2 font-semibold">{day.text}</span>
    </>
  );
}

function RingDay({ day }: { day: RecentDay }) {
  return (
    <>
      <DayCircle picture={<img src={day.photo} alt="" className="size-full object-cover" />} />
      {day.text}
    </>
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
      <Choices
        name="separation"
        values={separations}
        current={state.separation}
        pick={store.setSeparation}
      />
      <Choices
        name="date"
        values={legibilities}
        current={state.legibility}
        pick={store.setLegibility}
      />
      <Choices
        name="badge teal"
        values={markColours}
        current={state.markColour}
        pick={store.setMarkColour}
      />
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
