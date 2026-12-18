import {
  CalendarHeart,
  ChevronRight,
  Eye,
  Info,
  KeyRound,
  PowerOff,
  Settings,
  ShieldUser,
  SquarePlus,
  Trash2,
  UserPlus,
  X,
} from 'lucide-react';
import { domAnimation, LazyMotion } from 'motion/react';
import { useState, type ReactNode } from 'react';
import { Button as AriaButton, DialogTrigger } from 'react-aria-components';
import { Tab } from '../app/BottomBar';
import { barIcon, Pill } from '../shared/ui/Pill';
import { knobPlace } from '../shared/ui/knob-place';
import { ActionBar } from '../shared/ui/ActionBar';
import { Alert } from '../shared/ui/Alert';
import { Button, buttonStyles } from '../shared/ui/Button';
import { Card } from '../shared/ui/Card';
import { CloseButton, glassButton } from '../shared/ui/CloseButton';
import { ReturnButton } from '../shared/ui/ReturnButton';
import { DayCircle, dayCircle } from '../shared/ui/DayCircle';
import { FlashbackCard } from '../shared/ui/FlashbackCard';
import { BusyPage, CentredPage } from '../shared/ui/CentredPage';
import { Failed, MoreFailed } from '../shared/ui/Failed';
import { FormStatus } from '../shared/ui/FormStatus';
import { EmptyList } from '../shared/ui/EmptyList';
import { InfoButton, infoButtonStyles } from '../shared/ui/InfoButton';
import { ListTitle } from '../shared/ui/ListTitle';
import { themes as themeNames, type Theme as ThemeName } from '../shared/theme';
import { SegmentedControl, segmentStyles } from '../shared/ui/SegmentedControl';
import { SelectRow, selectRowStyles } from '../shared/ui/SelectRow';
import { Skeleton } from '../shared/ui/Skeleton';
import { SwipeRow, swipeActionStyles } from '../shared/ui/SwipeRow';
import { TwoSidedSwitch, twoSidedStyles } from '../shared/ui/TwoSidedSwitch';
import { Backdrop } from '../shared/ui/Backdrop';
import { Band } from '../shared/ui/Band';
import { Folded, foldActionStyles } from '../shared/ui/Folded';
import { Headline, HubPage } from '../shared/ui/HubPage';
import { PillAction, pillActionStyles as pillActionLook } from '../shared/ui/PillAction';
import { Switch, switchStyles, thumbStyles, trackStyles } from '../shared/ui/Switch';
import { Modal, modalStyles } from '../shared/ui/Modal';
import { TemporaryPasswordDialog } from '../shared/ui/TemporaryPasswordDialog';
import { SelectableTile, selectableTileStyles } from '../shared/ui/SelectableTile';
import { LeavingItem } from '../shared/ui/Leaving';
import { GridSkeleton, MemoryGrid, MemoryTile } from '../shared/ui/MemoryGrid';
import { ListViewer, ViewerCaption } from '../shared/ui/ListViewer';
import { Blurhash } from '../shared/ui/BlurhashCanvas';
import { TickMark } from '../shared/ui/TickMark';
import type { MemoryMedia } from '../api/memories';
import { NumberField, stepStyles } from '../shared/ui/NumberField';
import {
  BurstBadge,
  LiveButton,
  PauseButton,
  pillActionStyles,
  Sound,
} from '../shared/ui/PlayerControls';
import { ViewerTop } from '../shared/ui/Viewer';
import { optionStyles, Select, selectTriggerStyles } from '../shared/ui/Select';
import { RowAction, RowButton, RowChevron, rowLinkStyles } from '../shared/ui/Row';
import { inputStyles, TextField } from '../shared/ui/TextField';
import { toastActionStyles, toastMessageStyles, toastStyles } from '../shared/ui/Toast';
import { contrastRatio, themeColours, type Theme, type ThemeColours } from '../shared/ui/contrast';
import { GlassPreview } from '../shared/ui/GlassPreview';
import { Motion } from './Motion';
import { stillSelecting, tileMemory } from './tiles';
import { Slider, sliderThumbStyles } from '../shared/ui/Slider';
import { applyGlass, blurRange, glassDefault, opacityRange } from '../shared/glass';

const themes: Theme[] = ['light', 'dark'];

const typeScale = [
  ['text-display', 'text-display font-bold'],
  ['text-title', 'text-title font-semibold'],
  ['text-body', 'text-body'],
  ['text-small', 'text-small'],
];

const ratio = (a = '', b = '') => contrastRatio(a, b).toFixed(2);

const underReview = Object.values(
  import.meta.glob<() => ReactNode>('./review.tsx', { eager: true, import: 'Review' }),
);

