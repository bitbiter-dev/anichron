// PROTOTYPE, throwaway: every Admin screen in C. See prototype.ts.
import {
  ChevronRight,
  FolderPlus,
  ListPlus,
  Power,
  PowerOff,
  ChevronDown,
  KeyRound,
  type LucideIcon,
  Trash2,
  UserPlus,
} from 'lucide-react';
import { Fragment, type ReactNode, useRef, useState } from 'react';
import { Button } from '../../shared/ui/Button';
import { Band, Group, Pill, RowLink, ShareBar, Status, TitleLine } from './parts';
import {
  about,
  count,
  type Folder,
  folderMark,
  folderTone,
  go,
  firstOf,
  hiddenOf,
  type Item,
  libraryLine,
  type Person,
  personMark,
  personParts,
  initialOf,
  roleOf,
  rootOf,
  shareLine,
  shownPeople,
  plural,
  type Schedule,
  type Screen,
  selectedUser,
  type StorageRow,
  storageRows,
  settlesOpen,
  swipeOffset,
  swipeReveal,
  type Worker,
  workerStates,
  type World,
} from './prototype';

interface Props {
  w: World;
}

// ---------- Admin: the library's people and the Workers live here, nowhere else ----------

export function Hub({ w }: Props) {
  return (
    <>
      <h1 className="sr-only">Admin</h1>
      <p aria-hidden className="greeting font-bold tracking-tight">
        {libraryLine(w.total)}
      </p>
      <Workers workers={w.workers} />
      <People w={w} end={plural(w.people.length, 'person', 'people')} />
    </>
  );
}

function People({ w, end }: { w: World; end: string }) {
  return (
    <Group heading="People" end={end}>
      <Folded
        first={shownPeople}
        items={w.people}
        keyOf={(p) => p.name}
        render={(p) => <PersonRow p={p} total={w.total} />}
        action={<RowAction icon={UserPlus} label="Add a person" to="new user" />}
      />
    </Group>
  );
}

interface FoldedProps<T> {
  first?: number;
  items: T[];
  keyOf: (item: T) => string;
  render: (item: T) => ReactNode;
  action?: ReactNode;
}

function Folded<T>({ first, items, keyOf, render, action }: FoldedProps<T>) {
  const [open, setOpen] = useState(false);
  return (
    <>
      {firstOf(items, open, first).map((item) => (
        <Fragment key={keyOf(item)}>{render(item)}</Fragment>
      ))}
      <FoldFoot
        hidden={hiddenOf(items, first)}
        open={open}
        toggle={() => {
          setOpen(!open);
        }}
        action={action}
      />
    </>
  );
}

interface FoldFootProps {
  hidden: number;
  open: boolean;
  toggle: () => void;
  action: ReactNode;
}

function FoldFoot({ hidden, open, toggle, action }: FoldFootProps) {
  if (hidden === 0 && !action) return null;
  return (
    <div className="fold-foot flex min-h-12 items-center justify-between">
      <Fold hidden={hidden} open={open} toggle={toggle} />
      {action}
    </div>
  );
}

function PersonRow({ p, total }: { p: Person; total: number }) {
  return (
    <RowLink
      to="user"
      title={
        <span className="flex items-baseline justify-between gap-3">
          <NameLine p={p} />
          <PersonMark p={p} />
        </span>
      }
      detail={
        <span className="block pt-1.5">
          <ShareBar parts={personParts(p)} whole={total} />
        </span>
      }
    />
  );
}

function PersonMark({ p }: { p: Person }) {
  const mark = personMark(p);
  return (
    <span
      data-tone={mark.tone}
      className="status text-small font-normal text-fg-muted tabular-nums"
    >
      {mark.text}
    </span>
  );
}

function NameLine({ p }: { p: Person }) {
  return (
    <span className="flex min-w-0 items-baseline gap-2">
      {p.name}
      <span className="truncate text-small font-normal text-fg-muted">{p.marks.join(', ')}</span>
    </span>
  );
}

function Fold({ hidden, open, toggle }: { hidden: number; open: boolean; toggle: () => void }) {
  if (hidden === 0) return <span />;
  return (
    <button
      type="button"
      aria-expanded={open}
      onClick={toggle}
      className="flex min-h-12 items-center gap-2 rounded-full px-4 text-left text-fg-muted outline-none focus-visible:focus-ring"
    >
      <ChevronDown aria-hidden className="fold-chevron size-5" />
      {open ? 'Show fewer' : 'Show all'}
    </button>
  );
}

