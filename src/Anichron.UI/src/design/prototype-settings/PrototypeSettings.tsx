// PROTOTYPE, throwaway. See prototype.ts for the question and the variants.
import {
  CalendarHeart,
  CalendarOff,
  ChevronDown,
  EyeOff,
  ImageOff,
  Info,
  ChevronUp,
  ChevronLeft,
  ChevronRight,
  KeyRound,
  LogOut,
  type LucideIcon,
  Settings,
  SquarePlus,
  Undo2,
  UserRound,
  X,
} from 'lucide-react';
import {
  createContext,
  type CSSProperties,
  type ReactNode,
  use,
  useState,
  useSyncExternalStore,
} from 'react';
import { Button as AriaButton, SwitchButton, SwitchField } from 'react-aria-components';
import { pillStyles, returnButton, TabKnob, tabRowStyles, tabStyles } from '../../app/BottomBar';
import { knobPlace } from '../../app/tab-knob';
import { thumbStyles, trackStyles } from '../../shared/ui/Switch';
import { TickMark } from '../../shared/ui/TickMark';
import {
  type IconPlace,
  abouts,
  iconPlaces,
  accounts,
  backdrops,
  type ButtonLook,
  buttonLooks,
  buttonPlaces,
  getState,
  groupings,
  headings,
  headline,
  installs,
  knob,
  languages,
  lists,
  news,
  photos,
  screens,
  set,
  type Shelf,
  shelfOf,
  shelves,
  slides,
  type State,
  step,
  subscribe,
  type ThemeChoice,
  themeChoices,
  themeModes,
  variants,
} from './prototype';

type Scheme = 'light' | 'dark';

export function PrototypeSettings() {
  const state = useSyncExternalStore(subscribe, getState);
  const schemes: Scheme[] = state.themeMode === 'both' ? ['light', 'dark'] : [state.themeMode];
  return (
    <div className="proto-page min-h-dvh p-6 pb-72">
      <Panel state={state} />
      <div className="flex flex-wrap justify-center gap-8">
        {schemes.map((scheme) => (
          <Phone key={scheme} scheme={scheme} state={state} />
        ))}
      </div>
    </div>
  );
}

interface PhoneProps {
  scheme: Scheme;
  state: State;
}

function Phone({ scheme, state }: PhoneProps) {
  const [choice, choose] = useState<ThemeChoice>('system');
  const shown = choice === 'system' ? scheme : choice;
  const [accountOpen, setAccountOpen] = useState(false);
  const openAccount = () => {
    setAccountOpen(true);
  };
  return (
    <div
      style={{ colorScheme: shown }}
      data-backdrop={state.backdrop}
      data-grouping={state.grouping}
      data-slide={state.slide}
      className="phone relative h-[844px] w-[390px] overflow-hidden rounded-[2.5rem] text-fg shadow-2xl"
    >
      <div className="scroller no-scrollbar h-full overflow-y-auto pb-23">
        <AccountOpener value={openAccount}>
          <Screen state={state} theme={{ choice, choose }} />
        </AccountOpener>
      </div>
      <Bar slot={slotOf(state)} screen={state.screen} look={state.buttonLook} open={openAccount} />
      {accountOpen && (
        <AccountDialog
          withInstall={state.install === 'menu'}
          close={() => {
            setAccountOpen(false);
          }}
        />
      )}
    </div>
  );
}

type Slot = 'account' | 'return' | undefined;

function slotOf(state: State): Slot {
  if (state.screen === 'today') return undefined;
  if (state.screen !== 'settings') return 'return';
  return state.buttonPlace === 'bottom' ? 'account' : undefined;
}

interface ThemePick {
  choice: ThemeChoice;
  choose: (choice: ThemeChoice) => void;
}

interface ScreenProps {
  state: State;
  theme: ThemePick;
}

const settingsPages = { A: QuietSheet, B: LibraryFirst, C: AppearancePreview };

const plainScreens = { password: PasswordScreen, today: TodayScreen };

function Screen({ state, theme }: ScreenProps) {
  const shelf = shelfOf(state.screen);
  if (shelf) return <ShelfScreen shelf={shelf} empty={state.list === 'empty'} />;
  const Plain = plainScreens[state.screen as keyof typeof plainScreens] as
    (() => ReactNode) | undefined;
  if (Plain) return <Plain />;
  if (state.screen === 'appearance') return <AppearanceScreen theme={theme} />;
  const Page = settingsPages[state.variant];
  return <Page theme={theme} />;
}