export function DesignPage({ tokens }: { tokens: string }) {
  const colours = themeColours(tokens);
  return (
    <div className="mx-auto flex max-w-5xl flex-col gap-10 p-6">
      <h1 className="text-title font-semibold">Anichron design</h1>
      {underReview.map((Review) => (
        <Section key="under-review" id="under-review" title="Under review">
          <div className="grid gap-6 md:grid-cols-2">
            {themes.map((theme) => (
              <ThemePanel key={theme} theme={theme}>
                <Review />
              </ThemePanel>
            ))}
          </div>
        </Section>
      ))}
      <Section title="Palette">
        <div className="grid gap-6 md:grid-cols-2">
          {themes.map((theme) => (
            <Palette key={theme} theme={theme} colours={colours} />
          ))}
        </div>
      </Section>
      <Section title="Type scale">
        {typeScale.map(([token, className]) => (
          <p key={token} className={className}>
            {token}: Sign in to Anichron
          </p>
        ))}
      </Section>
      <Section title="Glass">
        <div className="grid gap-6 md:grid-cols-2">
          {themes.map((theme) => (
            <LoginMock key={theme} theme={theme} />
          ))}
        </div>
      </Section>
      <Section title="Floating glass">
        <div className="grid gap-6 md:grid-cols-2">
          {themes.map((theme) => (
            <Floating key={theme} theme={theme} />
          ))}
        </div>
      </Section>
      <Section title="Starting">
        <div className="grid gap-6 md:grid-cols-2">
          {themes.map((theme) => (
            <div key={theme} className="flex flex-col gap-2">
              <h3 className="text-small font-semibold">{theme}</h3>
              <div style={{ colorScheme: theme }}>
                <BusyPage className="h-[280px] min-h-0" />
              </div>
            </div>
          ))}
        </div>
      </Section>
      <Section title="Motion">
        <Motion />
      </Section>
      <Section title="Components">
        <div className="grid gap-6 md:grid-cols-2">
          {themes.map((theme) => (
            <Components key={theme} theme={theme} />
          ))}
        </div>
      </Section>
    </div>
  );
}

function Section({ id, title, children }: { id?: string; title: string; children: ReactNode }) {
  return (
    <section id={id} className="flex flex-col gap-4">
      <h2 className="text-body font-semibold">{title}</h2>
      {children}
    </section>
  );
}

function Palette({ theme, colours }: { theme: Theme; colours: ThemeColours }) {
  const values = colours[theme];
  return (
    <div
      className="flex flex-col gap-2 rounded-card p-4"
      style={{ backgroundColor: values.surface, color: values.fg }}
    >
      <h3 className="font-semibold">{theme}</h3>
      {Object.entries(values).map(([name, value]) => (
        <div key={name} className="flex items-center gap-3 text-small">
          <span
            className="size-8 shrink-0 rounded-field border"
            style={{ backgroundColor: value, borderColor: values.border }}
          />
          <span className="w-32 font-medium">{name}</span>
          <span className="font-mono">{value}</span>
          <span style={{ color: values['fg-muted'] }}>
            {ratio(value, values.surface)} on surface · {ratio(value, values['surface-raised'])} on
            raised
          </span>
        </div>
      ))}
    </div>
  );
}

function LoginMock({ theme }: { theme: Theme }) {
  return (
    <div className="flex flex-col gap-2">
      <h3 className="text-small font-semibold">{theme}</h3>
      <div className="text-fg" style={{ colorScheme: theme }}>
        <CentredPage title="Sign in to Anichron" className="h-[560px] min-h-0">
          <div className="mt-2 flex flex-col gap-4">
            <MockField label="Username or email" value="mira" />
            <MockField label="Password" value="••••••••••" />
            <span className="mt-2 flex min-h-11 items-center justify-center rounded-full bg-accent px-6 font-semibold text-on-accent lift-accent">
              Sign in
            </span>
          </div>
        </CentredPage>
      </div>
    </div>
  );
}

const photoLike = {
  background:
    'linear-gradient(160deg, #e85d75 0 18%, #f5b83d 18% 34%, #2f9e8f 34% 52%, #3d5af1 52% 70%, #141414 70%)',
};

const tabs = [
  { label: 'Today', icon: CalendarHeart },
  { label: 'Settings', icon: Settings },
  { label: 'Admin', icon: ShieldUser },
];

const litStates = [...tabs.map(({ label }) => label), 'none'];

function LitPill({ lit, className }: { lit: string; className?: string }) {
  const [shown, setShown] = useState(lit);
  const current = tabs.map(({ label }) => (label === shown ? ('page' as const) : undefined));
  return (
    <Pill knob={knobPlace(current)} className={className}>
      {tabs.map(({ label, icon: Icon }, place) => (
        <Tab
          key={label}
          current={current[place]}
          onPress={() => {
            setShown(label);
          }}
          aria-label={label}
        >
          <Icon aria-hidden className={barIcon} />
        </Tab>
      ))}
    </Pill>
  );
}

function MockToast({
  message,
  action,
  focused,
}: {
  message: string;
  action?: string;
  focused?: boolean;
}) {
  return (
    <span className={toastStyles({ isFocusVisible: focused })}>
      <span className={toastMessageStyles}>{message}</span>
      {action && <AriaButton className={toastActionStyles}>{action}</AriaButton>}
    </span>
  );
}

