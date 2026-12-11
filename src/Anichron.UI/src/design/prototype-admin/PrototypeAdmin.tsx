// PROTOTYPE, throwaway. See prototype.ts for the question and the variants.
import { ChevronLeft, ChevronRight, CalendarHeart, Settings, ShieldUser } from 'lucide-react';
import { useSyncExternalStore } from 'react';
import { pillStyles, TabKnob, tabRowStyles, tabStyles } from '../../app/BottomBar';
import { knobPlace } from '../../app/tab-knob';
import { LoadingScreen, TopBar } from './parts';
import {
  getState,
  panelTitle,
  phoneThemes,
  screens,
  situations,
  type State,
  store,
  subscribe,
  themes,
  titleOf,
  world,
} from './prototype';
import { Hub, NewUser, Storage, User, Users, Work } from './screens';

export function PrototypeAdmin() {
  const state = useSyncExternalStore(subscribe, getState);
  return (
    <div className="proto-page min-h-dvh p-6 pb-72">
      <Panel state={state} />
      <div className="flex flex-wrap justify-center gap-8">
        {phoneThemes(state.theme).map((theme) => (
          <Phone key={theme} theme={theme} state={state} />
        ))}
      </div>
    </div>
  );
}

const views = {
  hub: Hub,
  users: Users,
  user: User,
  'new user': NewUser,
  storage: Storage,
  work: Work,
};

function Phone({ theme, state }: { theme: 'light' | 'dark'; state: State }) {
  return (
    <div
      style={{ colorScheme: theme }}
      data-variant={state.variant}
      className="phone relative h-[844px] w-[390px] overflow-hidden rounded-[2.5rem] bg-surface text-fg shadow-2xl"
    >
      <div className="no-scrollbar h-full overflow-y-auto pb-32">
        <TopBar title={titleOf(state.screen, state.variant)} screen={state.screen} />
        <main className="flex flex-col gap-5 p-4">
          <Body state={state} />
        </main>
      </div>
      <Bar />
    </div>
  );
}

function Body({ state }: { state: State }) {
  if (state.situation === 'loading') return <LoadingScreen />;
  const View = views[state.screen];
  return <View w={world(state.situation)} variant={state.variant} />;
}

function Bar() {
  return (
    <div className="absolute inset-x-4 bottom-6 mx-auto flex max-w-xs">
      <div className={`flex-1 ${pillStyles}`}>
        <div className={tabRowStyles}>
          <TabKnob place={knobPlace([undefined, undefined, 'page'])} />
          <span className={tabStyles}>
            <CalendarHeart aria-hidden className="size-6" />
            Today
          </span>
          <span className={tabStyles}>
            <Settings aria-hidden className="size-6" />
            Settings
          </span>
          <span className={tabStyles}>
            <ShieldUser aria-hidden className="size-6" />
            Admin
          </span>
        </div>
      </div>
    </div>
  );
}

function Panel({ state }: { state: State }) {
  const View = state.panel ? FullPanel : PanelHandle;
  return <View state={state} />;
}

function PanelHandle({ state }: { state: State }) {
  return (
    <button
      type="button"
      onClick={store.togglePanel}
      className="proto-panel proto-handle rounded-xl text-sm fixed z-50 px-3 py-1 shadow-xl"
    >
      {state.variant} ▴
    </button>
  );
}

function FullPanel({ state }: { state: State }) {
  return (
    <div className="proto-panel rounded-xl text-sm fixed bottom-3 left-1/2 z-50 flex w-[min(96vw,34rem)] -translate-x-1/2 flex-col gap-2 p-3 shadow-xl">
      <div className="flex items-center justify-between gap-2">
        <button
          type="button"
          aria-label="Previous variant"
          onClick={() => {
            store.stepVariant(-1);
          }}
        >
          <ChevronLeft />
        </button>
        <strong>{panelTitle(state.variant)}</strong>
        <button
          type="button"
          aria-label="Next variant"
          onClick={() => {
            store.stepVariant(1);
          }}
        >
          <ChevronRight />
        </button>
        <button type="button" className="rounded px-2" onClick={store.togglePanel}>
          hide
        </button>
      </div>
      <Choosers state={state} />
    </div>
  );
}

function Choosers({ state }: { state: State }) {
  return (
    <>
      <Choices name="screen" values={screens} current={state.screen} pick={store.setScreen} />
      <Choices
        name="state"
        values={situations}
        current={state.situation}
        pick={store.setSituation}
      />
      <Choices name="theme" values={themes} current={state.theme} pick={store.setTheme} />
    </>
  );
}

function Choices<T extends string>(props: {
  name: string;
  values: readonly T[];
  current: T;
  pick: (value: T) => void;
}) {
  return (
    <div className="flex flex-wrap items-center gap-1">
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