function RowAction({ icon: Icon, label, to }: { icon: LucideIcon; label: string; to?: Screen }) {
  return (
    <a
      href="#action"
      onClick={go(to)}
      className="flex min-h-12 items-center gap-2 rounded-full px-4 font-semibold text-accent outline-none focus-visible:focus-ring"
    >
      <Icon aria-hidden className="size-5" />
      {label}
    </a>
  );
}

function Workers({ workers }: { workers: Worker[] }) {
  return (
    <Group heading="Workers" end={plural(workers.length, 'Worker', 'Workers')}>
      <a
        href="#workers"
        onClick={go('workers')}
        className="flex min-h-12 items-center justify-between gap-3 px-4 py-3 outline-none focus-visible:focus-ring-inset"
      >
        <WorkerStates workers={workers} />
        <ChevronRight aria-hidden className="size-5 text-fg-muted" />
      </a>
    </Group>
  );
}

function WorkerStates({ workers }: { workers: Worker[] }) {
  if (workers.length === 0)
    return <span className="text-fg-muted">No Worker has reported yet</span>;
  return (
    <span className="flex flex-wrap items-center gap-x-4 gap-y-1">
      {workerStates(workers).map(({ tone, text }) => (
        <Status key={text} tone={tone}>
          <span className="text-body tabular-nums">{text}</span>
        </Status>
      ))}
    </span>
  );
}

function WorkerRow({ wk }: { wk: Worker }) {
  return (
    <div className="flex min-h-12 items-center justify-between gap-3 px-4 py-3">
      <span className="flex min-w-0 flex-col">
        <span className="truncate font-semibold">{wk.name}</span>
        <span className="truncate text-small text-fg-muted">{wk.detail}</span>
      </span>
      <Status tone={wk.tone}>{wk.state}</Status>
    </div>
  );
}

export function WorkersPage({ w }: Props) {
  return (
    <>
      <TitleLine title="Work queue" about={about.workers} />
      <Section
        heading="Workers"
        end={plural(w.workers.length, 'Worker', 'Workers')}
        empty={w.workers.length === 0}
      >
        <Folded items={w.workers} keyOf={(wk) => wk.name} render={(wk) => <WorkerRow wk={wk} />} />
      </Section>
      <Items
        heading="Active"
        items={w.active}
        action={<RowAction icon={ListPlus} label="Queue work" />}
      />
      <Section heading="Schedules" about={about.schedules} empty={false}>
        <Folded items={w.schedules} keyOf={(s) => s.kind} render={(s) => <ScheduleRow s={s} />} />
      </Section>
      <Items heading="Finished" items={w.finished} />
    </>
  );
}

// ---------- Storage, a band on the hub ----------

function StorageBand({ p }: { p: Person }) {
  const rows = storageRows(p);
  const root = rootOf(p);
  const [swiped, setSwiped] = useState<string | undefined>();
  return (
    <Group heading="Storage" end={root}>
      <Folded
        items={rows}
        keyOf={(row) => row.key}
        render={(row) => (
          <SwipeRow
            row={row}
            open={swiped === row.key}
            setOpen={(open) => {
              setSwiped(open ? row.key : undefined);
            }}
          />
        )}
        action={<RowAction icon={FolderPlus} label="Add folder" />}
      />
    </Group>
  );
}

interface SwipeRowProps {
  row: StorageRow;
  open: boolean;
  setOpen: (open: boolean) => void;
}

function SwipeRow({ row, open, setOpen }: SwipeRowProps) {
  const [drag, setDrag] = useState<number | undefined>();
  const start = useRef<{ x: number; base: number } | undefined>(undefined);
  const base = open ? -swipeReveal : 0;
  const offset = drag ?? base;
  const end = () => {
    if (drag !== undefined) setOpen(settlesOpen(drag));
    setDrag(undefined);
    start.current = undefined;
  };
  return (
    <div className="overflow-hidden">
      <div
        data-dragging={drag !== undefined || undefined}
        className="swipe flex touch-pan-y"
        style={{ transform: `translateX(${String(offset)}px)` }}
        onPointerDown={(event) => {
          start.current = { x: event.clientX, base };
          event.currentTarget.setPointerCapture(event.pointerId);
        }}
        onPointerMove={(event) => {
          const from = start.current;
          if (from) setDrag(swipeOffset(from.base, event.clientX - from.x));
        }}
        onPointerUp={end}
        onPointerCancel={end}
      >
        <StorageLine row={row} />
        <SwipeActions folder={row.folder} />
      </div>
    </div>
  );
}