function Floating({ theme }: { theme: Theme }) {
  return (
    <div className="flex flex-col gap-2">
      <h3 className="text-small font-semibold">{theme}</h3>
      <div
        className="flex flex-col gap-4 overflow-hidden rounded-card p-4 text-fg"
        style={{ colorScheme: theme, ...photoLike }}
      >
        <div className="flex h-11 items-center justify-center glass-bar font-semibold">
          Top bar, scrolled
        </div>
        {litStates.map((lit) => (
          <div key={lit} className="flex flex-col gap-1">
            <span className="text-small">
              {lit === 'none' ? 'no tab current' : `${lit} current`}, tap a tab: the knob slides
            </span>
            <LitPill lit={lit} />
          </div>
        ))}
        <span className="text-small">with the return button</span>
        <div data-slot className="slot-row flex w-full">
          <LitPill lit="Settings" className="slot-row-pill" />
          <div className="ml-auto">
            <ReturnButton label="Back" onPress={() => undefined} />
          </div>
        </div>
        <Card>A card in the glass</Card>
        <div className="flex items-center justify-center bg-scrim/50 p-4">
          <div className={`${modalStyles} flex flex-col gap-2`}>
            <span className="text-title font-semibold">Modal</span>
            <span className="text-fg-muted">Stays opaque, with the glass edge and shadow.</span>
          </div>
        </div>
        <span className="text-small">toasts at the pill&apos;s width</span>
        <div className="flex flex-col items-center gap-2">
          <MockToast message="Saved" />
          <MockToast message="Memory hidden" action="Undo" />
          <MockToast message="Anichron is temporarily unavailable. Try again shortly." />
        </div>
      </div>
      <div
        className="flex flex-col items-center gap-2 rounded-card bg-player p-4 py-8"
        style={{ colorScheme: theme }}
      >
        <span className="text-small text-on-player">in the story, over the player</span>
        <div className="flex w-full flex-col items-center gap-2 text-fg scheme-dark">
          <MockToast message="Couldn't save" />
          <MockToast message="Memory hidden" action="Undo" />
        </div>
      </div>
    </div>
  );
}

function MockField({ label, value }: { label: string; value: string }) {
  return (
    <div className="flex flex-col gap-1.5">
      <span className="text-small font-medium">{label}</span>
      <span className="flex min-h-11 items-center rounded-field border border-border bg-surface px-3">
        {value}
      </span>
    </div>
  );
}

function ThemePanel({ theme, children }: { theme: Theme; children: ReactNode }) {
  return (
    <div
      className="flex flex-col gap-6 rounded-card bg-surface-raised p-4 text-fg"
      style={{ colorScheme: theme }}
    >
      <h3 className="text-small font-semibold">{theme}</h3>
      {children}
    </div>
  );
}