function Page({ children }: { children: ReactNode }) {
  return <main className="flex flex-col gap-8 px-4 pt-14">{children}</main>;
}

function Title({ children }: { children: string }) {
  return <h1 className="text-display font-bold tracking-tight">{children}</h1>;
}

function Group({ heading, children }: { heading?: string; children: ReactNode }) {
  return (
    <section className="flex flex-col gap-2">
      {heading && <h2 className="px-4 text-small font-semibold text-fg-muted">{heading}</h2>}
      <div className="group-surface flex flex-col py-1">{children}</div>
    </section>
  );
}

const rowStyles =
  'flex min-h-12 w-full items-center gap-3 px-4 py-3 text-left outline-none focus-visible:focus-ring-inset';

interface RowProps {
  label: string;
  value?: string | number;
  onPress?: () => void;
}

function Row({ label, value, onPress }: RowProps) {
  return (
    <button type="button" className={rowStyles} onClick={onPress}>
      <span className="flex-1">{label}</span>
      <span className="text-fg-muted tabular-nums">{value}</span>
      <ChevronRight aria-hidden className="size-5 text-fg-muted" />
    </button>
  );
}

function Account() {
  return (
    <div className="flex items-center gap-4 px-4">
      <span
        aria-hidden
        className="flex size-14 items-center justify-center rounded-full bg-accent text-title font-semibold text-on-accent"
      >
        M
      </span>
      <span className="flex flex-col items-start">
        <span className="text-title font-semibold">mira</span>
        <button
          type="button"
          className="text-accent outline-none focus-visible:focus-ring"
          onClick={() => {
            set({ screen: 'password' });
          }}
        >
          Change password
        </button>
      </span>
    </div>
  );
}

function ThemeControl({ choice, choose }: ThemePick) {
  const at = themeChoices.indexOf(choice);
  return (
    <div className="flex flex-col gap-2 px-4 py-3">
      <span id="theme-label">Theme</span>
      <div
        role="radiogroup"
        aria-labelledby="theme-label"
        className="segments relative flex rounded-full bg-surface p-1"
      >
        <span aria-hidden className="segment-knob" style={knob(at, themeChoices.length)} />
        {themeChoices.map((value) => (
          <button
            key={value}
            type="button"
            role="radio"
            aria-checked={value === choice}
            className="segment relative min-h-10 flex-1 rounded-full text-small font-medium capitalize outline-none focus-visible:focus-ring"
            onClick={() => {
              choose(value);
            }}
          >
            {value}
          </button>
        ))}
      </div>
    </div>
  );
}

function LanguageRow() {
  const [open, setOpen] = useState(false);
  const [language, setLanguage] = useState<string>(languages[0]);
  return (
    <>
      <button
        type="button"
        aria-expanded={open}
        className={rowStyles}
        onClick={() => {
          setOpen(!open);
        }}
      >
        <span className="flex-1">Language</span>
        <span className="text-fg-muted">{language}</span>
        <ChevronDown aria-hidden className="chevron size-5 text-fg-muted" />
      </button>
      {open && <Languages chosen={language} choose={setLanguage} />}
    </>
  );
}

function Languages({ chosen, choose }: { chosen: string; choose: (value: string) => void }) {
  return (
    <div role="radiogroup" aria-label="Language" className="flex flex-col pl-4">
      {languages.map((value) => (
        <button
          key={value}
          type="button"
          role="radio"
          aria-checked={value === chosen}
          className={rowStyles}
          onClick={() => {
            choose(value);
          }}
        >
          <span className="flex-1">{value}</span>
          <TickMark selected={value === chosen} />
        </button>
      ))}
    </div>
  );
}

function YearSwitch() {
  const [on, setOn] = useState(true);
  return (
    <SwitchField isSelected={on} onChange={setOn}>
      <SwitchButton className={`${rowStyles} cursor-default`}>
        {({ isSelected }) => (
          <>
            <span className="flex-1">Year transition</span>
            <span aria-hidden className={trackStyles({ isSelected })}>
              <span className={thumbStyles({ isSelected })} />
            </span>
          </>
        )}
      </SwitchButton>
    </SwitchField>
  );
}

