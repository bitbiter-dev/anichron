import type { ReactNode } from 'react';
import { Band } from '../shared/ui/Band';
import { Button } from '../shared/ui/Button';
import { CloseButton } from '../shared/ui/CloseButton';
import { DayCircle } from '../shared/ui/DayCircle';
import { InfoButton } from '../shared/ui/InfoButton';
import { NumberField } from '../shared/ui/NumberField';
import type { PinTarget } from '../shared/ui/pinned';
import { SegmentedControl } from '../shared/ui/SegmentedControl';
import { Select, SelectOptions } from '../shared/ui/Select';
import { SelectRow } from '../shared/ui/SelectRow';
import { Slider } from '../shared/ui/Slider';
import { Switch } from '../shared/ui/Switch';
import { TextField } from '../shared/ui/TextField';
import { ThumbnailLink } from '../shared/ui/ThumbnailLink';
import { TwoSidedSwitch } from '../shared/ui/TwoSidedSwitch';
import {
  blurSlider,
  kindItems,
  nothing,
  SampleCard,
  SamplePicture,
  SwipeDemo,
  Tile,
  ToastSample,
} from './samples';

export interface PinnedEntry {
  section: string;
  name: string;
  pinned: PinTarget;
  part: { role: string; name: string | RegExp };
  keys?: string;
  render: () => ReactNode;
}

const themes = ['system', 'light', 'dark'].map((theme) => ({ value: theme, label: theme }));

const languages = [
  { value: 'system', label: 'System (English)' },
  { value: 'en', label: 'English' },
];

function theme(value: string) {
  return <SegmentedControl label="Theme" options={themes} value={value} onChange={nothing} />;
}

function thumbnail(face: Parameters<typeof ThumbnailLink>[0]['face'], className = '') {
  return (
    <ThumbnailLink
      to="/"
      aria-label="On This Day"
      look={() => `block outline-none ${className}`}
      face={face}
    />
  );
}

function signIn() {
  return <Button>Sign in</Button>;
}

function usernameField() {
  return <TextField label="Username or email" defaultValue="mira" />;
}

function kindSelect() {
  return <Select label="Kind" items={kindItems} value="crawl" onChange={nothing} />;
}