function Components({ theme }: { theme: Theme }) {
  return (
    <ThemePanel theme={theme}>
      <States title="Button">
        <State name="default">
          <Button>Sign in</Button>
        </State>
        <State name="hover">
          <span className={buttonStyles({ isHovered: true })}>Sign in</span>
        </State>
        <State name="pressed">
          <span className={buttonStyles({ isHovered: true, isPressed: true })}>Sign in</span>
        </State>
        <State name="focused">
          <span className={buttonStyles({ isFocusVisible: true })}>Sign in</span>
        </State>
        <State name="disabled">
          <Button isDisabled>Sign in</Button>
        </State>
        <State name="secondary">
          <Button variant="secondary">Later</Button>
        </State>
        <State name="danger">
          <Button variant="danger">Sign out</Button>
        </State>
        <State name="danger, focused">
          <span className={buttonStyles({ variant: 'danger', isFocusVisible: true })}>
            Sign out
          </span>
        </State>
      </States>
      <States title="Press (hold each)">
        <State name="pressed, held">
          <span data-pressed className={buttonStyles({ isPressed: true })}>
            Sign in
          </span>
        </State>
        <State name="buttons">
          <div className="flex flex-wrap gap-2">
            <Button>Sign in</Button>
            <Button variant="secondary">Later</Button>
          </div>
        </State>
        <State name="round buttons">
          <div className="flex items-center gap-2">
            <CloseButton close={() => undefined} />
            <ReturnButton label="Back" onPress={() => undefined} />
            <div className="p-2.5">
              <InfoButton label="About Not read">Skipped files are not failures.</InfoButton>
            </div>
          </div>
        </State>
        <State name="bar tabs">
          <LitPill lit="Today" />
        </State>
        <State name="toast action">
          <MockToast message="Memory hidden" action="Undo" />
        </State>
        <State name="player controls">
          <div className="relative flex h-32 w-full items-start gap-2 rounded-card bg-player p-2 text-on-player">
            <PauseButton label="viewer.pause" toggle={() => undefined} />
            <LiveButton shown live="still" play={() => undefined} />
            <BurstBadge count={5} open={() => undefined} />
            <span className="rounded-full player-glass">
              <AriaButton className={pillActionStyles}>Unhide</AriaButton>
            </span>
          </div>
        </State>
        <State name="return, mute off and on">
          <LazyMotion features={domAnimation} strict>
            <div className="flex items-center gap-2 rounded-card bg-player p-2 text-on-player">
              <ReturnButton label="Back" onPress={() => undefined} on="player" />
              <MuteDemo label="story.soundOn" />
              <MuteDemo label="story.soundOff" />
            </div>
          </LazyMotion>
        </State>
        <State name="story top: progress, title, burst">
          <LazyMotion features={domAnimation} strict>
            <div className="relative h-36 w-full overflow-hidden rounded-card bg-player text-on-player">
              <ViewerTop
                title={
                  <div className="flex flex-col text-small font-semibold">
                    <p>Flashback from November 11</p>
                    <p>3 years ago</p>
                  </div>
                }
                live={{ shown: false, state: 'still', play: () => undefined }}
                burst={{ count: 12, open: () => undefined }}
                controls="visible"
                close={() => undefined}
              >
                <ol aria-hidden className="flex gap-1">
                  {[1, 0.4, 0.4].map((opacity, place) => (
                    <li
                      key={place}
                      style={{ opacity }}
                      className="h-0.5 flex-1 rounded-full bg-on-player"
                    />
                  ))}
                </ol>
              </ViewerTop>
            </div>
          </LazyMotion>
        </State>
      </States>
      <States title="Flashback card">
        <State name="rest">
          <SampleCard />
        </State>
        <State name="busy">
          <SampleCard busy />
        </State>
        <State name="focused">
          <SampleCard focused />
        </State>
        <State name="pressed, held">
          <span data-pressed className="block w-full max-w-56">
            <SampleCard />
          </span>
        </State>
      </States>
      <States title="Recent day">
        <State name="on the band: unseen, seen, earlier">
          <span className="no-scrollbar flex w-full gap-4 overflow-x-auto px-4 py-3 glass-band">
            <DayCircle unseen picture={<SamplePicture />} />
            <DayCircle unseen={false} picture={<SamplePicture />} />
            <span className={`${dayCircle} ${glassButton}`}>
              <ChevronRight aria-hidden className="size-6" />
            </span>
          </span>
        </State>
        <State name="on the surface: unseen">
          <DayCircle unseen picture={<SamplePicture />} />
        </State>
        <State name="pressed, held">
          <span data-pressed>
            <DayCircle unseen={false} picture={<SamplePicture />} />
          </span>
        </State>
      </States>
      <States title="Player focus">
        <State name="close, focused">
          <span className="flex rounded-card bg-player p-2 text-on-player player-focus">
            <span className="flex size-11 items-center justify-center rounded-full focus-ring">
              <X aria-hidden className="size-6" />
            </span>
          </span>
        </State>
      </States>
      <States title="Segmented control">
        <State name="default">
          <ThemeDemo />
        </State>
        <State name="segment hover">
          <span className={segmentStyles({ isHovered: true })}>Light</span>
        </State>
        <State name="segment focused">
          <span className={segmentStyles({ isSelected: true, isFocusVisible: true })}>Light</span>
        </State>
      </States>
      <States title="Select row">
        <State name="on the band">
          <div className="flex w-full flex-col py-1 glass-band">
            <LanguageDemo />
          </div>
        </State>
        <State name="focused">
          <span className={selectRowStyles({ isFocusVisible: true, class: 'w-full' })}>
            <span className="flex-1">Language</span>
            <span className="font-normal text-fg-muted">English</span>
          </span>
        </State>
      </States>
      <States title="Text field">
        <State name="default">
          <TextField label="Username or email" defaultValue="mira" />
        </State>
        <State name="hover">
          <StaticField state={{ isHovered: true }} />
        </State>
        <State name="focused">
          <StaticField state={{ isFocusVisible: true }} />
        </State>
        <State name="disabled">
          <TextField label="Username or email" defaultValue="mira" isDisabled />
        </State>
        <State name="invalid">
          <TextField label="Username or email" error="errors.required" />
        </State>
        <State name="description">
          <TextField
            label="Username"
            defaultValue="mira"
            description="Usernames are stored in lowercase."
          />
        </State>
      </States>
      <States title="Number field">
        <State name="between its limits">
          <NumberField
            label="Hours"
            value={4}
            minValue={0}
            maxValue={23}
            onChange={() => undefined}
          />
        </State>
        <State name="at its top">
          <NumberField
            label="Days"
            value={30}
            minValue={0}
            maxValue={30}
            onChange={() => undefined}
          />
        </State>
        <State name="step hover, focused">
          <div className="flex gap-2">
            <span className={stepStyles({ isHovered: true })}>+</span>
            <span className={stepStyles({ isFocusVisible: true })}>+</span>
          </div>
        </State>
      </States>
      <States title="Select">
        <State name="placeholder, description">
          <Select
            label="Storage config"
            placeholder="Select a storage config"
            items={[]}
            value={null}
            onChange={() => undefined}
            description="There is no storage config yet."
          />
        </State>
        <State name="chosen">
          <SelectDemo />
        </State>
        <State name="hover">
          <StaticSelect state={{ isHovered: true }} />
        </State>
        <State name="focused">
          <StaticSelect state={{ isFocusVisible: true }} />
        </State>
        <State name="disabled">
          <Select
            label="Kind"
            items={kindItems}
            value="crawl"
            onChange={() => undefined}
            isDisabled
          />
        </State>
        <State name="options">
          <div className="flex w-full flex-col rounded-field bg-surface-raised p-1 shadow-(--shadow-glass)">
            <span className={optionStyles({ isSelected: true })}>Crawl</span>
            <span className={optionStyles({ isFocused: true })}>Burst detection</span>
            <span className={optionStyles()}>Compact previews</span>
          </div>
        </State>
      </States>
      <States title="Alert">
        <State name="shown">
          <Alert message="login.errors.invalidCredentials" />
        </State>
        <State name="with a count">
          <Alert message="login.errors.triesLeft" count={2} />
        </State>
      </States>
      <States title="Failed">
        <State name="the first page">
          <Failed message="removed.failed" onRetry={() => undefined} />
        </State>
        <State name="a later page">
          <MoreFailed
            paged={{ moreFailed: true, retryMore: () => undefined }}
            message="removed.failedMore"
            className="w-full"
          />
        </State>
      </States>
      <States title="Form status">
        <State name="error, counting down">
          <FormStatus error="login.errors.signInCooldown" retryIn={42} />
        </State>
      </States>
      <States title="Card">
        <State name="padded">
          <Card className="w-full">
            <span className="font-semibold">Appearance</span>
          </Card>
        </State>
      </States>
      <States title="Backdrop">
        <State name="behind a band">
          <div className="relative isolate flex h-40 [transform:translateZ(0)] flex-col justify-center overflow-clip rounded-card px-4">
            <Backdrop />
            <Band title="Workers">
              <p className="px-4 py-3">2 working, 1 idle</p>
            </Band>
          </div>
        </State>
      </States>
      <States title="Hub page">
        <State name="headline above a band, over the backdrop">
          <div className="relative isolate h-96 [transform:translateZ(0)] overflow-clip rounded-card">
            <HubPage title="Admin">
              <Headline>1,204 photos and videos</Headline>
              <Band title="People">
                <p className="px-4 py-3">mira</p>
              </Band>
            </HubPage>
          </div>
        </State>
      </States>
      <States title="Band">
        <State name="titled, with an info button and a count">
          <Band title="People" about="Everyone the library belongs to." end="3 people">
            <p className="px-4 py-3">mira</p>
          </Band>
        </State>
        <State name="striped, untitled">
          <Band striped>
            <p className="px-4 py-3">First row</p>
            <p className="px-4 py-3">Second row</p>
            <p className="px-4 py-3">Third row</p>
          </Band>
        </State>
      </States>
      <States title="Folded">
        <State name="folded, with an action">
          <FoldedDemo size={6} />
        </State>
        <State name="expanded">
          <FoldedDemo size={6} expanded />
        </State>
        <State name="short, with an action">
          <FoldedDemo size={2} />
        </State>
        <State name="empty">
          <FoldedDemo size={0} />
        </State>
      </States>
      <States title="Swipe row">
        <State name="shut">
          <SwipeDemo />
        </State>
        <State name="open">
          <SwipeDemo open />
        </State>
        <State name="open, busy">
          <SwipeDemo open busy />
        </State>
        <State name="action focused">
          <Band>
            <div className="flex h-14 w-44 self-end">
              <span className={swipeActionStyles({ tone: 'neutral', isFocusVisible: true })}>
                <PowerOff aria-hidden className="size-5" />
                Disable
              </span>
              <span className={swipeActionStyles({ tone: 'danger' })}>
                <Trash2 aria-hidden className="size-5" />
                Remove
              </span>
            </div>
          </Band>
        </State>
      </States>
      <States title="Two-sided switch">
        <State name="access, enabled">
          <TwoSidedDemo tone="access" />
        </State>
        <State name="access, disabled">
          <TwoSidedDemo tone="access" selected />
        </State>
        <State name="role, user">
          <TwoSidedDemo tone="role" />
        </State>
        <State name="role, admin">
          <TwoSidedDemo tone="role" selected />
        </State>
        <State name="focused">
          <Band>
            <span className={twoSidedStyles({ tone: 'access', isFocusVisible: true }).base()}>
              <span className={twoSidedStyles({ tone: 'access', isSelected: false }).off()}>
                Enabled
              </span>
              <span className={twoSidedStyles({ tone: 'access', isSelected: false }).track()}>
                <span className={thumbStyles({ isSelected: false })} />
              </span>
              <span className={twoSidedStyles({ tone: 'access', isSelected: false }).on()}>
                Disabled
              </span>
            </span>
          </Band>
        </State>
        <State name="disabled">
          <Band>
            <TwoSidedSwitch
              off="User"
              on="Admin"
              tone="role"
              isSelected={false}
              isDisabled
              onChange={() => undefined}
            />
          </Band>
        </State>
      </States>
      <States title="Pill action">
        <State name="neutral">
          <PillAction icon={KeyRound} onPress={() => undefined}>
            Reset password
          </PillAction>
        </State>
        <State name="danger">
          <PillAction icon={Trash2} tone="danger" onPress={() => undefined}>
            Delete user
          </PillAction>
        </State>
      </States>
      <States title="Tick mark">
        <State name="not selected">
          <TickMark selected={false} />
        </State>
        <State name="selected">
          <TickMark selected />
        </State>
        <State name="over an image">
          <div className="flex rounded-card bg-player p-2">
            <TickMark selected={false} overImage />
          </div>
        </State>
      </States>
      <States title="Selectable tile">
        <State name="browsing">
          <Tile selecting={false} selected={false} />
        </State>
        <State name="selecting, not selected">
          <Tile selecting selected={false} />
        </State>
        <State name="selected">
          <Tile selecting selected />
        </State>
        <State name="Live Photo">
          <Tile selecting={false} selected={false} live />
        </State>
        <State name="focused">
          <div className="w-24">
            <div className={selectableTileStyles({ isFocusVisible: true })}>
              <Blurhash hash={tileMemory.blurhash as string} width={32} height={24} />
            </div>
          </div>
        </State>
      </States>
      <States title="Memory grid">
        <State name="tiles">
          <div className="w-72">
            <MemoryGridDemo />
          </div>
        </State>
        <State name="loading">
          <div className="w-72">
            <GridSkeleton />
          </div>
        </State>
      </States>
      <States title="List viewer">
        <State name="caption and action">
          <ListViewerDemo />
        </State>
      </States>
      <States title="Row">
        <State name="link">
          <Card padded={false} className="w-full">
            <span className={rowLinkStyles}>
              Change password
              <RowChevron />
            </span>
          </Card>
        </State>
        <State name="link with a summary">
          <Card padded={false} className="w-full">
            <span className={rowLinkStyles}>
              <span className="flex-1">Animations</span>
              <span className="font-normal text-fg-muted">On</span>
              <RowChevron />
            </span>
          </Card>
        </State>
        <State name="action">
          <Card padded={false} className="w-full">
            <RowAction icon={SquarePlus} onPress={() => undefined}>
              Install the app
            </RowAction>
          </Card>
        </State>
        <State name="danger">
          <Card padded={false} className="w-full">
            <RowButton onPress={() => undefined}>Sign out</RowButton>
          </Card>
        </State>
      </States>
      <States title="Info button">
        <State name="default">
          <div className="p-2.5">
            <InfoButton label="About Not read">Skipped files are not failures.</InfoButton>
          </div>
        </State>
        <State name="focused">
          <span className="flex w-fit rounded-full focus-ring">
            <span className={infoButtonStyles({ class: 'm-0' })}>
              <Info aria-hidden className="size-5" />
            </span>
          </span>
        </State>
      </States>
      <States title="List title">
        <State name="with its count">
          <div className="w-full px-2.5">
            <ListTitle title="Removed memories" about="What the list holds." total={1234} />
          </div>
        </State>
        <State name="loading or empty">
          <div className="w-full px-2.5">
            <ListTitle title="Undated" about="What the list holds." total={undefined} />
          </div>
        </State>
        <State name="empty list">
          <div className="relative h-32 w-full transform-gpu rounded-card bg-surface">
            <EmptyList />
          </div>
        </State>
      </States>
      <States title="Switch">
        <State name="off">
          <Card padded={false} className="w-full">
            <SwitchDemo />
          </Card>
        </State>
        <State name="on, disabled">
          <Card padded={false} className="w-full">
            <Switch isSelected isDisabled onChange={() => undefined}>
              Admin
            </Switch>
          </Card>
        </State>
        <State name="focused">
          <Card padded={false} className="w-full">
            <span className={switchStyles({ isFocusVisible: true })}>
              Admin
              <span className={trackStyles({ isSelected: true })}>
                <span className={thumbStyles({ isSelected: true })} />
              </span>
            </span>
          </Card>
        </State>
      </States>
      <States title="Slider">
        <State name="default">
          <SliderDemo />
        </State>
        <State name="disabled">
          <Slider
            {...blurSlider()}
            value={10}
            isDisabled
            onChange={nothing}
            onChangeEnd={nothing}
          />
        </State>
        <State name="thumb focused">
          <span className={`relative block h-11 w-full`}>
            <span
              className={sliderThumbStyles({
                isFocusVisible: true,
                className: 'absolute left-1/3 -translate-y-1/2',
              })}
            />
          </span>
        </State>
      </States>
      <States title="Glass preview">
        <State name="drag to try every glass">
          <GlassDemo />
        </State>
      </States>
      <States title="Modal">
        <State name="open">
          <ModalDemo />
        </State>
        <State name="action disabled">
          <ModalDisabledDemo />
        </State>
        <State name="locked, temporary password">
          <TemporaryPasswordDemo />
        </State>
        <State name="at the bottom, the account sheet">
          <BottomModalDemo />
        </State>
      </States>
      <States title="Action bar">
        <State name="above the bottom bar">
          <ActionBarDemo />
        </State>
      </States>
      <States title="Skeleton">
        <State name="on surface">
          <div className="flex w-full flex-col gap-2 rounded-card bg-surface p-3">
            <Skeleton className="aspect-[3/4] w-16 rounded-card" />
            <Skeleton className="h-3 w-20 rounded-full" />
          </div>
        </State>
        <State name="on glass">
          <Card className="w-full gap-2 p-3">
            <Skeleton className="h-4 w-24 rounded-full" />
            <Skeleton className="h-1.5 w-full rounded-full" />
          </Card>
        </State>
      </States>
      <States title="Toast">
        <State name="message">
          <MockToast message="Couldn't save" />
        </State>
        <State name="with action">
          <MockToast message="Memory hidden" action="Undo" />
        </State>
        <State name="focused">
          <MockToast message="Couldn't save" focused />
        </State>
      </States>
    </ThemePanel>
  );
}