function Preferences({ theme, children }: { theme: ThemePick; children?: ReactNode }) {
  return (
    <Group heading="Appearance">
      <ThemeControl {...theme} />
      {children}
      <LanguageRow />
      <YearSwitch />
    </Group>
  );
}

function LibraryRows() {
  return (
    <Group heading="Library">
      {shelves.map((shelf) => (
        <Row
          key={shelf.screen}
          label={shelf.short}
          value={shelf.count}
          onPress={() => {
            set({ screen: shelf.screen });
          }}
        />
      ))}
    </Group>
  );
}

function Leaving() {
  return (
    <div className="flex flex-col gap-2">
      <Group>
        <button type="button" className={rowStyles}>
          <SquarePlus aria-hidden className="size-5 text-accent" />
          <span className="flex-1">Install the app</span>
          <ChevronRight aria-hidden className="size-5 text-fg-muted" />
        </button>
      </Group>
      <button
        type="button"
        className="min-h-12 rounded-card font-semibold text-danger outline-none focus-visible:focus-ring"
      >
        Sign out
      </button>
    </div>
  );
}

function QuietSheet({ theme }: { theme: ThemePick }) {
  return (
    <Page>
      <Title>Settings</Title>
      <Account />
      <Preferences theme={theme} />
      <LibraryRows />
      <Leaving />
    </Page>
  );
}

function LibraryFirst({ theme }: { theme: ThemePick }) {
  const state = useSyncExternalStore(subscribe, getState);
  return (
    <main className="flex min-h-full flex-col gap-8 px-4 pt-14">
      <Greeting state={state} />
      <ul className="grid grid-cols-3 gap-4 pr-2">
        {shelves.map((shelf) => (
          <li key={shelf.screen}>
            <ShelfStack
              shelf={shelf}
              fresh={shelf.fresh && state.news === 'new'}
              icons={state.icons}
            />
          </li>
        ))}
      </ul>
      <Group heading="Appearance">
        <ThemeControl {...theme} />
        <Row label="Glass" value="Default" />
        <LanguageRow />
        <YearSwitch />
      </Group>
      <Footer state={state} />
    </main>
  );
}

function Greeting({ state }: { state: State }) {
  return (
    <div className="flex items-start gap-3">
      <h1 className="sr-only">Settings</h1>
      <p aria-hidden className="greeting min-w-0 flex-1 font-bold tracking-tight">
        {headline(state.heading)}
      </p>
      {state.account === 'button' && state.buttonPlace === 'top' && (
        <AccountButton look={state.buttonLook} />
      )}
    </div>
  );
}

const AccountOpener = createContext<() => void>(() => undefined);

function AccountButton({ look }: { look: ButtonLook }) {
  const open = use(AccountOpener);
  return (
    <AriaButton
      aria-label="Account"
      data-look={look}
      className="account-button relative mt-1 flex size-13 shrink-0 press items-center justify-center rounded-full outline-none focus-visible:focus-ring"
      onPress={open}
    >
      <UserRound aria-hidden className="size-6" />
      <AccountChevron />
    </AriaButton>
  );
}

function AccountChevron({ up }: { up?: boolean }) {
  const Icon = up ? ChevronUp : ChevronDown;
  return (
    <span aria-hidden className="account-chevron">
      <Icon className="size-2.5" strokeWidth={3} />
    </span>
  );
}

function AccountDialog({ withInstall, close }: { withInstall: boolean; close: () => void }) {
  return (
    <div className="absolute inset-0 z-30 flex items-end justify-center px-4 pb-6">
      <button
        type="button"
        aria-label="Close"
        className="account-scrim absolute inset-0"
        onClick={close}
      />
      <div
        role="dialog"
        aria-labelledby="account-title"
        className="account-dialog relative flex w-full flex-col gap-5 rounded-card p-5 glass-card"
      >
        <div className="flex items-center justify-between">
          <h2 id="account-title" className="text-title font-bold">
            Account
          </h2>
          <button
            type="button"
            aria-label="Close"
            className="flex size-11 press items-center justify-center rounded-full bg-surface outline-none focus-visible:focus-ring"
            onClick={close}
          >
            <X aria-hidden className="size-5" />
          </button>
        </div>
        <div className="flex flex-col gap-2">
          <DialogAction
            icon={KeyRound}
            label="Change password"
            onPress={() => {
              set({ screen: 'password' });
            }}
          />
          {withInstall && <DialogAction icon={SquarePlus} label="Install the app" />}
          <DialogAction icon={LogOut} label="Sign out" danger />
        </div>
      </div>
    </div>
  );
}