export function pinnedEntries(): PinnedEntry[] {
  const signInButton = { role: 'button', name: 'Sign in' } as const;
  return [
    {
      section: 'Button',
      name: 'hover',
      pinned: { part: 'button', pin: 'hover' },
      part: signInButton,
      render: signIn,
    },
    {
      section: 'Button',
      name: 'pressed',
      pinned: { part: 'button', pin: 'press' },
      part: signInButton,
      render: signIn,
    },
    {
      section: 'Button',
      name: 'focused',
      pinned: { part: 'button', pin: 'focus' },
      part: signInButton,
      render: signIn,
    },
    {
      section: 'Button',
      name: 'danger, focused',
      pinned: { part: 'button', pin: 'focus' },
      part: { role: 'button', name: 'Sign out' },
      render: () => <Button variant="danger">Sign out</Button>,
    },
    {
      section: 'Flashback card',
      name: 'focused',
      pinned: { part: 'thumbnail', pin: 'focus' },
      part: { role: 'link', name: 'On This Day' },
      render: () => thumbnail((state) => <SampleCard state={state} />, 'w-full max-w-56'),
    },
    {
      section: 'Flashback card',
      name: 'pressed, held',
      pinned: { part: 'thumbnail', pin: 'press' },
      part: { role: 'link', name: 'On This Day' },
      render: () => thumbnail((state) => <SampleCard state={state} />, 'w-full max-w-56'),
    },
    {
      section: 'Recent day',
      name: 'pressed, held',
      pinned: { part: 'thumbnail', pin: 'press' },
      part: { role: 'link', name: 'On This Day' },
      render: () =>
        thumbnail((state) => (
          <DayCircle unseen={false} pressed={state.isPressed} picture={<SamplePicture />} />
        )),
    },
    {
      section: 'Player focus',
      name: 'close, focused',
      pinned: { part: 'close', pin: 'focus' },
      part: { role: 'button', name: 'Close' },
      render: () => (
        <span className="flex rounded-card bg-player p-2 text-on-player player-focus">
          <CloseButton close={nothing} />
        </span>
      ),
    },
    {
      section: 'Segmented control',
      name: 'segment hover',
      pinned: { part: 'segment', id: 'light', pin: 'hover' },
      part: { role: 'radio', name: 'light' },
      render: () => theme('system'),
    },
    {
      section: 'Segmented control',
      name: 'segment focused',
      pinned: { part: 'segment', id: 'light', pin: 'focus' },
      part: { role: 'radio', name: 'light' },
      render: () => theme('light'),
    },
    {
      section: 'Select row',
      name: 'focused',
      pinned: { part: 'select-row', pin: 'focus' },
      part: { role: 'combobox', name: 'Language' },
      render: () => (
        <div className="flex w-full flex-col py-1 glass-band">
          <SelectRow
            label="Language"
            options={languages}
            value="en"
            shown="English"
            onChange={nothing}
          />
        </div>
      ),
    },
    {
      section: 'Text field',
      name: 'hover',
      pinned: { part: 'input', pin: 'hover' },
      part: { role: 'textbox', name: 'Username or email' },
      render: usernameField,
    },
    {
      section: 'Text field',
      name: 'focused',
      pinned: { part: 'input', pin: 'focus' },
      part: { role: 'textbox', name: 'Username or email' },
      render: usernameField,
    },
    {
      section: 'Number field',
      name: 'step hover',
      pinned: { part: 'step', id: 'increment', pin: 'hover' },
      part: { role: 'button', name: /^Increase/ },
      render: () => (
        <NumberField label="Hours" value={4} minValue={0} maxValue={23} onChange={nothing} />
      ),
    },
    {
      section: 'Select',
      name: 'hover',
      pinned: { part: 'select-trigger', pin: 'hover' },
      part: { role: 'button', name: /Kind/ },
      render: kindSelect,
    },
    {
      section: 'Select',
      name: 'focused',
      pinned: { part: 'select-trigger', pin: 'focus' },
      part: { role: 'button', name: /Kind/ },
      render: kindSelect,
    },
    {
      section: 'Select',
      name: 'options',
      pinned: { part: 'option', id: 'bursts', pin: 'focus' },
      part: { role: 'option', name: 'Burst detection' },
      keys: '{Tab}{ArrowDown}',
      render: () => (
        <div className="flex w-full flex-col rounded-field bg-surface-raised p-1 shadow-(--shadow-glass)">
          <SelectOptions
            aria-label="Kind"
            items={kindItems}
            selectionMode="single"
            selectedKeys={['crawl']}
          />
        </div>
      ),
    },
    {
      section: 'Swipe row',
      name: 'action focused',
      pinned: { part: 'swipe-action', id: 'Disable', pin: 'focus' },
      part: { role: 'button', name: 'Disable' },
      render: () => <SwipeDemo open />,
    },
    {
      section: 'Two-sided switch',
      name: 'focused',
      pinned: { part: 'switch', pin: 'focus' },
      part: { role: 'switch', name: 'Disabled' },
      render: () => (
        <Band>
          <TwoSidedSwitch
            off="Enabled"
            on="Disabled"
            tone="access"
            isSelected={false}
            onChange={nothing}
          />
        </Band>
      ),
    },
    {
      section: 'Selectable tile',
      name: 'focused',
      pinned: { part: 'tile', pin: 'focus' },
      part: { role: 'button', name: 'Photo' },
      render: () => <Tile selecting={false} selected={false} />,
    },
    {
      section: 'Info button',
      name: 'focused',
      pinned: { part: 'info', pin: 'focus' },
      part: { role: 'button', name: 'About Not read' },
      render: () => (
        <div className="p-2.5">
          <InfoButton label="About Not read">Skipped files are not failures.</InfoButton>
        </div>
      ),
    },
    {
      section: 'Switch',
      name: 'focused',
      pinned: { part: 'switch', pin: 'focus' },
      part: { role: 'switch', name: 'Admin' },
      render: () => (
        <Switch isSelected onChange={nothing}>
          Admin
        </Switch>
      ),
    },
    {
      section: 'Slider',
      name: 'thumb focused',
      pinned: { part: 'slider-thumb', pin: 'focus' },
      part: { role: 'slider', name: 'Blur' },
      render: () => (
        <Slider {...blurSlider()} value={10} onChange={nothing} onChangeEnd={nothing} />
      ),
    },
    {
      section: 'Toast',
      name: 'focused',
      pinned: { part: 'toast', pin: 'focus' },
      part: { role: 'alertdialog', name: /Memory hidden/ },
      render: () => (
        <ToastSample
          messages={[
            { message: 'story.hidden', action: { label: 'story.undo', onAction: nothing } },
          ]}
          className="h-36"
        />
      ),
    },
  ];
}

export function pinnedEntry(section: string, name: string) {
  return pinnedEntries().find((entry) => entry.section === section && entry.name === name);
}