function MuteDemo({ label }: Pick<Parameters<typeof Sound>[0], 'label'>) {
  return (
    <span className="relative size-(--pill-height) [--player-pill-bottom:0px] [&>button]:right-0">
      <Sound shown label={label} toggle={() => undefined} />
    </span>
  );
}

function SamplePicture() {
  return <span className="block size-full bg-linear-to-br from-backdrop-warm to-backdrop-cool" />;
}

const snow = `data:image/svg+xml,${encodeURIComponent(
  '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 4 5"><defs><linearGradient id="g" x2="0" y2="1"><stop offset="0" stop-color="#9cc3e6"/><stop offset=".55" stop-color="#e8eef3"/><stop offset="1" stop-color="#ffffff"/></linearGradient></defs><rect width="4" height="5" fill="url(#g)"/></svg>',
)}`;

function SampleCard(states: { busy?: boolean; focused?: boolean }) {
  return (
    <span className="block w-full max-w-56">
      <FlashbackCard
        {...states}
        name="On This Day"
        pictures={[{ key: 0, source: snow, date: '11 Dec 2021', shown: true }]}
      />
    </span>
  );
}

function ModalDemo() {
  const [open, setOpen] = useState(false);
  return (
    <>
      <Button
        onPress={() => {
          setOpen(true);
        }}
      >
        Open
      </Button>
      <Modal
        isOpen={open}
        title="A new version is available"
        onClose={() => {
          setOpen(false);
        }}
        buttons={{ dismiss: 'Later', action: { label: 'Reload', onPress: () => undefined } }}
      />
    </>
  );
}