interface DialogActionProps {
  icon: LucideIcon;
  label: string;
  danger?: boolean;
  onPress?: () => void;
}

function DialogAction({ icon: Icon, label, danger, onPress }: DialogActionProps) {
  return (
    <button
      type="button"
      data-danger={danger || undefined}
      className="dialog-action flex min-h-13 press items-center gap-3 rounded-full px-5 font-semibold outline-none focus-visible:focus-ring"
      onClick={onPress}
    >
      <Icon aria-hidden className="size-5" />
      {label}
    </button>
  );
}

function Footer({ state }: { state: State }) {
  return (
    <div className="mt-auto flex flex-col items-center gap-4 px-4">
      {state.install === 'hint' && (
        <button
          type="button"
          className="flex min-h-11 items-center gap-2 rounded-full px-3 text-accent outline-none focus-visible:focus-ring"
        >
          <SquarePlus aria-hidden className="size-5" />
          Add Anichron to your Home Screen
        </button>
      )}
      {state.account === 'footer' && <AccountLinks />}
    </div>
  );
}

function AccountLinks() {
  return (
    <div className="flex flex-col items-start gap-1 text-small">
      <span className="text-fg-muted">Signed in as mira</span>
      <span className="flex gap-5">
        <button
          type="button"
          className="min-h-11 text-accent outline-none focus-visible:focus-ring"
          onClick={() => {
            set({ screen: 'password' });
          }}
        >
          Change password
        </button>
        <button
          type="button"
          className="min-h-11 font-semibold text-danger outline-none focus-visible:focus-ring"
        >
          Sign out
        </button>
      </span>
    </div>
  );
}

const shelfIcons = { hidden: EyeOff, removed: ImageOff, undated: CalendarOff };

interface ShelfStackProps {
  shelf: Shelf;
  fresh: boolean;
  icons: IconPlace;
}

function ShelfStack({ shelf, fresh, icons }: ShelfStackProps) {
  return (
    <button
      type="button"
      aria-label={`${shelf.short}, ${String(shelf.count)}${fresh ? ', new' : ''}`}
      className="group flex w-full flex-col gap-2 text-left outline-none"
      onClick={() => {
        set({ screen: shelf.screen });
      }}
    >
      <span className="stack relative block aspect-square group-focus-visible:focus-ring">
        {shelf.photos.map((photo, at) => (
          <span key={photo} className="stack-layer" data-layer={at}>
            <img
              src={photo}
              alt=""
              className="size-full object-cover"
              data-blurred={shelf.blurred || undefined}
            />
          </span>
        ))}
        {fresh && <span aria-hidden className="stack-badge" />}
        <PhotoIcon shelf={shelf} icons={icons} />
      </span>
      <span className="flex flex-col">
        <span className="flex items-center gap-1.5 font-semibold">
          <LabelIcon shelf={shelf} icons={icons} />
          {shelf.short}
        </span>
        <span className="text-small text-fg-muted tabular-nums">{shelf.count}</span>
      </span>
    </button>
  );
}

function PhotoIcon({ shelf, icons }: { shelf: Shelf; icons: IconPlace }) {
  if (icons !== 'photo') return null;
  const Icon = shelfIcons[shelf.screen];
  return (
    <span
      aria-hidden
      className="absolute bottom-2 left-2 z-4 flex size-8 items-center justify-center rounded-full text-fg glass-card"
    >
      <Icon className="size-4" />
    </span>
  );
}

function LabelIcon({ shelf, icons }: { shelf: Shelf; icons: IconPlace }) {
  if (icons !== 'label') return null;
  const Icon = shelfIcons[shelf.screen];
  return <Icon aria-hidden className="size-4 text-fg-muted" />;
}

function AppearanceScreen({ theme }: { theme: ThemePick }) {
  return (
    <>
      <Back />
      <main className="flex flex-col gap-6 px-4 pt-4">
        <h1 className="text-title font-bold">Appearance</h1>
        <div className="group-surface flex flex-col py-1">
          <ThemeControl {...theme} />
          <Row label="Glass" value="Default" />
          <LanguageRow />
          <YearSwitch />
        </div>
      </main>
    </>
  );
}

