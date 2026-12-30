import {
  CalendarHeart,
  Eye,
  KeyRound,
  type LucideIcon,
  Settings,
  ShieldUser,
  SquarePlus,
  Trash2,
  UserPlus,
} from 'lucide-react';
import { domAnimation, LazyMotion } from 'motion/react';
import { useState, type ReactNode } from 'react';
import { AccountButton } from '../app/AccountButton';
import { Tab } from '../app/BottomBar';
import { Pill } from '../shared/ui/Pill';
import { knobPlace } from '../shared/ui/knob-place';
import { ActionBar } from '../shared/ui/ActionBar';
import { Alert } from '../shared/ui/Alert';
import { Button } from '../shared/ui/Button';
import { Card } from '../shared/ui/Card';
import { CloseButton } from '../shared/ui/CloseButton';
import { ReturnButton } from '../shared/ui/ReturnButton';
import { DayCircle } from '../shared/ui/DayCircle';
import { EarlierButton } from '../features/on-this-day/EarlierButton';
import { BusyPage, CentredPage } from '../shared/ui/CentredPage';
import { Failed, MoreFailed } from '../shared/ui/Failed';
import { FormStatus } from '../shared/ui/FormStatus';
import { EmptyList } from '../shared/ui/EmptyList';
import { InfoButton } from '../shared/ui/InfoButton';
import { ListTitle } from '../shared/ui/ListTitle';
import { themes as themeNames, type Theme as ThemeName } from '../shared/theme';
import { SegmentedControl } from '../shared/ui/SegmentedControl';
import { SelectRow } from '../shared/ui/SelectRow';
import { Skeleton } from '../shared/ui/Skeleton';
import { TwoSidedSwitch } from '../shared/ui/TwoSidedSwitch';
import { Backdrop } from '../shared/ui/Backdrop';
import { Band } from '../shared/ui/Band';
import { FoldAction, Folded } from '../shared/ui/Folded';
import { Headline, HubPage } from '../shared/ui/HubPage';
import { PillAction } from '../shared/ui/PillAction';
import { StackFace } from '../features/settings/StackFace';
import { blurhashOf } from '../shared/blurhash';
import { Switch } from '../shared/ui/Switch';
import { Modal } from '../shared/ui/Modal';
import { TemporaryPasswordDialog } from '../shared/ui/TemporaryPasswordDialog';
import { LeavingItem } from '../shared/ui/Leaving';
import { GridSkeleton, MemoryGrid, MemoryTile, OpeningTile } from '../shared/ui/MemoryGrid';
import { ListViewer, ViewerCaption } from '../shared/ui/ListViewer';
import { TickMark } from '../shared/ui/TickMark';
import type { MemoryMedia } from '../api/memories';
import { NumberField } from '../shared/ui/NumberField';
import {
  BurstBadge,
  LiveButton,
  PauseButton,
  PlayerAction,
  Sound,
} from '../shared/ui/PlayerControls';
import { ViewerTop } from '../shared/ui/Viewer';
import { Select } from '../shared/ui/Select';
import { RowAction, RowButton, RowLink } from '../shared/ui/Row';
import { TextField } from '../shared/ui/TextField';
import { stackDepths } from '../shared/stack-depths';
import { contrastRatio, themeColours, type Theme, type ThemeColours } from '../shared/ui/contrast';
import { GlassPreview } from '../shared/ui/GlassPreview';
import { Motion } from './Motion';
import { stillSelecting, tileMemory } from './tiles';
import { Slider } from '../shared/ui/Slider';
import { applyGlass, glassDefault, opacityRange } from '../shared/glass';
import { pinnedEntries } from './pinned-entries';
import { inSection } from './pinned-section';
import { tv } from '../shared/ui/tv';
import { Pinned } from './Pinned';
import {
  blurSlider,
  kindItems,
  nothing,
  SampleCard,
  SamplePicture,
  SwipeDemo,
  SwipeRowsDemo,
  Tile,
  ToastSample,
} from './samples';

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
    <div className="mx-auto flex max-w-384 flex-col gap-10 p-3 sm:p-6">
      <h1 className="text-title font-semibold">Anichron design</h1>
      {underReview.map((Review) => (
        <Section key="under-review" id="under-review" title="Under review">
          <div className="grid gap-6 xl:grid-cols-2">
            {themes.map((theme) => (
              <ThemePanel key={theme} theme={theme}>
                <Review />
              </ThemePanel>
            ))}
          </div>
        </Section>
      ))}
      <Section title="Palette">
        <div className="grid gap-6 xl:grid-cols-2">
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
        <div className="grid gap-6 xl:grid-cols-2">
          {themes.map((theme) => (
            <LoginMock key={theme} theme={theme} />
          ))}
        </div>
      </Section>
      <Section title="Floating glass">
        <div className="grid gap-6 xl:grid-cols-2">
          {themes.map((theme) => (
            <Floating key={theme} theme={theme} />
          ))}
        </div>
      </Section>
      <Section title="Starting">
        <div className="grid gap-6 xl:grid-cols-2">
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
        <div className="grid gap-6 xl:grid-cols-2">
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
            <TextField label="Username or email" defaultValue="mira" />
            <TextField label="Password" type="password" defaultValue="correct-horse" />
            <Button className="mt-2">Sign in</Button>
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
          icon={Icon}
        />
      ))}
    </Pill>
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
        <span className="text-small">toasts at the pill&apos;s width</span>
        <ToastSample
          messages={[
            { message: 'story.notSaved' },
            { message: 'story.hidden', action: { label: 'story.undo', onAction: nothing } },
            { message: 'errors.serviceUnavailable' },
          ]}
        />
      </div>
      <div
        className="flex flex-col items-center gap-2 rounded-card bg-player p-4 py-8"
        style={{ colorScheme: theme }}
      >
        <span className="text-small text-on-player">in the story, over the player</span>
        <ToastSample
          inPlayer
          messages={[
            { message: 'story.notSaved' },
            { message: 'story.hidden', action: { label: 'story.undo', onAction: nothing } },
          ]}
          className="text-fg"
        />
      </div>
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
        <State name="disabled">
          <Button isDisabled>Sign in</Button>
        </State>
        <State name="secondary">
          <Button variant="secondary">Later</Button>
        </State>
        <State name="danger">
          <Button variant="danger">Sign out</Button>
        </State>
      </States>
      <States title="Press (hold each)">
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
        <State name="toast action" wide>
          <ToastSample
            messages={[
              { message: 'story.hidden', action: { label: 'story.undo', onAction: nothing } },
            ]}
          />
        </State>
        <State name="player controls" wide>
          <div className="relative flex h-32 w-full items-start gap-2 rounded-card bg-player p-2 text-on-player">
            <PauseButton label="viewer.pause" toggle={() => undefined} />
            <LiveButton shown live="still" play={() => undefined} />
            <BurstBadge count={5} open={() => undefined} />
            <span className="rounded-full player-glass">
              <PlayerAction icon={Eye} label="Unhide" onPress={nothing} />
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
          <span className="block w-full max-w-56">
            <SampleCard />
          </span>
        </State>
        <State name="busy">
          <span className="block w-full max-w-56">
            <SampleCard busy />
          </span>
        </State>
      </States>
      <States title="Recent day">
        <State name="on the band: unseen, seen, earlier" wide>
          <span className="no-scrollbar flex w-full gap-4 overflow-x-auto px-4 py-3 glass-band">
            <DayCircle unseen picture={<SamplePicture />} blurhash={tileMemory.blurhash} />
            <DayCircle unseen={false} picture={<SamplePicture />} />
            <EarlierButton label="Earlier" disabled={false} loading={false} onPress={nothing} />
          </span>
        </State>
        <State name="on the surface: unseen">
          <DayCircle unseen picture={<SamplePicture />} />
        </State>
      </States>
      <States title="Library stack">
        <State name="with memories, new">
          <div className="flex w-24 flex-col gap-2">
            <StackFace
              name="Removed"
              total="3"
              empty={false}
              fresh
              covers={stackDepths().map((depth) => ({
                depth,
                thumbnail: null,
                hash: blurhashOf(tileMemory),
              }))}
              state={{}}
            />
          </div>
        </State>
        <State name="empty">
          <div className="flex w-24 flex-col gap-2">
            <StackFace
              name="Undated"
              total="0"
              empty
              covers={[{ depth: 0, thumbnail: null, hash: null }]}
              state={{}}
            />
          </div>
        </State>
      </States>
      <States title="Player focus" />
      <States title="Segmented control">
        <State name="default">
          <ThemeDemo />
        </State>
      </States>
      <States title="Select row">
        <State name="on the band">
          <div className="flex w-full flex-col py-1 glass-band">
            <LanguageDemo />
          </div>
        </State>
      </States>
      <States title="Text field">
        <State name="default">
          <TextField label="Username or email" defaultValue="mira" />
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
        <State name="disabled">
          <Select
            label="Kind"
            items={kindItems}
            value="crawl"
            onChange={() => undefined}
            isDisabled
          />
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
        <State name="several, the first and last open">
          <SwipeRowsDemo />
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
      </States>
      <States title="Memory grid">
        <State name="tiles">
          <div className="w-full max-w-72">
            <MemoryGridDemo />
          </div>
        </State>
        <State name="tiles that only open">
          <div className="w-full max-w-72">
            <MemoryGrid>
              <li>
                <OpeningTile memory={tileMemory} label="Photo" open={nothing} />
              </li>
            </MemoryGrid>
          </div>
        </State>
        <State name="loading">
          <div className="w-full max-w-72">
            <GridSkeleton />
          </div>
        </State>
      </States>
      <States title="List viewer">
        <State name="caption and action">
          <ListViewerDemo
            label="Hidden"
            caption="Taken 12 Nov 2019 · hidden 3 days ago"
            action={{ icon: Eye, label: 'Unhide' }}
          />
        </State>
        <State name="caption only">
          <ListViewerDemo label="Undated" caption="Modified 20 Oct 2022" />
        </State>
      </States>
      <States title="Row">
        <State name="link">
          <Card padded={false} className="w-full">
            <RowLink to="/">Change password</RowLink>
          </Card>
        </State>
        <State name="link with a summary">
          <Card padded={false} className="w-full">
            <RowLink to="/" detail="On">
              Animations
            </RowLink>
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
            onChangeCancel={nothing}
          />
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
          <AccountButton show={nothing} />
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
      <States title="Toast" single>
        <State name="message">
          <ToastSample messages={[{ message: 'story.notSaved' }]} />
        </State>
        <State name="with action">
          <ToastSample
            messages={[
              { message: 'story.hidden', action: { label: 'story.undo', onAction: nothing } },
            ]}
          />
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
          <FoldAction icon={UserPlus} onPress={nothing}>
            Add a person
          </FoldAction>
        }
      />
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