function StorageLine({ row }: { row: StorageRow }) {
  return (
    <div className="flex min-h-12 w-full shrink-0 items-center justify-between gap-3 px-4 py-2.5 select-none">
      <span className="min-w-0 truncate">{row.path}</span>
      <FolderCount f={row.folder} />
    </div>
  );
}

function SwipeActions({ folder }: { folder: Folder }) {
  const Toggle = folder.disabled ? Power : PowerOff;
  return (
    <div className="flex shrink-0" style={{ width: `${String(swipeReveal)}px` }}>
      <button
        type="button"
        className="swipe-disable flex flex-1 flex-col items-center justify-center gap-1 text-small font-semibold outline-none focus-visible:focus-ring-inset"
      >
        <Toggle aria-hidden className="size-5" />
        {folder.disabled ? 'Enable' : 'Disable'}
      </button>
      <button
        type="button"
        className="swipe-remove flex flex-1 flex-col items-center justify-center gap-1 text-small font-semibold outline-none focus-visible:focus-ring-inset"
      >
        <Trash2 aria-hidden className="size-5" />
        Remove
      </button>
    </div>
  );
}

// ---------- A user ----------

export function User({ w }: Props) {
  const p = selectedUser(w);
  return (
    <>
      <Profile p={p} total={w.total} />
      <StorageBand p={p} />
      <Actions p={p} />
    </>
  );
}

function Profile({ p, total }: { p: Person; total: number }) {
  return (
    <header className="flex flex-col gap-4">
      <div className="flex items-center gap-4">
        <span
          aria-hidden
          className="avatar flex size-16 shrink-0 items-center justify-center rounded-full text-title font-bold"
        >
          {initialOf(p)}
        </span>
        <div className="flex min-w-0 flex-col">
          <h1 className="truncate text-title font-bold">{p.name}</h1>
          <span className="truncate text-fg-muted">{p.email}</span>
          <span className="text-small text-fg-muted">{roleOf(p)}</span>
        </div>
      </div>
      <div className="flex flex-col gap-1.5">
        <span className="flex items-baseline justify-between gap-3">
          <span className="font-semibold tabular-nums">
            {plural(p.count, 'photo or video', 'photos and videos')}
          </span>
          <span className="text-small text-fg-muted">{shareLine(p, total)}</span>
        </span>
        <ShareBar parts={personParts(p)} whole={total} />
      </div>
    </header>
  );
}

function BottomActions({ rows = 1, children }: { rows?: number; children: ReactNode }) {
  return (
    <>
      <div
        aria-hidden
        className="mt-auto shrink-0"
        style={{ height: `${String(rows * 3.75)}rem` }}
      />
      <div
        data-rows={rows}
        className="bottom-actions absolute inset-x-4 bottom-26 z-20 grid grid-cols-2 gap-2 data-[rows=1]:auto-cols-fr data-[rows=1]:grid-flow-col data-[rows=1]:grid-cols-none"
      >
        {children}
      </div>
    </>
  );
}

function FolderCount({ f }: { f: Folder }) {
  const mark = folderMark(f);
  if (mark)
    return (
      <Status tone={folderTone(f)} calm>
        {mark}
      </Status>
    );
  return <span className="text-small text-fg-muted tabular-nums">{count(f.count)}</span>;
}

function Actions({ p }: { p: Person }) {
  const [admin, setAdmin] = useState(p.marks.includes('Admin'));
  const [disabled, setDisabled] = useState(p.disabled);
  return (
    <>
      <Band>
        <TwoSided
          label="Disabled"
          off="Enabled"
          on="Disabled"
          look="access"
          value={disabled}
          set={setDisabled}
        />
        <TwoSided label="Admin" off="User" on="Admin" look="role" value={admin} set={setAdmin} />
      </Band>
      <BottomActions>
        <Pill icon={KeyRound} label="Reset password" />
        <Pill icon={Trash2} label="Delete user" danger />
      </BottomActions>
    </>
  );
}