function BottomModalDemo() {
  return (
    <DialogTrigger>
      <Button>Open</Button>
      <Modal placement="bottom" title="Account">
        <div className="flex flex-col gap-2">
          <AriaButton className={pillActionLook({ on: 'bubble' })}>Change password</AriaButton>
          <AriaButton className={pillActionLook({ tone: 'danger', on: 'bubble' })}>
            Sign out
          </AriaButton>
        </div>
      </Modal>
    </DialogTrigger>
  );
}

function ModalDisabledDemo() {
  const [open, setOpen] = useState(false);
  return (
    <>
      <Button
        onPress={() => {
          setOpen(true);
        }}
      >
        Open
      </Button>
      <Modal
        isOpen={open}
        title="Queue work"
        onClose={() => {
          setOpen(false);
        }}
        buttons={{
          dismiss: 'Cancel',
          action: { label: 'Queue crawl', onPress: () => undefined, isDisabled: true },
        }}
      />
    </>
  );
}

function TemporaryPasswordDemo() {
  const [open, setOpen] = useState(false);
  return (
    <>
      <Button
        onPress={() => {
          setOpen(true);
        }}
      >
        Open
      </Button>
      <TemporaryPasswordDialog
        isOpen={open}
        title="User created"
        note="They must choose their own password when they first sign in."
        password="zoologist-zookeeper-zigzagged"
        onDone={() => {
          setOpen(false);
        }}
      >
        <p className="font-semibold">mira</p>
      </TemporaryPasswordDialog>
    </>
  );
}