function SelectDemo() {
  const [value, setValue] = useState('bursts');
  return <Select label="Kind" items={kindItems} value={value} onChange={setValue} />;
}

function SwitchDemo() {
  const [on, setOn] = useState(false);
  return (
    <Switch isSelected={on} onChange={setOn}>
      Admin
    </Switch>
  );
}

function opacitySlider() {
  return {
    label: 'Opacity',
    ...opacityRange(),
  };
}

function SliderDemo() {
  const [value, setValue] = useState(10);
  return (
    <Slider
      {...blurSlider()}
      value={value}
      onChange={setValue}
      onChangeEnd={nothing}
      onChangeCancel={setValue}
    />
  );
}

function GlassDemo() {
  const [glass, setGlass] = useState(glassDefault);
  const choose = (next: typeof glass) => {
    setGlass(next);
    applyGlass(next);
  };
  const chooseBlur = (blur: number) => {
    choose({ ...glass, blur });
  };
  const chooseOpacity = (opacity: number) => {
    choose({ ...glass, opacity });
  };
  return (
    <div className="flex w-full flex-col gap-3">
      <GlassPreview />
      <Slider
        {...blurSlider()}
        value={glass.blur}
        onChange={chooseBlur}
        onChangeEnd={nothing}
        onChangeCancel={chooseBlur}
      />
      <Slider
        {...opacitySlider()}
        value={glass.opacity}
        onChange={chooseOpacity}
        onChangeEnd={nothing}
        onChangeCancel={chooseOpacity}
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

interface ListViewerDemoProps {
  label: string;
  caption: string;
  action?: { icon: LucideIcon; label: string };
}

function ListViewerDemo({ label, caption, action }: ListViewerDemoProps) {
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
        label={label}
        screen={{ items: [tileMemory], opened, close, move: () => undefined, memoryOf: shown }}
        title={() => <ViewerCaption>{caption}</ViewerCaption>}
        action={action && (() => ({ ...action, onPress: close }))}
      />
    </>
  );
}

const statesGrid = tv({
  base: 'grid grid-cols-1 gap-4 sm:grid-cols-2',
  variants: { single: { true: 'sm:grid-cols-1' } },
});

const stateCell = tv({
  base: 'flex flex-col gap-1.5',
  variants: { wide: { true: 'sm:col-span-2' } },
});

function States({
  title,
  single,
  children,
}: {
  title: string;
  single?: boolean;
  children?: ReactNode;
}) {
  return (
    <div className="flex flex-col gap-3">
      <h4 className="font-semibold">{title}</h4>
      <div className={statesGrid({ single })}>
        {children}
        {inSection(pinnedEntries(), title).map(({ name, entry }) => (
          <State key={name} name={name}>
            <Pinned {...entry.pinned}>{entry.render()}</Pinned>
          </State>
        ))}
      </div>
    </div>
  );
}

function State({ name, wide, children }: { name: string; wide?: boolean; children: ReactNode }) {
  return (
    <div className={stateCell({ wide })}>
      <span className="text-small text-fg-muted">{name}</span>
      {children}
    </div>
  );
}