interface TwoSidedProps {
  label: string;
  off: string;
  on: string;
  look: 'access' | 'role';
  value: boolean;
  set: (value: boolean) => void;
}

function TwoSided({ label, off, on, look, value, set }: TwoSidedProps) {
  return (
    <button
      type="button"
      role="switch"
      aria-checked={value}
      aria-label={label}
      data-look={look}
      onClick={() => {
        set(!value);
      }}
      className="two-sided grid min-h-12 w-full grid-cols-[1fr_auto_1fr] items-center gap-4 px-4 outline-none focus-visible:focus-ring-inset"
    >
      <span className="side-off text-right">{off}</span>
      <span aria-hidden className="two-track flex h-7 w-12 items-center rounded-full p-0.5">
        <span className="two-thumb size-6 rounded-full bg-surface-raised shadow-(--shadow-glass)" />
      </span>
      <span className="side-on text-left">{on}</span>
    </button>
  );
}

// ---------- A new user ----------

export function NewUser() {
  return (
    <>
      <TitleLine title="New user" />
      <Band className="gap-4 px-4 py-4">
        <Field label="Username" note="Usernames are stored in lowercase." />
        <Field label="Email" />
      </Band>
      <p className="text-center text-small text-fg-muted">
        They choose their own password the first time they sign in.
      </p>
      <BottomActions>
        <Button>Create</Button>
      </BottomActions>
    </>
  );
}

function Field({ label, note }: { label: string; note?: string }) {
  return (
    <label className="flex flex-col gap-1.5">
      <span className="text-small font-medium">{label}</span>
      <input className="field min-h-11 rounded-field px-3 outline-none focus-visible:focus-ring" />
      <FieldNote note={note} />
    </label>
  );
}

function FieldNote({ note }: { note: string | undefined }) {
  if (!note) return null;
  return <span className="text-small text-fg-muted">{note}</span>;
}

// ---------- Work items ----------

function Section({
  heading,
  end,
  about: info,
  empty,
  children,
}: {
  heading?: string;
  end?: string;
  about?: string;
  empty: boolean;
  children: ReactNode;
}) {
  return (
    <Group heading={heading} end={end} about={info}>
      {empty && <p className="px-4 py-3 text-center text-fg-muted">Nothing here yet.</p>}
      {children}
    </Group>
  );
}

function Items({ heading, items, action }: { heading: string; items: Item[]; action?: ReactNode }) {
  return (
    <Section heading={heading} empty={items.length === 0}>
      <Folded
        items={items}
        keyOf={(item) => item.id}
        render={(item) => <ItemRow item={item} />}
        action={action}
      />
    </Section>
  );
}

function ItemRow({ item }: { item: Item }) {
  return (
    <div className="flex flex-col gap-1.5 px-4 py-3">
      <span className="flex items-center justify-between gap-3">
        <span className="font-semibold">
          {item.kind} <span className="font-normal text-fg-muted">for {item.owner}</span>
        </span>
        <Status tone={item.tone}>{item.status}</Status>
      </span>
      {item.progress !== undefined && <Progress value={item.progress} />}
      <span data-tone={item.tone} className="status text-small">
        {item.summary}
      </span>
      <span className="text-small text-fg-muted">{item.when}</span>
    </div>
  );
}

function Progress({ value }: { value: number }) {
  return (
    <span aria-hidden className="share block h-1.5 overflow-hidden rounded-full">
      <span
        className="share-part block h-full rounded-full"
        style={{ width: `${String(value * 100)}%` }}
      />
    </span>
  );
}

function ScheduleRow({ s }: { s: Schedule }) {
  return (
    <div className="flex flex-col px-4 py-3">
      <span className="flex items-baseline justify-between gap-3">
        <span className="font-semibold">{s.kind}</span>
        <span className="text-small text-fg-muted">{s.every}</span>
      </span>
      <ScheduleLast s={s} />
    </div>
  );
}

function ScheduleLast({ s }: { s: Schedule }) {
  if (s.warn) return <Status tone="bad">{s.last}</Status>;
  return <span className="text-small text-fg-muted">{s.last}</span>;
}
