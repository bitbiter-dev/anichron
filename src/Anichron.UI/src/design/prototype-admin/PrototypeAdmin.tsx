// PROTOTYPE, throwaway. See prototype.ts for the question.
import {
  CalendarHeart,
  ChevronLeft,
  ChevronRight,
  Settings,
  ShieldUser,
  Undo2,
} from 'lucide-react';
import { useSyncExternalStore } from 'react';
import { Button as AriaButton } from 'react-aria-components';
import { pillStyles, returnButton, TabKnob, tabRowStyles, tabStyles } from '../../app/BottomBar';
import { knobPlace } from '../../app/tab-knob';
import { LoadingScreen } from './parts';
import {
  backOf,
  getState,
  go,
  headlines,
  panelTitle,
  phoneThemes,
  type Screen,
  screens,
  situations,
  type State,
  store,
  subscribe,
  themes,
  workerLooks,
  world,
} from './prototype';
import { Hub, NewUser, Storage, User, Work } from './screens';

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
  user: User,
  'new user': NewUser,
  storage: Storage,
  work: Work,
};

function Phone({ theme, state }: { theme: 'light' | 'dark'; state: State }) {
  return (
    <div
      style={{ colorScheme: theme }}
      className="phone relative h-[844px] w-[390px] overflow-hidden rounded-[2.5rem] text-fg shadow-2xl"
    >
      <div className="no-scrollbar h-full overflow-y-auto pb-28">
        <main
          data-hub={state.screen === 'hub' || undefined}
          className="flex min-h-full flex-col gap-8 px-4 pt-16 data-hub:pt-14"
        >
          <Body state={state} />
        </main>
      </div>
      <Bar back={backOf(state.screen)} />
    </div>
  );
}

function Body({ state }: { state: State }) {
  if (state.situation === 'loading') return <LoadingScreen />;
  const View = views[state.screen];
  return (
    <View w={world(state.situation)} headline={state.headline} workerLook={state.workerLook} />
  );
}

function Bar({ back }: { back: Screen | undefined }) {
  return (
    <div
      data-return={back ? true : undefined}
      className="absolute inset-x-4 bottom-6 mx-auto flex max-w-[calc(var(--container-xs)+var(--return-room))] items-center"
    >
      <div className={`bottom-bar-pill flex-1 ${pillStyles}`}>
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
          <button type="button" className={tabStyles} onClick={go('hub')}>
            <ShieldUser aria-hidden className="size-6" />
            Admin
          </button>
        </div>
      </div>
      <div className="return-slot shrink-0">
        <ReturnButton back={back} />
      </div>
    </div>
  );
}

function ReturnButton({ back }: { back: Screen | undefined }) {
  if (!back) return null;
  return (
    <AriaButton
      key={back}
      aria-label="Back"
      className={returnButton()}
      onPress={() => {
        go(back)();
      }}
    >
      <Undo2 aria-hidden className="size-6" />
    </AriaButton>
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
      {state.headline} ▴
    </button>
  );
}

function FullPanel({ state }: { state: State }) {
  return (
    <div className="proto-panel rounded-xl text-sm fixed bottom-3 left-1/2 z-50 flex w-[min(96vw,34rem)] -translate-x-1/2 flex-col gap-2 p-3 shadow-xl">
      <div className="flex items-center justify-between gap-2">
        <button
          type="button"
          aria-label="Previous headline"
          onClick={() => {
            store.stepHeadline(-1);
          }}
        >
          <ChevronLeft />
        </button>
        <strong>{panelTitle(state.headline)}</strong>
        <button
          type="button"
          aria-label="Next headline"
          onClick={() => {
            store.stepHeadline(1);
          }}
        >
          <ChevronRight />
        </button>
        <button type="button" className="rounded px-2" onClick={store.togglePanel}>
          hide
        </button>
      </div>
      <Choices
        name="opens with"
        values={headlines}
        current={state.headline}
        pick={store.setHeadline}
      />
      <Choices
        name="workers"
        values={workerLooks}
        current={state.workerLook}
        pick={store.setWorkerLook}
      />
      <Choices name="screen" values={screens} current={state.screen} pick={store.setScreen} />
      <Choices
        name="state"
        values={situations}
        current={state.situation}
        pick={store.setSituation}
      />
      <Choices name="theme" values={themes} current={state.theme} pick={store.setTheme} />
    </div>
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