function AppearancePreview({ theme }: { theme: ThemePick }) {
  return (
    <Page>
      <Title>Settings</Title>
      <Account />
      <section className="flex flex-col gap-2">
        <h2 className="px-4 text-small font-semibold text-fg-muted">Appearance</h2>
        <MiniApp />
        <div className="group-surface flex flex-col py-1">
          <ThemeControl {...theme} />
          <Row label="Glass" value="Default" />
          <LanguageRow />
          <YearSwitch />
        </div>
      </section>
      <LibraryRows />
      <Leaving />
    </Page>
  );
}

function MiniApp() {
  return (
    <div
      aria-hidden
      className="mini relative mx-auto flex h-56 w-full items-start gap-3 overflow-hidden rounded-card bg-surface p-4"
    >
      <MiniCard photo={photos[9]} stamp="11 Dec 2021" />
      <MiniCard photo={photos[10]} stamp="Nov 2026" />
      <span className="absolute inset-x-12 bottom-4 flex h-9 items-center rounded-full p-1 glass-card">
        <span className="h-full flex-1 rounded-full tab-knob" />
        <span className="flex-1" />
      </span>
    </div>
  );
}

function MiniCard({ photo, stamp }: { photo: string | undefined; stamp: string }) {
  return (
    <span className="relative block aspect-[4/5] w-2/5 shrink-0 overflow-hidden rounded-field">
      <img src={photo} alt="" className="size-full object-cover" />
      <span className="absolute top-2 right-2 text-[0.65rem] font-semibold text-on-player [text-shadow:0_1px_3px_rgb(0_0_0/0.6)]">
        {stamp}
      </span>
    </span>
  );
}

function ShelfScreen({ shelf, empty }: { shelf: Shelf; empty: boolean }) {
  const { about } = useSyncExternalStore(subscribe, getState);
  const [tail, setTail] = useState<number | undefined>();
  return (
    <>
      <Back />
      <main className="flex min-h-[calc(100%-6.5rem)] flex-col gap-6 px-4 pt-4">
        <header className="flex flex-col gap-2">
          <div className="relative flex items-center">
            <h1 className="text-title font-bold">{shelf.title}</h1>
            {about === 'info' && <InfoToggle open={tail !== undefined} openAt={setTail} />}
            <Count shelf={shelf} empty={empty} />
            <Bubble
              tail={tail}
              text={shelf.about}
              close={() => {
                setTail(undefined);
              }}
            />
          </div>
          <About shown={about === 'below'} text={shelf.about} />
        </header>
        {empty ? (
          <p className="flex flex-1 items-center justify-center pb-16 text-fg-muted">
            Nothing here yet.
          </p>
        ) : (
          <Grid shelf={shelf} />
        )}
      </main>
    </>
  );
}

interface InfoToggleProps {
  open: boolean;
  openAt: (tail: number) => void;
}

function InfoToggle({ open, openAt }: InfoToggleProps) {
  return (
    <button
      type="button"
      aria-label="What is this?"
      aria-expanded={open}
      className="-my-2 -ml-1 flex size-11 shrink-0 press items-center justify-center rounded-full text-fg-muted outline-none focus-visible:focus-ring aria-expanded:text-fg"
      onClick={(event) => {
        const { offsetLeft, offsetWidth } = event.currentTarget;
        openAt(offsetLeft + offsetWidth / 2);
      }}
    >
      <Info aria-hidden className="size-5" />
    </button>
  );
}

interface BubbleProps {
  tail: number | undefined;
  text: string;
  close: () => void;
}

function Bubble({ tail, text, close }: BubbleProps) {
  if (tail === undefined) return null;
  return (
    <>
      <button
        type="button"
        aria-label="Close"
        tabIndex={-1}
        className="fixed inset-0 z-20 cursor-default"
        onClick={close}
      />
      <div
        role="dialog"
        aria-label="What is this?"
        tabIndex={-1}
        ref={(node) => {
          node?.focus();
        }}
        style={{ '--tail-x': `${String(tail)}px` } as CSSProperties}
        className="bubble absolute top-full right-0 left-0 z-30 mt-3 rounded-card px-4 py-3 outline-none"
      >
        {text}
      </div>
    </>
  );
}