const people = ['mira', 'alice', 'cleo', 'dora', 'emil', 'fritz'];

function FoldedDemo({ size, expanded = false }: { size: number; expanded?: boolean }) {
  const [open, setOpen] = useState(expanded);
  return (
    <Band title="People" end={`${String(size)} people`}>
      <Folded
        label="People"
        first={4}
        size={size}
        items={people.slice(0, size)}
        keyOf={(name) => name}
        render={(name) => <p className="px-4 py-3">{name}</p>}
        empty={size === 0}
        expanded={open}
        onExpand={() => {
          setOpen(true);
        }}
        onCollapse={() => {
          setOpen(false);
        }}
        action={
          <AriaButton className={foldActionStyles}>
            <UserPlus aria-hidden className="size-5" />
            Add a person
          </AriaButton>
        }
      />
    </Band>
  );
}

function SwipeDemo({ open: initial = false, busy = false }: { open?: boolean; busy?: boolean }) {
  const [open, setOpen] = useState(initial);
  return (
    <Band>
      <SwipeRow
        open={open}
        onOpenChange={setOpen}
        isDisabled={false}
        busy={busy}
        actions={[
          { label: 'Disable', icon: PowerOff, tone: 'neutral', onPress: () => undefined },
          { label: 'Remove', icon: Trash2, tone: 'danger', onPress: () => undefined },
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

function TwoSidedDemo({ tone, selected = false }: { tone: 'access' | 'role'; selected?: boolean }) {
  const [isSelected, setSelected] = useState(selected);
  const [off, on] = tone === 'access' ? ['Enabled', 'Disabled'] : ['User', 'Admin'];
  return (
    <Band>
      <TwoSidedSwitch
        off={off}
        on={on}
        tone={tone}
        isSelected={isSelected}
        onChange={setSelected}
      />
    </Band>
  );
}

function ActionBarDemo() {
  const [shown, setShown] = useState(false);
  return (
    <>
      <Switch isSelected={shown} onChange={setShown}>
        Show
      </Switch>
      {shown && (
        <ActionBar>
          <Button>Create user</Button>
        </ActionBar>
      )}
    </>
  );
}

const kindItems = [
  { id: 'crawl', text: 'Crawl' },
  { id: 'bursts', text: 'Burst detection' },
  { id: 'previews', text: 'Compact previews' },
];

function SelectDemo() {
  const [value, setValue] = useState('bursts');
  return <Select label="Kind" items={kindItems} value={value} onChange={setValue} />;
}

function StaticSelect({ state }: { state: Parameters<typeof selectTriggerStyles>[0] }) {
  return (
    <div className="flex flex-col gap-1.5">
      <span className="text-small font-medium">Kind</span>
      <span className={selectTriggerStyles(state)}>Crawl</span>
    </div>
  );
}

function SwitchDemo() {
  const [on, setOn] = useState(false);
  return (
    <Switch isSelected={on} onChange={setOn}>
      Admin
    </Switch>
  );
}

const nothing = () => undefined;

function blurSlider() {
  return {
    label: 'Blur',
    ...blurRange(),
    valueLabel: (value: number) => `${String(value)} px`,
  };
}

function opacitySlider() {
  return {
    label: 'Opacity',
    ...opacityRange(),
  };
}

function SliderDemo() {
  const [value, setValue] = useState(10);
  return <Slider {...blurSlider()} value={value} onChange={setValue} onChangeEnd={nothing} />;
}

function GlassDemo() {
  const [glass, setGlass] = useState(glassDefault);
  const choose = (next: typeof glass) => {
    setGlass(next);
    applyGlass(next);
  };
  return (
    <div className="flex w-full flex-col gap-3">
      <GlassPreview />
      <Slider
        {...blurSlider()}
        value={glass.blur}
        onChange={(blur) => {
          choose({ ...glass, blur });
        }}
        onChangeEnd={nothing}
      />
      <Slider
        {...opacitySlider()}
        value={glass.opacity}
        onChange={(opacity) => {
          choose({ ...glass, opacity });
        }}
        onChangeEnd={nothing}
      />
    </div>
  );
}

function ThemeDemo() {
  const [value, setValue] = useState<ThemeName>('system');
  return (
    <SegmentedControl
      label="Theme"
      options={themeNames().map((option) => ({ value: option, label: option }))}
      value={value}
      onChange={setValue}
    />
  );
}

const languageOptions = [
  { value: 'system', label: 'System (English)' },
  { value: 'en', label: 'English' },
  { value: 'de', label: 'Deutsch' },
];

function LanguageDemo() {
  const [value, setValue] = useState('system');
  return (
    <SelectRow
      label="Language"
      options={languageOptions}
      value={value}
      shown={languageOptions.find((option) => option.value === value)?.label ?? ''}
      onChange={setValue}
    />
  );
}

interface TileProps {
  selecting: boolean;
  selected: boolean;
  live?: boolean;
}

function Tile({ selecting, selected, live = false }: TileProps) {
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

function MemoryGridDemo() {
  const selecting = stillSelecting(false, false);
  const live: MemoryMedia = { ...tileMemory, id: 'design-live', mediaType: 'LivePhoto' };
  return (
    <MemoryGrid>
      {[tileMemory, live, { ...tileMemory, id: 'design-third' }].map((memory, index) => (
        <LeavingItem key={memory.id} id={memory.id}>
          <MemoryTile selecting={selecting} index={index} memory={memory} label="Photo" />
        </LeavingItem>
      ))}
    </MemoryGrid>
  );
}

function shown(memory: MemoryMedia) {
  return memory;
}

function ListViewerDemo() {
  const [opened, setOpened] = useState<number | null>(null);
  const close = () => {
    setOpened(null);
  };
  return (
    <>
      <Button
        onPress={() => {
          setOpened(0);
        }}
      >
        Open
      </Button>
      <ListViewer
        label="Hidden"
        screen={{ items: [tileMemory], opened, close, move: () => undefined, memoryOf: shown }}
        title={() => <ViewerCaption>Taken 12 Nov 2019 · hidden 3 days ago</ViewerCaption>}
        action={() => ({ icon: Eye, label: 'Unhide', onPress: close })}
      />
    </>
  );
}

function States({ title, children }: { title: string; children: ReactNode }) {
  return (
    <div className="flex flex-col gap-3">
      <h4 className="font-semibold">{title}</h4>
      <div className="grid grid-cols-2 gap-4">{children}</div>
    </div>
  );
}

function State({ name, children }: { name: string; children: ReactNode }) {
  return (
    <div className="flex flex-col gap-1.5">
      <span className="text-small text-fg-muted">{name}</span>
      {children}
    </div>
  );
}

function StaticField({ state }: { state: Parameters<typeof inputStyles>[0] }) {
  return (
    <div className="flex flex-col gap-1.5">
      <span className="text-small font-medium">Username or email</span>
      <span className={`flex items-center ${inputStyles(state)}`}>mira</span>
    </div>
  );
}