function About({ shown, text }: { shown: boolean; text: string }) {
  if (!shown) return null;
  return <p className="text-fg-muted">{text}</p>;
}

function Count({ shelf, empty }: { shelf: Shelf; empty: boolean }) {
  if (empty) return null;
  return <span className="ml-auto text-fg-muted tabular-nums">{shelf.count}</span>;
}

function Grid({ shelf }: { shelf: Shelf }) {
  return (
    <section className="flex flex-col gap-2">
      <h2 className="text-small font-semibold">This month</h2>
      <div className="grid grid-cols-3 gap-1">
        {[...photos, ...photos].slice(0, Math.min(shelf.count, 15)).map((photo, at) => (
          <img
            key={`${photo}-${String(at)}`}
            src={photo}
            alt=""
            className="rounded-sm aspect-square object-cover"
          />
        ))}
      </div>
    </section>
  );
}

function back() {
  set({ screen: 'settings' });
}

function Back() {
  return (
    <div className="sticky top-0 z-10 flex px-2 pt-12 pb-1">
      <button
        type="button"
        className="flex min-h-11 items-center gap-1 rounded-full px-2 text-accent outline-none focus-visible:focus-ring"
        onClick={back}
      >
        <ChevronLeft aria-hidden className="size-5" />
        Settings
      </button>
    </div>
  );
}

function PasswordScreen() {
  return (
    <>
      <Back />
      <main className="flex flex-col gap-6 px-4 pt-4">
        <h1 className="text-title font-bold">Change password</h1>
        <form
          className="group-surface flex flex-col gap-4 p-4"
          onSubmit={(event) => {
            event.preventDefault();
          }}
        >
          <Field label="Current password" />
          <Field label="New password" />
          <Field label="Confirm new password" />
          <button
            type="submit"
            className="mt-2 min-h-11 rounded-full bg-accent px-6 font-semibold text-on-accent lift-accent outline-none focus-visible:focus-ring"
          >
            Change password
          </button>
        </form>
      </main>
    </>
  );
}

function Field({ label }: { label: string }) {
  return (
    <label className="flex flex-col gap-1.5">
      <span className="text-small font-medium">{label}</span>
      <input
        type="password"
        className="min-h-11 rounded-field bg-surface px-3 outline-none focus-visible:focus-ring"
      />
    </label>
  );
}

interface BarProps {
  slot: Slot;
  screen: State['screen'];
  look: ButtonLook;
  open: () => void;
}

function Bar({ slot, screen, look, open }: BarProps) {
  const today = screen === 'today';
  return (
    <div
      data-return={slot ? true : undefined}
      className="absolute inset-x-4 bottom-6 mx-auto flex max-w-[calc(var(--container-xs)+var(--return-room))] items-center"
    >
      <div className={`bottom-bar-pill flex-1 ${pillStyles}`}>
        <div className={tabRowStyles}>
          <TabKnob place={knobPlace(today ? ['page', undefined] : [undefined, 'page'])} />
          <TabButton label="Today" icon={CalendarHeart} to="today" />
          <TabButton label="Settings" icon={Settings} to="settings" />
        </div>
      </div>
      <div className="return-slot shrink-0">
        <SlotButton slot={slot} look={look} open={open} />
      </div>
    </div>
  );
}

interface TabButtonProps {
  label: string;
  icon: LucideIcon;
  to: 'today' | 'settings';
}

function TabButton({ label, icon: Icon, to }: TabButtonProps) {
  return (
    <button
      type="button"
      className={tabStyles}
      onClick={() => {
        set({ screen: to });
      }}
    >
      <Icon aria-hidden className="size-6" />
      {label}
    </button>
  );
}

function SlotButton({ slot, look, open }: { slot: Slot; look: ButtonLook; open: () => void }) {
  if (slot === 'return')
    return (
      <AriaButton key="return" aria-label="Back" className={returnButton()} onPress={back}>
        <Undo2 aria-hidden className="size-6" />
      </AriaButton>
    );
  if (slot !== 'account') return null;
  return (
    <AriaButton
      key="account"
      aria-label="Account"
      data-look={look}
      className={`${returnButton()} relative`}
      onPress={open}
    >
      <UserRound aria-hidden className="size-6" />
      <AccountChevron up />
    </AriaButton>
  );
}

function TodayScreen() {
  return (
    <main className="flex flex-col gap-5 px-4 pt-14">
      <h1 className="text-display font-bold tracking-tight">11 December</h1>
      <ul className="no-scrollbar -mx-4 flex gap-3 overflow-x-auto px-4">
        {[photos[0], photos[4], photos[7]].map((photo, at) => (
          <li key={photo} className="flex w-[72%] shrink-0 flex-col gap-2">
            <img src={photo} alt="" className="aspect-[4/5] rounded-card object-cover" />
            <span className="font-semibold">{['On This Day', 'November', 'Autumn'][at]}</span>
          </li>
        ))}
      </ul>
      <ul className="-mx-4 flex gap-4 overflow-x-hidden bg-surface-raised px-4 py-3">
        {photos.slice(2, 7).map((photo) => (
          <li key={photo} className="size-16 shrink-0 overflow-hidden rounded-full">
            <img src={photo} alt="" className="size-full object-cover" />
          </li>
        ))}
      </ul>
    </main>
  );
}

function Panel({ state }: { state: State }) {
  return (
    <div
      data-open={state.panelOpen || undefined}
      className="proto-panel rounded-xl text-sm fixed z-50 flex flex-col gap-2 p-3 shadow-xl"
    >
      <VariantStepper state={state} />
      {state.panelOpen && <PanelChoices state={state} />}
    </div>
  );
}

function VariantStepper({ state }: { state: State }) {
  const current = variants.find(({ key }) => key === state.variant);
  return (
    <div className="flex items-center justify-center gap-2">
      <button
        type="button"
        aria-label="Previous variant"
        onClick={() => {
          step(-1);
        }}
      >
        <ChevronLeft />
      </button>
      <strong>
        {current?.key} <span className="proto-name">{current?.name}</span>
      </strong>
      <button
        type="button"
        aria-label="Next variant"
        onClick={() => {
          step(1);
        }}
      >
        <ChevronRight />
      </button>
      <button
        type="button"
        className="rounded px-2"
        onClick={() => {
          set({ panelOpen: !state.panelOpen });
        }}
      >
        {state.panelOpen ? 'hide' : 'more'}
      </button>
    </div>
  );
}

function PanelChoices({ state }: { state: State }) {
  return (
    <>
      <Choices
        name="screen"
        values={screens}
        current={state.screen}
        pick={(screen) => {
          set({ screen });
        }}
      />
      <Choices
        name="theme"
        values={themeModes}
        current={state.themeMode}
        pick={(themeMode) => {
          set({ themeMode });
        }}
      />
      <Choices
        name="groups"
        values={groupings}
        current={state.grouping}
        pick={(grouping) => {
          set({ grouping });
        }}
      />
      <Choices
        name="#991 backdrop"
        values={backdrops}
        current={state.backdrop}
        pick={(backdrop) => {
          set({ backdrop });
        }}
      />
      <Choices
        name="#987 theme switch"
        values={slides}
        current={state.slide}
        pick={(slide) => {
          set({ slide });
        }}
      />
      <Choices
        name="heading"
        values={headings}
        current={state.heading}
        pick={(heading) => {
          set({ heading });
        }}
      />
      <Choices
        name="account"
        values={accounts}
        current={state.account}
        pick={(account) => {
          set({ account });
        }}
      />
      <Choices
        name="place"
        values={buttonPlaces}
        current={state.buttonPlace}
        pick={(buttonPlace) => {
          set({ buttonPlace });
        }}
      />
      <Choices
        name="button"
        values={buttonLooks}
        current={state.buttonLook}
        pick={(buttonLook) => {
          set({ buttonLook });
        }}
      />
      <Choices
        name="about"
        values={abouts}
        current={state.about}
        pick={(about) => {
          set({ about });
        }}
      />
      <Choices
        name="icons"
        values={iconPlaces}
        current={state.icons}
        pick={(icons) => {
          set({ icons });
        }}
      />
      <Choices
        name="install"
        values={installs}
        current={state.install}
        pick={(install) => {
          set({ install });
        }}
      />
      <Choices
        name="badge"
        values={news}
        current={state.news}
        pick={(news) => {
          set({ news });
        }}
      />
      <Choices
        name="lists"
        values={lists}
        current={state.list}
        pick={(list) => {
          set({ list });
        }}
      />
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
